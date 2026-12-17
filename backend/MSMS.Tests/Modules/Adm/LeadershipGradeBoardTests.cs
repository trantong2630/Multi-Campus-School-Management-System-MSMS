using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using MSMS.Api.Data;
using MSMS.Api.Modules.Adm.Services;
using MSMS.Api.Modules.Grd.Services;
using MSMS.Tests.Modules.Iam;

namespace MSMS.Tests.Modules.Adm;

/// <summary>
/// Khu Học tập, dải cuối năm và việc của hiệu phó trên màn Tình hình, đọc trên dữ liệu demo: năm hiện hành giữa học kỳ I (6A1, 6A3 chưa có điểm),
/// năm 2025-2026 đã duyệt kết quả, chưa xét hè, chưa kết chuyển.
/// </summary>
public class LeadershipGradeBoardTests
{
    private static async Task<(AuthTestFixture F, LeadershipGradeBoard Board)> SeededAsync()
    {
        var f = new AuthTestFixture();
        var n = 0;
        await DemoSeeder.RunAsync(f.Db, f.Clock, NullLogger.Instance, _ => Task.FromResult(++n));
        var data = new GradeData(f.Db);
        return (f, new LeadershipGradeBoard(f.Db, f.Clock, new ClassSummaryService(f.Db, f.Clock, null!, data), data));
    }

    [Fact]
    public async Task Grades_ShowEntryProgress_TheEmptyBooksFirst_AndPupilsBelowFive()
    {
        var (f, board) = await SeededAsync();
        using var _ = f;
        var year = await f.Db.AcademicYear.SingleAsync(y => y.IsCurrent);
        var classes = await f.Db.Class.Where(c => c.AcademicYearId == year.AcademicYearId)
            .Select(c => new { c.ClassId, c.Name, c.GradeLevel }).ToListAsync();

        var s = (await board.GradesAsync(year.AcademicYearId, classes.Select(c => (c.ClassId, c.Name, (int)c.GradeLevel)).ToList()))!;

        Assert.False(s.Closed);
        Assert.Equal(9 * 5, s.BookCount);                     // 9 lớp × 5 môn
        Assert.Equal(0, s.CompleteBooks);                     // giữa kỳ: chưa có điểm cuối kỳ
        Assert.InRange(s.Filled, 1, s.Required - 1);
        Assert.Equal(LeadershipGradeBoard.SlowestCount, s.Slowest.Count);
        Assert.All(s.Slowest, b => Assert.Contains(b.ClassName, DemoSeeder.UngradedClasses));   // 6A1, 6A3 để trống cho demo nhập
        Assert.All(s.Slowest, b => Assert.Equal(0, b.Rate));
        Assert.True(s.AtRiskTotal >= 1);                      // Mai Xuân Đạt: Toán 4,0
        Assert.Empty(s.Academic);                             // chưa hết hạn nhập: chưa xếp mức
    }

    [Fact]
    public async Task Stage_ShowsTheEndedYearUntilEveryClassIsRolledOver()
    {
        var (f, board) = await SeededAsync();
        using var _ = f;
        var campuses = await f.Db.Campus.Select(c => c.CampusId).ToListAsync();

        var st = (await board.StageAsync(campuses))!;

        Assert.Equal("2025-2026", st.YearName);
        Assert.NotNull(st.ApprovedAt);
        Assert.Null(st.SummerApprovedAt);
        Assert.Equal(4, st.Undecided);        // Châu, Khải (kiểm tra lại), Long (rèn luyện hè), Yến (cả hai)
        Assert.Equal(4, st.SummerMissing);    // chưa ai nhập
        Assert.Equal((2, 0), (st.ClassCount, st.RolledClasses));
    }

    [Fact]
    public async Task Vice_CountsWaitingPupilsOfTheCampus()
    {
        var (f, board) = await SeededAsync();
        using var _ = f;
        var year = await f.Db.AcademicYear.SingleAsync(y => y.IsCurrent);
        var main = await f.Db.Campus.Where(c => c.Code == "PH1").Select(c => c.CampusId).SingleAsync();

        var v = await board.ViceAsync(year.AcademicYearId, [main]);

        Assert.Equal((12, 0), (v.Waiting, v.Retained));   // 12 em lớp 6 mới của phân hiệu chính, chưa có em ở lại (chưa kết chuyển)
    }

    private static readonly GradeSubject Math = new(1, "Toán", "TOAN", MSMS.Api.Common.Rules.Grading.Score, 4);
    private static readonly GradeSubject Pe = new(5, "Giáo dục thể chất", "GDTC", MSMS.Api.Common.Rules.Grading.Comment, 3);

    [Fact]
    public void AtRisk_ScoreSubject_WaitsForTheMidterm()
    {
        List<MSMS.Api.Common.Rules.ScoreCell> onlyRegular = [new("Regular", 1, 4.0m, null)];
        List<MSMS.Api.Common.Rules.ScoreCell> withMidterm = [new("Regular", 1, 4.0m, null), new("Midterm", 1, 4.5m, null)];
        List<MSMS.Api.Common.Rules.ScoreCell> passing = [new("Regular", 1, 4.0m, null), new("Midterm", 1, 6.0m, null)];

        Assert.False(LeadershipGradeBoard.AtRisk(Math, onlyRegular));   // một bài thường xuyên chưa đủ để kết luận
        Assert.True(LeadershipGradeBoard.AtRisk(Math, withMidterm));     // (4 + 2 × 4,5) / 3 = 4,3
        Assert.False(LeadershipGradeBoard.AtRisk(Math, passing));        // (4 + 2 × 6) / 3 = 5,3
    }

    [Fact]
    public void AtRisk_CommentSubject_OneFailIsEnough()
    {
        // Môn nhận xét: một lần Chưa đạt là học kỳ đã Chưa đạt (BR-30), nên cảnh báo ngay.
        Assert.True(LeadershipGradeBoard.AtRisk(Pe, [new("Regular", 1, null, false)]));
        Assert.False(LeadershipGradeBoard.AtRisk(Pe, [new("Regular", 1, null, true)]));
    }
}
