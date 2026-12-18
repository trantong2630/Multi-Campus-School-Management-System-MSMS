using System.Collections.Concurrent;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using MSMS.Api.Common.Audit;
using MSMS.Api.Common.Auth;
using MSMS.Api.Common.Email;
using MSMS.Api.Common.Errors;
using MSMS.Api.Common.Notifications;
using MSMS.Api.Common.Time;
using MSMS.Api.Data;
using MSMS.Api.Data.Entities;
using MSMS.Api.Modules.Com.Services;
using MSMS.Api.Modules.Sch.Services;
using MSMS.Api.Modules.Scd.Dtos;
using MSMS.Api.Modules.Scd.Services;
using static MSMS.Tests.Modules.Sch.SchTestSupport;

namespace MSMS.Tests.Modules.Scd;

/// <summary>
/// Đơn nghỉ giáo viên (BR-16): giáo viên gửi đơn, Hiệu trưởng duyệt hoặc từ chối; đơn duyệt thì tiết chuyển Chờ xử lý và tổ trưởng của giáo viên
/// chọn người dạy thay hoặc hủy từng tiết, áp dụng ngay. Tổ không có tổ trưởng thì hiệu phó phân hiệu có tiết xử lý.
/// Tổ Toán (tổ 1) có tổ trưởng; tổ Văn (tổ 2) thì không.
/// </summary>
public class TeacherLeaveTests
{
    private const int Campus1 = 1, Campus2 = 2, Year1 = 1, Class6A = 11, Class7A = 12;
    private const int Principal = 80, Head = 60, Vice1 = 70, Vice2 = 71, MathA = 50, MathB = 51, LitTeacher = 52, NotHead = 61, Dept1 = 1, Dept2 = 2, MathSubject = 1, LitSubject = 2;
    private const int Slot1 = 1, Slot2 = 2;
    private static readonly DateOnly Monday = D(2026, 10, 26);

    /// <summary>Ghi lại thư đã gửi; tín hiệu mỗi lần gửi để test chờ tác vụ gửi nền.</summary>
    private sealed class RecordingSender : IEmailSender
    {
        public readonly ConcurrentQueue<(string To, string Subject, string Body)> Sent = new();
        public readonly SemaphoreSlim Signal = new(0);

        public Task<bool> SendAsync(string recipient, string subject, string body, CancellationToken ct = default)
        {
            Sent.Enqueue((recipient, subject, body));
            Signal.Release();
            return Task.FromResult(true);
        }

        public async Task<(string To, string Subject, string Body)> NextAsync()
        {
            Assert.True(await Signal.WaitAsync(TimeSpan.FromSeconds(5)), "Không có email nào được gửi.");
            Sent.TryDequeue(out var mail);
            return mail;
        }

        /// <summary>Chờ ngắn để chắc tác vụ gửi nền (nếu có) đã chạy, rồi khẳng định không có thư.</summary>
        public async Task AssertNoneAsync()
        {
            Assert.False(await Signal.WaitAsync(TimeSpan.FromMilliseconds(300)), "Không được gửi email.");
            Assert.Empty(Sent);
        }
    }

    private sealed class Env
    {
        public required MsmsDbContext Db { get; init; }
        public required IClock Clock { get; init; }
        public RecordingSender Mail { get; } = new();
        public TeacherAbsenceService For(string accountType, int personId) => Build<TeacherAbsenceService>(accountType, personId);

        /// <summary>Lưới Điều chỉnh (SCD-02) của hiệu phó 1.</summary>
        public ScheduleAdjustmentService Adjust1 => Build<ScheduleAdjustmentService>(AccountTypes.VicePrincipal, Vice1);

        /// <summary>Phần đọc lịch dạy (SCD-01) của một giáo viên.</summary>
        public ScheduleQueryService QueryAs(int teacherId) => Build<ScheduleQueryService>(AccountTypes.Teacher, teacherId);

        private T Build<T>(string accountType, int personId) where T : class
        {
            var user = UserOf(accountType, personId);
            var provider = new ServiceCollection()
                .AddSingleton(Db).AddSingleton(user).AddSingleton(Clock).AddLogging().AddSingleton<IEmailSender>(Mail)
                .AddScoped<ScopeResolver>().AddScoped<AuditWriter>().AddScoped<NotificationSender>().AddScoped<ScheduleSupport>()
                .AddScoped<SchoolDayService>().AddScoped<AssignmentEmailNotifier>().AddScoped<TimetablePublishService>()
                .BuildServiceProvider();
            return ActivatorUtilities.CreateInstance<T>(provider);
        }

