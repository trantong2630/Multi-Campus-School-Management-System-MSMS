using Microsoft.EntityFrameworkCore;
using MSMS.Api.Common.Audit;
using MSMS.Api.Common.Auth;
using MSMS.Api.Common.Errors;
using MSMS.Api.Common.Rules;
using MSMS.Api.Common.Time;
using MSMS.Api.Data;
using MSMS.Api.Data.Entities;
using MSMS.Api.Modules.Grd.Dtos;

namespace MSMS.Api.Modules.Grd.Services;

/// <summary>
/// GRD-03 Xét duyệt cuối năm (BR-33). Trước khi duyệt, màn hình hiện kết quả dự kiến tính thẳng từ sổ điểm và rèn luyện cả năm. Hiệu trưởng
/// duyệt khi mọi học sinh đã đủ dữ liệu: hệ thống chụp mức học tập, rèn luyện, số ngày nghỉ, danh hiệu và quyết định lên lớp / ở lại / kiểm tra
/// lại / rèn luyện hè vào YearResult, sổ điểm và rèn luyện khóa hẳn. Hè: giáo viên đã dạy môn đó của lớp trong năm nhập điểm kiểm tra lại,
/// giáo viên chủ nhiệm đánh giá rèn luyện hè (Hiệu trưởng nhập thay được cả hai), Hiệu trưởng duyệt sau hè. Kết chuyển năm học, bảng điều khiển và các module khác đọc kết quả từ YearResult.
/// </summary>
public sealed class YearResultService(MsmsDbContext db, IClock clock, GradeAccess access, ClassSummaryService summaries, GradeData data,
    ScopeResolver scope, AuditWriter audit, GradeNotifier notifier)
{
    /// <summary>
    /// Tình hình và danh sách học sinh trong phạm vi người xem: dự kiến khi chưa duyệt, kết quả đã chụp khi đã duyệt. Sau khi duyệt, giáo viên
    /// bộ môn thấy thêm các em lớp khác phải kiểm tra lại môn mình đã dạy trong năm.
    /// </summary>
    public async Task<YearReviewDto> ReviewAsync(int yearId)
    {
        var year = await LoadYearAsync(yearId);
        var all = await ClassesWithPupilsAsync(year);
        var classes = new List<Class>();
        foreach (var c in all)
            if (await SeesClassAsync(c.ClassId, c.CampusId, year)) classes.Add(c);
        if (year.ResultsApprovedAt is null)
        {
            var preview = await PreviewRowsAsync(year, classes);
            return new YearReviewDto(await StatusAsync(year, classes.Count, preview), preview);
        }

        var seen = classes.Select(c => c.ClassId).ToHashSet();
        var taught = await access.YearSubjectsAsync(await data.SemestersAsync(yearId), all.Select(c => c.ClassId).ToList());
        var rows = (await SavedRowsAsync(year, seen.Union(taught.Select(t => t.ClassId)).ToList(), null, taught))
            .Where(r => seen.Contains(r.ClassId) || r.RetestSubjects.Any(s => taught.Contains((r.ClassId, s.SubjectId))))
            .ToList();
        return new YearReviewDto(await StatusAsync(year, seen.Union(rows.Select(r => r.ClassId)).Count(), rows), rows);
    }

    private async Task<YearStatusDto> StatusAsync(AcademicYear year, int classCount, List<YearResultRowDto> rows)
    {
        var names = await db.Person.AsNoTracking()
            .Where(p => p.PersonId == year.ResultsApprovedByPersonId || p.PersonId == year.SummerApprovedByPersonId)
            .ToDictionaryAsync(p => p.PersonId, p => p.FullName);
        var approved = year.ResultsApprovedAt is not null;
        var summerDone = year.SummerApprovedAt is not null;
        var incomplete = rows.Where(r => r.Incomplete).ToList();
        var undecided = rows.Count(r => !r.Incomplete && r.Outcome == null);

        return new YearStatusDto(year.AcademicYearId, year.Name, classCount,
            year.ResultsApprovedAt, year.ResultsApprovedByPersonId is { } a ? names.GetValueOrDefault(a) : null,
            year.SummerApprovedAt, year.SummerApprovedByPersonId is { } b ? names.GetValueOrDefault(b) : null,
            rows.Count, incomplete.Count, rows.Count(r => r.Outcome == Grading.Promoted), rows.Count(r => r.Outcome == Grading.Graduated),
            rows.Count(r => r.Outcome == Grading.Retained), undecided, rows.Count(r => r.NeedsRetest), rows.Count(r => r.NeedsSummerTraining),
            rows.Count(r => r.Title == Grading.Outstanding), rows.Count(r => r.Title == Grading.Excellent),
            incomplete.GroupBy(r => r.ClassName).Select(g => $"{g.Key} ({g.Count()})").ToList(),
            CanApprove: access.IsPrincipal && !approved && classCount > 0 && incomplete.Count == 0,
            CanCancel: access.IsPrincipal && approved && !summerDone && !await RolledOverAsync(year),
            CanApproveSummer: access.IsPrincipal && approved && !summerDone && undecided > 0);
    }

    /// <summary>Kết quả dự kiến từng học sinh: tính từ sổ điểm, rèn luyện và số ngày nghỉ cả năm, theo đúng quy tắc sẽ chụp khi duyệt.</summary>
    private async Task<List<YearResultRowDto>> PreviewRowsAsync(AcademicYear year, IReadOnlyList<Class> classes)
    {
        var semesters = await data.SemestersAsync(year.AcademicYearId);
        var list = new List<YearResultRowDto>();
        foreach (var cls in classes)
        {
            var computed = await summaries.ComputeAsync(cls, year, semesters, Grading.YearTerm);
            var names = computed.Subjects.ToDictionary(s => s.SubjectId, s => s.Name);
            foreach (var row in computed.Rows)
            {
                var d = Decide(cls, row);
                var retest = d is { Retest: true }
                    ? row.Outcomes.Where(GradingRules.NeedsRetest)
                        .Select(o => new RetestSubjectDto(o.SubjectId, names[o.SubjectId], o.AssessmentType, o.Average, o.Passed, null, null, false)).ToList()
                    : [];
                list.Add(new YearResultRowDto(row.Pupil.StudentId, row.Pupil.PersonCode, row.Pupil.FullName, cls.ClassId, cls.Name,
                    row.AcademicLevel, row.Conduct, row.AbsentDays, row.Title, d?.Retest ?? false, d?.Summer ?? false, null, null, d?.Outcome,
                    d is null, retest, false));
            }
        }
        return list;
    }

    /// <summary>Quyết định cuối năm của một học sinh; null khi chưa đủ mức học tập hoặc rèn luyện cả năm.</summary>
    private static (bool Retest, bool Summer, string? Outcome)? Decide(Class cls, ComputedRow row) =>
        row.AcademicLevel is null || row.Conduct is null
            ? null
            : GradingRules.YearDecision(row.AcademicLevel, row.Conduct, row.AbsentDays, cls.GradeLevel == RolloverRules.MaxGrade);

    /// <summary>
    /// Kết quả đã chụp của các lớp (lọc một học sinh nếu có), kèm môn phải kiểm tra lại, quyền nhập điểm kiểm tra lại từng môn và quyền ghi
    /// rèn luyện hè. taught: lớp × môn giáo viên đã dạy trong năm (null thì tự tra).
    /// </summary>
    private async Task<List<YearResultRowDto>> SavedRowsAsync(AcademicYear year, List<int> classIds, int? studentId,
        HashSet<(int ClassId, int SubjectId)>? taught = null)
    {
        var rows = await db.YearResult.AsNoTracking()
            .Where(r => r.AcademicYearId == year.AcademicYearId && classIds.Contains(r.ClassId) && (studentId == null || r.StudentId == studentId))
            .Select(r => new
            {
                r.StudentId, r.Student.Student.PersonCode, r.Student.Student.FullName, r.ClassId, ClassName = r.Class.Name, r.Class.GradeLevel,
                r.AcademicLevel, r.Conduct, r.AbsentDays, r.Title, r.NeedsRetest, r.NeedsSummerTraining, r.SummerPassed, r.RetestAcademicLevel, r.Outcome,
            }).OrderBy(r => r.GradeLevel).ThenBy(r => r.ClassName).ThenBy(r => r.FullName).ToListAsync();

        var homeroom = new HashSet<int>();
        if (access.IsTeacher)
            foreach (var id in rows.Select(r => r.ClassId).Distinct())
                if (await access.IsHomeroomAsync(id, year.EndDate)) homeroom.Add(id);

        var summerOpen = year.SummerApprovedAt is null;
        taught ??= await access.YearSubjectsAsync(await data.SemestersAsync(year.AcademicYearId), classIds);
        var retest = await RetestSubjectsAsync(year, rows.Where(r => r.NeedsRetest).Select(r => (r.StudentId, r.ClassId)).ToList(),
            (classId, subjectId) => summerOpen && (access.IsPrincipal || taught.Contains((classId, subjectId))));
        return rows.Select(r => new YearResultRowDto(r.StudentId, r.PersonCode, r.FullName, r.ClassId, r.ClassName, r.AcademicLevel, r.Conduct,
            r.AbsentDays, r.Title, r.NeedsRetest, r.NeedsSummerTraining, r.SummerPassed, r.RetestAcademicLevel, r.Outcome, false,
            retest.GetValueOrDefault(r.StudentId) ?? [],
            summerOpen && r.NeedsSummerTraining && (access.IsPrincipal || homeroom.Contains(r.ClassId)))).ToList();
    }

    /// <summary>
    /// Hiệu trưởng duyệt kết quả năm học khi mọi học sinh còn học ở ngày cuối năm đã đủ mức học tập và rèn luyện cả năm. Chụp kết quả vào
    /// YearResult; từ đây sổ điểm và rèn luyện năm học khóa hẳn (BR-31, BR-33).
    /// </summary>
    public async Task<YearReviewDto> ApproveAsync(int yearId)
    {
        EnsurePrincipal();
        var year = await db.AcademicYear.FirstOrDefaultAsync(y => y.AcademicYearId == yearId) ?? throw ApiException.NotFound("Không tìm thấy năm học.");
        if (year.ResultsApprovedAt is not null) throw ApiException.BadRequest($"Năm học {year.Name} đã duyệt kết quả.");
        var classes = await ClassesWithPupilsAsync(year);
        if (classes.Count == 0) throw ApiException.BadRequest($"Năm học {year.Name} chưa có lớp nào có học sinh.");

        var semesters = await data.SemestersAsync(yearId);
        var now = clock.Now;
        var results = new List<YearResult>();
        var missing = new List<string>();
        var news = new List<PupilNews>();
        var retests = new List<RetestNeed>();
        foreach (var cls in classes)
        {
            var computed = await summaries.ComputeAsync(cls, year, semesters, Grading.YearTerm);
            var names = computed.Subjects.ToDictionary(s => s.SubjectId, s => s.Name);
            var lacking = 0;
            foreach (var row in computed.Rows)
            {
                if (Decide(cls, row) is not { } d) { lacking++; continue; }
                var failed = d.Retest ? row.Outcomes.Where(GradingRules.NeedsRetest).Select(o => o.SubjectId).ToList() : [];
                retests.AddRange(failed.Select(id => new RetestNeed(cls.ClassId, cls.Name, id, names[id])));
                news.Add(new PupilNews(row.Pupil.StudentId, row.Pupil.FullName,
                    GradeNotifier.OutcomeText(d.Outcome, d.Retest, d.Summer, failed.Select(id => names[id]).ToList(), row.Title)));
                results.Add(new YearResult
                {
                    StudentId = row.Pupil.StudentId, AcademicYearId = yearId, ClassId = cls.ClassId, AcademicLevel = row.AcademicLevel!, Conduct = row.Conduct!,
                    AbsentDays = row.AbsentDays, Title = row.Title, NeedsRetest = d.Retest, NeedsSummerTraining = d.Summer, Outcome = d.Outcome, CreatedAt = now,
                });
            }
            if (lacking > 0) missing.Add($"{cls.Name} ({lacking})");
        }
        if (missing.Count > 0)
            throw ApiException.BadRequest($"Còn học sinh chưa đủ điểm hoặc rèn luyện cả năm: {string.Join(", ", missing.Take(8))}{(missing.Count > 8 ? "…" : "")}.");

        db.YearResult.AddRange(results);
        year.ResultsApprovedAt = now;
        year.ResultsApprovedByPersonId = access.PersonId;
        audit.Add(AuditCategories.Grades, AuditActions.ApproveYearResults, null, ("Năm học", year.Name), ("Số học sinh", results.Count));
        await notifier.YearApprovedAsync(year, semesters, news, retests);
        await db.SaveChangesAsync();
        return await ReviewAsync(yearId);
    }

    /// <summary>Hủy duyệt khi phát hiện sai sót: chỉ khi chưa duyệt sau hè và chưa kết chuyển. Xóa kết quả đã chụp và điểm kiểm tra lại.</summary>
    public async Task<YearReviewDto> CancelAsync(int yearId)
    {
        EnsurePrincipal();
        var year = await db.AcademicYear.FirstOrDefaultAsync(y => y.AcademicYearId == yearId) ?? throw ApiException.NotFound("Không tìm thấy năm học.");
        if (year.ResultsApprovedAt is null) throw ApiException.BadRequest("Năm học chưa duyệt kết quả.");
        if (year.SummerApprovedAt is not null) throw ApiException.BadRequest("Đã duyệt kết quả sau hè nên không hủy duyệt được.");
        if (await RolledOverAsync(year)) throw ApiException.BadRequest("Đã kết chuyển học sinh sang năm học mới nên không hủy duyệt được.");

        await using var tx = await db.Database.BeginTransactionAsync();
        await db.RetestScore.Where(r => r.AcademicYearId == yearId).ExecuteDeleteAsync();
        await db.YearResult.Where(r => r.AcademicYearId == yearId).ExecuteDeleteAsync();
        year.ResultsApprovedAt = null;
        year.ResultsApprovedByPersonId = null;
        audit.Add(AuditCategories.Grades, AuditActions.CancelYearResults, null, ("Năm học", year.Name));
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        return await ReviewAsync(yearId);
    }

    /// <summary>
    /// Nhập điểm kiểm tra lại các môn chưa đạt của học sinh phải kiểm tra lại (trước khi duyệt sau hè): giáo viên đã dạy môn đó của lớp trong
    /// năm nhập môn mình; Hiệu trưởng nhập thay được mọi môn.
    /// </summary>
    public async Task<YearResultRowDto> SaveRetestAsync(int yearId, SaveRetestRequest r)
    {
        if (!access.IsPrincipal && !access.IsTeacher) throw ApiException.Forbidden("Chỉ giáo viên dạy môn hoặc Hiệu trưởng nhập điểm kiểm tra lại.");
        var (year, result) = await LoadSummerRowAsync(yearId, r.StudentId);
        if (!result.NeedsRetest) throw ApiException.BadRequest("Học sinh này không phải kiểm tra lại.");
        var taught = await access.YearSubjectsAsync(await data.SemestersAsync(yearId), [result.ClassId]);
        var allowed = (await RetestSubjectsAsync(year, [(result.StudentId, result.ClassId)], (_, _) => true)).GetValueOrDefault(result.StudentId) ?? [];
        var now = clock.Now;
        var existing = await db.RetestScore.Where(x => x.StudentId == r.StudentId && x.AcademicYearId == yearId).ToListAsync();
        foreach (var i in r.Items ?? [])
        {
            var subject = allowed.FirstOrDefault(s => s.SubjectId == i.SubjectId)
                ?? throw ApiException.BadRequest("Môn này không nằm trong danh sách phải kiểm tra lại của học sinh.");
            if (!access.IsPrincipal && !taught.Contains((result.ClassId, i.SubjectId)))
                throw ApiException.Forbidden($"Chỉ giáo viên đã dạy {subject.SubjectName} của lớp hoặc Hiệu trưởng nhập điểm kiểm tra lại môn này.");
            if (subject.AssessmentType == Grading.Score)
            {
                if (i.Value is { } v && (v < 0 || v > 10 || v * 10 != decimal.Truncate(v * 10)))
                    throw ApiException.BadRequest($"{subject.SubjectName}: điểm phải từ 0 đến 10, lấy tới một chữ số thập phân.");
            }
            var row = existing.FirstOrDefault(x => x.SubjectId == i.SubjectId);
            var value = subject.AssessmentType == Grading.Score ? i.Value : null;
            var passed = subject.AssessmentType == Grading.Comment ? i.Passed : null;
            if (value is null && passed is null)
            {
                if (row is not null) db.RetestScore.Remove(row);
                continue;
            }
            if (row is null) db.RetestScore.Add(row = new RetestScore { StudentId = r.StudentId, AcademicYearId = yearId, SubjectId = i.SubjectId });
            row.Value = value;
            row.Passed = passed;
            row.UpdatedByPersonId = access.PersonId;
            row.UpdatedAt = now;
        }
        await db.SaveChangesAsync();
        return (await SavedRowsAsync(year, [result.ClassId], r.StudentId, taught)).Single();
    }

    /// <summary>Giáo viên chủ nhiệm (hoặc Hiệu trưởng) ghi kết quả rèn luyện hè: Đạt / Chưa đạt.</summary>
    public async Task<YearResultRowDto> SaveSummerConductAsync(int yearId, SaveSummerConductRequest r)
    {
        var (year, result) = await LoadSummerRowAsync(yearId, r.StudentId);
        if (!result.NeedsSummerTraining) throw ApiException.BadRequest("Học sinh này không phải rèn luyện trong hè.");
        if (!access.IsPrincipal && !(access.IsTeacher && await access.IsHomeroomAsync(result.ClassId, year.EndDate)))
            throw ApiException.Forbidden("Chỉ giáo viên chủ nhiệm của lớp hoặc Hiệu trưởng đánh giá rèn luyện hè.");
        var tracked = await db.YearResult.FirstAsync(x => x.YearResultId == result.YearResultId);
        tracked.SummerPassed = r.Passed;
        await db.SaveChangesAsync();
        return (await SavedRowsAsync(year, [result.ClassId], r.StudentId)).Single();
    }

    /// <summary>
    /// Hiệu trưởng duyệt kết quả sau hè (BR-33): điểm kiểm tra lại thay kết quả cả năm của môn đó rồi xếp lại mức học tập; rèn luyện hè phải Đạt.
    /// Phải nhập đủ điểm kiểm tra lại mọi môn và đánh giá rèn luyện hè của mọi em xét hè mới duyệt được; thiếu thì báo các ô còn thiếu.
    /// </summary>
    public async Task<YearReviewDto> ApproveSummerAsync(int yearId)
    {
        EnsurePrincipal();
        var year = await db.AcademicYear.FirstOrDefaultAsync(y => y.AcademicYearId == yearId) ?? throw ApiException.NotFound("Không tìm thấy năm học.");
        if (year.ResultsApprovedAt is null) throw ApiException.BadRequest("Duyệt kết quả năm học trước rồi mới duyệt sau hè.");
        if (year.SummerApprovedAt is not null) throw ApiException.BadRequest("Đã duyệt kết quả sau hè.");

        var pending = await db.YearResult.Include(r => r.Class).Where(r => r.AcademicYearId == yearId && r.Outcome == null).ToListAsync();
        var semesters = await data.SemestersAsync(yearId);
        var retestScores = await db.RetestScore.AsNoTracking().Where(r => r.AcademicYearId == yearId).ToListAsync();
        var subjectNames = await db.Subject.AsNoTracking().ToDictionaryAsync(s => s.SubjectId, s => s.Name);
        var decide = new List<(YearResult Row, IReadOnlyCollection<SubjectOutcome> Outcomes, Dictionary<int, (decimal? Value, bool? Passed)> Retest)>();
        var missing = new List<string>();
        foreach (var g in pending.GroupBy(r => r.ClassId))
        {
            var cls = g.First().Class;
            var computed = (await summaries.ComputeAsync(cls, year, semesters, Grading.YearTerm)).Rows.ToDictionary(x => x.Pupil.StudentId);
            foreach (var r in g)
            {
                IReadOnlyCollection<SubjectOutcome> outcomes = computed.TryGetValue(r.StudentId, out var row) ? row.Outcomes : [];
                var retest = retestScores.Where(x => x.StudentId == r.StudentId).ToDictionary(x => x.SubjectId, x => (x.Value, x.Passed));
                if (r.NeedsRetest)
                    missing.AddRange(outcomes.Where(GradingRules.NeedsRetest)
                        .Where(s => !retest.TryGetValue(s.SubjectId, out var v) || v.Value is null && v.Passed is null)
                        .Select(s => $"điểm kiểm tra lại {subjectNames.GetValueOrDefault(s.SubjectId)} {cls.Name}"));
                if (r.NeedsSummerTraining && r.SummerPassed is null) missing.Add($"rèn luyện hè {cls.Name}");
                decide.Add((r, outcomes, retest));
            }
        }
        // Phải nhập đủ mới duyệt (BR-33): ô bỏ trống không được tự thành ở lại lớp.
        if (missing.Count > 0)
            throw ApiException.BadRequest("Còn thiếu " + string.Join(", ", missing.GroupBy(m => m).Select(m => $"{m.Key} ({m.Count()} em)")) + ". Nhập đủ rồi duyệt lại.");
        foreach (var (r, outcomes, retest) in decide)
            (r.RetestAcademicLevel, r.Outcome) = GradingRules.SummerDecision(outcomes, retest, r.NeedsRetest, r.NeedsSummerTraining, r.SummerPassed,
                r.Class.GradeLevel == RolloverRules.MaxGrade);
        year.SummerApprovedAt = clock.Now;
        year.SummerApprovedByPersonId = access.PersonId;
        var ids = pending.Select(r => r.StudentId).ToList();
        var fullNames = await db.Person.AsNoTracking().Where(p => ids.Contains(p.PersonId)).ToDictionaryAsync(p => p.PersonId, p => p.FullName);
        await notifier.SummerApprovedAsync(year, pending.Select(r =>
            new PupilNews(r.StudentId, fullNames[r.StudentId], GradeNotifier.OutcomeText(r.Outcome, false, false, [], r.Title))).ToList());
        audit.Add(AuditCategories.Grades, AuditActions.ApproveSummerResults, null, ("Năm học", year.Name), ("Số học sinh xét hè", pending.Count));
        await db.SaveChangesAsync();
        return await ReviewAsync(yearId);
    }

    /// <summary>Kết quả các năm học đã duyệt của một học sinh (hồ sơ học sinh; bảng điều khiển, trợ lý đọc cùng nguồn YearResult).</summary>
    public async Task<List<StudentYearResultDto>> StudentResultsAsync(int studentId)
    {
        var visible = await scope.FilterStudentProfileAsync(db.StudentProfile.AsNoTracking().Where(s => s.StudentId == studentId));
        if (!await visible.AnyAsync()) throw ApiException.NotFound("Không tìm thấy hồ sơ học sinh.");
        return await db.YearResult.AsNoTracking().Where(r => r.StudentId == studentId)
            .OrderByDescending(r => r.AcademicYear.StartDate)
            .Select(r => new StudentYearResultDto(r.AcademicYearId, r.AcademicYear.Name, r.Class.Name, r.AcademicLevel, r.Conduct, r.AbsentDays,
                r.Title, r.RetestAcademicLevel, r.Outcome))
            .ToListAsync();
    }

    /// <summary>Môn phải kiểm tra lại của từng học sinh (ĐTBmcn dưới 5,0 hoặc Chưa đạt) kèm điểm kiểm tra lại đã nhập và quyền nhập theo lớp × môn.</summary>
    private async Task<Dictionary<int, List<RetestSubjectDto>>> RetestSubjectsAsync(AcademicYear year, List<(int StudentId, int ClassId)> pupils,
        Func<int, int, bool> canEdit)
    {
        var result = new Dictionary<int, List<RetestSubjectDto>>();
        if (pupils.Count == 0) return result;
        var semesters = await data.SemestersAsync(year.AcademicYearId);
        var ids = pupils.Select(p => p.StudentId).ToList();
        var saved = await db.RetestScore.AsNoTracking().Where(r => r.AcademicYearId == year.AcademicYearId && ids.Contains(r.StudentId)).ToListAsync();
        foreach (var g in pupils.GroupBy(p => p.ClassId))
        {
            var cls = await db.Class.AsNoTracking().FirstAsync(c => c.ClassId == g.Key);
            var computed = await summaries.ComputeAsync(cls, year, semesters, Grading.YearTerm);
            var names = computed.Subjects.ToDictionary(s => s.SubjectId, s => s.Name);
            foreach (var row in computed.Rows.Where(x => g.Any(p => p.StudentId == x.Pupil.StudentId)))
                result[row.Pupil.StudentId] = row.Outcomes.Where(GradingRules.NeedsRetest).Select(o =>
                {
                    var s = saved.FirstOrDefault(x => x.StudentId == row.Pupil.StudentId && x.SubjectId == o.SubjectId);
                    return new RetestSubjectDto(o.SubjectId, names[o.SubjectId], o.AssessmentType, o.Average, o.Passed, s?.Value, s?.Passed, canEdit(g.Key, o.SubjectId));
                }).ToList();
        }
        return result;
    }

    private async Task<(AcademicYear, YearResult)> LoadSummerRowAsync(int yearId, int studentId)
    {
        var year = await LoadYearAsync(yearId);
        if (year.ResultsApprovedAt is null) throw ApiException.BadRequest("Năm học chưa duyệt kết quả.");
        if (year.SummerApprovedAt is not null) throw ApiException.BadRequest("Đã duyệt kết quả sau hè nên không sửa được.");
        var result = await db.YearResult.AsNoTracking().FirstOrDefaultAsync(r => r.AcademicYearId == yearId && r.StudentId == studentId)
            ?? throw ApiException.NotFound("Không tìm thấy kết quả năm học của học sinh.");
        return (year, result);
    }

    /// <summary>Lớp đang hoạt động có học sinh còn học ở ngày cuối năm (lớp cần tổng kết).</summary>
    private Task<List<Class>> ClassesWithPupilsAsync(AcademicYear year) =>
        db.Class.AsNoTracking().Where(c => c.AcademicYearId == year.AcademicYearId && c.IsActive)
            .Where(c => c.Enrollment.AsQueryable().Where(EnrollmentRules.ActiveAt(year.EndDate)).Any())
            .OrderBy(c => c.GradeLevel).ThenBy(c => c.Name).ToListAsync();

    /// <summary>Đã kết chuyển: có học sinh của năm học này được xếp vào lớp năm sau, hoặc đã tốt nghiệp theo kết quả năm học này.</summary>
    private Task<bool> RolledOverAsync(AcademicYear year) =>
        db.YearResult.AnyAsync(r => r.AcademicYearId == year.AcademicYearId
            && (r.Student.Enrollment.Any(e => e.Class.AcademicYear.StartDate > year.StartDate) || r.Student.Status == "Graduated"));

    private async Task<bool> SeesClassAsync(int classId, int campusId, AcademicYear year) =>
        await access.ManagerSeesAsync(campusId) || (access.IsTeacher && await access.IsHomeroomAsync(classId, year.EndDate));

    private async Task<AcademicYear> LoadYearAsync(int yearId) =>
        await db.AcademicYear.AsNoTracking().FirstOrDefaultAsync(y => y.AcademicYearId == yearId) ?? throw ApiException.NotFound("Không tìm thấy năm học.");

    private void EnsurePrincipal()
    {
        if (!access.IsPrincipal) throw ApiException.Forbidden("Chỉ Hiệu trưởng duyệt kết quả.");
    }
}
