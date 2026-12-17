using Microsoft.EntityFrameworkCore;
using MSMS.Api.Common.Audit;
using MSMS.Api.Common.Errors;
using MSMS.Api.Common.Rules;
using MSMS.Api.Common.Time;
using MSMS.Api.Data;
using MSMS.Api.Data.Entities;
using MSMS.Api.Modules.Grd.Dtos;

namespace MSMS.Api.Modules.Grd.Services;

/// <summary>
/// GRD-01 Sổ điểm một lớp × môn × học kỳ (BR-30, BR-31). Giáo viên dạy sổ nhập đủ thường xuyên, giữa kỳ, cuối kỳ (gõ tay hoặc từ file Excel
/// của sổ); Hiệu trưởng, hiệu phó và chủ nhiệm chỉ xem. Hiệu trưởng mở lại sổ đã khóa tới một ngày, có ghi nhật ký.
/// </summary>
public sealed class GradebookService(MsmsDbContext db, IClock clock, GradeAccess access, GradeData data, GradeWindowService windows)
{
    /// <summary>Các sổ điểm mở được trong học kỳ: giáo viên thấy sổ mình dạy và mọi môn của lớp mình chủ nhiệm; quản lý thấy theo phạm vi.</summary>
    public async Task<List<GradebookOptionDto>> OptionsAsync(int semesterId)
    {
        var semester = await db.Semester.AsNoTracking().FirstOrDefaultAsync(s => s.SemesterId == semesterId)
            ?? throw ApiException.NotFound("Không tìm thấy học kỳ.");
        var entries = await PublishedTimetable.LatestEntries(db, semesterId)
            .Select(e => new
            {
                e.ClassId, ClassName = e.Class.Name, CampusName = e.Class.Campus.Name, e.Class.CampusId, e.Class.GradeLevel,
                e.SubjectId, SubjectName = e.Subject.Name, e.Subject.AssessmentType, e.TeacherId,
            })
            .ToListAsync();

        var homeroom = new HashSet<int>();
        if (access.IsTeacher)
        {
            var on = Clamp(clock.Today, semester.StartDate, semester.EndDate);
            homeroom = (await db.HomeroomAssignment.AsNoTracking()
                .Where(h => h.StaffId == access.PersonId && h.StartDate <= on && (h.EndDate == null || h.EndDate >= on))
                .Select(h => h.ClassId).ToListAsync()).ToHashSet();
        }

        var result = new List<GradebookOptionDto>();
        foreach (var g in entries.GroupBy(e => (e.ClassId, e.SubjectId)))
        {
            var e = g.First();
            var mine = access.IsTeacher && g.Any(x => x.TeacherId == access.PersonId);
            var visible = access.IsTeacher ? mine || homeroom.Contains(e.ClassId) : await access.ManagerSeesAsync(e.CampusId);
            if (visible)
                result.Add(new GradebookOptionDto(e.ClassId, e.ClassName, e.CampusName, e.GradeLevel, e.SubjectId, e.SubjectName, e.AssessmentType, mine));
        }
        return result.OrderByDescending(o => o.Mine).ThenBy(o => o.GradeLevel).ThenBy(o => o.ClassName).ThenBy(o => o.SubjectName).ToList();
    }

