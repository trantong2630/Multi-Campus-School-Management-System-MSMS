using Microsoft.EntityFrameworkCore;
using MSMS.Api.Common.Audit;
using MSMS.Api.Common.Errors;
using MSMS.Api.Common.Rules;
using MSMS.Api.Common.Time;
using MSMS.Api.Data;
using MSMS.Api.Data.Entities;
using MSMS.Api.Modules.Grd.Dtos;

namespace MSMS.Api.Modules.Grd.Services;

public sealed record ComputedRow(GradePupil Pupil, IReadOnlyList<SubjectOutcome> Outcomes, string? AcademicLevel, string? Conduct, string? ConductComment,
    int AbsentSessions, string? Title);
public sealed record ComputedSummary(IReadOnlyList<GradeSubject> Subjects, IReadOnlyList<ComputedRow> Rows);

/// <summary>
/// GRD-02 Tổng kết lớp theo học kỳ và cả năm (BR-32): điểm trung bình từng môn, mức học tập tính từ điểm, mức rèn luyện do giáo viên chủ nhiệm
/// xếp, số buổi nghỉ. Hiệu trưởng hoặc hiệu phó phân hiệu chốt tổng kết từng học kỳ; chốt rồi thì sổ điểm và rèn luyện học kỳ đó khóa.
/// </summary>
public sealed class ClassSummaryService(MsmsDbContext db, IClock clock, GradeAccess access, GradeData data, AuditWriter audit)
{
    /// <summary>Lớp xem được kèm tiến độ chốt: quản lý theo phạm vi; giáo viên chỉ lớp mình chủ nhiệm.</summary>
    public async Task<List<ClassProgressDto>> ProgressAsync(int yearId)
    {
        var year = await db.AcademicYear.AsNoTracking().FirstOrDefaultAsync(y => y.AcademicYearId == yearId) ?? throw ApiException.NotFound("Không tìm thấy năm học.");
        var on = HomeroomDate(year);
        var classes = await db.Class.AsNoTracking().Where(c => c.AcademicYearId == yearId && c.IsActive)
            .Select(c => new
            {
                c.ClassId, c.Name, CampusName = c.Campus.Name, c.CampusId, c.GradeLevel,
                Students = c.Enrollment.AsQueryable().Where(EnrollmentRules.ActiveAt(on)).Count(),
                Homeroom = c.HomeroomAssignment.Where(h => h.StartDate <= on && (h.EndDate == null || h.EndDate >= on)).Select(h => new { h.StaffId, h.Staff.Staff.FullName }).FirstOrDefault(),
                Closed = db.ClassReview.Where(r => r.ClassId == c.ClassId).Select(r => r.Term).ToList(),
            })
            .OrderBy(c => c.GradeLevel).ThenBy(c => c.Name).ThenBy(c => c.CampusName)
            .ToListAsync();

        var result = new List<ClassProgressDto>();
        foreach (var c in classes)
        {
            var mine = access.IsTeacher && c.Homeroom?.StaffId == access.PersonId;
            if (!mine && !await access.ManagerSeesAsync(c.CampusId)) continue;
            result.Add(new ClassProgressDto(c.ClassId, c.Name, c.CampusName, c.GradeLevel, c.Students, c.Homeroom?.FullName,
                c.Closed.Contains((byte)1), c.Closed.Contains((byte)2), mine));
        }
        return result;
    }

