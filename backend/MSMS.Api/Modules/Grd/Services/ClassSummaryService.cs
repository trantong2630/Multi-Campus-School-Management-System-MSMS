using Microsoft.EntityFrameworkCore;
using MSMS.Api.Common.Errors;
using MSMS.Api.Common.Rules;
using MSMS.Api.Common.Time;
using MSMS.Api.Data;
using MSMS.Api.Data.Entities;
using MSMS.Api.Modules.Grd.Dtos;

namespace MSMS.Api.Modules.Grd.Services;

public sealed record ComputedRow(GradePupil Pupil, IReadOnlyList<SubjectOutcome> Outcomes, string? AcademicLevel, string? Conduct, string? ConductComment,
    decimal AbsentDays, string? Title);
public sealed record ComputedSummary(IReadOnlyList<GradeSubject> Subjects, IReadOnlyList<ComputedRow> Rows);

/// <summary>
/// GRD-02 Rèn luyện và Kết quả học tập theo học kỳ và cả năm (BR-32). Kết quả học tập chỉ xem: điểm trung bình từng môn, mức học tập tính từ
/// điểm, mức rèn luyện, số ngày nghỉ, danh hiệu (cả năm). Rèn luyện do giáo viên chủ nhiệm xếp, mở theo thời hạn nhập điểm của học kỳ.
/// Không có bước chốt tay: hết hạn là tự khóa, duyệt kết quả năm học là khóa hẳn.
/// </summary>
public sealed class ClassSummaryService(MsmsDbContext db, IClock clock, GradeAccess access, GradeData data)
{
    /// <summary>Lớp xem được: quản lý theo phạm vi; giáo viên chỉ lớp mình chủ nhiệm.</summary>
    public async Task<List<ClassOptionDto>> ClassesAsync(int yearId)
    {
        var year = await db.AcademicYear.AsNoTracking().FirstOrDefaultAsync(y => y.AcademicYearId == yearId) ?? throw ApiException.NotFound("Không tìm thấy năm học.");
        var on = HomeroomDate(year);
        var classes = await db.Class.AsNoTracking().Where(c => c.AcademicYearId == yearId && c.IsActive)
            .Select(c => new
            {
                c.ClassId, c.Name, CampusName = c.Campus.Name, c.CampusId, c.GradeLevel,
                Students = c.Enrollment.AsQueryable().Where(EnrollmentRules.ActiveAt(on)).Count(),
                Homeroom = c.HomeroomAssignment.Where(h => h.StartDate <= on && (h.EndDate == null || h.EndDate >= on)).Select(h => new { h.StaffId, h.Staff.Staff.FullName }).FirstOrDefault(),
            })
            .OrderBy(c => c.GradeLevel).ThenBy(c => c.Name).ThenBy(c => c.CampusName)
            .ToListAsync();

        var result = new List<ClassOptionDto>();
        foreach (var c in classes)
        {
            var mine = access.IsTeacher && c.Homeroom?.StaffId == access.PersonId;
            if (!mine && !await access.ManagerSeesAsync(c.CampusId)) continue;
            result.Add(new ClassOptionDto(c.ClassId, c.Name, c.CampusName, c.GradeLevel, c.Students, c.Homeroom?.FullName, mine));
        }
        return result;
    }

    /// <summary>Kết quả học tập của lớp (chỉ xem).</summary>
    public async Task<ClassSummaryDto> GetAsync(int classId, byte term)
    {
        var (cls, year, semesters) = await LoadAsync(classId, term);
        await access.EnsureReadClassAsync(cls, HomeroomDate(year));
        var computed = await ComputeAsync(cls, year, semesters, term);
        return new ClassSummaryDto(cls.ClassId, cls.Name, year.AcademicYearId, year.Name, term, year.ResultsApprovedAt is not null,
            computed.Subjects.Select(s => new SummarySubjectDto(s.SubjectId, s.Abbreviation, s.Name, s.AssessmentType)).ToList(),
            computed.Rows.Select(r => new SummaryRowDto(r.Pupil.StudentId, r.Pupil.PersonCode, r.Pupil.FullName,
                r.Outcomes.Select(o => new SummaryCellDto(o.SubjectId, o.Average, o.Passed)).ToList(),
                r.AcademicLevel, r.Conduct, r.ConductComment, r.AbsentDays, r.Title)).ToList());
    }