        public TeacherAbsenceService HeadSvc => For(AccountTypes.Teacher, Head);
        public TeacherAbsenceService PrincipalSvc => For(AccountTypes.Principal, Principal);
        public TeacherAbsenceService TeacherSvc(int id) => For(AccountTypes.Teacher, id);
        public TeacherAbsenceService Vice1Svc => For(AccountTypes.VicePrincipal, Vice1);
        public TeacherAbsenceService Vice2Svc => For(AccountTypes.VicePrincipal, Vice2);

        public TeachingSession S(long id) => Db.TeachingSession.AsNoTracking().Single(s => s.SessionId == id);
    }

    private static void AddTeacher(MsmsDbContext db, int id, string name, int? department)
    {
        AddStaff(db, id, name);
        db.StaffProfile.Find(id)!.DepartmentId = department;
        db.Account.Add(new Account
        {
            PersonId = id, Username = $"gv{id}", PasswordHash = "x", AccountType = AccountTypes.Teacher, Status = AccountStatuses.Active, CreatedAt = DateTime.UtcNow,
        });
        db.SaveChanges();
    }

    private static TeachingSession Session(MsmsDbContext db, int classId, int subjectId, int? teacherId, int slotId, string status = "Scheduled")
    {
        var s = new TeachingSession
        {
            ClassId = classId, SubjectId = subjectId, TeacherId = teacherId, SessionDate = Monday, PeriodSlotId = slotId,
            Status = status, Source = "Timetable", CreatedAt = DateTime.UtcNow,
        };
        db.TeachingSession.Add(s);
        db.SaveChanges();
        return s;
    }

    /// <summary>Giáo viên Toán A dạy lớp 6A (phân hiệu 1, tiết 1) và 7A (phân hiệu 2, tiết 2); Toán B rảnh; giáo viên Văn dạy 6A tiết 2.</summary>
    private static (Env Env, long Campus1Session, long Campus2Session, long LitSession) Create()
    {
        var db = NewDb();
        var clock = ClockAt();
        AddCampus(db, Campus1, "Phân hiệu 1");
        AddCampus(db, Campus2, "Phân hiệu 2");
        AddYear(db, Year1, "2026-2027", D(2026, 9, 5), D(2027, 5, 31), current: true);
        db.Semester.Add(new Semester { AcademicYearId = Year1, SemesterNo = 1, Name = "Học kỳ 1", StartDate = D(2026, 9, 5), EndDate = D(2027, 1, 18) });
        AddClass(db, Class6A, Campus1, Year1, "6A");
        AddClass(db, Class7A, Campus2, Year1, "7A", 7);
        db.SubjectDepartment.AddRange(new SubjectDepartment { DepartmentId = Dept1, Name = "Tổ Toán", IsActive = true },
            new SubjectDepartment { DepartmentId = Dept2, Name = "Tổ Văn", IsActive = true });
        db.Subject.AddRange(new Subject { SubjectId = MathSubject, DepartmentId = Dept1, Name = "Toán", Abbreviation = "TOAN", IsActive = true },
            new Subject { SubjectId = LitSubject, DepartmentId = Dept2, Name = "Ngữ văn", Abbreviation = "VAN", IsActive = true });
        db.PeriodSlot.AddRange(
            new PeriodSlot { PeriodSlotId = Slot1, SessionOfDay = "Morning", PeriodNo = 1, StartTime = new TimeOnly(7, 0), EndTime = new TimeOnly(7, 45), IsActive = true },
            new PeriodSlot { PeriodSlotId = Slot2, SessionOfDay = "Morning", PeriodNo = 2, StartTime = new TimeOnly(7, 50), EndTime = new TimeOnly(8, 35), IsActive = true });
        db.SaveChanges();

        AddStaff(db, Vice1, "Hiệu phó 1", Campus1);
        AddStaff(db, Vice2, "Hiệu phó 2", Campus2);
        foreach (var (campus, vice) in new[] { (Campus1, Vice1), (Campus2, Vice2) })
        {
            db.Account.Add(new Account { PersonId = vice, Username = $"hp{vice}", PasswordHash = "x", AccountType = AccountTypes.VicePrincipal, Status = AccountStatuses.Active, CreatedAt = DateTime.UtcNow });
            db.CampusLeadership.Add(new CampusLeadership { CampusId = campus, StaffId = vice, StartDate = D(2026, 9, 5), CreatedAt = DateTime.UtcNow });
        }
        AddStaff(db, Principal, "Hiệu trưởng", Campus1);
        db.Account.Add(new Account { PersonId = Principal, Username = "ht", PasswordHash = "x", AccountType = AccountTypes.Principal, Status = AccountStatuses.Active, CreatedAt = DateTime.UtcNow });
        AddTeacher(db, Head, "Tổ trưởng Toán", Dept1);
        AddTeacher(db, NotHead, "Giáo viên Toán không phải tổ trưởng", Dept1);
        AddTeacher(db, MathA, "Toán A", Dept1);
        AddTeacher(db, MathB, "Toán B", Dept1);
        AddTeacher(db, LitTeacher, "Giáo viên Văn", Dept2);
        db.DepartmentHead.Add(new DepartmentHead { DepartmentId = Dept1, StaffId = Head, StartDate = D(2026, 9, 5), CreatedAt = DateTime.UtcNow });
        db.SaveChanges();

        var s1 = Session(db, Class6A, MathSubject, MathA, Slot1);
        var s2 = Session(db, Class7A, MathSubject, MathA, Slot2);
        var lit = Session(db, Class6A, LitSubject, LitTeacher, Slot2);
        return (new Env { Db = db, Clock = clock }, s1.SessionId, s2.SessionId, lit.SessionId);
    }