    public async Task<ClassSummaryDto> GetAsync(int classId, byte term)
    {
        var (cls, year, semesters) = await LoadAsync(classId, term);
        await access.EnsureReadClassAsync(cls, HomeroomDate(year));
        var computed = await ComputeAsync(cls, year, semesters, term);

        var reviewTerm = term == Grading.YearTerm ? (byte)2 : term;
        var review = await db.ClassReview.AsNoTracking().Where(r => r.ClassId == classId && r.Term == reviewTerm)
            .Select(r => new { r.ClosedAt, Name = db.Person.Where(p => p.PersonId == r.ClosedByPersonId).Select(p => p.FullName).FirstOrDefault() })
            .FirstOrDefaultAsync();
        var approved = year.ResultsApprovedAt is not null;
        var homeroom = access.IsTeacher && await access.IsHomeroomAsync(classId, HomeroomDate(year));
        var canClose = term != Grading.YearTerm && !approved && await access.CanCloseAsync(cls.CampusId);

        return new ClassSummaryDto(cls.ClassId, cls.Name, year.AcademicYearId, year.Name, term, review is not null, review?.Name, review?.ClosedAt, approved,
            homeroom && review is null && !approved, canClose,
            computed.Subjects.Select(s => new SummarySubjectDto(s.SubjectId, s.Abbreviation, s.Name, s.AssessmentType)).ToList(),
            computed.Rows.Select(r => new SummaryRowDto(r.Pupil.StudentId, r.Pupil.PersonCode, r.Pupil.FullName,
                r.Outcomes.Select(o => new SummaryCellDto(o.SubjectId, o.Average, o.Passed)).ToList(),
                r.AcademicLevel, r.Conduct, r.ConductComment, r.AbsentSessions, r.Title)).ToList());
    }

    /// <summary>Giáo viên chủ nhiệm xếp loại rèn luyện học kỳ hoặc cả năm cho học sinh lớp mình (BR-32). Học kỳ đã chốt thì không sửa được.</summary>
    public async Task<ClassSummaryDto> SaveConductAsync(int classId, SaveConductRequest r)
    {
        var (cls, year, _) = await LoadAsync(classId, r.Term);
        if (!(access.IsTeacher && await access.IsHomeroomAsync(classId, HomeroomDate(year))))
            throw ApiException.Forbidden("Chỉ giáo viên chủ nhiệm của lớp xếp loại rèn luyện.");
        if (year.ResultsApprovedAt is not null) throw ApiException.BadRequest($"Năm học {year.Name} đã duyệt kết quả nên không sửa được rèn luyện.");
        var reviewTerm = r.Term == Grading.YearTerm ? (byte)2 : r.Term;
        if (await db.ClassReview.AnyAsync(x => x.ClassId == classId && x.Term == reviewTerm))
            throw ApiException.BadRequest("Lớp đã chốt tổng kết học kỳ này. Đề nghị Hiệu trưởng hoặc hiệu phó mở lại tổng kết nếu cần sửa.");
        if (r.Items is not { Count: > 0 }) throw ApiException.BadRequest("Chưa có học sinh nào thay đổi.");

        var semesters = await data.SemestersAsync(year.AcademicYearId);
        var pupils = (await data.PupilsAsync(classId, PupilDate(year, semesters, r.Term))).Select(p => p.StudentId).ToHashSet();
        foreach (var i in r.Items)
        {
            if (!pupils.Contains(i.StudentId)) throw ApiException.BadRequest("Có học sinh không thuộc lớp. Tải lại trang rồi nhập lại.");
            if (i.Level is not null && !Grading.Levels.Contains(i.Level)) throw ApiException.BadRequest("Mức rèn luyện chỉ gồm Tốt, Khá, Đạt, Chưa đạt.");
            Guard.Optional(i.Comment, "Nhận xét", 255);
        }

        var ids = r.Items.Select(i => i.StudentId).ToList();
        var existing = await db.ConductResult.Where(c => ids.Contains(c.StudentId) && c.AcademicYearId == year.AcademicYearId && c.Term == r.Term).ToListAsync();
        var now = clock.Now;
        foreach (var i in r.Items)
        {
            var row = existing.FirstOrDefault(c => c.StudentId == i.StudentId);
            if (row is null)
                db.ConductResult.Add(row = new ConductResult { StudentId = i.StudentId, AcademicYearId = year.AcademicYearId, Term = r.Term });
            row.ClassId = classId;
            row.Level = i.Level;
            row.Comment = string.IsNullOrWhiteSpace(i.Comment) ? null : i.Comment.Trim();
            row.UpdatedByPersonId = access.PersonId;
            row.UpdatedAt = now;
        }
        await db.SaveChangesAsync();
        return await GetAsync(classId, r.Term);
    }

