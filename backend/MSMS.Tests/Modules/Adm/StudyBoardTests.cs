using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using MSMS.Api.Data;
using MSMS.Api.Modules.Adm.Services;
using MSMS.Api.Modules.Grd.Services;
using MSMS.Tests.Modules.Iam;

namespace MSMS.Tests.Modules.Adm;

/// <summary>
/// Khu Học tập của màn lớp chủ nhiệm và màn tổ chuyên môn, đọc trên dữ liệu demo: giữa học kỳ I năm hiện hành (6A1, 6A3 chưa có điểm;
/// Mai Xuân Đạt 8A1 có Toán dưới 5), năm 2025-2026 đã duyệt kết quả, chưa xét hè.
/// </summary>
public class StudyBoardTests
{
    private static async Task<(AuthTestFixture F, LeadershipGradeBoard Board, int YearId)> SeededAsync()
    {
        var f = new AuthTestFixture();
        var n = 0;
        await DemoSeeder.RunAsync(f.Db, f.Clock, NullLogger.Instance, _ => Task.FromResult(++n));
        var data = new GradeData(f.Db);
        var year = await f.Db.AcademicYear.SingleAsync(y => y.IsCurrent);
        return (f, new LeadershipGradeBoard(f.Db, f.Clock, new ClassSummaryService(f.Db, f.Clock, null!, data), data), year.AcademicYearId);
    }

    [Fact]
    public async Task Homeroom_AnEmptyClass_ListsEverySubjectAsIncomplete_AndNobodyAtRisk()
    {
        var (f, board, yearId) = await SeededAsync();
        using var _ = f;
        var cls = await f.Db.Class.SingleAsync(c => c.AcademicYearId == yearId && c.Name == "6A1");

        var s = (await board.HomeroomAsync(yearId, cls.ClassId, cls.Name, cls.GradeLevel))!;

        Assert.False(s.Closed);
        Assert.Equal(0, s.Filled);
        Assert.Equal(s.SubjectCount, s.Incomplete.Count);
        Assert.All(s.Incomplete, b => Assert.Equal(0, b.Rate));
        Assert.Empty(s.AtRisk);
        Assert.Empty(s.Results);
    }

    [Fact]
    public async Task Homeroom_NamesThePupilBelowFive_WithTheSubjectAndAverage()
    {
        var (f, board, yearId) = await SeededAsync();
        using var _ = f;
        var cls = await f.Db.Class.SingleAsync(c => c.AcademicYearId == yearId && c.Name == "8A1");

        var s = (await board.HomeroomAsync(yearId, cls.ClassId, cls.Name, cls.GradeLevel))!;

        var dat = Assert.Single(s.AtRisk, p => p.Name == "Mai Xuân Đạt");
        var math = Assert.Single(dat.Marks, m => m.SubjectName == "Toán");
        Assert.True(math.Average < 5.0m);
        Assert.InRange(s.Filled, 1, s.Required);
    }

    [Fact]
    public async Task Department_ShowsProgressByTeacher_AndBelowFiveByClass()
    {
        var (f, board, yearId) = await SeededAsync();
        using var _ = f;
        var subjectIds = await f.Db.Subject.Where(s => s.Department.Name == "Tổ Toán – Tin").Select(s => s.SubjectId).ToListAsync();

        var s = (await board.DepartmentAsync(yearId, subjectIds))!;

        Assert.NotEmpty(s.Teachers);
        Assert.True(s.Teachers[0].Incomplete >= 1);                                   // người có sổ ở 6A1, 6A3 lên đầu
        var math = Assert.Single(s.Subjects, x => x.SubjectName == "Toán");
        Assert.Null(Assert.Single(math.Classes, c => c.Name == "6A1").Rate);           // chưa có điểm thì không tính tỷ lệ
        Assert.True(Assert.Single(math.Classes, c => c.Name == "8A1").Rate > 0);       // Đạt dưới 5 môn Toán
        Assert.Empty(s.Bands);
    }

    [Fact]
    public async Task HomeroomSummer_CountsRetestAndSummerTraining_OfTheTeachersOldClasses()
    {
        var (f, board, _) = await SeededAsync();
        using var _ = f;
        var old = await f.Db.AcademicYear.SingleAsync(y => y.Name == "2025-2026");
        var teachers = await f.Db.HomeroomAssignment.Where(h => h.Class.AcademicYearId == old.AcademicYearId).Select(h => h.StaffId).Distinct().ToListAsync();

        var tasks = new List<MSMS.Api.Modules.Adm.Dtos.SummerTasksDto>();
        foreach (var t in teachers)
            if (await board.HomeroomSummerAsync(t) is { } x) tasks.Add(x);

        Assert.All(tasks, t => Assert.Equal("2025-2026", t.YearName));
        Assert.Equal(3, tasks.Sum(t => t.Retest));          // Châu, Khải, Yến
        Assert.Equal(2, tasks.Sum(t => t.Summer));          // Long, Yến
        Assert.Equal(2, tasks.Sum(t => t.SummerMissing));   // chưa ai đánh giá
    }
}