    private static SubmitLeaveRequest Leave() => new(Monday, Monday, null, "Ốm");
    private static readonly ResolvePendingRequest Cancel = new("Cancel", null);
    private static ResolvePendingRequest Sub(int teacherId) => new("Substitute", teacherId);

    private static async Task<int> StatusOf(Func<Task> act)
    {
        var ex = await Assert.ThrowsAsync<ApiException>(act);
        return ex.StatusCode;
    }

    private static async Task<string> MessageOf(Func<Task> act) => (await Assert.ThrowsAsync<ApiException>(act)).Message;

    /// <summary>Giáo viên gửi đơn rồi Hiệu trưởng duyệt; trả mã đơn.</summary>
    private static async Task<int> ApprovedLeaveAsync(Env env, int teacherId)
    {
        var state = await env.TeacherSvc(teacherId).SubmitAsync(Leave());
        await env.PrincipalSvc.ApproveAsync(state.AbsenceId);
        return state.AbsenceId;
    }

    // ---------------------------------------------------------------- Xem lịch dạy của giáo viên trong tổ

    [Fact(DisplayName = "SCD | Tổ trưởng | Xem lịch dạy giáo viên của tổ | thấy tiết ở mọi phân hiệu")]
    public async Task Head_ViewsDepartmentTeacherSchedule_AllCampuses()
    {
        var (env, s1, s2, _) = Create();

        var sessions = await env.QueryAs(Head).GetDepartmentTeacherSessionsAsync(MathA, Monday, Monday);

        Assert.Equal(new[] { s1, s2 }, sessions.Select(s => s.SessionId).OrderBy(id => id));
    }

    [Fact(DisplayName = "SCD | Tổ trưởng | Xem lịch dạy giáo viên tổ khác | bị từ chối")]
    public async Task Head_CannotViewOtherDepartmentTeacherSchedule()
    {
        var (env, _, _, _) = Create();

        Assert.Equal(403, await StatusOf(() => env.QueryAs(Head).GetDepartmentTeacherSessionsAsync(LitTeacher, Monday, Monday)));
    }

    // ---------------------------------------------------------------- Giáo viên gửi đơn

    [Fact(DisplayName = "SCD | Giáo viên | Gửi đơn nghỉ | đơn Chờ duyệt, lịch dạy chưa đổi, Hiệu trưởng được báo")]
    public async Task Teacher_Submits_RequestWaitsForPrincipal()
    {
        var (env, s1, s2, _) = Create();

        var state = await env.TeacherSvc(MathA).SubmitAsync(Leave());

        Assert.Equal("Requested", state.Status);
        Assert.All(new[] { s1, s2 }, id => Assert.Equal("Scheduled", env.S(id).Status));
        Assert.True(await env.Db.Notification.AnyAsync(n => n.RecipientPersonId == Principal && n.NotificationType == NotificationTypes.SessionPending));
    }