    /// <summary>
    /// Chốt tổng kết học kỳ: mọi học sinh đã đủ điểm để xếp mức học tập và đã có mức rèn luyện (học kỳ II thì kèm cả năm).
    /// Chốt rồi sổ điểm và rèn luyện học kỳ đó khóa (BR-31).
    /// </summary>
    public async Task<ClassSummaryDto> CloseAsync(int classId, byte term)
    {
        if (term is not (1 or 2)) throw ApiException.BadRequest("Chỉ chốt tổng kết học kỳ I hoặc học kỳ II.");
        var (cls, year, semesters) = await LoadAsync(classId, term);
        await EnsureCanCloseAsync(cls, year);
        if (await db.ClassReview.AnyAsync(r => r.ClassId == classId && r.Term == term)) throw ApiException.BadRequest("Lớp đã chốt tổng kết học kỳ này.");

        var computed = await ComputeAsync(cls, year, semesters, term);
        var missing = computed.Rows.Where(r => r.AcademicLevel is null || r.Conduct is null).Select(r => r.Pupil.FullName).ToList();
        if (term == 2)
        {
            var yearly = await ComputeAsync(cls, year, await data.SemestersAsync(year.AcademicYearId), Grading.YearTerm);
            missing = missing.Union(yearly.Rows.Where(r => r.AcademicLevel is null || r.Conduct is null).Select(r => r.Pupil.FullName)).ToList();
        }
        if (missing.Count > 0)
            throw ApiException.BadRequest(
                $"Còn {missing.Count} học sinh chưa đủ điểm hoặc chưa xếp loại rèn luyện{(term == 2 ? " (học kỳ II và cả năm)" : "")}: {string.Join(", ", missing.Take(5))}{(missing.Count > 5 ? "…" : "")}.");

        db.ClassReview.Add(new ClassReview { ClassId = classId, Term = term, ClosedByPersonId = access.PersonId, ClosedAt = clock.Now });
        audit.Add(AuditCategories.Grades, AuditActions.CloseClassReview, [classId], ("Lớp", classId), ("Học kỳ", term == 1 ? "Học kỳ I" : "Học kỳ II"));
        await db.SaveChangesAsync();
        return await GetAsync(classId, term);
    }

    public async Task<ClassSummaryDto> ReopenAsync(int classId, byte term)
    {
        var (cls, year, _) = await LoadAsync(classId, term);
        await EnsureCanCloseAsync(cls, year);
        var review = await db.ClassReview.FirstOrDefaultAsync(r => r.ClassId == classId && r.Term == term)
            ?? throw ApiException.BadRequest("Lớp chưa chốt tổng kết học kỳ này.");
        db.ClassReview.Remove(review);
        audit.Add(AuditCategories.Grades, AuditActions.ReopenClassReview, [classId], ("Lớp", classId), ("Học kỳ", term == 1 ? "Học kỳ I" : "Học kỳ II"));
        await db.SaveChangesAsync();
        return await GetAsync(classId, term);
    }

