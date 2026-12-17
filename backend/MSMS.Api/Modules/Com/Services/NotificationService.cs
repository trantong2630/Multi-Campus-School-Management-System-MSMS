using Microsoft.EntityFrameworkCore;
using MSMS.Api.Common.Auth;
using MSMS.Api.Common.Errors;
using MSMS.Api.Common.Notifications;
using MSMS.Api.Common.Time;
using MSMS.Api.Data;
using MSMS.Api.Modules.Com.Dtos;

namespace MSMS.Api.Modules.Com.Services;

/// <summary>
/// Trung tâm thông báo (COM-01, BR-26): xem danh sách của chính mình, đánh dấu đã đọc,
/// mở thông báo và kiểm lại quyền trên bản ghi nguồn trước khi trả đường dẫn đích.
/// </summary>
public sealed class NotificationService(MsmsDbContext db, CurrentUser user, IClock clock)
{
    private const int MaxPageSize = 100;

    /// <summary>4.8.2 — Danh sách thông báo của chính mình, mới nhất trước.</summary>
    public async Task<NotificationListResultDto> ListAsync(NotificationQueryDto q)
    {
        var me = user.PersonId;
        var mine = Mine(me).AsNoTracking();
        var unread = await mine.CountAsync(n => !n.IsRead);

        var filtered = q.IsRead is { } read ? mine.Where(n => n.IsRead == read) : mine;
        var page = await filtered
            .OrderByDescending(n => n.CreatedAt).ThenByDescending(n => n.NotificationId)
            .Select(n => new NotificationItemDto(n.NotificationId, n.RecipientPersonId, n.NotificationType, n.Title, n.Body,
                n.RefEntityType, n.RefEntityId, n.IsRead, n.ReadAt, n.CreatedAt))
            .ToPagedAsync(q.Page, Math.Min(q.PageSize, MaxPageSize));
        return new NotificationListResultDto(page.Items, page.Total, unread);
    }

    public async Task<UnreadCountDto> UnreadCountAsync()
    {
        var me = user.PersonId;
        return new UnreadCountDto(await Mine(me).CountAsync(n => !n.IsRead));
    }

    // Tin nhắn phụ huynh - giáo viên (PAR) có hộp thư riêng nên không hiện ở chuông. PAR vẫn ghi dòng thông báo như cũ.
    private static readonly string[] HiddenFromBell = [NotificationTypes.MessageReceived];

    private IQueryable<Data.Entities.Notification> Mine(int me) =>
        db.Notification.Where(n => n.RecipientPersonId == me && !HiddenFromBell.Contains(n.NotificationType));

    /// <summary>4.8.4 — Đánh dấu một thông báo đã đọc. Thông báo của người khác coi như không tồn tại.</summary>
    public async Task MarkReadAsync(long id)
    {
        var n = await FindMineAsync(id);
        MarkRead(n);
        await db.SaveChangesAsync();
    }

    /// <summary>4.8.4 — Đánh dấu tất cả thông báo của mình đã đọc.</summary>
    public async Task<int> MarkAllReadAsync()
    {
        var me = user.PersonId;
        var now = clock.Now;
        var unread = await Mine(me).Where(n => !n.IsRead).ToListAsync();
        foreach (var n in unread) { n.IsRead = true; n.ReadAt = now; }
        await db.SaveChangesAsync();
        return unread.Count;
    }

    /// <summary>
    /// 4.8.3 — Mở thông báo: đánh dấu đã đọc rồi kiểm lại quyền trên bản ghi nguồn tại thời điểm mở (BR-26).
    /// Có thông báo không đồng nghĩa có quyền: không đủ quyền thì trả CanAccess = false, không trả đường dẫn.
    /// </summary>
    public async Task<OpenNotificationResultDto> OpenAsync(long id)
    {
        var n = await FindMineAsync(id);
        MarkRead(n);
        await db.SaveChangesAsync();

        var (allowed, route, reason) = await ResolveTargetAsync(n);
        return new OpenNotificationResultDto(n.NotificationId, n.IsRead, allowed, allowed ? route : null,
            n.RefEntityType, n.RefEntityId, allowed ? null : reason);
    }

