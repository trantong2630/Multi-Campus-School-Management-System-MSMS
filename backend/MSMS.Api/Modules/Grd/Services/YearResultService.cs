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
/// GRD-03 Kết quả năm học (BR-33). Hiệu trưởng duyệt khi mọi lớp đã chốt tổng kết hai học kỳ: hệ thống chụp lại mức học tập, rèn luyện,
/// số buổi nghỉ, danh hiệu và quyết định lên lớp / ở lại / xét hè. Hè: nhân viên hành chính nhập điểm kiểm tra lại, giáo viên chủ nhiệm
/// đánh giá rèn luyện hè, Hiệu trưởng duyệt kết quả xét hè. Kết chuyển năm học dựa trên kết quả này.
/// </summary>
public sealed class YearResultService(MsmsDbContext db, IClock clock, GradeAccess access, ClassSummaryService summaries, GradeData data,
    ScopeResolver scope, AuditWriter audit)
{
    public async Task<YearStatusDto> StatusAsync(int yearId)
    {
        var year = await LoadYearAsync(yearId);
        var classes = await ClassesWithPupilsAsync(year);
        var visible = new List<int>();
        foreach (var c in classes)
            if (await SeesClassAsync(c.ClassId, c.CampusId, year)) visible.Add(c.ClassId);
        var closed = await db.ClassReview.Where(r => visible.Contains(r.ClassId) && r.Term == 2).Select(r => r.ClassId).Distinct().CountAsync();
        var allClosed = await AllClosedAsync(classes.Select(c => c.ClassId).ToList()) is { Count: 0 };

        var results = await db.YearResult.AsNoTracking().Where(r => r.AcademicYearId == yearId && visible.Contains(r.ClassId))
            .Select(r => new { r.Outcome, r.NeedsRetest, r.NeedsSummerTraining, r.Title }).ToListAsync();
        var names = await db.Person.AsNoTracking()
            .Where(p => p.PersonId == year.ResultsApprovedByPersonId || p.PersonId == year.SummerApprovedByPersonId)
            .ToDictionaryAsync(p => p.PersonId, p => p.FullName);
        var approved = year.ResultsApprovedAt is not null;
        var summerDone = year.SummerApprovedAt is not null;
        var undecided = results.Count(r => r.Outcome == null);

        return new YearStatusDto(year.AcademicYearId, year.Name, visible.Count, closed,
            year.ResultsApprovedAt, year.ResultsApprovedByPersonId is { } a ? names.GetValueOrDefault(a) : null,
            year.SummerApprovedAt, year.SummerApprovedByPersonId is { } b ? names.GetValueOrDefault(b) : null,
            results.Count, results.Count(r => r.Outcome == Grading.Promoted), results.Count(r => r.Outcome == Grading.Graduated),
            results.Count(r => r.Outcome == Grading.Retained), undecided,
            results.Count(r => r.NeedsRetest), results.Count(r => r.NeedsSummerTraining),
            results.Count(r => r.Title == Grading.Outstanding), results.Count(r => r.Title == Grading.Excellent),
            CanApprove: access.IsPrincipal && !approved && allClosed && classes.Count > 0,
            CanCancel: access.IsPrincipal && approved && !summerDone && !await RolledOverAsync(year),
            CanApproveSummer: access.IsPrincipal && approved && !summerDone && undecided > 0,
            CanEnterRetest: access.IsOfficeStaff && approved && !summerDone);
    }

    /// <summary>Danh sách kết quả đã duyệt. Filter: all, summer (phải kiểm tra lại hoặc rèn luyện hè), retained, titles.</summary>
    public async Task<List<YearResultRowDto>> ListAsync(int yearId, int? classId, string? filter)
    {
        var year = await LoadYearAsync(yearId);
        var q = db.YearResult.AsNoTracking().Where(r => r.AcademicYearId == yearId && (classId == null || r.ClassId == classId));
        q = filter switch
        {
            null or "" or "all" => q,
            "summer" => q.Where(r => r.NeedsRetest || r.NeedsSummerTraining),
            "retained" => q.Where(r => r.Outcome == Grading.Retained),
            "titles" => q.Where(r => r.Title != null),
            _ => throw ApiException.BadRequest("Bộ lọc không hợp lệ."),
        };
        var rows = await q.Select(r => new
        {
            r.StudentId, r.Student.Student.PersonCode, r.Student.Student.FullName, r.ClassId, ClassName = r.Class.Name, r.Class.CampusId, r.Class.GradeLevel,
            r.AcademicLevel, r.Conduct, r.AbsentSessions, r.Title, r.NeedsRetest, r.NeedsSummerTraining, r.SummerPassed, r.RetestAcademicLevel, r.Outcome,
        }).OrderBy(r => r.GradeLevel).ThenBy(r => r.ClassName).ThenBy(r => r.FullName).ToListAsync();

        var visibleClasses = new Dictionary<int, (bool Sees, bool Homeroom)>();
        foreach (var c in rows.Select(r => (r.ClassId, r.CampusId)).Distinct())
            visibleClasses[c.ClassId] = (await SeesClassAsync(c.ClassId, c.CampusId, year),
                access.IsTeacher && await access.IsHomeroomAsync(c.ClassId, year.EndDate));
        rows = rows.Where(r => visibleClasses[r.ClassId].Sees).ToList();

        var retest = await RetestSubjectsAsync(year, rows.Where(r => r.NeedsRetest).Select(r => (r.StudentId, r.ClassId)).ToList());
        var summerOpen = year.SummerApprovedAt is null;
        return rows.Select(r => new YearResultRowDto(r.StudentId, r.PersonCode, r.FullName, r.ClassId, r.ClassName, r.AcademicLevel, r.Conduct,
            r.AbsentSessions, r.Title, r.NeedsRetest, r.NeedsSummerTraining, r.SummerPassed, r.RetestAcademicLevel, r.Outcome,
            retest.GetValueOrDefault(r.StudentId) ?? [],
            summerOpen && r.NeedsSummerTraining && (access.IsPrincipal || visibleClasses[r.ClassId].Homeroom))).ToList();
    }

    /// <summary>
    /// Hiệu trưởng duyệt kết quả năm học: mọi lớp có học sinh đã chốt tổng kết hai học kỳ. Chụp kết quả cả năm của từng học sinh còn học
    /// ở ngày cuối năm vào YearResult; từ đây sổ điểm và rèn luyện năm học khóa hẳn (BR-31, BR-33).
    /// </summary>
    public async Task<YearStatusDto> ApproveAsync(int yearId)
    {
        EnsurePrincipal();
        var year = await db.AcademicYear.FirstOrDefaultAsync(y => y.AcademicYearId == yearId) ?? throw ApiException.NotFound("Không tìm thấy năm học.");
        if (year.ResultsApprovedAt is not null) throw ApiException.BadRequest($"Năm học {year.Name} đã duyệt kết quả.");
        var classes = await ClassesWithPupilsAsync(year);
        if (classes.Count == 0) throw ApiException.BadRequest($"Năm học {year.Name} chưa có lớp nào có học sinh.");
        var open = await AllClosedAsync(classes.Select(c => c.ClassId).ToList());
        if (open.Count > 0)
            throw ApiException.BadRequest($"Còn {open.Count} lớp chưa chốt tổng kết đủ hai học kỳ: {string.Join(", ", open.Take(6))}{(open.Count > 6 ? "…" : "")}.");

        var semesters = await data.SemestersAsync(yearId);
        var now = clock.Now;
        var count = 0;
        foreach (var cls in classes)
        {
            var computed = await summaries.ComputeAsync(cls, year, semesters, Grading.YearTerm);
            foreach (var row in computed.Rows)
            {
                if (row.AcademicLevel is null || row.Conduct is null)
                    throw ApiException.BadRequest($"Lớp {cls.Name}: {row.Pupil.FullName} chưa đủ kết quả cả năm. Mở lại tổng kết học kỳ II để bổ sung.");
                var (retest, summer, outcome) = GradingRules.YearDecision(row.AcademicLevel, row.Conduct, row.AbsentSessions, cls.GradeLevel == RolloverRules.MaxGrade);
                db.YearResult.Add(new YearResult
                {
                    StudentId = row.Pupil.StudentId, AcademicYearId = yearId, ClassId = cls.ClassId, AcademicLevel = row.AcademicLevel, Conduct = row.Conduct,
                    AbsentSessions = row.AbsentSessions, Title = row.Title, NeedsRetest = retest, NeedsSummerTraining = summer, Outcome = outcome, CreatedAt = now,
                });
                count++;
            }
        }
        year.ResultsApprovedAt = now;
        year.ResultsApprovedByPersonId = access.PersonId;
        audit.Add(AuditCategories.Grades, AuditActions.ApproveYearResults, null, ("Năm học", year.Name), ("Số học sinh", count));
        await db.SaveChangesAsync();
        return await StatusAsync(yearId);
    }

    /// <summary>Hủy duyệt khi phát hiện sai sót: chỉ khi chưa duyệt xét hè và chưa kết chuyển. Xóa kết quả đã chụp và điểm kiểm tra lại.</summary>
    public async Task<YearStatusDto> CancelAsync(int yearId)
    {
        EnsurePrincipal();
        var year = await db.AcademicYear.FirstOrDefaultAsync(y => y.AcademicYearId == yearId) ?? throw ApiException.NotFound("Không tìm thấy năm học.");
        if (year.ResultsApprovedAt is null) throw ApiException.BadRequest("Năm học chưa duyệt kết quả.");
        if (year.SummerApprovedAt is not null) throw ApiException.BadRequest("Đã duyệt kết quả xét hè nên không hủy duyệt được.");
        if (await RolledOverAsync(year)) throw ApiException.BadRequest("Đã kết chuyển học sinh sang năm học mới nên không hủy duyệt được.");

        await using var tx = await db.Database.BeginTransactionAsync();
        await db.RetestScore.Where(r => r.AcademicYearId == yearId).ExecuteDeleteAsync();
        await db.YearResult.Where(r => r.AcademicYearId == yearId).ExecuteDeleteAsync();
        year.ResultsApprovedAt = null;
        year.ResultsApprovedByPersonId = null;
        audit.Add(AuditCategories.Grades, AuditActions.CancelYearResults, null, ("Năm học", year.Name));
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        return await StatusAsync(yearId);
    }

    /// <summary>Nhân viên hành chính nhập điểm kiểm tra lại các môn chưa đạt của học sinh phải kiểm tra lại (trước khi duyệt xét hè).</summary>
    public async Task<YearResultRowDto> SaveRetestAsync(int yearId, SaveRetestRequest r)
    {
        if (!access.IsOfficeStaff) throw ApiException.Forbidden("Chỉ nhân viên hành chính nhập điểm kiểm tra lại.");
        var (year, result) = await LoadSummerRowAsync(yearId, r.StudentId);
        if (!result.NeedsRetest) throw ApiException.BadRequest("Học sinh này không phải kiểm tra lại.");
        var allowed = (await RetestSubjectsAsync(year, [(result.StudentId, result.ClassId)])).GetValueOrDefault(result.StudentId) ?? [];
        var now = clock.Now;
        var existing = await db.RetestScore.Where(x => x.StudentId == r.StudentId && x.AcademicYearId == yearId).ToListAsync();
        foreach (var i in r.Items ?? [])
        {
            var subject = allowed.FirstOrDefault(s => s.SubjectId == i.SubjectId)
                ?? throw ApiException.BadRequest("Môn này không nằm trong danh sách phải kiểm tra lại của học sinh.");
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
        return (await ListAsync(yearId, result.ClassId, "summer")).First(x => x.StudentId == r.StudentId);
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
        return (await ListAsync(yearId, result.ClassId, "summer")).First(x => x.StudentId == r.StudentId);
    }

    /// <summary>
    /// Hiệu trưởng duyệt kết quả xét hè (BR-33): điểm kiểm tra lại thay kết quả cả năm của môn đó rồi xếp lại mức học tập; rèn luyện hè phải Đạt.
    /// Em nào chưa có điểm kiểm tra lại hoặc chưa được đánh giá rèn luyện hè thì tính là chưa đạt và ở lại lớp.
    /// </summary>
    public async Task<YearStatusDto> ApproveSummerAsync(int yearId)
    {
        EnsurePrincipal();
        var year = await db.AcademicYear.FirstOrDefaultAsync(y => y.AcademicYearId == yearId) ?? throw ApiException.NotFound("Không tìm thấy năm học.");
        if (year.ResultsApprovedAt is null) throw ApiException.BadRequest("Duyệt kết quả năm học trước rồi mới duyệt xét hè.");
        if (year.SummerApprovedAt is not null) throw ApiException.BadRequest("Đã duyệt kết quả xét hè.");

        var pending = await db.YearResult.Include(r => r.Class).Where(r => r.AcademicYearId == yearId && r.Outcome == null).ToListAsync();
        var semesters = await data.SemestersAsync(yearId);
        var retestScores = await db.RetestScore.AsNoTracking().Where(r => r.AcademicYearId == yearId).ToListAsync();
        foreach (var g in pending.GroupBy(r => r.ClassId))
        {
            var cls = g.First().Class;
            var computed = (await summaries.ComputeAsync(cls, year, semesters, Grading.YearTerm)).Rows.ToDictionary(x => x.Pupil.StudentId);
            foreach (var r in g)
            {
                var outcomes = computed.TryGetValue(r.StudentId, out var row) ? row.Outcomes : [];
                var retest = retestScores.Where(x => x.StudentId == r.StudentId).ToDictionary(x => x.SubjectId, x => (x.Value, x.Passed));
                var (level, outcome) = GradingRules.SummerDecision(outcomes, retest, r.NeedsRetest, r.NeedsSummerTraining, r.SummerPassed,
                    cls.GradeLevel == RolloverRules.MaxGrade);
                r.RetestAcademicLevel = level;
                r.Outcome = outcome;
            }
        }
        year.SummerApprovedAt = clock.Now;
        year.SummerApprovedByPersonId = access.PersonId;
        audit.Add(AuditCategories.Grades, AuditActions.ApproveSummerResults, null, ("Năm học", year.Name), ("Số học sinh xét hè", pending.Count));
        await db.SaveChangesAsync();
        return await StatusAsync(yearId);
    }

    /// <summary>Kết quả các năm học đã duyệt của một học sinh, hiện ở hồ sơ học sinh.</summary>
    public async Task<List<StudentYearResultDto>> StudentResultsAsync(int studentId)
    {
        var visible = await scope.FilterStudentProfileAsync(db.StudentProfile.AsNoTracking().Where(s => s.StudentId == studentId));
        if (!await visible.AnyAsync()) throw ApiException.NotFound("Không tìm thấy hồ sơ học sinh.");
        return await db.YearResult.AsNoTracking().Where(r => r.StudentId == studentId)
            .OrderByDescending(r => r.AcademicYear.StartDate)
            .Select(r => new StudentYearResultDto(r.AcademicYearId, r.AcademicYear.Name, r.Class.Name, r.AcademicLevel, r.Conduct, r.AbsentSessions,
                r.Title, r.RetestAcademicLevel, r.Outcome))
            .ToListAsync();
    }

    /// <summary>Môn phải kiểm tra lại của từng học sinh (ĐTBmcn dưới 5,0 hoặc Chưa đạt) kèm điểm kiểm tra lại đã nhập.</summary>
    private async Task<Dictionary<int, List<RetestSubjectDto>>> RetestSubjectsAsync(AcademicYear year, List<(int StudentId, int ClassId)> pupils)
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
                    return new RetestSubjectDto(o.SubjectId, names[o.SubjectId], o.AssessmentType, o.Average, o.Passed, s?.Value, s?.Passed);
                }).ToList();
        }
        return result;
    }

    private async Task<(AcademicYear, YearResult)> LoadSummerRowAsync(int yearId, int studentId)
    {
        var year = await LoadYearAsync(yearId);
        if (year.ResultsApprovedAt is null) throw ApiException.BadRequest("Năm học chưa duyệt kết quả.");
        if (year.SummerApprovedAt is not null) throw ApiException.BadRequest("Đã duyệt kết quả xét hè nên không sửa được.");
        var result = await db.YearResult.AsNoTracking().FirstOrDefaultAsync(r => r.AcademicYearId == yearId && r.StudentId == studentId)
            ?? throw ApiException.NotFound("Không tìm thấy kết quả năm học của học sinh.");
        return (year, result);
    }

    /// <summary>Lớp đang hoạt động có học sinh còn học ở ngày cuối năm (lớp cần tổng kết).</summary>
    private Task<List<Class>> ClassesWithPupilsAsync(AcademicYear year) =>
        db.Class.AsNoTracking().Where(c => c.AcademicYearId == year.AcademicYearId && c.IsActive)
            .Where(c => c.Enrollment.AsQueryable().Where(EnrollmentRules.ActiveAt(year.EndDate)).Any())
            .OrderBy(c => c.GradeLevel).ThenBy(c => c.Name).ToListAsync();

    /// <summary>Tên các lớp chưa chốt đủ hai học kỳ.</summary>
    private async Task<List<string>> AllClosedAsync(List<int> classIds)
    {
        var closed = await db.ClassReview.Where(r => classIds.Contains(r.ClassId)).GroupBy(r => r.ClassId)
            .Where(g => g.Select(r => r.Term).Distinct().Count() == 2).Select(g => g.Key).ToListAsync();
        var open = classIds.Except(closed).ToList();
        return await db.Class.Where(c => open.Contains(c.ClassId)).OrderBy(c => c.Name).Select(c => c.Name).ToListAsync();
    }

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
