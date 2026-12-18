using Microsoft.EntityFrameworkCore;
using MSMS.Api.Common.Errors;
using MSMS.Api.Data;
using MSMS.Api.Modules.Sch.Services;

namespace MSMS.Api.Common.Rules;

/// <summary>Khung giờ tiết rút gọn đủ để kiểm tra và ghi nhãn phạm vi nghỉ.</summary>
public sealed record LeaveSlot(int PeriodSlotId, string SessionOfDay, byte PeriodNo, bool IsActive);

/// <summary>
/// Phạm vi nghỉ dùng chung cho đơn xin nghỉ của học sinh (PAR-01, BR-19) và đơn nghỉ của giáo viên (SCD-03, BR-16): hoặc nghỉ cả ngày trong một
/// khoảng ngày (SlotIds trống), hoặc nghỉ một số tiết trong một ngày (SlotIds là mã khung giờ, FromDate = ToDate). Nghỉ một buổi là chọn mọi tiết
/// của buổi đó trong một ngày. Hai đơn chồng nhau khi chồng ngày và (một bên nghỉ cả ngày hoặc trùng ít nhất một tiết).
/// </summary>
public static class LeaveScope
{
    /// <summary>Mọi khung giờ (cả khung đã ngừng dùng, để ghi nhãn đơn cũ).</summary>
    public static Task<List<LeaveSlot>> SlotsAsync(MsmsDbContext db) =>
        db.PeriodSlot.AsNoTracking().Select(p => new LeaveSlot(p.PeriodSlotId, p.SessionOfDay, p.PeriodNo, p.IsActive)).ToListAsync();

    public static List<int> Parse(string? slotIds) =>
        string.IsNullOrEmpty(slotIds) ? [] : slotIds.Split(',', StringSplitOptions.RemoveEmptyEntries).Select(int.Parse).ToList();

    public static string? Join(IEnumerable<int> slotIds) =>
        slotIds.Distinct().OrderBy(i => i).ToList() is { Count: > 0 } list ? string.Join(',', list) : null;

    /// <summary>
    /// Kiểm tra khoảng ngày và tiết của một đơn mới; trả về danh sách tiết đã chuẩn hóa (rỗng = cả ngày). Chỉ xin từ hôm nay trở đi; theo tiết
    /// thì một ngày và chỉ các khung giờ đang dùng.
    /// </summary>
    public static List<int> Validate(DateOnly from, DateOnly to, IReadOnlyCollection<int>? slotIds, DateOnly today, IEnumerable<LeaveSlot> slots, bool fromTomorrow = false)
    {
        if (to < from) throw ApiException.BadRequest("Ngày kết thúc phải từ ngày bắt đầu trở đi.");
        if (from < (fromTomorrow ? today.AddDays(1) : today))
            throw ApiException.BadRequest(fromTomorrow ? "Chỉ xin nghỉ từ ngày mai trở đi." : "Chỉ xin nghỉ từ hôm nay trở đi.");
        var ids = (slotIds ?? []).Distinct().Order().ToList();
        if (ids.Count == 0) return ids;
        if (from != to) throw ApiException.BadRequest("Nghỉ theo buổi hoặc theo tiết chỉ chọn một ngày. Nghỉ nhiều ngày thì xin cả ngày.");
        var active = slots.Where(s => s.IsActive).Select(s => s.PeriodSlotId).ToHashSet();
        if (ids.Any(i => !active.Contains(i))) throw ApiException.BadRequest("Có tiết không tồn tại hoặc đã ngừng dùng.");
        return ids;
    }

    /// <summary>Hai đơn chồng nhau: chồng ngày và một bên nghỉ cả ngày hoặc trùng ít nhất một tiết.</summary>
    public static bool Overlaps(DateOnly from, DateOnly to, IReadOnlyCollection<int> slotIds, DateOnly otherFrom, DateOnly otherTo, string? otherSlotIds) =>
        from <= otherTo && otherFrom <= to
        && (slotIds.Count == 0 || string.IsNullOrEmpty(otherSlotIds) || Parse(otherSlotIds).Intersect(slotIds).Any());

    /// <summary>Đơn phủ một tiết (ngày, khung giờ): ngày nằm trong khoảng và đơn nghỉ cả ngày hoặc có chọn khung giờ đó.</summary>
    public static bool Covers(DateOnly from, DateOnly to, string? slotIds, DateOnly date, int periodSlotId) =>
        from <= date && to >= date && (string.IsNullOrEmpty(slotIds) || Parse(slotIds).Contains(periodSlotId));

    /// <summary>
    /// Nhãn phạm vi trong ngày: "Cả ngày"; "Buổi sáng" / "Buổi chiều" khi chọn đủ mọi tiết đang dùng của buổi; còn lại "Tiết 2, 3 sáng",
    /// hai buổi thì nối bằng " · ".
    /// </summary>
    public static string Label(string? slotIds, IReadOnlyCollection<LeaveSlot> slots)
    {
        var ids = Parse(slotIds);
        if (ids.Count == 0) return "Cả ngày";
        var picked = slots.Where(s => ids.Contains(s.PeriodSlotId)).ToList();
        var parts = new List<string>();
        foreach (var session in new[] { SessionOfDay.Morning, SessionOfDay.Afternoon })
        {
            var mine = picked.Where(s => s.SessionOfDay == session).OrderBy(s => s.PeriodNo).ToList();
            if (mine.Count == 0) continue;
            var all = slots.Where(s => s.SessionOfDay == session && s.IsActive).Select(s => s.PeriodSlotId).ToHashSet();
            parts.Add(all.SetEquals(mine.Select(s => s.PeriodSlotId))
                ? $"Buổi {SessionOfDay.Label(session).ToLowerInvariant()}"
                : $"Tiết {string.Join(", ", mine.Select(s => s.PeriodNo))} {SessionOfDay.Label(session).ToLowerInvariant()}");
        }
        return parts.Count == 0 ? "Theo tiết" : string.Join(" · ", parts);
    }
}
