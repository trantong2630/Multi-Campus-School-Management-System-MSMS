using MSMS.Api.Common.Time;
using MSMS.Api.Data;
using MSMS.Api.Data.Entities;

namespace MSMS.Api.Common.Notifications;

/// <summary>
/// Danh sách đóng các loại thông báo (BR-26). Thêm sự kiện mới = sửa spec trước, rồi mới thêm ở đây.
/// </summary>
public static class NotificationTypes
{
    public const string TimetablePublished = "TimetablePublished";
    public const string SessionPending = "SessionPending";
    /// <summary>Đổi giáo viên, hủy, thêm bù, dạy thay, trả lại giáo viên khi xóa khai báo vắng.</summary>
    public const string ScheduleChanged = "ScheduleChanged";
    public const string AssignmentAssigned = "AssignmentAssigned";
    public const string MessageReceived = "MessageReceived";
    /// <summary>Ba ngày trước hạn nhập điểm của học kỳ: giáo viên còn sổ thiếu điểm (RefEntityType Gradebook), chủ nhiệm còn em chưa xếp rèn luyện (Conduct).</summary>
    public const string GradeDeadlineSoon = "GradeDeadlineSoon";
    /// <summary>Học kỳ vừa hết hạn nhập điểm: học sinh và phụ huynh xem được mức học tập, rèn luyện của học kỳ.</summary>
    public const string TermResultsReady = "TermResultsReady";
    /// <summary>Hiệu trưởng duyệt kết quả năm học: học sinh và phụ huynh nhận kết quả của em.</summary>
    public const string YearResultsReady = "YearResultsReady";
    /// <summary>Hiệu trưởng duyệt kết quả năm học: giáo viên đã dạy môn có em phải kiểm tra lại.</summary>
    public const string RetestEntryNeeded = "RetestEntryNeeded";
    /// <summary>Hiệu trưởng duyệt sau hè: học sinh xét hè và phụ huynh nhận kết quả cuối cùng.</summary>
    public const string SummerResultsReady = "SummerResultsReady";

    public static readonly IReadOnlySet<string> All = new HashSet<string>
    {
        TimetablePublished, SessionPending, ScheduleChanged, AssignmentAssigned, MessageReceived,
        GradeDeadlineSoon, TermResultsReady, YearResultsReady, RetestEntryNeeded, SummerResultsReady,
    };
}

/// <summary>
/// Cổng duy nhất tạo thông báo trong ứng dụng (BR-26, danh sách đóng). Chỉ thêm vào context,
/// người gọi SaveChanges để thông báo cùng transaction với sự kiện sinh ra nó.
/// Các thông báo vừa thêm được giữ lại để <see cref="NotificationPushInterceptor"/> đẩy realtime
/// sau khi SaveChanges thành công (COM-4.8.7); chữ ký <see cref="Add"/> không đổi.
/// </summary>
public sealed class NotificationSender(MsmsDbContext db, IClock clock)
{
    private readonly List<Notification> _pending = [];

    public void Add(IEnumerable<int> recipientPersonIds, string type, string title, string? body = null,
        string? refEntityType = null, long? refEntityId = null)
    {
        if (!NotificationTypes.All.Contains(type))
            throw new ArgumentException($"Loại thông báo '{type}' không thuộc danh sách đóng (BR-26).", nameof(type));

        var now = clock.Now;
        foreach (var id in recipientPersonIds.Distinct())
        {
            var n = new Notification
            {
                RecipientPersonId = id, NotificationType = type, Title = title, Body = body,
                RefEntityType = refEntityType, RefEntityId = refEntityId, CreatedAt = now,
            };
            db.Notification.Add(n);
            _pending.Add(n);
        }
    }

    /// <summary>Số thông báo đã thêm mà chưa lưu (tác vụ nền dùng để biết có cần SaveChanges không).</summary>
    public int PendingCount => _pending.Count;

    /// <summary>Lấy và xóa các thông báo chờ đẩy. Chỉ gọi sau khi SaveChanges đã thành công.</summary>
    internal IReadOnlyList<Notification> TakePending()
    {
        var items = _pending.ToArray();
        _pending.Clear();
        return items;
    }

    /// <summary>Bỏ các thông báo chờ đẩy khi SaveChanges thất bại, để không đẩy nhầm ở lần lưu sau.</summary>
    internal void DiscardPending() => _pending.Clear();
}