    [Fact(DisplayName = "SCD | Giáo viên | Gửi đơn thiếu lý do, cho ngày đã qua hoặc cho hôm nay | bị từ chối")]
    public async Task Teacher_Submit_Validates()
    {
        var (env, _, _, _) = Create();

        await MessageOf(() => env.TeacherSvc(MathA).SubmitAsync(new SubmitLeaveRequest(Monday, Monday, null, " ")));
        Assert.Contains("ngày mai", await MessageOf(() => env.TeacherSvc(MathA).SubmitAsync(new SubmitLeaveRequest(D(2026, 10, 19), D(2026, 10, 19), null, "Ốm"))));
        Assert.Contains("ngày mai", await MessageOf(() => env.TeacherSvc(MathA).SubmitAsync(new SubmitLeaveRequest(D(2026, 10, 20), D(2026, 10, 20), null, "Ốm"))));   // hôm nay
        Assert.Empty(env.Db.TeacherAbsence);
    }

    [Fact(DisplayName = "SCD | Giáo viên | Gửi đơn trùng ngày với đơn đang chờ | bị từ chối")]
    public async Task Teacher_CannotSubmitOverlapping()
    {
        var (env, _, _, _) = Create();
        await env.TeacherSvc(MathA).SubmitAsync(Leave());

        Assert.Contains("trùng", await MessageOf(() => env.TeacherSvc(MathA).SubmitAsync(Leave())));
    }

    [Fact(DisplayName = "SCD | Giáo viên | Rút đơn đang chờ | đơn Đã rút, không rút được đơn đã duyệt")]
    public async Task Teacher_Withdraws_OnlyWhileRequested()
    {
        var (env, _, _, _) = Create();
        var first = await env.TeacherSvc(MathA).SubmitAsync(Leave());

        Assert.Equal("Withdrawn", (await env.TeacherSvc(MathA).WithdrawAsync(first.AbsenceId)).Status);

        var id = await ApprovedLeaveAsync(env, MathA);
        await MessageOf(() => env.TeacherSvc(MathA).WithdrawAsync(id));
    }

    // ---------------------------------------------------------------- Hiệu trưởng duyệt / từ chối

    [Fact(DisplayName = "SCD | Hiệu trưởng | Duyệt đơn | tiết ở mọi phân hiệu chuyển Chờ xử lý, tổ trưởng được báo, có nhật ký")]
    public async Task Principal_Approves_SessionsBecomePending()
    {
        var (env, s1, s2, lit) = Create();
        var state = await env.TeacherSvc(MathA).SubmitAsync(Leave());

        var result = await env.PrincipalSvc.ApproveAsync(state.AbsenceId);

        Assert.Equal(2, result.PendingCount);
        Assert.All(new[] { s1, s2 }, id => Assert.Equal("Pending", env.S(id).Status));
        Assert.All(new[] { s1, s2 }, id => Assert.Null(env.S(id).TeacherId));
        Assert.Equal("Scheduled", env.S(lit).Status);
        Assert.True(await env.Db.Notification.AnyAsync(n => n.RecipientPersonId == Head && n.Title == "Tiết cần sắp xếp người dạy"));
        Assert.True(await env.Db.Notification.AnyAsync(n => n.RecipientPersonId == MathA && n.Title == "Đơn nghỉ đã được duyệt"));
        Assert.True(await env.Db.AuditLog.AnyAsync(a => a.Action == AuditActions.ApproveTeacherLeave));
    }

    [Fact(DisplayName = "SCD | Hiệu trưởng | Từ chối đơn | bắt buộc lý do, lịch dạy giữ nguyên, giáo viên được báo")]
    public async Task Principal_Rejects_WithReason()
    {
        var (env, s1, _, _) = Create();
        var state = await env.TeacherSvc(MathA).SubmitAsync(Leave());

        await MessageOf(() => env.PrincipalSvc.RejectAsync(state.AbsenceId, new RejectLeaveRequest(" ")));
        var result = await env.PrincipalSvc.RejectAsync(state.AbsenceId, new RejectLeaveRequest("Trùng lịch thi"));

        Assert.Equal("Rejected", result.Status);
        Assert.Equal("Scheduled", env.S(s1).Status);
        Assert.Equal("Trùng lịch thi", (await env.Db.TeacherAbsence.SingleAsync()).RejectReason);
        Assert.True(await env.Db.Notification.AnyAsync(n => n.RecipientPersonId == MathA && n.Title == "Đơn nghỉ bị từ chối"));
    }

