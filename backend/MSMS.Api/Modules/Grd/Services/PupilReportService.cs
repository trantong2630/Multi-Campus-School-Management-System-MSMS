using Microsoft.EntityFrameworkCore;
using MSMS.Api.Common.Auth;
using MSMS.Api.Common.Errors;
using MSMS.Api.Common.Rules;
using MSMS.Api.Common.Time;
using MSMS.Api.Data;
using MSMS.Api.Data.Entities;
using MSMS.Api.Modules.Grd.Dtos;

namespace MSMS.Api.Modules.Grd.Services;

/// <summary>
/// GRD-05 Kết quả học tập của em: học sinh xem của mình, phụ huynh xem của con đã liên kết (cùng một nội dung, chỉ xem). Điểm thành phần và
/// điểm trung bình môn hiện ngay khi giáo viên lưu; mức học tập, rèn luyện và nhận xét của học kỳ chỉ hiện khi học kỳ đã khóa (hết hạn nhập
/// điểm hoặc năm đã duyệt); mức cả năm, danh hiệu và quyết định lên lớp chỉ hiện sau khi Hiệu trưởng duyệt kết quả năm học (BR-35).
/// </summary>
public sealed class PupilReportService(MsmsDbContext db, CurrentUser user, IClock clock, GradeAccess access, GradeData data)
{
    public async Task<PupilReportDto> GetAsync(int? studentId, int? yearId)
    {
        var id = await PupilIdAsync(studentId);
        var today = clock.Today;
        var enrollments = await db.Enrollment.AsNoTracking().Where(e => e.StudentId == id)
            .Select(e => new { e.ClassId, ClassName = e.Class.Name, e.Class.AcademicYearId, e.StartDate, e.EndDate })
            .ToListAsync();
        var yearIds = enrollments.Select(e => e.AcademicYearId).Distinct().ToList();
        var years = await db.AcademicYear.AsNoTracking().Where(y => yearIds.Contains(y.AcademicYearId))
            .OrderByDescending(y => y.StartDate).ToListAsync();
        var fullName = await db.Person.AsNoTracking().Where(p => p.PersonId == id).Select(p => p.FullName).FirstAsync();
        var options = years.Select(y => new PupilYearOptionDto(y.AcademicYearId, y.Name, y.IsCurrent)).ToList();

        var year = yearId is int wanted
            ? years.FirstOrDefault(y => y.AcademicYearId == wanted) ?? throw ApiException.NotFound("Học sinh không học năm học này.")
            : years.FirstOrDefault(y => y.IsCurrent) ?? years.FirstOrDefault(y => y.StartDate <= today) ?? years.FirstOrDefault();
        if (year is null)
            return new PupilReportDto(id, fullName, 0, "", null, options, [], new PupilYearDto(false, null, null, null, 0, null, false, false, null, null, null, []));

        var semesters = await data.SemestersAsync(year.AcademicYearId);
        var mine = enrollments.Where(e => e.AcademicYearId == year.AcademicYearId).ToList();
        var className = mine.Where(e => e.StartDate <= Min(today, year.EndDate)).OrderByDescending(e => e.StartDate).Select(e => e.ClassName).FirstOrDefault()
            ?? mine.OrderBy(e => e.StartDate).Select(e => e.ClassName).FirstOrDefault();

        // Môn của từng học kỳ: theo thời khóa biểu đã phát hành của các lớp em học trong học kỳ, cộng môn em đã có điểm (chuyển lớp giữa kỳ).
        var scores = await data.ScoresAsync([id], semesters.Select(s => s.SemesterId).ToList());
        var subjectsBySemester = new Dictionary<int, List<GradeSubject>>();
        foreach (var s in semesters)
        {
            var classIds = mine.Where(e => e.StartDate <= s.EndDate && (e.EndDate == null || e.EndDate >= s.StartDate)).Select(e => e.ClassId).Distinct();
            var ids = new HashSet<int>(scores.Keys.Where(k => k.SemesterId == s.SemesterId).Select(k => k.SubjectId));
            foreach (var classId in classIds)
                ids.UnionWith((await data.ClassSubjectsAsync(classId, [s.SemesterId])).Select(x => x.SubjectId));
            subjectsBySemester[s.SemesterId] = await data.SubjectsAsync(ids);
        }

        var conduct = await db.ConductResult.AsNoTracking().Where(c => c.StudentId == id && c.AcademicYearId == year.AcademicYearId)
            .ToDictionaryAsync(c => c.Term, c => new { c.Level, c.Comment });
        List<ScoreCell>? Cells(Semester s, int subjectId) => scores.GetValueOrDefault((id, subjectId, s.SemesterId));

        var terms = new List<PupilTermDto>();
        foreach (var s in semesters.Where(s => s.SemesterNo is 1 or 2))
        {
            var subjects = subjectsBySemester[s.SemesterId];
            var outcomes = subjects.Select(x => GradeData.SemesterOutcome(x, Cells(s, x.SubjectId))).ToList();
            var closed = access.ConductLock(s, year).State is "Expired" or "YearApproved";
            var c = conduct.GetValueOrDefault(s.SemesterNo);
            terms.Add(new PupilTermDto(s.SemesterNo, s.Name, closed,
                closed ? GradingRules.AcademicLevel(outcomes) : null, closed ? c?.Level : null, closed ? c?.Comment : null,
                await AbsentDaysAsync(id, year, semesters, s.SemesterNo),
                subjects.Select((x, i) => Subject(x, Cells(s, x.SubjectId), outcomes[i])).ToList()));
        }

        return new PupilReportDto(id, fullName, year.AcademicYearId, year.Name, className, options, terms,
            await YearAsync(id, year, semesters, subjectsBySemester, Cells, conduct.GetValueOrDefault(Grading.YearTerm)?.Comment));
    }

