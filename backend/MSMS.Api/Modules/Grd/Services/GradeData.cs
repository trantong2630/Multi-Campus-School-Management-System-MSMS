using Microsoft.EntityFrameworkCore;
using MSMS.Api.Common.Rules;
using MSMS.Api.Data;
using MSMS.Api.Data.Entities;

namespace MSMS.Api.Modules.Grd.Services;

public sealed record GradeSubject(int SubjectId, string Name, string Abbreviation, string AssessmentType, byte RegularCount);
public sealed record GradePupil(int StudentId, string PersonCode, string FullName, string? Gender);

/// <summary>
/// Đọc dữ liệu điểm dùng chung cho sổ điểm, tổng kết lớp và kết quả năm học (GRD). Môn của lớp lấy từ thời khóa biểu đã phát hành
/// của học kỳ (BR-14); điểm gắn với học sinh × môn × học kỳ nên đi theo học sinh khi chuyển lớp giữa năm.
/// </summary>
public sealed class GradeData(MsmsDbContext db)
{
    /// <summary>Môn lớp học trong các học kỳ đã cho (theo thời khóa biểu đã phát hành), xếp theo tên.</summary>
    public async Task<List<GradeSubject>> ClassSubjectsAsync(int classId, IEnumerable<int> semesterIds)
    {
        var ids = new HashSet<int>();
        foreach (var semesterId in semesterIds)
            ids.UnionWith(await PublishedTimetable.LatestEntries(db, semesterId).Where(e => e.ClassId == classId).Select(e => e.SubjectId).Distinct().ToListAsync());
        return await SubjectsAsync(ids);
    }

    public async Task<List<GradeSubject>> SubjectsAsync(IEnumerable<int> subjectIds)
    {
        var ids = subjectIds.Distinct().ToList();
        return await db.Subject.AsNoTracking().Where(s => ids.Contains(s.SubjectId))
            .OrderBy(s => s.Name)
            .Select(s => new GradeSubject(s.SubjectId, s.Name, s.Abbreviation, s.AssessmentType, s.RegularScoreCount))
            .ToListAsync();
    }

    /// <summary>Học sinh đang học của lớp tại một ngày (ghi danh hiệu lực ngày đó, BR-09), xếp theo tên.</summary>
    public Task<List<GradePupil>> PupilsAsync(int classId, DateOnly on) =>
        db.Enrollment.AsNoTracking().RosterAt(classId, on)
            .OrderBy(e => e.Student.Student.FullName).ThenBy(e => e.StudentId)
            .Select(e => new GradePupil(e.StudentId, e.Student.Student.PersonCode, e.Student.Student.FullName, e.Student.Student.Gender))
            .Distinct()
            .ToListAsync();

    /// <summary>Mọi ô điểm của các học sinh trong các học kỳ, nhóm theo (học sinh, môn, học kỳ).</summary>
    public async Task<Dictionary<(int StudentId, int SubjectId, int SemesterId), List<ScoreCell>>> ScoresAsync(
        IReadOnlyCollection<int> studentIds, IReadOnlyCollection<int> semesterIds, IReadOnlyCollection<int>? subjectIds = null)
    {
        var q = db.Score.AsNoTracking().Where(s => studentIds.Contains(s.StudentId) && semesterIds.Contains(s.SemesterId));
        if (subjectIds is not null) q = q.Where(s => subjectIds.Contains(s.SubjectId));
        var rows = await q.Select(s => new { s.StudentId, s.SubjectId, s.SemesterId, s.Kind, s.Seq, s.Value, s.Passed }).ToListAsync();
        return rows.GroupBy(r => (r.StudentId, r.SubjectId, r.SemesterId))
            .ToDictionary(g => g.Key, g => g.Select(r => new ScoreCell(r.Kind, r.Seq, r.Value, r.Passed)).ToList());
    }

