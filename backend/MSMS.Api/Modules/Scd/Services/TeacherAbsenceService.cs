using Microsoft.EntityFrameworkCore;
using MSMS.Api.Common.Audit;
using MSMS.Api.Common.Auth;
using MSMS.Api.Common.Errors;
using MSMS.Api.Common.Notifications;
using MSMS.Api.Common.Rules;
using MSMS.Api.Common.Time;
using MSMS.Api.Data;
using MSMS.Api.Data.Entities;
using MSMS.Api.Modules.Scd.Dtos;

namespace MSMS.Api.Modules.Scd.Services;

/// <summary>
/// SCD-03: đơn nghỉ của giáo viên (BR-16). Giáo viên tự gửi đơn (theo ngày hoặc theo tiết); Hiệu trưởng duyệt hoặc từ chối.
/// Đơn được duyệt đưa các tiết Đã xếp lịch chưa bị khóa của giáo viên trong khoảng, ở mọi phân hiệu, về Chờ xử lý (Chỉnh tay, để trống giáo viên).
/// Tổ trưởng của giáo viên nghỉ xử lý từng tiết ngay — giáo viên cùng tổ với môn dạy thay hoặc hủy tiết — không qua bước duyệt nào nữa.
/// Hiệu phó chỉ xử lý tiết Chờ xử lý không có tổ trưởng nào lo: tổ của giáo viên không có tổ trưởng, hoặc tiết trống vì khóa tài khoản giáo viên.
/// </summary>
public sealed class TeacherAbsenceService(
    MsmsDbContext db, CurrentUser user, ScopeResolver scope, IClock clock, AuditWriter audit, ScheduleSupport support,
    AssignmentEmailNotifier mailer, NotificationSender notifier)
{
    private const int MaxDays = 90;
    public const string Requested = "Requested", Approved = "Approved", Rejected = "Rejected", Withdrawn = "Withdrawn";

    // ---------------------------------------------------------------- Giáo viên: đơn nghỉ của mình
    /// <summary>Đơn nghỉ của chính giáo viên, mới nhất trước.</summary>
    public async Task<List<AbsenceDto>> ListMineAsync() =>
        await BuildAbsencesAsync(db.TeacherAbsence.AsNoTracking().Where(a => a.TeacherId == user.PersonId), null);

    /// <summary>
    /// Giáo viên gửi đơn nghỉ, cùng phạm vi với đơn xin nghỉ của học sinh (LeaveScope): cả ngày trong một khoảng ngày, hoặc buổi / tiết của một
    /// ngày. Chỉ từ hôm nay trở đi, tối đa 90 ngày, không chồng với đơn Chờ duyệt hoặc Đã duyệt khác của mình. Đơn chưa đổi lịch dạy; Hiệu trưởng được báo để duyệt.
    /// </summary>
    public async Task<AbsenceStateDto> SubmitAsync(SubmitLeaveRequest r)
    {
        var teacher = await db.StaffProfile.AsNoTracking().Include(t => t.Staff)
                          .FirstOrDefaultAsync(t => t.StaffId == user.PersonId)
                      ?? throw ApiException.Forbidden("Chỉ giáo viên có hồ sơ cán bộ mới gửi được đơn nghỉ.");
        var reason = Guard.Required(r.Reason, "Lý do", 255);
        // Giáo viên xin nghỉ từ ngày mai để kịp xếp người dạy thay; phụ huynh vẫn xin được trong ngày.
        var slotIds = LeaveScope.Validate(r.FromDate, r.ToDate, r.SlotIds, clock.Today, await LeaveScope.SlotsAsync(db), fromTomorrow: true);
        if (r.ToDate.DayNumber - r.FromDate.DayNumber + 1 > MaxDays) throw ApiException.BadRequest($"Một đơn tối đa {MaxDays} ngày. Chia thành nhiều đơn.");

        var overlaps = await db.TeacherAbsence.AsNoTracking()
            .Where(a => a.TeacherId == user.PersonId && (a.Status == Requested || a.Status == Approved)
                        && a.FromDate <= r.ToDate && a.ToDate >= r.FromDate)
            .Select(a => new { a.FromDate, a.ToDate, a.SlotIds }).ToListAsync();
        if (overlaps.Any(o => LeaveScope.Overlaps(r.FromDate, r.ToDate, slotIds, o.FromDate, o.ToDate, o.SlotIds)))
            throw ApiException.BadRequest("Đã có đơn nghỉ chờ duyệt hoặc đã duyệt trùng ngày, trùng tiết. Rút đơn cũ hoặc chọn ngày khác.");

        var absence = new TeacherAbsence
        {
            TeacherId = user.PersonId, FromDate = r.FromDate, ToDate = r.ToDate, SlotIds = AbsenceQueries.JoinSlots(slotIds), Reason = reason,
            DeclaredByPersonId = user.PersonId, CreatedAt = clock.Now, Status = Requested,
        };
        // Đơn nghỉ để xếp người dạy thay: không có tiết nào phải dạy trong khoảng xin nghỉ thì không nhận đơn.
        if (!await AffectedByApproval(db.TeachingSession.AsNoTracking(), absence).AnyAsync())
            throw ApiException.BadRequest("Bạn không có tiết dạy nào trong thời gian xin nghỉ nên không cần gửi đơn.");
        db.TeacherAbsence.Add(absence);
        await db.SaveChangesAsync();

        var principals = await db.Account.AsNoTracking()
            .Where(a => a.AccountType == AccountTypes.Principal && a.Status != AccountStatuses.Locked)
            .Select(a => a.PersonId).ToListAsync();
        notifier.Add(principals, NotificationTypes.SessionPending, "Đơn nghỉ của giáo viên chờ duyệt",
            $"{teacher.Staff.FullName} xin nghỉ {Range(r.FromDate, r.ToDate)}: {reason}", "TeacherAbsence", absence.AbsenceId);
        await db.SaveChangesAsync();
        return new AbsenceStateDto(absence.AbsenceId, Requested, 0);
    }

    /// <summary>Giáo viên rút đơn khi đơn còn Chờ duyệt.</summary>
    public async Task<AbsenceStateDto> WithdrawAsync(int absenceId)
    {
        var absence = await db.TeacherAbsence.FirstOrDefaultAsync(a => a.AbsenceId == absenceId && a.TeacherId == user.PersonId)
                      ?? throw ApiException.NotFound("Không tìm thấy đơn nghỉ.");
        if (absence.Status != Requested) throw ApiException.BadRequest("Chỉ rút được đơn đang chờ duyệt.");
        absence.Status = Withdrawn;
        await db.SaveChangesAsync();
        return new AbsenceStateDto(absenceId, Withdrawn, 0);
    }

    // ---------------------------------------------------------------- Hiệu trưởng: duyệt đơn
    /// <summary>Mọi đơn nghỉ của giáo viên toàn trường (Hiệu trưởng): đơn chờ duyệt lên đầu.</summary>
    public async Task<List<AbsenceDto>> ListRequestsAsync() =>
        (await BuildAbsencesAsync(db.TeacherAbsence.AsNoTracking(), null))
            .OrderBy(a => a.Status == Requested ? 0 : 1).ThenByDescending(a => a.FromDate).ThenByDescending(a => a.AbsenceId).ToList();

    /// <summary>
    /// Hiệu trưởng duyệt đơn: các tiết Đã xếp lịch chưa bị khóa, chưa điểm danh của giáo viên trong khoảng, ở mọi phân hiệu, chuyển Chờ xử lý và để trống giáo viên.
    /// Tổ trưởng của giáo viên được báo để xử lý từng tiết; tổ không có tổ trưởng thì hiệu phó các phân hiệu có tiết được báo.
    /// </summary>
    public async Task<AbsenceStateDto> ApproveAsync(int absenceId)
    {
        var absence = await db.TeacherAbsence.Include(a => a.Teacher).ThenInclude(t => t.Staff)
                          .FirstOrDefaultAsync(a => a.AbsenceId == absenceId)
                      ?? throw ApiException.NotFound("Không tìm thấy đơn nghỉ.");
        if (absence.Status != Requested) throw ApiException.BadRequest("Đơn này không còn chờ duyệt. Tải lại danh sách.");
        if (absence.ToDate < clock.Today) throw ApiException.BadRequest("Các ngày xin nghỉ đã qua nên không duyệt được nữa. Từ chối đơn kèm lý do.");
        var name = absence.Teacher.Staff.FullName;
        var slotIds = AbsenceQueries.ParseSlots(absence.SlotIds);

        await using var tx = await db.Database.BeginTransactionAsync();
        var sessions = await AffectedByApproval(db.TeachingSession.Include(s => s.Class), absence).ToListAsync();

        absence.Status = Approved;
        absence.DecidedByPersonId = user.PersonId;
        absence.DecidedAt = clock.Now;
        foreach (var s in sessions)
        {
            s.Status = "Pending";
            s.TeacherId = null;
            s.TeacherAbsenceId = absence.AbsenceId;
            support.MarkManual(s, $"Giáo viên {name} nghỉ {Range(absence.FromDate, absence.ToDate)}");
        }
        audit.Add(AuditCategories.ScheduleAdjust, AuditActions.ApproveTeacherLeave, [absence.AbsenceId],
            ("Giáo viên", absence.TeacherId), ("Từ ngày", absence.FromDate), ("Đến ngày", absence.ToDate), ("Các tiết", slotIds),
            ("Số tiết chuyển Chờ xử lý", sessions.Count), ("Mã các tiết", sessions.Select(s => s.SessionId)));

        notifier.Add([absence.TeacherId], NotificationTypes.SessionPending, "Đơn nghỉ đã được duyệt",
            $"Đơn nghỉ {Range(absence.FromDate, absence.ToDate)} đã được Hiệu trưởng duyệt." + (sessions.Count > 0 ? $" Tổ trưởng sẽ sắp xếp {sessions.Count} tiết của bạn." : ""),
            "TeacherAbsence", absence.AbsenceId);
        if (sessions.Count > 0)
        {
            var heads = absence.Teacher.DepartmentId is { } dept ? await support.HeadIdsAsync(dept) : [];
            heads.Remove(absence.TeacherId);
            if (heads.Count > 0)
                notifier.Add(heads, NotificationTypes.SessionPending, "Tiết cần sắp xếp người dạy",
                    $"{name} nghỉ {Range(absence.FromDate, absence.ToDate)} (đã duyệt): {sessions.Count} tiết chờ tổ trưởng chọn giáo viên dạy thay hoặc hủy.",
                    "TeacherAbsence", absence.AbsenceId);
            else
                foreach (var campus in sessions.GroupBy(s => s.Class.CampusId))
                    await support.NotifyVicesAsync(campus.Key, "Tiết Chờ xử lý",
                        $"{name} nghỉ {Range(absence.FromDate, absence.ToDate)} (đã duyệt), tổ không có tổ trưởng: {campus.Count()} tiết của phân hiệu chờ bạn xử lý.", absence.AbsenceId);
        }
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        return new AbsenceStateDto(absenceId, Approved, sessions.Count);
    }

    /// <summary>Các tiết bị ảnh hưởng khi duyệt đơn: Đã xếp lịch, chưa kết thúc, chưa điểm danh, trong khoảng ngày và đúng các tiết xin nghỉ.</summary>
    private IQueryable<TeachingSession> AffectedByApproval(IQueryable<TeachingSession> query, TeacherAbsence absence)
    {
        var slotIds = AbsenceQueries.ParseSlots(absence.SlotIds);
        var start = absence.FromDate < clock.Today ? clock.Today : absence.FromDate;
        return query.Where(support.NotEnded())
            .Where(s => s.TeacherId == absence.TeacherId && s.Status == "Scheduled" && s.SessionDate >= start && s.SessionDate <= absence.ToDate
                        && !s.AttendanceRecord.Any()
                        && (slotIds.Count == 0 || slotIds.Contains(s.PeriodSlotId)));
    }

    /// <summary>Hiệu trưởng từ chối đơn kèm lý do bắt buộc; giáo viên được báo và thấy lý do. Lịch dạy không đổi.</summary>
    public async Task<AbsenceStateDto> RejectAsync(int absenceId, RejectLeaveRequest r)
    {
        var reason = Guard.Required(r.Reason, "Lý do từ chối", 300);
        var absence = await db.TeacherAbsence.FirstOrDefaultAsync(a => a.AbsenceId == absenceId)
                      ?? throw ApiException.NotFound("Không tìm thấy đơn nghỉ.");
        if (absence.Status != Requested) throw ApiException.BadRequest("Đơn này không còn chờ duyệt. Tải lại danh sách.");
        absence.Status = Rejected;
        absence.DecidedByPersonId = user.PersonId;
        absence.DecidedAt = clock.Now;
        absence.RejectReason = reason;
        audit.Add(AuditCategories.ScheduleAdjust, AuditActions.RejectTeacherLeave, [absenceId],
            ("Giáo viên", absence.TeacherId), ("Từ ngày", absence.FromDate), ("Đến ngày", absence.ToDate), ("Lý do", reason));
        notifier.Add([absence.TeacherId], NotificationTypes.SessionPending, "Đơn nghỉ bị từ chối",
            $"Đơn nghỉ {Range(absence.FromDate, absence.ToDate)} bị từ chối: {reason}", "TeacherAbsence", absenceId);
        await db.SaveChangesAsync();
        return new AbsenceStateDto(absenceId, Rejected, 0);
    }

    // ---------------------------------------------------------------- Danh sách đơn đã duyệt theo phân hiệu (Hiệu trưởng, hiệu phó chỉ đọc)
    /// <summary>Đơn đã duyệt có tiết ở phân hiệu. Tiết đếm theo phân hiệu.</summary>
    public async Task<List<AbsenceDto>> ListAsync(int campusId)
    {
        await scope.EnsureCanReadCampusAsync(campusId);
        return await BuildAbsencesAsync(db.TeacherAbsence.AsNoTracking()
            .Where(a => a.Status == Approved && a.TeachingSession.Any(s => s.Class.CampusId == campusId)), campusId);
    }

    /// <summary>Các tiết của một đơn ở phân hiệu (Hiệu trưởng, hiệu phó đọc), kể cả tiết đã xử lý hay đã qua, theo tình trạng hiện tại.</summary>
    public async Task<List<AbsenceSessionDto>> SessionsAsync(int absenceId, int campusId)
    {
        await scope.EnsureCanReadCampusAsync(campusId);
        if (!await db.TeacherAbsence.AnyAsync(a => a.AbsenceId == absenceId)) throw ApiException.NotFound("Không tìm thấy đơn nghỉ.");
        return await ProjectAbsenceSessions(db.TeachingSession.AsNoTracking()
            .Where(s => s.TeacherAbsenceId == absenceId && s.Class.CampusId == campusId));
    }

    /// <summary>
    /// Các tiết của một đơn ở mọi phân hiệu: giáo viên xem đơn của mình, Hiệu trưởng xem mọi đơn.
    /// Đơn chờ duyệt chưa gắn tiết nào nên trả các tiết sẽ chuyển Chờ xử lý nếu duyệt lúc này, để Hiệu trưởng xem trước khi quyết định.
    /// </summary>
    public async Task<List<AbsenceSessionDto>> SessionsOfRequestAsync(int absenceId)
    {
        var absence = await db.TeacherAbsence.AsNoTracking().FirstOrDefaultAsync(a => a.AbsenceId == absenceId)
                      ?? throw ApiException.NotFound("Không tìm thấy đơn nghỉ.");
        if (user.AccountType != AccountTypes.Principal && absence.TeacherId != user.PersonId)
            throw ApiException.Forbidden("Không xem được đơn nghỉ của giáo viên khác.");
        var sessions = db.TeachingSession.AsNoTracking();
        return await ProjectAbsenceSessions(absence.Status == Requested
            ? AffectedByApproval(sessions, absence)
            : sessions.Where(s => s.TeacherAbsenceId == absenceId));
    }

    // ---------------------------------------------------------------- Tổ trưởng
    /// <summary>Các tổ người gọi đang làm tổ trưởng hôm nay (BR-09); rỗng nếu không phải tổ trưởng.</summary>
    private async Task<List<int>> HeadDepartmentIdsAsync() => (await scope.HeadDepartmentIdsAsync()).ToList();

    private async Task<List<int>> RequireHeadAsync()
    {
        var departments = await HeadDepartmentIdsAsync();
        if (departments.Count == 0) throw ApiException.Forbidden("Chỉ tổ trưởng đang giữ trách nhiệm mới dùng được chức năng này.");
        return departments;
    }

    /// <summary>Giáo viên thuộc các tổ người gọi làm tổ trưởng — danh sách chọn khi xem lịch dạy đồng nghiệp trong tổ.</summary>
    public async Task<List<TeacherOptionDto>> DepartmentTeachersAsync()
    {
        var departments = await RequireHeadAsync();
        return await db.StaffProfile.AsNoTracking()
            .Where(t => t.IsActive && t.DepartmentId != null && departments.Contains(t.DepartmentId.Value)
                        && t.Staff.Account != null && t.Staff.Account.AccountType == AccountTypes.Teacher
                        && t.Staff.Account.Status != AccountStatuses.Locked)
            .OrderBy(t => t.Staff.FullName).ThenBy(t => t.StaffId)
            .Select(t => new TeacherOptionDto(t.StaffId, t.Staff.FullName, t.TeacherAbbr)).ToListAsync();
    }

    /// <summary>Đơn đã duyệt của giáo viên thuộc tổ mình (mọi phân hiệu).</summary>
    public async Task<List<AbsenceDto>> ListForDepartmentAsync()
    {
        var departments = await RequireHeadAsync();
        return await BuildAbsencesAsync(db.TeacherAbsence.AsNoTracking()
            .Where(a => a.Status == Approved && a.Teacher.DepartmentId != null && departments.Contains(a.Teacher.DepartmentId.Value)), null);
    }

    /// <summary>Các tiết của một đơn ở mọi phân hiệu, cho tổ trưởng của giáo viên nghỉ.</summary>
    public async Task<List<AbsenceSessionDto>> SessionsForDepartmentAsync(int absenceId)
    {
        var departments = await RequireHeadAsync();
        var department = await db.TeacherAbsence.AsNoTracking().Where(a => a.AbsenceId == absenceId)
            .Select(a => new { a.Teacher.DepartmentId }).FirstOrDefaultAsync()
            ?? throw ApiException.NotFound("Không tìm thấy đơn nghỉ.");
        if (!(department.DepartmentId is { } d && departments.Contains(d)))
            throw ApiException.Forbidden("Đơn này không thuộc tổ bạn làm tổ trưởng.");
        return await ProjectAbsenceSessions(db.TeachingSession.AsNoTracking().Where(s => s.TeacherAbsenceId == absenceId));
    }

    /// <summary>
    /// Tiết Chờ xử lý, chưa kết thúc, của đơn nghỉ đã duyệt của giáo viên thuộc tổ mình, ở mọi phân hiệu — tổ trưởng xử lý từng tiết.
    /// Tiết của chính tổ trưởng nghỉ không có ở đây: hiệu phó (hoặc tổ trưởng khác của tổ) xử lý.
    /// </summary>
    public async Task<List<PendingSessionDto>> ListPendingForDepartmentAsync()
    {
        var departments = await RequireHeadAsync();
        return await ProjectPending(db.TeachingSession.AsNoTracking().Where(support.NotEnded())
            .Where(s => s.Status == "Pending" && s.TeacherAbsence != null && s.TeacherAbsence.Teacher.DepartmentId != null
                        && departments.Contains(s.TeacherAbsence.Teacher.DepartmentId.Value) && s.TeacherAbsence.TeacherId != user.PersonId));
    }

    /// <summary>Tiết Chờ xử lý của giáo viên thuộc tổ người gọi làm tổ trưởng, kèm tổ đó (tổ của giáo viên vắng).</summary>
    private async Task<(TeachingSession Session, int DepartmentId)> LoadDepartmentSessionAsync(long sessionId)
    {
        var departments = await RequireHeadAsync();
        var s = await support.LoadSessionAsync(sessionId);
        var absent = s.TeacherAbsenceId is { } id
            ? await db.TeacherAbsence.AsNoTracking().Where(a => a.AbsenceId == id).Select(a => new { a.TeacherId, a.Teacher.DepartmentId }).FirstOrDefaultAsync()
            : null;
        if (absent?.TeacherId == user.PersonId)
            throw ApiException.Forbidden("Tiết trong đơn nghỉ của chính bạn do hiệu phó phân hiệu xử lý.");
        if (absent?.DepartmentId is not { } d || !departments.Contains(d))
            throw ApiException.Forbidden("Chỉ xử lý tiết của giáo viên thuộc tổ mình làm tổ trưởng.");
        return (s, d);
    }

    /// <summary>Gợi ý cho tổ trưởng: chỉ giáo viên trong tổ mình, rảnh, không nghỉ; tối đa 10, đúng chuyên môn trước (BR-16).</summary>
    public async Task<List<TeacherAvailabilityDto>> DepartmentSuggestionsAsync(long sessionId)
    {
        var (s, department) = await LoadDepartmentSessionAsync(sessionId);
        return await SuggestForAsync(s, department);
    }

    /// <summary>
    /// Tổ trưởng xử lý ngay một tiết Chờ xử lý của giáo viên tổ mình: dạy thay hoặc hủy. Áp ngay, kèm thông báo và email.
    /// Người dạy thay phải thuộc tổ mình; cần người tổ khác thì hiệu phó điều động (BR-16).
    /// </summary>
    public async Task<AdjustResultDto> ResolveForDepartmentAsync(long sessionId, ResolvePendingRequest r)
    {
        var (s, department) = await LoadDepartmentSessionAsync(sessionId);
        return await ApplyResolveAsync(s, r, department);
    }

    // ---------------------------------------------------------------- Hiệu phó: tiết Chờ xử lý không có tổ trưởng lo
    /// <summary>Tiết Chờ xử lý của phân hiệu từ hôm nay trở đi (Hiệu trưởng, hiệu phó đọc); tiết đã qua bị khóa nên không còn trong danh sách.</summary>
    public async Task<List<PendingSessionDto>> ListPendingAsync(int campusId, DateOnly? from, DateOnly? to, int? classId)
    {
        await scope.EnsureCanReadCampusAsync(campusId);
        var query = db.TeachingSession.AsNoTracking().Where(support.NotEnded()).Where(s => s.Class.CampusId == campusId && s.Status == "Pending");
        if (from is { } f) query = query.Where(s => s.SessionDate >= f);
        if (to is { } t) query = query.Where(s => s.SessionDate <= t);
        if (classId is { } c) query = query.Where(s => s.ClassId == c);
        var sessions = await ProjectPending(query);
        // Tiết tổ trưởng đang lo (BR-16): vẫn liệt kê để theo dõi nhưng hiệu phó không xử lý.
        var ids = sessions.Select(s => s.SessionId).ToList();
        var awaitingHead = (await db.TeachingSession.AsNoTracking().Where(s => ids.Contains(s.SessionId))
            .Where(support.AwaitingHead()).Select(s => s.SessionId).ToListAsync()).ToHashSet();
        return sessions.Select(s => awaitingHead.Contains(s.SessionId) ? s with { AwaitingHead = true } : s).ToList();
    }

    public async Task<List<TeacherAvailabilityDto>> SuggestionsAsync(long sessionId) =>
        await SuggestForAsync(await LoadViceSessionAsync(sessionId));

    /// <summary>Hiệu phó xử lý tiết Chờ xử lý ở phân hiệu mình khi không có tổ trưởng lo (BR-16); tiết của đơn nghỉ mà tổ có tổ trưởng thì tổ trưởng xử lý.</summary>
    public async Task<AdjustResultDto> ResolveAsync(long sessionId, ResolvePendingRequest r) =>
        await ApplyResolveAsync(await LoadViceSessionAsync(sessionId), r);

    private async Task<TeachingSession> LoadViceSessionAsync(long sessionId)
    {
        var s = await support.LoadManagedSessionAsync(sessionId);
        if (await db.TeachingSession.Where(x => x.SessionId == s.SessionId).AnyAsync(support.AwaitingHead()))
            throw ApiException.BadRequest("Tiết này thuộc đơn nghỉ đã duyệt của giáo viên có tổ trưởng: tổ trưởng sắp xếp người dạy thay hoặc hủy tiết.");
        return s;
    }

    // ---------------------------------------------------------------- Dùng chung
    /// <summary>
    /// Người rảnh, không nghỉ: hiệu phó thấy người cùng tổ với môn của tiết hoặc đúng chuyên môn môn đó (kể cả khác tổ, khác phân hiệu);
    /// tổ trưởng (<paramref name="onlyDepartment"/>) chỉ thấy người trong tổ mình. Đúng chuyên môn lên trước, trái chuyên môn xuống cuối.
    /// </summary>
    private async Task<List<TeacherAvailabilityDto>> SuggestForAsync(TeachingSession s, int? onlyDepartment = null)
    {
        EnsurePending(s);
        await support.EnsureNotLockedAsync(s);
        var departmentId = onlyDepartment ?? s.Subject.DepartmentId;
        var sameDepartment = (await db.StaffProfile.AsNoTracking().Where(t => t.DepartmentId == departmentId).Select(t => t.StaffId).ToListAsync()).ToHashSet();
        var specializations = await Specializations.MapAsync(db);
        var all = await support.AvailabilityAsync(s.SessionDate, s.PeriodSlot, s.SessionId);
        return all.Where(t => !t.Busy && !t.Absent
                              && (sameDepartment.Contains(t.TeacherId)
                                  || (onlyDepartment is null && Specializations.Matches(specializations, t.TeacherId, s.SubjectId))))
            .OrderBy(t => Specializations.Rank(specializations, t.TeacherId, s.SubjectId))
            .Take(10).ToList();
    }

    /// <summary><paramref name="onlyDepartment"/>: tổ trưởng xử lý thì người dạy thay phải thuộc tổ này.</summary>
    private async Task<AdjustResultDto> ApplyResolveAsync(TeachingSession s, ResolvePendingRequest r, int? onlyDepartment = null)
    {
        EnsurePending(s);
        await support.EnsureNotLockedAsync(s);
        if (r.Action == "Substitute")
        {
            var teacherId = r.TeacherId ?? throw ApiException.BadRequest("Chọn giáo viên dạy thay.");
            var teacher = await support.EnsureEligibleTeacherAsync(teacherId);
            var name = teacher.Staff.FullName;
            if (onlyDepartment is { } dept && teacher.DepartmentId != dept)
                throw ApiException.BadRequest($"{name} không thuộc tổ của bạn. Tổ trưởng chỉ chọn người dạy thay trong tổ; cần người tổ khác thì báo hiệu phó.");
            await support.EnsureTeacherFreeAsync(teacherId, name, s.SessionDate, s.PeriodSlotId, s.SessionId);
            await support.EnsureTeacherNotAbsentAsync(teacherId, name, s.SessionDate, s.PeriodSlot);
            audit.AddLong(AuditCategories.ScheduleAdjust, AuditActions.ResolvePendingSubstitute, [s.SessionId],
                ("Ngày", s.SessionDate), ("Giáo viên", teacherId), ("Mã đơn nghỉ", s.TeacherAbsenceId));
            var what = ScheduleSupport.Describe(s.Subject.Name, s.Class.Name, s.Class.Campus.Name, s.SessionDate, s.PeriodSlot);
            s.Status = "Scheduled";
            s.TeacherId = teacherId;
            support.MarkManual(s, $"Dạy thay: {name}");
            var notified = await support.NotifyAsync([s.ClassId], s.SessionDate, [teacherId],
                "Tiết có giáo viên dạy thay", $"{what}: {name} dạy thay.", "TeachingSession", s.SessionId);
            await mailer.QueueAsync(teacherId, $"[MSMS] Phân công dạy thay: {what}",
                AssignmentEmailNotifier.Body("Bạn được phân công dạy thay tiết sau:", what, s.PeriodSlot));
            await db.SaveChangesAsync();
            _ = mailer.Dispatch();
            return new AdjustResultDto(s.SessionId, notified);
        }
        if (r.Action == "Cancel")
        {
            audit.AddLong(AuditCategories.ScheduleAdjust, AuditActions.ResolvePendingCancel, [s.SessionId],
                ("Ngày", s.SessionDate), ("Mã đơn nghỉ", s.TeacherAbsenceId));
            var what = ScheduleSupport.Describe(s.Subject.Name, s.Class.Name, s.Class.Campus.Name, s.SessionDate, s.PeriodSlot);
            s.Status = "Cancelled";
            support.MarkManual(s, "Hủy tiết Chờ xử lý");
            var notified = await support.NotifyAsync([s.ClassId], s.SessionDate, [], "Tiết đã hủy", $"{what} đã hủy.", "TeachingSession", s.SessionId);
            await db.SaveChangesAsync();
            return new AdjustResultDto(s.SessionId, notified);
        }
        throw ApiException.BadRequest("Chọn một trong hai cách xử lý: giáo viên dạy thay hoặc hủy tiết.");
    }

    private async Task<List<AbsenceSessionDto>> ProjectAbsenceSessions(IQueryable<TeachingSession> query)
    {
        var rows = await query.OrderBy(s => s.SessionDate).ThenBy(s => s.StartTime).ThenBy(s => s.Class.Name)
            .Select(s => new
            {
                s.SessionId, s.SessionDate, s.PeriodSlot, s.StartTime, s.EndTime, ClassName = s.Class.Name, SubjectName = s.Subject.Name, CampusName = s.Class.Campus.Name,
                s.Status, TeacherName = s.Teacher == null ? null : s.Teacher.Staff.FullName,
            }).ToListAsync();
        // "Đã kết thúc" cần so giờ kết thúc của tiết nên tính trong bộ nhớ.
        return rows.Select(s => new AbsenceSessionDto(
            s.SessionId, s.SessionDate, s.PeriodSlot.SessionOfDay, s.PeriodSlot.PeriodNo, s.StartTime, s.EndTime,
            s.ClassName, s.SubjectName, s.CampusName, s.Status, s.Status == "Pending" ? null : s.TeacherName,
            support.HasEnded(s.SessionDate, s.EndTime))).ToList();
    }

    /// <summary><paramref name="campusId"/> null: đếm tiết ở mọi phân hiệu.</summary>
    private async Task<List<AbsenceDto>> BuildAbsencesAsync(IQueryable<TeacherAbsence> source, int? campusId)
    {
        var rows = await source
            .OrderByDescending(a => a.FromDate).ThenByDescending(a => a.AbsenceId).Take(200)
            .Select(a => new
            {
                a.AbsenceId, a.TeacherId, TeacherName = a.Teacher.Staff.FullName, a.Teacher.TeacherAbbr,
                DepartmentName = a.Teacher.Department == null ? null : a.Teacher.Department.Name,
                a.FromDate, a.ToDate, a.SlotIds, a.Reason, a.CreatedAt, a.Status, a.DecidedAt, a.RejectReason,
                DecidedBy = db.Person.Where(p => p.PersonId == a.DecidedByPersonId).Select(p => p.FullName).FirstOrDefault(),
            }).ToListAsync();

        // Đếm trong bộ nhớ vì "đã kết thúc" cần so giờ kết thúc của tiết.
        var ids = rows.Select(a => a.AbsenceId).ToList();
        var sessions = (await db.TeachingSession.AsNoTracking()
                .Where(s => s.TeacherAbsenceId != null && ids.Contains(s.TeacherAbsenceId.Value))
                .Select(s => new { Id = s.TeacherAbsenceId!.Value, s.Class.CampusId, s.Status, s.SessionDate, s.EndTime })
                .ToListAsync())
            .ToLookup(s => s.Id);
        var canDecide = user.AccountType == AccountTypes.Principal;
        var slots = await LeaveScope.SlotsAsync(db);

        return rows.Select(a =>
        {
            var all = sessions[a.AbsenceId].ToList();
            var here = campusId is null ? all : all.Where(s => s.CampusId == campusId).ToList();
            bool Ended(DateOnly d, TimeOnly end) => support.HasEnded(d, end);
            var pending = here.Count(s => s.Status == "Pending" && !Ended(s.SessionDate, s.EndTime));
            var missed = here.Count(s => s.Status == "Pending" && Ended(s.SessionDate, s.EndTime));
            var handled = here.Count(s => s.Status != "Pending");
            var isPast = a.ToDate < clock.Today || (all.Count > 0 && all.All(s => Ended(s.SessionDate, s.EndTime)));
            return new AbsenceDto(
                a.AbsenceId, a.TeacherId, a.TeacherName, a.TeacherAbbr, a.DepartmentName, a.FromDate, a.ToDate, AbsenceQueries.ParseSlots(a.SlotIds),
                LeaveScope.Label(a.SlotIds, slots), a.Reason,
                a.CreatedAt, a.Status, a.DecidedBy, a.DecidedAt, a.RejectReason, pending, handled, missed, isPast,
                canDecide && a.Status == Requested && a.ToDate >= clock.Today,
                a.TeacherId == user.PersonId && a.Status == Requested);
        }).ToList();
    }

    private static Task<List<PendingSessionDto>> ProjectPending(IQueryable<TeachingSession> query) =>
        query.OrderBy(s => s.SessionDate).ThenBy(s => s.StartTime).ThenBy(s => s.Class.Name).Take(500)
            .Select(s => new PendingSessionDto(
                s.SessionId, s.SessionDate, s.PeriodSlotId, s.PeriodSlot.SessionOfDay, s.PeriodSlot.PeriodNo, s.StartTime, s.EndTime,
                s.ClassId, s.Class.Name, s.SubjectId, s.Subject.Name, s.Subject.Abbreviation,
                s.TeacherAbsenceId, s.TeacherAbsence == null ? null : s.TeacherAbsence.Teacher.Staff.FullName, s.ChangeNote,
                s.Class.Campus.Name,
                s.TeacherAbsence == null ? null : s.TeacherAbsence.Reason,
                s.TeacherAbsence == null ? null : (DateOnly?)s.TeacherAbsence.FromDate,
                s.TeacherAbsence == null ? null : (DateOnly?)s.TeacherAbsence.ToDate))
            .ToListAsync();

    private static void EnsurePending(TeachingSession s)
    {
        if (s.Status != "Pending")
            throw ApiException.BadRequest("Tiết này không còn ở trạng thái Chờ xử lý. Tải lại danh sách.");
    }

    private static string Range(DateOnly from, DateOnly to) => from == to ? $"ngày {from:dd/MM/yyyy}" : $"{from:dd/MM/yyyy} – {to:dd/MM/yyyy}";
}