    public async Task<GradebookDto> GetAsync(int classId, int subjectId, int semesterId)
    {
        var ctx = await LoadAsync(classId, subjectId, semesterId);
        var pupils = await data.PupilsAsync(classId, ctx.On);
        var ids = pupils.Select(p => p.StudentId).ToList();
        var scores = await data.ScoresAsync(ids, [semesterId], [subjectId]);
        var subject = new GradeSubject(ctx.Subject.SubjectId, ctx.Subject.Name, ctx.Subject.Abbreviation, ctx.Subject.AssessmentType, ctx.Subject.RegularScoreCount);

        var columns = Columns(ctx).ToList();
        var rows = pupils.Select(p =>
        {
            var cells = scores.GetValueOrDefault((p.StudentId, subjectId, semesterId)) ?? [];
            var outcome = GradeData.SemesterOutcome(subject, cells);
            return new GradebookRowDto(p.StudentId, p.PersonCode, p.FullName,
                cells.Select(c => new GradebookCellDto(c.Kind, c.Seq, c.Value, c.Passed)).ToList(), outcome.Average, outcome.Passed);
        }).ToList();

        var canUnlock = access.IsPrincipal && ctx.Lock.State != "YearApproved";
        return new GradebookDto(ctx.Class.ClassId, ctx.Class.Name, subjectId, ctx.Subject.Name, ctx.Subject.AssessmentType, ctx.Subject.RegularScoreCount,
            semesterId, ctx.Semester.Name, ctx.Lock.From, ctx.Lock.Until, ctx.Lock.State, ctx.Lock.Message, ctx.Lock.UnlockedUntil, canUnlock, columns, rows);
    }

    /// <summary>
    /// Lưu các ô thay đổi trong một lần lưu. Ô để trống thì xóa điểm. Điểm số từ 0 đến 10, lấy tới một chữ số thập phân (BR-30).
    /// Chỉ ghi được cột người dùng được nhập và khi sổ đang mở.
    /// </summary>
    public async Task<GradebookDto> SaveAsync(GradebookSaveRequest r)
    {
        var ctx = await LoadAsync(r.ClassId, r.SubjectId, r.SemesterId);
        if (!ctx.Lock.Editable) throw ApiException.BadRequest(ctx.Lock.Message ?? "Sổ điểm đang khóa.");
        var editable = Columns(ctx).Where(c => c.Editable).Select(c => (c.Kind, c.Seq)).ToHashSet();
        if (editable.Count == 0) throw ApiException.Forbidden("Bạn chỉ được xem sổ điểm này.");
        if (r.Cells is not { Count: > 0 }) throw ApiException.BadRequest("Chưa có ô điểm nào thay đổi.");

        var pupils = (await data.PupilsAsync(r.ClassId, ctx.On)).ToDictionary(p => p.StudentId);
        var isScore = ctx.Subject.AssessmentType == Grading.Score;
        foreach (var c in r.Cells)
        {
            if (!pupils.TryGetValue(c.StudentId, out var pupil)) throw ApiException.BadRequest("Có học sinh không thuộc lớp này. Tải lại sổ điểm rồi nhập lại.");
            if (!editable.Contains((c.Kind, c.Seq))) throw ApiException.Forbidden($"{pupil.FullName}: bạn không được nhập cột này.");
            if (isScore)
            {
                if (c.Passed is not null) throw ApiException.BadRequest("Môn chấm điểm chỉ nhập điểm số.");
                if (c.Value is { } v && (v < 0 || v > 10 || v * 10 != decimal.Truncate(v * 10)))
                    throw ApiException.BadRequest($"{pupil.FullName}: điểm phải từ 0 đến 10, lấy tới một chữ số thập phân.");
            }
            else if (c.Value is not null) throw ApiException.BadRequest("Môn đánh giá bằng nhận xét chỉ ghi Đạt hoặc Chưa đạt.");
        }

        var studentIds = r.Cells.Select(c => c.StudentId).Distinct().ToList();
        var existing = await db.Score.Where(s => studentIds.Contains(s.StudentId) && s.SubjectId == r.SubjectId && s.SemesterId == r.SemesterId).ToListAsync();
        var now = clock.Now;
        foreach (var c in r.Cells)
        {
            var row = existing.FirstOrDefault(s => s.StudentId == c.StudentId && s.Kind == c.Kind && s.Seq == c.Seq);
            if (c.Value is null && c.Passed is null)
            {
                if (row is not null) db.Score.Remove(row);
                continue;
            }
            if (row is null)
            {
                row = new Score { StudentId = c.StudentId, SubjectId = r.SubjectId, SemesterId = r.SemesterId, Kind = c.Kind, Seq = c.Seq };
                db.Score.Add(row);
                existing.Add(row);
            }
            row.Value = c.Value;
            row.Passed = c.Passed;
            row.UpdatedByPersonId = access.PersonId;
            row.UpdatedAt = now;
        }
        await db.SaveChangesAsync();
        return await GetAsync(r.ClassId, r.SubjectId, r.SemesterId);
    }