    private async Task<Data.Entities.Notification> FindMineAsync(long id)
    {
        var me = user.PersonId;
        return await db.Notification.FirstOrDefaultAsync(n => n.NotificationId == id && n.RecipientPersonId == me)
               ?? throw ApiException.NotFound("Không tìm thấy thông báo.");
    }

    private void MarkRead(Data.Entities.Notification n)
    {
        if (n.IsRead) return;
        n.IsRead = true;
        n.ReadAt = clock.Now;
    }

    private const string Denied = "Bạn không còn quyền xem nội dung này.";
    private const string Gone = "Nội dung này không còn tồn tại.";

    private async Task<(bool Allowed, string? Route, string? Reason)> ResolveTargetAsync(Data.Entities.Notification n)
    {
        var me = user.PersonId;
        var type = user.AccountType;
        var today = clock.Today;
        var isStudent = type == AccountTypes.Student;
        var isParent = type == AccountTypes.Parent;
        var isTeacher = type == AccountTypes.Teacher;
        var isVice = type == AccountTypes.VicePrincipal;
        var scheduleRoute = isStudent || isParent ? "/scd/my-class" : "/scd/schedule";

        // Học sinh có ghi danh hiệu lực vào lớp (hoặc con của phụ huynh) — dùng chung cho các nguồn theo lớp.
        IQueryable<int> myStudentIds = isStudent
            ? db.Enrollment.Where(e => e.StudentId == me).Select(e => e.StudentId)
            : isParent
                ? db.ParentStudentLink.Where(l => l.ParentId == me).Select(l => l.StudentId)
                : db.StudentProfile.Where(_ => false).Select(s => s.StudentId);
        bool InClass(IQueryable<Data.Entities.Enrollment> e, int classId) =>
            e.Any(x => x.ClassId == classId && x.StartDate <= today && (x.EndDate == null || x.EndDate >= today));
        IQueryable<Data.Entities.Enrollment> myEnrollments() =>
            db.Enrollment.AsNoTracking().Where(e => myStudentIds.Contains(e.StudentId));

        switch (n.NotificationType)
        {
            case NotificationTypes.TimetablePublished when n.RefEntityId is { } versionId:
            {
                var v = (int)versionId;
                var classIds = db.TimetableVersionClass.Where(c => c.VersionId == v).Select(c => c.ClassId);
                var ok = isTeacher
                    ? await db.TimetableEntry.AnyAsync(e => e.VersionId == v && e.TeacherId == me)
                    : isVice
                        ? await db.TimetableVersion.Where(x => x.VersionId == v)
                            .AnyAsync(x => db.CampusLeadership.Any(l => l.CampusId == x.CampusId && l.StaffId == me
                                                                         && l.StartDate <= today && (l.EndDate == null || l.EndDate > today)))
                        : await myEnrollments().AnyAsync(e => classIds.Contains(e.ClassId) && e.StartDate <= today && (e.EndDate == null || e.EndDate >= today));
                return ok ? (true, scheduleRoute, null) : (false, null, Denied);
            }

            case NotificationTypes.ScheduleChanged when n.RefEntityType == "TeachingSession" && n.RefEntityId is { } sid:
            {
                var s = await db.TeachingSession.AsNoTracking().Where(x => x.SessionId == sid)
                    .Select(x => new { x.ClassId, x.TeacherId, x.Class.CampusId }).FirstOrDefaultAsync();
                if (s is null) return (false, null, Gone);
                // Giáo viên nhận thông báo đổi lịch là người dạy cũ hoặc mới của tiết; người cũ không còn trên tiết nhưng vẫn được mở lịch dạy của mình.
                var ok = s.TeacherId == me || isTeacher
                         || (isVice && await db.CampusLeadership.AnyAsync(l => l.CampusId == s.CampusId && l.StaffId == me
                                                                                && l.StartDate <= today && (l.EndDate == null || l.EndDate > today)))
                         || ((isStudent || isParent) && InClass(myEnrollments(), s.ClassId));
                return ok ? (true, scheduleRoute, null) : (false, null, Denied);
            }

            // Thông báo trả tiết cũ trỏ vào khai báo vắng (đã bị xóa cùng lúc): người nhận là giáo viên hoặc học sinh của lớp, mở lịch của mình.
            case NotificationTypes.ScheduleChanged when n.RefEntityType == "TeacherAbsence":
                return isTeacher || isStudent || isParent ? (true, scheduleRoute, null) : (false, null, Gone);

            case NotificationTypes.SessionPending:
            {
                // Thông báo về khai báo vắng (tổ trưởng gửi duyệt, hiệu phó trả lại) trỏ vào khai báo; thông báo tiết Chờ xử lý do khóa tài khoản thì không.
                var aboutAbsence = n.RefEntityType == "TeacherAbsence";
                if (aboutAbsence)
                {
                    // Hiệu trưởng nhận thông báo đơn chờ duyệt; giáo viên gửi đơn nhận kết quả duyệt hoặc từ chối đơn của mình
                    // (xét trước vai trò tổ trưởng, vì tổ trưởng cũng gửi đơn nghỉ).
                    if (type == AccountTypes.Principal) return (true, "/scd/absences", null);
                    if (isTeacher && await db.TeacherAbsence.AnyAsync(a => a.AbsenceId == n.RefEntityId && a.TeacherId == me))
                        return (true, "/scd/my-leave", null);
                }
                // Hiệu phó phụ trách phân hiệu còn hiệu lực: mọi tiết Chờ xử lý đều xử lý trên lưới Điều chỉnh của màn Lịch dạy (hiệu phó không có màn Giáo viên vắng).
                if (isVice && await db.CampusLeadership.AnyAsync(l => l.StaffId == me && l.StartDate <= today && (l.EndDate == null || l.EndDate > today)))
                    return (true, "/scd/schedule", null);
                // Tổ trưởng còn giữ trách nhiệm nhận thông báo khai báo vắng bị trả lại: mở danh sách khai báo của tổ.
                if (isTeacher && aboutAbsence
                    && await db.DepartmentHead.AnyAsync(h => h.StaffId == me && h.StartDate <= today && (h.EndDate == null || h.EndDate > today)))
                    return (true, "/scd/department-absences", null);
                return (false, null, Denied);
            }

            case NotificationTypes.AssignmentAssigned when n.RefEntityId is { } aid:
            {
                var a = (int)aid;
                var exists = await db.Assignment.AsNoTracking().Where(x => x.AssignmentId == a)
                    .Select(x => new { x.AssignedByPersonId }).FirstOrDefaultAsync();
                if (exists is null) return (false, null, Gone);
                if (isStudent)
                    return await db.AssignmentRecipient.AnyAsync(r => r.AssignmentId == a && r.StudentId == me)
                        ? (true, "/lrn/todo", null) : (false, null, Denied);
                if (isParent)
                    return await db.AssignmentRecipient.AnyAsync(r => r.AssignmentId == a && myStudentIds.Contains(r.StudentId))
                        ? (true, "/lrn/children", null) : (false, null, Denied);
                return isTeacher && exists.AssignedByPersonId == me ? (true, "/lrn/assigned", null) : (false, null, Denied);
            }

            case NotificationTypes.MessageReceived when n.RefEntityId is { } cid:
            {
                var c = (int)cid;
                var c0 = await db.Conversation.AsNoTracking().Where(x => x.ConversationId == c)
                    .Select(x => new { x.ParentId, x.StaffId }).FirstOrDefaultAsync();
                if (c0 is null) return (false, null, Gone);
                return !user.IsSchoolAdmin && (c0.ParentId == me || c0.StaffId == me)
                    ? (true, $"/par/inbox?conversationId={c}", null) : (false, null, Denied);
            }

            // Luồng điểm (BR-35): học sinh, phụ huynh mở Kết quả học tập; giáo viên mở sổ điểm, rèn luyện hoặc xét duyệt cuối năm.
            // Quyền trên từng lớp, từng em do chính các màn đó kiểm khi tải dữ liệu.
            case NotificationTypes.TermResultsReady or NotificationTypes.YearResultsReady or NotificationTypes.SummerResultsReady:
                return isStudent || isParent ? (true, "/grd/my-results", null) : (false, null, Denied);

            case NotificationTypes.GradeDeadlineSoon:
                return isTeacher ? (true, n.RefEntityType == "Conduct" ? "/grd/conduct" : "/grd/gradebook", null) : (false, null, Denied);

            case NotificationTypes.RetestEntryNeeded:
                return isTeacher ? (true, "/grd/year-review", null) : (false, null, Denied);

            default:
                return (false, null, Gone);
        }
    }
}