    /// <summary>Bảng rèn luyện của lớp theo học kỳ I, II hoặc cả năm.</summary>
    public async Task<ConductSheetDto> ConductAsync(int classId, byte term)
    {
        var (cls, year, semesters) = await LoadAsync(classId, term);
        await access.EnsureReadClassAsync(cls, HomeroomDate(year));
        var lockState = access.ConductLock(LockSemester(year, semesters, term), year);
        var homeroom = access.IsTeacher && await access.IsHomeroomAsync(classId, HomeroomDate(year));

        var pupils = await data.PupilsAsync(classId, PupilDate(year, semesters, term));
        var ids = pupils.Select(p => p.StudentId).ToList();
        var conduct = await db.ConductResult.AsNoTracking().Where(c => ids.Contains(c.StudentId) && c.AcademicYearId == year.AcademicYearId)
            .Select(c => new { c.StudentId, c.Term, c.Level, c.Comment }).ToListAsync();
        var (from, to) = AbsenceRange(year, semesters, term);
        var absences = await data.AbsentDaysAsync(ids, from, to);

        var rows = pupils.Select(p =>
        {
            var mine = conduct.Where(c => c.StudentId == p.StudentId).ToList();
            var current = mine.FirstOrDefault(c => c.Term == term);
            return new ConductRowDto(p.StudentId, p.PersonCode, p.FullName, current?.Level, current?.Comment, absences.GetValueOrDefault(p.StudentId),
                mine.FirstOrDefault(c => c.Term == 1)?.Level, mine.FirstOrDefault(c => c.Term == 2)?.Level);
        }).ToList();
        return new ConductSheetDto(cls.ClassId, cls.Name, year.AcademicYearId, year.Name, term, lockState.State, lockState.Message,
            lockState.From, lockState.Until, homeroom && lockState.Editable, rows);
    }

    /// <summary>Giáo viên chủ nhiệm xếp loại rèn luyện học kỳ hoặc cả năm cho học sinh lớp mình (BR-32), trong thời hạn nhập của học kỳ.</summary>
    public async Task<ConductSheetDto> SaveConductAsync(int classId, SaveConductRequest r)
    {
        var (cls, year, semesters) = await LoadAsync(classId, r.Term);
        if (!(access.IsTeacher && await access.IsHomeroomAsync(classId, HomeroomDate(year))))
            throw ApiException.Forbidden("Chỉ giáo viên chủ nhiệm của lớp xếp loại rèn luyện.");
        var lockState = access.ConductLock(LockSemester(year, semesters, r.Term), year);
        if (!lockState.Editable) throw ApiException.BadRequest(lockState.Message ?? "Rèn luyện đang khóa.");
        if (r.Items is not { Count: > 0 }) throw ApiException.BadRequest("Chưa có học sinh nào thay đổi.");
        if (r.Items.Select(i => i.StudentId).Distinct().Count() != r.Items.Count)
            throw ApiException.BadRequest("Mỗi học sinh chỉ xếp loại một lần. Tải lại trang rồi nhập lại.");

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
        return await ConductAsync(classId, r.Term);
    }

    /// <summary>
    /// Tính tổng kết của một lớp: Term 1, 2 theo học kỳ; Term 3 cả năm (môn học cả hai học kỳ dùng công thức cả năm, danh hiệu xét ở cả năm).
    /// Dùng chung cho màn Kết quả học tập, xét duyệt cuối năm và xuất Excel; module khác (bảng điều khiển, trợ lý) đọc kết quả cũng qua đây.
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
        var (from, to) = AbsenceRange(year, semesters, term);
        var absences = await data.AbsentDaysAsync(ids, from, to);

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

    /// <summary>Học kỳ quyết định thời hạn nhập rèn luyện: học kỳ I cho học kỳ I, học kỳ II cho học kỳ II và cả năm.</summary>
    private static Semester LockSemester(AcademicYear year, IReadOnlyList<Semester> semesters, byte term) =>
        semesters.FirstOrDefault(s => s.SemesterNo == (term == 1 ? 1 : 2)) ?? throw ApiException.BadRequest($"Năm học {year.Name} chưa khai đủ học kỳ.");

    /// <summary>Khoảng ngày đếm ngày nghỉ: học kỳ I, học kỳ II, hoặc cả năm.</summary>
    internal static (DateOnly From, DateOnly To) AbsenceRange(AcademicYear year, IReadOnlyList<Semester> semesters, byte term)
    {
        var sem1 = semesters.FirstOrDefault(s => s.SemesterNo == 1);
        var sem2 = semesters.FirstOrDefault(s => s.SemesterNo == 2);
        return term switch
        {
            1 => (year.StartDate, sem1?.EndDate ?? year.EndDate),
            2 => (sem2?.StartDate ?? year.StartDate, year.EndDate),
            _ => (year.StartDate, year.EndDate),
        };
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
