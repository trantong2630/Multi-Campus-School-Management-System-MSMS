using MSMS.Api.Common.Rules;

namespace MSMS.Tests.Rules;

/// <summary>
/// Đếm ngày nghỉ cho xét cuối năm (BR-33): TT22 tính mốc 45 theo 1 buổi/ngày nên nghỉ trọn một ngày là 1 dù trường học một hay hai buổi;
/// ngày học hai buổi mà chỉ vắng trọn một buổi là 0,5; vắng lẻ vài tiết không tính. Có phép hay không phép đều tính.
/// </summary>
public class AbsentDaysTests
{
    private static readonly DateOnly Mon = new(2026, 10, 26);

    private static IEnumerable<(DateOnly, string, bool)> Day(DateOnly date, int morningAbsent, int morningTotal, int afternoonAbsent = 0, int afternoonTotal = 0) =>
        Enumerable.Range(0, morningTotal).Select(i => (date, "Morning", i < morningAbsent))
            .Concat(Enumerable.Range(0, afternoonTotal).Select(i => (date, "Afternoon", i < afternoonAbsent)));

    [Fact]
    public void All_ten_periods_of_a_two_session_day_count_one_day() =>
        Assert.Equal(1m, GradingRules.AbsentDays(Day(Mon, 5, 5, 5, 5)));

    [Fact]
    public void Whole_morning_of_a_two_session_day_counts_half() =>
        Assert.Equal(0.5m, GradingRules.AbsentDays(Day(Mon, 5, 5, 0, 5)));

    [Fact]
    public void Whole_afternoon_of_a_two_session_day_counts_half() =>
        Assert.Equal(0.5m, GradingRules.AbsentDays(Day(Mon, 0, 5, 5, 5)));

    [Fact]
    public void Morning_only_school_counts_a_missed_morning_as_one_day() =>
        Assert.Equal(1m, GradingRules.AbsentDays(Day(Mon, 5, 5)));

    [Fact]
    public void Some_periods_missed_count_nothing()
    {
        Assert.Equal(0m, GradingRules.AbsentDays(Day(Mon, 3, 5)));
        Assert.Equal(0m, GradingRules.AbsentDays(Day(Mon, 4, 5, 4, 5)));
    }

    [Fact]
    public void Days_add_up()
    {
        var periods = Day(Mon, 5, 5, 5, 5)                // 1
            .Concat(Day(Mon.AddDays(1), 5, 5, 0, 5))       // 0,5
            .Concat(Day(Mon.AddDays(2), 2, 5, 0, 5))       // 0
            .Concat(Day(Mon.AddDays(3), 4, 4));            // 1: chỉ có tiết buổi sáng đã điểm danh
        Assert.Equal(2.5m, GradingRules.AbsentDays(periods));
    }

    [Theory]
    [InlineData(45, Grading.Promoted)]
    [InlineData(45.5, Grading.Retained)]
    [InlineData(46, Grading.Retained)]
    public void Over_45_days_is_retained(decimal days, string outcome) =>
        Assert.Equal(outcome, GradingRules.YearDecision(Grading.Good, Grading.Good, days, false).Outcome);
}