    // ---------------------------------------------------------------- Tổ trưởng xử lý tiết

    [Fact(DisplayName = "SCD | Tổ trưởng | Xếp người dạy thay tiết của đơn đã duyệt | tiết Đã xếp lịch với giáo viên mới, áp dụng ngay")]
    public async Task Head_ResolvesSubstitute_AppliesImmediately()
    {
        var (env, s1, _, _) = Create();
        await ApprovedLeaveAsync(env, MathA);

        var pending = await env.HeadSvc.ListPendingForDepartmentAsync();
        await env.HeadSvc.ResolveForDepartmentAsync(s1, Sub(MathB));

        Assert.Contains(pending, p => p.SessionId == s1);
        Assert.Equal("Scheduled", env.S(s1).Status);
        Assert.Equal(MathB, env.S(s1).TeacherId);
        Assert.True(await env.Db.Notification.AnyAsync(n => n.RecipientPersonId == MathB && n.NotificationType == NotificationTypes.ScheduleChanged));
    }

    [Fact(DisplayName = "SCD | Tổ trưởng | Hủy tiết của đơn đã duyệt | tiết Đã hủy")]
    public async Task Head_CancelsSession()
    {
        var (env, _, s2, _) = Create();
        await ApprovedLeaveAsync(env, MathA);

        await env.HeadSvc.ResolveForDepartmentAsync(s2, Cancel);

        Assert.Equal("Cancelled", env.S(s2).Status);
    }

    [Fact(DisplayName = "SCD | Tổ trưởng | Xử lý tiết của giáo viên tổ khác | bị từ chối")]
    public async Task Head_CannotResolveOtherDepartment()
    {
        var (env, _, _, lit) = Create();
        await ApprovedLeaveAsync(env, LitTeacher);

        Assert.Equal(403, await StatusOf(() => env.HeadSvc.ResolveForDepartmentAsync(lit, Cancel)));
        Assert.Equal("Pending", env.S(lit).Status);
    }

    [Fact(DisplayName = "SCD | Giáo viên không phải tổ trưởng | Xem tiết chờ của tổ | bị từ chối")]
    public async Task NonHead_CannotSeeDepartmentPending()
    {
        var (env, _, _, _) = Create();

        Assert.Equal(403, await StatusOf(() => env.For(AccountTypes.Teacher, NotHead).ListPendingForDepartmentAsync()));
    }

    // ---------------------------------------------------------------- Hiệu phó: chỉ tiết không có tổ trưởng lo

    [Fact(DisplayName = "SCD | Hiệu phó | Tiết của giáo viên có tổ trưởng | không xử lý được, để tổ trưởng làm")]
    public async Task Vice_CannotResolve_WhenHeadExists()
    {
        var (env, s1, _, _) = Create();
        await ApprovedLeaveAsync(env, MathA);

        Assert.Contains("tổ trưởng", await MessageOf(() => env.Vice1Svc.ResolveAsync(s1, Cancel)));
        Assert.Equal("Pending", env.S(s1).Status);
    }

    [Fact(DisplayName = "SCD | Hiệu phó | Tiết của giáo viên tổ không có tổ trưởng | hiệu phó phân hiệu xử lý được")]
    public async Task Vice_Resolves_WhenNoHead()
    {
        var (env, _, _, lit) = Create();
        await ApprovedLeaveAsync(env, LitTeacher);

        await env.Vice1Svc.ResolveAsync(lit, Cancel);

        Assert.Equal("Cancelled", env.S(lit).Status);
    }

    // ---------------------------------------------------------------- Chuyên môn khi chọn người dạy (chỉ xếp hạng, không chặn)

    private static void Specialize(Env env, int teacherId, params int[] subjectIds)
    {
        env.Db.StaffSpecialization.AddRange(subjectIds.Select(s => new StaffSpecialization { StaffId = teacherId, SubjectId = s }));
        env.Db.SaveChanges();
    }