    /// <summary>Kết quả một môn trong một học kỳ: môn điểm có ĐTBmhk, môn nhận xét có Đạt / Chưa đạt.</summary>
    public static SubjectOutcome SemesterOutcome(GradeSubject s, IEnumerable<ScoreCell>? cells)
    {
        var list = cells?.ToList() ?? [];
        return s.AssessmentType == Grading.Score
            ? new SubjectOutcome(s.SubjectId, s.AssessmentType, GradingRules.SemesterAverage(list), null)
            : new SubjectOutcome(s.SubjectId, s.AssessmentType, null, GradingRules.SemesterPassed(list, s.RegularCount));
    }

    /// <summary>
    /// Kết quả cả năm một môn. Môn học cả hai học kỳ: ĐTBmcn = (HK I + 2 × HK II) / 3, môn nhận xét theo HK II.
    /// Môn chỉ học một học kỳ thì lấy kết quả học kỳ đó.
    /// </summary>
    public static SubjectOutcome YearOutcome(GradeSubject s, bool inFirst, bool inSecond, IEnumerable<ScoreCell>? first, IEnumerable<ScoreCell>? second)
    {
        var a = SemesterOutcome(s, first);
        var b = SemesterOutcome(s, second);
        if (!inSecond) return a;
        if (!inFirst) return b;
        return s.AssessmentType == Grading.Score
            ? new SubjectOutcome(s.SubjectId, s.AssessmentType, GradingRules.YearAverage(a.Average, b.Average), null)
            : new SubjectOutcome(s.SubjectId, s.AssessmentType, null, GradingRules.YearPassed(b.Passed));
    }

    /// <summary>
    /// Số ngày nghỉ của từng học sinh trong khoảng ngày (BR-33, cách đếm ở <see cref="GradingRules.AbsentDays"/>), có phép hay không phép đều tính.
    /// </summary>
    public async Task<Dictionary<int, decimal>> AbsentDaysAsync(IReadOnlyCollection<int> studentIds, DateOnly from, DateOnly to)
    {
        var rows = await db.AttendanceRecord.AsNoTracking()
            .Where(a => studentIds.Contains(a.StudentId) && a.Session.SessionDate >= from && a.Session.SessionDate <= to && a.Session.Status == "Scheduled")
            .Select(a => new { a.StudentId, a.Session.SessionDate, a.Session.PeriodSlot.SessionOfDay, Absent = a.Status == AttendanceStatuses.Absent })
            .ToListAsync();
        return rows.GroupBy(r => r.StudentId)
            .ToDictionary(g => g.Key, g => GradingRules.AbsentDays(g.Select(r => (r.SessionDate, r.SessionOfDay, r.Absent))));
    }

    /// <summary>
    /// Giáo viên phụ trách từng lớp × môn trong cả năm học (BR-33): người dạy môn đó của lớp theo thời khóa biểu đã phát hành của học kỳ
    /// cuối cùng có xếp môn cho lớp (thường là học kỳ II). Dùng cho quyền nhập điểm kiểm tra lại và thông báo cần nhập.
    /// </summary>
    public static async Task<Dictionary<(int ClassId, int SubjectId), HashSet<int>>> YearTeachersAsync(MsmsDbContext db, IReadOnlyList<Semester> semesters,
        IReadOnlyCollection<int> classIds)
    {
        var result = new Dictionary<(int, int), HashSet<int>>();
        foreach (var s in semesters.OrderByDescending(x => x.SemesterNo))
        {
            var entries = await PublishedTimetable.LatestEntries(db, s.SemesterId).Where(e => classIds.Contains(e.ClassId))
                .Select(e => new { e.ClassId, e.SubjectId, e.TeacherId }).Distinct().ToListAsync();
            foreach (var g in entries.GroupBy(e => (e.ClassId, e.SubjectId)).Where(g => !result.ContainsKey(g.Key)))
                result[g.Key] = g.Select(e => e.TeacherId).ToHashSet();
        }
        return result;
    }

    public Task<List<Semester>> SemestersAsync(int yearId) =>
        db.Semester.AsNoTracking().Where(s => s.AcademicYearId == yearId).OrderBy(s => s.SemesterNo).ToListAsync();
}