    /// <summary>
    /// Tính tổng kết của một lớp: Term 1, 2 theo học kỳ; Term 3 cả năm (môn học cả hai học kỳ dùng công thức cả năm, danh hiệu xét ở cả năm).
    /// Dùng chung cho màn tổng kết, chốt, duyệt kết quả năm học và xuất Excel.
    /// </summary>
    public async Task<ComputedSummary> ComputeAsync(Class cls, AcademicYear year, IReadOnlyList<Semester> semesters, byte term)
    {
        var sem1 = semesters.FirstOrDefault(s => s.SemesterNo == 1);
        var sem2 = semesters.FirstOrDefault(s => s.SemesterNo == 2);
        Semester?[] picked = term switch { 1 => [sem1], 2 => [sem2], _ => [sem1, sem2] };
        var termSemesters = picked.OfType<Semester>().ToList();
        if (termSemesters.Count == 0) throw ApiException.BadRequest($"Năm học {year.Name} chưa khai học kỳ.");

        var pupils = await data.PupilsAsync(cls.ClassId, PupilDate(year, semesters, term));
        var ids = pupils.Select(p => p.StudentId).ToList();
        var in1 = sem1 is null ? [] : (await data.ClassSubjectsAsync(cls.ClassId, [sem1.SemesterId])).Select(s => s.SubjectId).ToHashSet();
        var in2 = sem2 is null ? [] : (await data.ClassSubjectsAsync(cls.ClassId, [sem2.SemesterId])).Select(s => s.SubjectId).ToHashSet();
        var subjectIds = term switch { 1 => in1, 2 => in2, _ => in1.Union(in2).ToHashSet() };
        var subjects = await data.SubjectsAsync(subjectIds);
        var scores = await data.ScoresAsync(ids, termSemesters.Select(s => s.SemesterId).ToList());

        var conduct = await db.ConductResult.AsNoTracking().Where(c => ids.Contains(c.StudentId) && c.AcademicYearId == year.AcademicYearId && c.Term == term)
            .ToDictionaryAsync(c => c.StudentId, c => new { c.Level, c.Comment });
        var from = term == 2 ? sem2!.StartDate : year.StartDate;
        var to = term == 1 ? sem1!.EndDate : year.EndDate;
        var absences = await data.AbsentSessionsAsync(ids, from, to);

        var rows = pupils.Select(p =>
        {
            List<ScoreCell>? Cells(Semester? s, int subjectId) => s is null ? null : scores.GetValueOrDefault((p.StudentId, subjectId, s.SemesterId));
            var outcomes = subjects.Select(s => term switch
            {
                1 => GradeData.SemesterOutcome(s, Cells(sem1, s.SubjectId)),
                2 => GradeData.SemesterOutcome(s, Cells(sem2, s.SubjectId)),
                _ => GradeData.YearOutcome(s, in1.Contains(s.SubjectId), in2.Contains(s.SubjectId), Cells(sem1, s.SubjectId), Cells(sem2, s.SubjectId)),
            }).ToList();
            var level = GradingRules.AcademicLevel(outcomes);
            var c = conduct.GetValueOrDefault(p.StudentId);
            var title = term == Grading.YearTerm && level is not null && c?.Level is not null ? GradingRules.Title(level, c.Level, outcomes) : null;
            return new ComputedRow(p, outcomes, level, c?.Level, c?.Comment, absences.GetValueOrDefault(p.StudentId), title);
        }).ToList();
        return new ComputedSummary(subjects, rows);
    }

    private async Task EnsureCanCloseAsync(Class cls, AcademicYear year)
    {
        if (!await access.CanCloseAsync(cls.CampusId))
            throw ApiException.Forbidden("Chỉ Hiệu trưởng hoặc hiệu phó phụ trách phân hiệu chốt và mở lại tổng kết lớp.");
        if (year.ResultsApprovedAt is not null) throw ApiException.BadRequest($"Năm học {year.Name} đã duyệt kết quả nên không đổi được tổng kết.");
    }

    private async Task<(Class, AcademicYear, List<Semester>)> LoadAsync(int classId, byte term)
    {
        if (term is not (1 or 2 or Grading.YearTerm)) throw ApiException.BadRequest("Chọn học kỳ I, học kỳ II hoặc cả năm.");
        var cls = await db.Class.AsNoTracking().Include(c => c.AcademicYear).FirstOrDefaultAsync(c => c.ClassId == classId)
            ?? throw ApiException.NotFound("Không tìm thấy lớp.");
        return (cls, cls.AcademicYear, await data.SemestersAsync(cls.AcademicYearId));
    }

    /// <summary>Ngày xét chủ nhiệm: hôm nay, kẹp trong năm học (sau khi năm học kết thúc vẫn là chủ nhiệm của năm đó).</summary>
    private DateOnly HomeroomDate(AcademicYear year)
    {
        var today = clock.Today;
        return today < year.StartDate ? year.StartDate : today > year.EndDate ? year.EndDate : today;
    }

    /// <summary>Ngày lấy danh sách học sinh: hôm nay kẹp trong học kỳ (cả năm thì theo học kỳ II).</summary>
    private DateOnly PupilDate(AcademicYear year, IReadOnlyList<Semester> semesters, byte term)
    {
        var s = semesters.FirstOrDefault(x => x.SemesterNo == (term == 1 ? 1 : 2));
        var (from, to) = s is null ? (year.StartDate, year.EndDate) : (s.StartDate, s.EndDate);
        var today = clock.Today;
        return today < from ? from : today > to ? to : today;
    }
}