    /// <summary>Hiệu trưởng mở lại sổ (lớp × môn × học kỳ) tới một ngày để sửa điểm sau hạn; ghi nhật ký (BR-31).</summary>
    public async Task<GradebookDto> UnlockAsync(UnlockGradebookRequest r)
    {
        if (!access.IsPrincipal) throw ApiException.Forbidden("Chỉ Hiệu trưởng mở lại sổ điểm.");
        await LoadAsync(r.ClassId, r.SubjectId, r.SemesterId);   // kiểm phạm vi đọc sổ
        await windows.SaveUnlockAsync(r);                          // cùng quy tắc với màn Thời hạn nhập điểm
        return await GetAsync(r.ClassId, r.SubjectId, r.SemesterId);
    }

    private sealed record Ctx(Class Class, Subject Subject, Semester Semester, AcademicYear Year, DateOnly On, GradeLockState Lock, bool Teaches);

    private async Task<Ctx> LoadAsync(int classId, int subjectId, int semesterId)
    {
        var cls = await db.Class.AsNoTracking().FirstOrDefaultAsync(c => c.ClassId == classId) ?? throw ApiException.NotFound("Không tìm thấy lớp.");
        var semester = await db.Semester.AsNoTracking().Include(s => s.AcademicYear).FirstOrDefaultAsync(s => s.SemesterId == semesterId)
            ?? throw ApiException.NotFound("Không tìm thấy học kỳ.");
        if (semester.AcademicYearId != cls.AcademicYearId) throw ApiException.BadRequest("Học kỳ không thuộc năm học của lớp.");
        var subject = await db.Subject.AsNoTracking().FirstOrDefaultAsync(s => s.SubjectId == subjectId) ?? throw ApiException.NotFound("Không tìm thấy môn.");

        var on = Clamp(clock.Today, semester.StartDate, semester.EndDate);
        var teaches = access.IsTeacher && await access.TeachesAsync(classId, subjectId, semesterId);
        if (!teaches && !await access.ManagerSeesAsync(cls.CampusId) && !(access.IsTeacher && await access.IsHomeroomAsync(classId, on)))
            throw ApiException.Forbidden("Không có quyền xem sổ điểm này.");
        if (!await PublishedTimetable.LatestEntries(db, semesterId).AnyAsync(e => e.ClassId == classId && e.SubjectId == subjectId))
            throw ApiException.BadRequest($"Lớp {cls.Name} không học môn {subject.Name} trong {semester.Name} theo thời khóa biểu đã phát hành.");

        var lockState = await access.LockAsync(classId, subjectId, semester, semester.AcademicYear);
        return new Ctx(cls, subject, semester, semester.AcademicYear, on, lockState, teaches);
    }

    /// <summary>Cột của sổ: thường xuyên TX1..TXn, giữa kỳ, cuối kỳ. Chỉ giáo viên dạy sổ nhập, và chỉ khi sổ đang mở.</summary>
    private static IEnumerable<GradebookColumnDto> Columns(Ctx ctx)
    {
        var editable = ctx.Lock.Editable && ctx.Teaches;
        for (byte i = 1; i <= ctx.Subject.RegularScoreCount; i++)
            yield return new GradebookColumnDto(Grading.Regular, i, $"TX{i}", editable);
        yield return new GradebookColumnDto(Grading.Midterm, 1, "Giữa kỳ", editable);
        yield return new GradebookColumnDto(Grading.Final, 1, "Cuối kỳ", editable);
    }

    private static DateOnly Clamp(DateOnly d, DateOnly min, DateOnly max) => d < min ? min : d > max ? max : d;
}
