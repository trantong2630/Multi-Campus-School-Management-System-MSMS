using MSMS.Api.Common.Errors;
using MSMS.Api.Common.Rules;

namespace MSMS.Tests.Rules;

/// <summary>
/// Phạm vi nghỉ dùng chung cho đơn xin nghỉ của học sinh (BR-19) và đơn nghỉ của giáo viên (BR-16): cả ngày trong khoảng ngày, hoặc buổi / tiết
/// của một ngày (mã khung giờ). Khung giờ mẫu: sáng 1–5, chiều 6–10.
/// </summary>
public class LeaveScopeTests
{
    private static readonly DateOnly Day = new(2026, 10, 28);
    private static readonly int[] Morning = [1, 2, 3, 4, 5];
    private static readonly int[] Afternoon = [6, 7, 8, 9, 10];
    private static readonly int[] AllDay = [];

    private static readonly List<LeaveSlot> Slots =
    [
        .. Morning.Select(i => new LeaveSlot(i, "Morning", (byte)i, true)),
        .. Afternoon.Select(i => new LeaveSlot(i, "Afternoon", (byte)(i - 5), true)),
        new LeaveSlot(11, "Afternoon", 6, false),
    ];

    private static bool Overlaps(DateOnly from, DateOnly to, int[] slots, DateOnly otherFrom, DateOnly otherTo, int[] otherSlots) =>
        LeaveScope.Overlaps(from, to, slots, otherFrom, otherTo, LeaveScope.Join(otherSlots));

    [Fact(DisplayName = "Sáng và chiều cùng một ngày bằng hai đơn riêng thì không chồng")]
    public void Morning_and_afternoon_same_day_do_not_overlap() => Assert.False(Overlaps(Day, Day, Afternoon, Day, Day, Morning));

    [Fact(DisplayName = "Đã có đơn cả ngày thì đơn buổi sáng cùng ngày bị chồng")]
    public void All_day_then_morning_overlaps() => Assert.True(Overlaps(Day, Day, Morning, Day, Day, AllDay));

    [Fact(DisplayName = "Đã có đơn buổi sáng thì đơn cả ngày cùng ngày bị chồng")]
    public void Morning_then_all_day_overlaps() => Assert.True(Overlaps(Day, Day, AllDay, Day, Day, Morning));

    [Fact(DisplayName = "Đơn cả ngày có khoảng ngày giao nhau thì bị chồng; tách biệt thì không")]
    public void All_day_ranges_overlap_only_when_dates_meet()
    {
        Assert.True(Overlaps(Day, Day.AddDays(3), AllDay, Day.AddDays(2), Day.AddDays(5), AllDay));
        Assert.False(Overlaps(Day, Day.AddDays(1), AllDay, Day.AddDays(2), Day.AddDays(5), AllDay));
    }

    [Fact(DisplayName = "Hai đơn theo tiết cùng ngày chỉ chồng khi trùng ít nhất một tiết")]
    public void Periods_overlap_only_on_a_shared_period()
    {
        Assert.True(Overlaps(Day, Day, [2, 3], Day, Day, [3, 4]));
        Assert.False(Overlaps(Day, Day, [1, 2], Day, Day, [3, 4]));
    }

    [Fact(DisplayName = "Đơn phủ tiết: cả ngày phủ mọi tiết trong khoảng; theo tiết chỉ phủ tiết đã chọn của ngày đó")]
    public void Covers_matches_dates_and_periods()
    {
        Assert.True(LeaveScope.Covers(Day, Day.AddDays(2), null, Day.AddDays(1), 7));
        Assert.False(LeaveScope.Covers(Day, Day.AddDays(2), null, Day.AddDays(3), 7));
        Assert.True(LeaveScope.Covers(Day, Day, "1,2,3,4,5", Day, 4));
        Assert.False(LeaveScope.Covers(Day, Day, "1,2,3,4,5", Day, 6));
    }

    [Fact(DisplayName = "Kiểm tra đơn mới: theo buổi hoặc tiết chỉ một ngày, tiết phải đang dùng, không xin ngày đã qua")]
    public void Validate_rules()
    {
        Assert.Empty(LeaveScope.Validate(Day, Day.AddDays(3), null, Day, Slots));
        Assert.Equal(Morning, LeaveScope.Validate(Day, Day, [5, 4, 3, 2, 1, 1], Day, Slots));
        Assert.Throws<ApiException>(() => LeaveScope.Validate(Day, Day.AddDays(1), Morning, Day, Slots));
        Assert.Throws<ApiException>(() => LeaveScope.Validate(Day, Day, [11], Day, Slots));
        Assert.Throws<ApiException>(() => LeaveScope.Validate(Day.AddDays(-1), Day, null, Day, Slots));
        Assert.Throws<ApiException>(() => LeaveScope.Validate(Day, Day.AddDays(-1), null, Day, Slots));
        // Đơn của giáo viên: hôm nay cũng bị từ chối, từ ngày mai thì được.
        Assert.Equal("Chỉ xin nghỉ từ ngày mai trở đi.", Assert.Throws<ApiException>(() => LeaveScope.Validate(Day, Day, null, Day, Slots, fromTomorrow: true)).Message);
        Assert.Empty(LeaveScope.Validate(Day.AddDays(1), Day.AddDays(1), null, Day, Slots, fromTomorrow: true));
    }

    [Fact(DisplayName = "Nhãn phạm vi: cả ngày, trọn buổi, hay từng tiết")]
    public void Label_reads_naturally()
    {
        Assert.Equal("Cả ngày", LeaveScope.Label(null, Slots));
        Assert.Equal("Buổi sáng", LeaveScope.Label("1,2,3,4,5", Slots));
        Assert.Equal("Buổi chiều", LeaveScope.Label("6,7,8,9,10", Slots));
        Assert.Equal("Tiết 2, 3 sáng", LeaveScope.Label("3,2", Slots));
        Assert.Equal("Tiết 5 sáng · Tiết 1 chiều", LeaveScope.Label("5,6", Slots));
    }
}