    private async Task<PupilYearDto> YearAsync(int id, AcademicYear year, List<Semester> semesters, Dictionary<int, List<GradeSubject>> subjectsBySemester,
        Func<Semester, int, List<ScoreCell>?> cells, string? conductComment)
    {
        var sem1 = semesters.FirstOrDefault(s => s.SemesterNo == 1);
        var sem2 = semesters.FirstOrDefault(s => s.SemesterNo == 2);
        var in1 = sem1 is null ? [] : subjectsBySemester[sem1.SemesterId].Select(s => s.SubjectId).ToHashSet();
        var in2 = sem2 is null ? [] : subjectsBySemester[sem2.SemesterId].Select(s => s.SubjectId).ToHashSet();
        var subjects = await data.SubjectsAsync(in1.Union(in2));

        var result = year.ResultsApprovedAt is null ? null
            : await db.YearResult.AsNoTracking().FirstOrDefaultAsync(r => r.StudentId == id && r.AcademicYearId == year.AcademicYearId);
        var retest = await db.RetestScore.AsNoTracking().Where(r => r.StudentId == id && r.AcademicYearId == year.AcademicYearId)
                .ToDictionaryAsync(r => r.SubjectId, r => new { r.Value, r.Passed });

        var rows = subjects.Select(s =>
        {
            var first = sem1 is null || !in1.Contains(s.SubjectId) ? null : GradeData.SemesterOutcome(s, cells(sem1, s.SubjectId));
            var second = sem2 is null || !in2.Contains(s.SubjectId) ? null : GradeData.SemesterOutcome(s, cells(sem2, s.SubjectId));
            var whole = GradeData.YearOutcome(s, in1.Contains(s.SubjectId), in2.Contains(s.SubjectId),
                sem1 is null ? null : cells(sem1, s.SubjectId), sem2 is null ? null : cells(sem2, s.SubjectId));
            var needs = result?.NeedsRetest == true && GradingRules.NeedsRetest(whole);
            var r = needs ? retest.GetValueOrDefault(s.SubjectId) : null;
            return new PupilYearSubjectDto(s.SubjectId, s.Name, s.AssessmentType, first?.Average, first?.Passed, second?.Average, second?.Passed,
                whole.Average, whole.Passed,
                needs, r?.Value, r?.Passed);
        }).ToList();

        var absent = result?.AbsentDays ?? await AbsentDaysAsync(id, year, semesters, Grading.YearTerm);
        return result is null
            ? new PupilYearDto(false, null, null, null, absent, null, false, false, null, null, null, rows)
            : new PupilYearDto(true, result.AcademicLevel, result.Conduct, conductComment, absent, result.Title, result.NeedsRetest,
                result.NeedsSummerTraining, result.SummerPassed, result.RetestAcademicLevel, result.Outcome, rows);
    }

    private async Task<decimal> AbsentDaysAsync(int id, AcademicYear year, List<Semester> semesters, byte term)
    {
        var (from, to) = ClassSummaryService.AbsenceRange(year, semesters, term);
        return (await data.AbsentDaysAsync([id], from, to)).GetValueOrDefault(id);
    }

    private static PupilSubjectDto Subject(GradeSubject s, List<ScoreCell>? cells, SubjectOutcome outcome)
    {
        var list = cells ?? [];
        PupilMarkDto? Mark(ScoreCell? c) => c is null ? null : new PupilMarkDto(c.Value, c.Passed);
        var count = Math.Max(s.RegularCount, list.Where(c => c.Kind == Grading.Regular).Select(c => (int)c.Seq).DefaultIfEmpty(0).Max());
        var regular = Enumerable.Range(1, count).Select(i => Mark(list.FirstOrDefault(c => c.Kind == Grading.Regular && c.Seq == i))).ToList();
        return new PupilSubjectDto(s.SubjectId, s.Name, s.AssessmentType, regular,
            Mark(list.FirstOrDefault(c => c.Kind == Grading.Midterm)), Mark(list.FirstOrDefault(c => c.Kind == Grading.Final)),
            outcome.Average, outcome.Passed);
    }

    /// <summary>Học sinh xem của chính mình; phụ huynh phải chọn con đã liên kết.</summary>
    private async Task<int> PupilIdAsync(int? studentId)
    {
        if (user.AccountType == AccountTypes.Student) return user.PersonId;
        if (studentId is not int id) throw ApiException.BadRequest("Chọn học sinh cần xem.");
        if (!await db.ParentStudentLink.AnyAsync(l => l.ParentId == user.PersonId && l.StudentId == id))
            throw ApiException.Forbidden("Học sinh này không được liên kết với tài khoản của bạn.");
        return id;
    }

    private static DateOnly Min(DateOnly a, DateOnly b) => a < b ? a : b;
}