    [Fact(DisplayName = "SCD | Dạy thay | Chuyên môn | đúng chuyên môn lên trước, chưa khai ở giữa, trái chuyên môn xuống cuối")]
    public async Task Suggestions_RankBySpecialization()
    {
        var (env, s1, _, _) = Create();
        Specialize(env, NotHead, LitSubject);   // cùng tổ Toán nhưng chuyên môn Văn
        Specialize(env, MathB, MathSubject);
        await ApprovedLeaveAsync(env, MathA);

        var ids = (await env.HeadSvc.DepartmentSuggestionsAsync(s1)).Select(t => t.TeacherId).ToList();

        Assert.Equal(MathB, ids[0]);
        Assert.Equal(NotHead, ids[^1]);
        Assert.True(ids.IndexOf(Head) < ids.IndexOf(NotHead));
        Assert.DoesNotContain(LitTeacher, ids);   // khác tổ, không có chuyên môn Toán
    }

    [Fact(DisplayName = "SCD | Dạy thay | Hiệu phó | giáo viên tổ khác nhưng đúng chuyên môn cũng được gợi ý và chọn được")]
    public async Task Vice_SuggestionsIncludeSpecialistFromOtherDepartment()
    {
        var (env, _, _, lit) = Create();
        Specialize(env, MathB, MathSubject, LitSubject);   // tổ Toán nhưng dạy được cả Văn
        await ApprovedLeaveAsync(env, LitTeacher);          // tổ Văn không có tổ trưởng nên hiệu phó xử lý

        var list = await env.Vice1Svc.SuggestionsAsync(lit);
        Assert.Equal(MathB, list[0].TeacherId);
        Assert.Equal([MathSubject, LitSubject], list[0].SubjectIds!.Order());

        await env.Vice1Svc.ResolveAsync(lit, Sub(MathB));
        Assert.Equal(("Scheduled", (int?)MathB), (env.S(lit).Status, env.S(lit).TeacherId));
    }

    [Fact(DisplayName = "SCD | Dạy thay | Tổ trưởng | gợi ý chỉ gồm giáo viên trong tổ, kể cả khi người tổ khác đúng chuyên môn")]
    public async Task Head_SuggestionsOnlyOwnDepartment()
    {
        var (env, s1, _, _) = Create();
        Specialize(env, LitTeacher, LitSubject, MathSubject);
        await ApprovedLeaveAsync(env, MathA);

        var ids = (await env.HeadSvc.DepartmentSuggestionsAsync(s1)).Select(t => t.TeacherId).ToList();

        Assert.DoesNotContain(LitTeacher, ids);
        Assert.Contains(MathB, ids);
    }

    [Fact(DisplayName = "SCD | Dạy thay | Tổ trưởng | chọn người tổ khác thì bị từ chối, tiết vẫn Chờ xử lý")]
    public async Task Head_ResolveWithOtherDepartmentTeacher_Rejected()
    {
        var (env, s1, _, _) = Create();
        Specialize(env, LitTeacher, MathSubject);
        await ApprovedLeaveAsync(env, MathA);

        Assert.Contains("không thuộc tổ", await MessageOf(() => env.HeadSvc.ResolveForDepartmentAsync(s1, Sub(LitTeacher))));
        Assert.Equal(("Pending", (int?)null), (env.S(s1).Status, env.S(s1).TeacherId));
    }

    [Fact(DisplayName = "SCD | Dạy thay | Chuyên môn | chọn người trái chuyên môn vẫn xử lý được tiết")]
    public async Task Resolve_WithOffSpecializationTeacher_Succeeds()
    {
        var (env, s1, _, _) = Create();
        Specialize(env, NotHead, LitSubject);
        await ApprovedLeaveAsync(env, MathA);

        await env.HeadSvc.ResolveForDepartmentAsync(s1, Sub(NotHead));

        Assert.Equal(("Scheduled", (int?)NotHead), (env.S(s1).Status, env.S(s1).TeacherId));
    }

    [Fact(DisplayName = "SCD | Đổi giáo viên, tiết bù | Chuyên môn | danh sách giáo viên toàn trường kèm môn chuyên môn")]
    public async Task Availability_IncludesSpecializations()
    {
        var (env, _, _, _) = Create();
        Specialize(env, MathB, MathSubject);

        var list = await env.Adjust1.AvailableTeachersAsync(Monday, Slot1, null);

        Assert.Equal([MathSubject], list.Single(t => t.TeacherId == MathB).SubjectIds!);
        Assert.Empty(list.Single(t => t.TeacherId == NotHead).SubjectIds!);
    }
}
