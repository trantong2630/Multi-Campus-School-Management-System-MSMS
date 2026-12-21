using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using MSMS.Api.Common.Auth;
using MSMS.Api.Common.Notifications;
using MSMS.Api.Data;
using MSMS.Api.Data.Entities;
using MSMS.Api.Modules.Com;
using MSMS.Api.Modules.Com.Dtos;
using MSMS.Api.Modules.Com.Services;
using MSMS.Tests.UnitTest.Infrastructure;
using MSMS.Tests.UnitTest.LRN;
using Xunit.Abstractions;
using static MSMS.Tests.UnitTest.Infrastructure.UtType;

// Report-5.1 Unit Test, sheet COM (bổ sung): realtime (SignalR giả bằng Moq), danh sách thông báo, mở thông báo theo nguồn, xem bảng tin, ảnh bài đăng.
namespace MSMS.Tests.UnitTest.COM;

/// <summary>Hub chạy trên kết nối giả: ghi lại nhóm đã vào và sự kiện đã gửi theo dạng "nhóm: sự kiện(tham số)".</summary>
internal sealed class HubKit
{
    public const string NotInConversation = "Bạn không thuộc hội thoại này.";
    public const string Conv = "Conversation between haudaph100033 (Đặng Anh Hậu, parent) and kientdcb100005 (Trần Đức Kiên, teacher)";

    public List<string> Sent { get; } = [];
    public List<string> Joined { get; } = [];
    public PresenceTracker Presence { get; } = new();

    private IClientProxy Proxy(string target)
    {
        var p = new Mock<IClientProxy>();
        p.Setup(x => x.SendCoreAsync(It.IsAny<string>(), It.IsAny<object?[]>(), It.IsAny<CancellationToken>()))
            .Callback((string m, object?[] a, CancellationToken _) => Sent.Add($"{target}: {m}({string.Join(", ", a)})")).Returns(Task.CompletedTask);
        return p.Object;
    }

    public static ClaimsPrincipal User(int person, string type, Guid? session = null) => new(new ClaimsIdentity([
        new Claim(CurrentUser.AccountIdClaim, person.ToString()), new Claim(CurrentUser.PersonIdClaim, person.ToString()),
        new Claim(CurrentUser.TypeClaim, type), new Claim(CurrentUser.SessionIdClaim, (session ?? Guid.NewGuid()).ToString())], "UnitTest"));

    public static Mock<HubCallerContext> Context(int person, string type, string connection = "c1", Guid? session = null)
    {
        var ctx = new Mock<HubCallerContext>();
        ctx.SetupGet(c => c.ConnectionId).Returns(connection);
        ctx.SetupGet(c => c.User).Returns(User(person, type, session));
        return ctx;
    }

    public CommunicationHub Hub(UtEnv env, int person, string type, string connection = "c1")
    {
        var clients = new Mock<IHubCallerClients>();
        clients.Setup(c => c.Groups(It.IsAny<IReadOnlyList<string>>())).Returns((IReadOnlyList<string> g) => Proxy(string.Join("+", g.Order())));
        clients.Setup(c => c.OthersInGroup(It.IsAny<string>())).Returns((string g) => Proxy($"others in {g}"));
        var groups = new Mock<IGroupManager>();
        groups.Setup(g => g.AddToGroupAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Callback((string c, string g, CancellationToken _) => Joined.Add($"{c} → {g}")).Returns(Task.CompletedTask);
        return new CommunicationHub(env.NewDb(), env.Get<CurrentUser>(), Presence)
        {
            Context = Context(person, type, connection).Object, Clients = clients.Object, Groups = groups.Object,
        };
    }

    public IHubContext<CommunicationHub> HubContext()
    {
        var clients = new Mock<IHubClients>();
        clients.Setup(c => c.Group(It.IsAny<string>())).Returns((string g) => Proxy(g));
        var hub = new Mock<IHubContext<CommunicationHub>>();
        hub.SetupGet(h => h.Clients).Returns(clients.Object);
        return hub.Object;
    }

    public static async Task<int> ConversationAsync(UtEnv env, int parent = Ut.Hau, int staff = Ut.Kien, int pupil = Ut.Quynh)
    {
        var c = new Conversation { ParentId = parent, StaffId = staff, StudentId = pupil, CreatedAt = UtArrange.Created };
        await env.ArrangeAsync(db => { db.Conversation.Add(c); });
        return c.ConversationId;
    }

    public static async Task RejectsAsync(UtEvidence e, string message, Func<Task> act)
    {
        var ex = await Record.ExceptionAsync(act);
        e.Actual(ex is null ? "Return: no exception" : $"Exception: {ex.GetType().Name} \"{ex.Message}\"");
        Assert.Equal(message, Assert.IsType<HubException>(ex).Message);
    }
}

[Trait("Module", "COM")]
[Trait("Function", "PresenceTracker.Connected")]
public class F10_PresenceTracker_Connected(ITestOutputHelper output) : UtTest(output)
{
    [UtFact("UTC066", N, "Kết nối đầu tiên → True, trạng thái online")]
    public void UTC066()
    {
        E.Case("Person 5 has no connection", "personId = 5, connectionId = \"c1\"", "Return: True; IsOnline(5) = True");
        var t = new PresenceTracker();
        Assert.False(t.IsOnline(5));
        Assert.True(E.Returns(() => t.Connected(5, "c1")));
        Assert.True(t.IsOnline(5));
    }

    [UtFact("UTC067", B, "Mở thêm thiết bị thứ hai → False (đã online từ trước)")]
    public void UTC067()
    {
        E.Case("Person 5 is connected with \"c1\"", "personId = 5, connectionId = \"c2\"", "Return: False; IsOnline(5) = True");
        var t = new PresenceTracker();
        t.Connected(5, "c1");
        Assert.False(E.Returns(() => t.Connected(5, "c2")));
        Assert.True(t.IsOnline(5));
    }
}

[Trait("Module", "COM")]
[Trait("Function", "PresenceTracker.Disconnected")]
public class F11_PresenceTracker_Disconnected(ITestOutputHelper output) : UtTest(output)
{
    [UtFact("UTC068", N, "Mất kết nối cuối cùng → True, offline")]
    public void UTC068()
    {
        E.Case("Person 5 is connected with \"c1\" only", "personId = 5, connectionId = \"c1\"", "Return: True; IsOnline(5) = False");
        var t = new PresenceTracker();
        t.Connected(5, "c1");
        Assert.True(E.Returns(() => t.Disconnected(5, "c1")));
        Assert.False(t.IsOnline(5));
    }

    [UtFact("UTC069", B, "Còn một thiết bị khác → False, vẫn online")]
    public void UTC069()
    {
        E.Case("Person 5 is connected with \"c1\" and \"c2\"", "personId = 5, connectionId = \"c1\"", "Return: False; IsOnline(5) = True");
        var t = new PresenceTracker();
        t.Connected(5, "c1");
        t.Connected(5, "c2");
        Assert.False(E.Returns(() => t.Disconnected(5, "c1")));
        Assert.True(t.IsOnline(5));
    }

    [UtFact("UTC070", A, "Người chưa từng kết nối → False")]
    public void UTC070()
    {
        E.Case("Person 5 has no connection", "personId = 5, connectionId = \"c1\"", "Return: False");
        Assert.False(E.Returns(() => new PresenceTracker().Disconnected(5, "c1")));
    }
}

[Trait("Module", "COM")]
[Trait("Function", "CommunicationHub.OnConnectedAsync")]
public class F12_CommunicationHub_OnConnectedAsync(ITestOutputHelper output) : UtTest(output)
{
    [UtFact("UTC071", N, "Giáo viên kết nối lần đầu → vào nhóm cá nhân, báo online cho phụ huynh đang có hội thoại")]
    public async Task UTC071()
    {
        E.Case(HubKit.Conv, "caller = kientdcb100005, connection \"c1\" (first)", "Joined group user_5; PresenceChanged(5, True) sent to user_33 only");
        await using var env = await Com.EnvAsync(UtEnv.Nov23, Ut.Kien);
        await HubKit.ConversationAsync(env);
        var kit = new HubKit();
        await E.SucceedsAsync(() => kit.Hub(env, Ut.Kien, AccountTypes.Teacher).OnConnectedAsync());
        E.Actual($"Joined = {string.Join("; ", kit.Joined)}; Sent = {string.Join("; ", kit.Sent)}");
        Assert.Equal(["c1 → user_5"], kit.Joined);
        Assert.Equal(["user_33: PresenceChanged(5, True)"], kit.Sent);
    }

    [UtFact("UTC072", B, "Kết nối thứ hai của cùng người → không báo online lần nữa")]
    public async Task UTC072()
    {
        E.Case(HubKit.Conv + " / kientdcb100005 already connected with \"c1\"", "caller = kientdcb100005, connection \"c2\"", "Joined group user_5; no event sent");
        await using var env = await Com.EnvAsync(UtEnv.Nov23, Ut.Kien);
        await HubKit.ConversationAsync(env);
        var kit = new HubKit();
        kit.Presence.Connected(Ut.Kien, "c1");
        await E.SucceedsAsync(() => kit.Hub(env, Ut.Kien, AccountTypes.Teacher, "c2").OnConnectedAsync());
        Assert.Equal(["c2 → user_5"], kit.Joined);
        Assert.Empty(kit.Sent);
    }

    [UtFact("UTC073", N, "Người chưa có hội thoại nào → online nhưng không gửi sự kiện")]
    public async Task UTC073()
    {
        E.Case("oanhtnph100035 (Trần Ngọc Oanh) has no conversation", "caller = oanhtnph100035, connection \"c1\"", "Joined group user_35; online; no event sent");
        await using var env = await Com.EnvAsync(UtEnv.Nov23, Ut.Oanh);
        var kit = new HubKit();
        await E.SucceedsAsync(() => kit.Hub(env, Ut.Oanh, AccountTypes.Parent).OnConnectedAsync());
        Assert.Equal(["c1 → user_35"], kit.Joined);
        Assert.True(kit.Presence.IsOnline(Ut.Oanh));
        Assert.Empty(kit.Sent);
    }

    [UtFact("UTC074", A, "School Admin kết nối → chỉ nhận thông báo, không hiện online")]
    public async Task UTC074()
    {
        E.Case("School Admin does not take part in conversations", "caller = admin123 (School Admin), connection \"c1\"", "Joined group user_1; IsOnline(1) = False; no event sent");
        await using var env = await Com.EnvAsync(UtEnv.Nov23, Ut.Admin);
        var kit = new HubKit();
        await E.SucceedsAsync(() => kit.Hub(env, Ut.Admin, AccountTypes.SchoolAdmin).OnConnectedAsync());
        Assert.Equal(["c1 → user_1"], kit.Joined);
        Assert.False(kit.Presence.IsOnline(Ut.Admin));
        Assert.Empty(kit.Sent);
    }
}

[Trait("Module", "COM")]
[Trait("Function", "CommunicationHub.OnDisconnectedAsync")]
public class F13_CommunicationHub_OnDisconnectedAsync(ITestOutputHelper output) : UtTest(output)
{
    private async Task Check(string[] connections, string pre, string expected, string[] sent)
    {
        E.Case(HubKit.Conv + " / " + pre, "caller = haudaph100033 (parent), connection \"c1\" closed", expected);
        await using var env = await Com.EnvAsync(UtEnv.Nov23, Ut.Hau);
        await HubKit.ConversationAsync(env);
        var kit = new HubKit();
        foreach (var c in connections) kit.Presence.Connected(Ut.Hau, c);
        await E.SucceedsAsync(() => kit.Hub(env, Ut.Hau, AccountTypes.Parent).OnDisconnectedAsync(null));
        E.Actual($"Sent = {string.Join("; ", kit.Sent)}");
        Assert.Equal(sent, kit.Sent);
    }

    [UtFact("UTC075", N, "Đóng kết nối cuối cùng → báo offline cho giáo viên")]
    public Task UTC075() => Check(["c1"], "haudaph100033 connected with \"c1\"", "PresenceChanged(33, False) sent to user_5", ["user_5: PresenceChanged(33, False)"]);

    [UtFact("UTC076", B, "Còn thiết bị khác → không báo offline")]
    public Task UTC076() => Check(["c1", "c2"], "haudaph100033 connected with \"c1\" and \"c2\"", "No event sent", []);
}

[Trait("Module", "COM")]
[Trait("Function", "CommunicationHub.SendTyping")]
public class F14_CommunicationHub_SendTyping(ITestOutputHelper output) : UtTest(output)
{
    private async Task Sends(bool typing)
    {
        E.Case(HubKit.Conv, $"caller = kientdcb100005, isTyping = {typing}", $"UserTyping(conversation, 5, {typing}) sent to the other side only");
        await using var env = await Com.EnvAsync(UtEnv.Nov23, Ut.Kien);
        var id = await HubKit.ConversationAsync(env);
        var kit = new HubKit();
        await E.SucceedsAsync(() => kit.Hub(env, Ut.Kien, AccountTypes.Teacher).SendTyping(id, typing));
        E.Actual($"Sent = {string.Join("; ", kit.Sent)}");
        Assert.Equal([$"others in conversation_{id}: UserTyping({id}, 5, {typing})"], kit.Sent);
    }

    private async Task Rejects(int caller, string type, string input, bool missing = false)
    {
        E.Case(HubKit.Conv, input, $"HubException \"{HubKit.NotInConversation}\"; no event sent");
        await using var env = await Com.EnvAsync(UtEnv.Nov23, caller);
        var id = await HubKit.ConversationAsync(env);
        var kit = new HubKit();
        await HubKit.RejectsAsync(E, HubKit.NotInConversation, () => kit.Hub(env, caller, type).SendTyping(missing ? 999999 : id, true));
        Assert.Empty(kit.Sent);
    }

    [UtFact("UTC077", N, "Giáo viên đang soạn → báo cho phụ huynh")]
    public Task UTC077() => Sends(true);

    [UtFact("UTC078", N, "Ngừng soạn → báo tắt chỉ báo")]
    public Task UTC078() => Sends(false);

    [UtFact("UTC079", A, "Giáo viên ngoài hội thoại → HubException")]
    public Task UTC079() => Rejects(Ut.Hanh, AccountTypes.Teacher, "caller = hanhhbcb100023 (not in the conversation)");

    [UtFact("UTC080", A, "Hội thoại không tồn tại → HubException")]
    public Task UTC080() => Rejects(Ut.Kien, AccountTypes.Teacher, "caller = kientdcb100005, conversationId = 999999 (not existing)", missing: true);

    [UtFact("UTC081", A, "School Admin → HubException")]
    public Task UTC081() => Rejects(Ut.Admin, AccountTypes.SchoolAdmin, "caller = admin123 (School Admin)");
}

[Trait("Module", "COM")]
[Trait("Function", "CommunicationHub.JoinConversation")]
public class F15_CommunicationHub_JoinConversation(ITestOutputHelper output) : UtTest(output)
{
    private async Task Joins(bool otherOnline)
    {
        E.Case(HubKit.Conv + $" / kientdcb100005 is {(otherOnline ? "online" : "offline")}", "caller = haudaph100033 (parent)", $"Joined the conversation group; Return: {otherOnline}");
        await using var env = await Com.EnvAsync(UtEnv.Nov23, Ut.Hau);
        var id = await HubKit.ConversationAsync(env);
        var kit = new HubKit();
        if (otherOnline) kit.Presence.Connected(Ut.Kien, "t1");
        var r = await E.ReturnsAsync(() => kit.Hub(env, Ut.Hau, AccountTypes.Parent).JoinConversation(id));
        Assert.Equal(otherOnline, r);
        Assert.Equal([$"c1 → conversation_{id}"], kit.Joined);
    }

    private async Task Rejects(int caller, string type, string input, bool missing = false)
    {
        E.Case(HubKit.Conv, input, $"HubException \"{HubKit.NotInConversation}\"; no group joined");
        await using var env = await Com.EnvAsync(UtEnv.Nov23, caller);
        var id = await HubKit.ConversationAsync(env);
        var kit = new HubKit();
        await HubKit.RejectsAsync(E, HubKit.NotInConversation, () => kit.Hub(env, caller, type).JoinConversation(missing ? 999999 : id));
        Assert.Empty(kit.Joined);
    }

    [UtFact("UTC082", N, "Phụ huynh mở hội thoại, giáo viên đang online → True")]
    public Task UTC082() => Joins(true);

    [UtFact("UTC083", N, "Phụ huynh mở hội thoại, giáo viên offline → False")]
    public Task UTC083() => Joins(false);

    [UtFact("UTC084", A, "Phụ huynh khác → HubException")]
    public Task UTC084() => Rejects(Ut.Oanh, AccountTypes.Parent, "caller = oanhtnph100035 (another parent)");

    [UtFact("UTC085", A, "Hội thoại không tồn tại → HubException")]
    public Task UTC085() => Rejects(Ut.Hau, AccountTypes.Parent, "caller = haudaph100033, conversationId = 999999 (not existing)", missing: true);

    [UtFact("UTC086", A, "School Admin → HubException")]
    public Task UTC086() => Rejects(Ut.Admin, AccountTypes.SchoolAdmin, "caller = admin123 (School Admin)");
}

[Trait("Module", "COM")]
[Trait("Function", "HubGuardFilter.OnConnectedAsync")]
public class F16_HubGuardFilter_OnConnectedAsync(ITestOutputHelper output) : UtTest(output)
{
    private const string Expired = "Phiên đăng nhập đã hết hạn hoặc không hợp lệ. Đăng nhập lại để tiếp tục.";

    private static async Task<(UtEnv Env, Mock<HubCallerContext> Ctx, HubKit Kit)> ArrangeAsync(string status, bool revoked)
    {
        var env = await Com.EnvAsync(UtEnv.Nov23, Ut.Kien);
        AccountSession s = null!;
        await env.ArrangeAsync(db =>
        {
            db.Account.Single(a => a.AccountId == Ut.Kien).Status = status;
            s = db.Session(Ut.Kien, UtEnv.Nov23);
            if (revoked) s.RevokedAt = UtEnv.Nov23;
        });
        return (env, HubKit.Context(Ut.Kien, AccountTypes.Teacher, session: s.SessionId), new HubKit());
    }

    private async Task Runs(string status, bool revoked, string pre, bool passes, string? message, bool command = false)
    {
        E.Case($"kientdcb100005: {pre}", command ? "hub command SendTyping" : "new hub connection",
            passes ? "The next step runs; connection kept" : $"HubException \"{message}\"; connection aborted, next step not run");
        var (env, ctx, kit) = await ArrangeAsync(status, revoked);
        await using var _ = env;
        var hub = kit.Hub(env, Ut.Kien, AccountTypes.Teacher);
        var filter = new HubGuardFilter(env.Get<AccountAccessValidator>());
        var ran = false;
        Func<Task> act = command
            ? async () => await filter.InvokeMethodAsync(
                new HubInvocationContext(ctx.Object, Mock.Of<IServiceProvider>(), hub, typeof(CommunicationHub).GetMethod(nameof(CommunicationHub.SendTyping))!, []),
                _ => { ran = true; return ValueTask.FromResult<object?>(null); })
            : () => filter.OnConnectedAsync(new HubLifetimeContext(ctx.Object, Mock.Of<IServiceProvider>(), hub), _ => { ran = true; return Task.CompletedTask; });
        if (passes) await E.SucceedsAsync(act);
        else await HubKit.RejectsAsync(E, message!, act);
        Assert.Equal(passes, ran);
        ctx.Verify(c => c.Abort(), passes ? Times.Never() : Times.Once());
    }

    [UtFact("UTC087", N, "Tài khoản hoạt động, phiên còn hiệu lực → cho kết nối")]
    public Task UTC087() => Runs(AccountStatuses.Active, false, "Active, valid session", true, null);

    [UtFact("UTC088", A, "Phiên đã bị thu hồi → ngắt kết nối")]
    public Task UTC088() => Runs(AccountStatuses.Active, true, "Active, session revoked", false, Expired);

    [UtFact("UTC089", A, "Tài khoản vừa bị khóa → ngắt kết nối")]
    public Task UTC089() => Runs(AccountStatuses.Locked, false, "Locked, session still open", false, "Tài khoản đã bị khóa. Liên hệ quản trị để được hỗ trợ.");

    [UtFact("UTC090", B, "Tài khoản chờ đổi mật khẩu → ngắt kết nối")]
    public Task UTC090() => Runs(AccountStatuses.PendingPasswordChange, false, "PendingPasswordChange, valid session", false, "Cần đổi mật khẩu ở lần đăng nhập đầu tiên.");

    [UtFact("UTC091", N, "Gửi lệnh khi phiên còn hiệu lực → lệnh được chạy")]
    public Task UTC091() => Runs(AccountStatuses.Active, false, "Active, valid session", true, null, command: true);

    [UtFact("UTC092", A, "Gửi lệnh sau khi phiên bị thu hồi → lệnh không chạy, ngắt kết nối")]
    public Task UTC092() => Runs(AccountStatuses.Active, true, "Active, session revoked after connecting", false, Expired, command: true);
}

[Trait("Module", "COM")]
[Trait("Function", "NotificationPushInterceptor.SavedChangesAsync")]
public class F17_NotificationPushInterceptor_SavedChangesAsync(ITestOutputHelper output) : UtTest(output)
{
    private enum Step { Saved, SavedSync, SaveFailed, SaveFailedSync, Committed, CommittedSync, RolledBack, RolledBackSync }

    private async Task Check(Step step, string pre, string expected, int pushed, string type = NotificationTypes.ScheduleChanged, bool hubDown = false)
    {
        E.Case(pre, $"event = {step}, notification {type} for kientdcb100005", expected);
        await using var env = await Com.EnvAsync(UtEnv.Nov23, Ut.Lan);
        var kit = new HubKit();
        // Sender riêng của ca này: sender trong DI đã được interceptor thật lấy hết ngay khi SaveChanges.
        var sender = new NotificationSender(env.Db, env.Clock);
        var services = new Mock<IServiceProvider>();
        services.Setup(s => s.GetService(typeof(NotificationSender))).Returns(sender);
        services.Setup(s => s.GetService(typeof(IHubContext<CommunicationHub>))).Returns(() => hubDown ? throw new InvalidOperationException("SignalR down") : kit.HubContext());
        var push = new NotificationPushInterceptor(services.Object, NullLogger<NotificationPushInterceptor>.Instance);

        sender.Add([Ut.Kien], type, "Đổi lịch dạy", "Tiết 1 ngày 02/12");
        await env.Db.SaveChangesAsync();
        var saved = new SaveChangesCompletedEventData(null!, null!, env.Db, 1);
        var failed = new DbContextErrorEventData(null!, null!, env.Db, new InvalidOperationException("x"));
        await E.SucceedsAsync(async () =>
        {
            switch (step)
            {
                case Step.Saved: Assert.Equal(1, await push.SavedChangesAsync(saved, 1)); break;
                case Step.SavedSync: Assert.Equal(1, push.SavedChanges(saved, 1)); break;
                case Step.SaveFailed: await push.SaveChangesFailedAsync(failed); break;
                case Step.SaveFailedSync: push.SaveChangesFailed(failed); break;
                case Step.Committed: await push.TransactionCommittedAsync(null!, null!); break;
                case Step.CommittedSync: push.TransactionCommitted(null!, null!); break;
                case Step.RolledBack: await push.TransactionRolledBackAsync(null!, null!); break;
                default: push.TransactionRolledBack(null!, null!); break;
            }
        });
        E.Actual($"Sent = {kit.Sent.Count} event(s) {string.Join("; ", kit.Sent)}; waiting = {sender.PendingCount}");
        Assert.Equal(pushed, kit.Sent.Count);
        if (pushed > 0) Assert.StartsWith("user_5: NotificationCreated(", kit.Sent[0]);
        Assert.Equal(0, sender.PendingCount);
    }

    private const string NoTx = "Notification added and saved, no outer transaction";
    private const string Tx = "Notification added and saved inside an outer transaction";

    [UtFact("UTC093", N, "Lưu thành công → đẩy NotificationCreated cho đúng người nhận")]
    public Task UTC093() => Check(Step.Saved, NoTx, "1 event NotificationCreated to group user_5", 1);

    [UtFact("UTC094", N, "Lưu đồng bộ thành công → đẩy như lưu bất đồng bộ")]
    public Task UTC094() => Check(Step.SavedSync, NoTx, "1 event NotificationCreated to group user_5", 1);

    [UtFact("UTC095", B, "Thông báo tin nhắn mới → không đẩy lại (hội thoại đã tự đẩy)")]
    public Task UTC095() => Check(Step.Saved, NoTx, "No event sent (conversation pushes it itself)", 0, NotificationTypes.MessageReceived);

    [UtFact("UTC096", A, "Lưu thất bại → bỏ thông báo chờ, không đẩy")]
    public Task UTC096() => Check(Step.SaveFailed, "Saving failed, no outer transaction", "No event sent; waiting list cleared", 0);

    [UtFact("UTC097", A, "Lưu đồng bộ thất bại → bỏ thông báo chờ")]
    public Task UTC097() => Check(Step.SaveFailedSync, "Saving failed, no outer transaction", "No event sent; waiting list cleared", 0);

    [UtFact("UTC098", N, "Giao dịch ngoài commit → đẩy thông báo")]
    public Task UTC098() => Check(Step.Committed, Tx, "1 event NotificationCreated to group user_5", 1);

    [UtFact("UTC099", N, "Giao dịch ngoài commit đồng bộ → đẩy thông báo")]
    public Task UTC099() => Check(Step.CommittedSync, Tx, "1 event NotificationCreated to group user_5", 1);

    [UtFact("UTC100", A, "Giao dịch ngoài rollback → không sinh thông báo ảo")]
    public Task UTC100() => Check(Step.RolledBack, Tx, "No event sent; waiting list cleared", 0);

    [UtFact("UTC101", A, "Giao dịch ngoài rollback đồng bộ → không sinh thông báo ảo")]
    public Task UTC101() => Check(Step.RolledBackSync, Tx, "No event sent; waiting list cleared", 0);

    [UtFact("UTC102", A, "SignalR lỗi → nghiệp vụ vẫn thành công, chỉ ghi log")]
    public Task UTC102() => Check(Step.Saved, NoTx + " / SignalR unavailable", "No exception; no event sent", 0, hubDown: true);
}

[Trait("Module", "COM")]
[Trait("Function", "NotificationService.ListAsync")]
public class F18_NotificationService_ListAsync(ITestOutputHelper output) : UtTest(output)
{
    private const string Pre = "kientdcb100005 has 3 notifications: A (01/11, read), B (05/11, unread), C (10/11, unread), plus 1 unread new-message notification; hanhhbcb100023 has 1 unread";

    private async Task<NotificationListResultDto> Lists(NotificationQueryDto q, string input, string expected)
    {
        E.Case(Pre, input, expected);
        await using var env = await Com.EnvAsync(UtEnv.Nov23, Ut.Kien);
        await env.ArrangeAsync(db =>
        {
            db.Notification.RemoveRange(db.Notification);
            void Add(int who, string title, int day, bool read, string type = NotificationTypes.ScheduleChanged)
            {
                var n = db.Notify(who, type, read: read, readAt: read ? UtArrange.Created : null);
                n.Title = title;
                n.CreatedAt = new DateTime(2026, 11, day, 8, 0, 0);
            }
            Add(Ut.Kien, "A", 1, true);
            Add(Ut.Kien, "B", 5, false);
            Add(Ut.Kien, "C", 10, false);
            Add(Ut.Kien, "M", 12, false, NotificationTypes.MessageReceived);
            Add(Ut.Hanh, "H", 11, false);
        });
        var r = await E.ReturnsAsync(() => env.Get<NotificationService>().ListAsync(q));
        Assert.Equal(2, r.UnreadCount);
        return r;
    }

    private static string Titles(NotificationListResultDto r) => string.Join(",", r.Items.Select(i => i.Title));

    [UtFact("UTC103", N, "Không lọc → mới nhất trước, không lẫn thông báo tin nhắn và của người khác")]
    public async Task UTC103()
    {
        var r = await Lists(new(), "no filter", "C, B, A; Total = 3; UnreadCount = 2");
        Assert.Equal("C,B,A", Titles(r));
        Assert.Equal(3, r.Total);
    }

    [UtFact("UTC104", N, "Lọc chưa đọc → 2 thông báo")]
    public async Task UTC104() => Assert.Equal("C,B", Titles(await Lists(new(IsRead: false), "isRead = false", "C, B; UnreadCount = 2")));

    [UtFact("UTC105", N, "Lọc đã đọc → 1 thông báo, số chưa đọc giữ nguyên")]
    public async Task UTC105() => Assert.Equal("A", Titles(await Lists(new(IsRead: true), "isRead = true", "A; UnreadCount = 2")));

    [UtFact("UTC106", B, "Trang 2, mỗi trang 2 → thông báo cuối, Total vẫn là 3")]
    public async Task UTC106()
    {
        var r = await Lists(new(Page: 2, PageSize: 2), "page = 2, pageSize = 2", "A; Total = 3");
        Assert.Equal("A", Titles(r));
        Assert.Equal(3, r.Total);
    }
}

[Trait("Module", "COM")]
[Trait("Function", "NotificationService.UnreadCountAsync")]
public class F19_NotificationService_UnreadCountAsync(ITestOutputHelper output) : UtTest(output)
{
    [UtFact("UTC107", N, "Đếm số chưa đọc trên chuông → không tính tin nhắn")]
    public async Task UTC107()
    {
        E.Case("kientdcb100005 has 2 unread, 1 read and 1 unread new-message notification", "N/A (caller = kientdcb100005)", "UnreadCount = 2");
        await using var env = await Com.EnvAsync(UtEnv.Nov23, Ut.Kien);
        await env.ArrangeAsync(db =>
        {
            db.Notification.RemoveRange(db.Notification);
            db.Notify(Ut.Kien, NotificationTypes.ScheduleChanged);
            db.Notify(Ut.Kien, NotificationTypes.SessionPending);
            db.Notify(Ut.Kien, NotificationTypes.ScheduleChanged, read: true);
            db.Notify(Ut.Kien, NotificationTypes.MessageReceived);
        });
        Assert.Equal(2, (await E.ReturnsAsync(() => env.Get<NotificationService>().UnreadCountAsync())).UnreadCount);
    }
}

[Trait("Module", "COM")]
[Trait("Function", "NotificationService.OpenAsync (other sources)")]
public class F20_NotificationService_OpenAsync_Sources(ITestOutputHelper output) : UtTest(output)
{
    private const string Denied = "Bạn không còn quyền xem nội dung này.";
    private const string Gone = "Nội dung này không còn tồn tại.";

    private async Task Opens(int caller, string pre, string type, string? route, string? reason, string? refType = null,
        Func<UtEnv, Task<long?>>? source = null)
    {
        E.Case(pre, $"notification = {type}{(refType is null ? "" : $" ({refType})")}",
            route is null ? $"IsRead = true, CanAccess = false, no route, \"{reason}\"" : $"IsRead = true, CanAccess = true, route \"{route}\"");
        await using var env = await Com.EnvAsync(UtEnv.SeedAt, caller);
        var id = source is null ? null : await source(env);
        if (route?.EndsWith('=') == true) route += id;
        Notification n = null!;
        await env.ArrangeAsync(db => n = db.Notify(caller, type, refType, id));
        var r = await E.ReturnsAsync(() => env.Get<NotificationService>().OpenAsync(n.NotificationId));
        Assert.True(r.IsRead);
        Assert.Equal(route is not null, r.CanAccess);
        Assert.Equal(route, r.TargetRoute);
        Assert.Equal(reason, r.ReasonNotAllowed);
    }

    // ---- Thời khóa biểu vừa phát hành ----

    private const string Version = "Published timetable version of campus PH1 (demo)";

    private static async Task<long?> VersionAsync(UtEnv env)
    {
        await using var db = env.NewDb();
        return await db.TimetableVersion.Where(v => v.CampusId == Ut.PH1 && v.Status == "Published").Select(v => (long?)v.VersionId).FirstAsync();
    }

    [UtFact("UTC108", N, "Giáo viên có tiết trong TKB vừa phát hành → /scd/schedule")]
    public Task UTC108() => Opens(Ut.Kien, Version + " / Caller = kientdcb100005 (has lessons in it)", NotificationTypes.TimetablePublished, "/scd/schedule", null, source: VersionAsync);

    [UtFact("UTC109", N, "Hiệu phó phụ trách phân hiệu → /scd/schedule")]
    public Task UTC109() => Opens(Ut.Lan, Version + " / Caller = landtcb100003 (leads PH1)", NotificationTypes.TimetablePublished, "/scd/schedule", null, source: VersionAsync);

    [UtFact("UTC110", N, "Phụ huynh có con học lớp trong TKB → /scd/my-class")]
    public Task UTC110() => Opens(Ut.Oanh, Version + " / Caller = oanhtnph100035 (child in 6A1)", NotificationTypes.TimetablePublished, "/scd/my-class", null, source: VersionAsync);

    [UtFact("UTC111", A, "Hiệu phó phân hiệu khác → không còn quyền")]
    public Task UTC111() => Opens(Ut.Quang, Version + " / Caller = quangbccb100004 (leads PH2)", NotificationTypes.TimetablePublished, null, Denied, source: VersionAsync);

    [UtFact("UTC112", A, "Học sinh phân hiệu khác → không còn quyền")]
    public Task UTC112() => Opens(Ut.GiaDung, Version + " / Caller = dungdghs100081 (class 6A3, PH2)", NotificationTypes.TimetablePublished, null, Denied, source: VersionAsync);

    // ---- Đổi lịch trỏ vào khai báo vắng đã xóa ----

    [UtFact("UTC113", N, "Học sinh mở thông báo trả tiết cũ → /scd/my-class")]
    public Task UTC113() => Opens(Ut.Thang, "Absence report deleted / Caller = thangtvhs100034 (student)", NotificationTypes.ScheduleChanged, "/scd/my-class", null, "TeacherAbsence",
        _ => Task.FromResult<long?>(999999));

    [UtFact("UTC114", A, "Nhân viên văn phòng mở thông báo trả tiết cũ → nội dung không còn")]
    public Task UTC114() => Opens(Ut.Hoa, "Absence report deleted / Caller = hoantcb100029 (office staff)", NotificationTypes.ScheduleChanged, null, Gone, "TeacherAbsence",
        _ => Task.FromResult<long?>(999999));

    [UtFact("UTC115", N, "Tổ trưởng mở khai báo vắng của giáo viên trong tổ bị trả lại → /scd/department-absences")]
    public Task UTC115() => Opens(Ut.Khoa, "Absence report of duyhvcb100009 returned / Caller = khoamgcb100006 (head of Toán – Tin)", NotificationTypes.SessionPending,
        "/scd/department-absences", null, "TeacherAbsence", async env =>
        {
            var a = new TeacherAbsence { TeacherId = Ut.Duy, FromDate = new(2026, 12, 8), ToDate = new(2026, 12, 8), Reason = "Ốm", Status = "Rejected", CreatedAt = UtArrange.Created };
            await env.ArrangeAsync(db => { db.TeacherAbsence.Add(a); });
            return a.AbsenceId;
        });

    // ---- Bài tập ----

    private const string Homework = "Assignment of 6A1 created by kientdcb100005, given to quynhdkhs100032 and thangtvhs100034";
    private static async Task<long?> HomeworkAsync(UtEnv env) => (await Quiz.CreateAsync(env, pupils: [Ut.Quynh, Ut.Thang])).Id;

    [UtFact("UTC116", N, "Học sinh được giao bài → /lrn/todo")]
    public Task UTC116() => Opens(Ut.Thang, Homework + " / Caller = thangtvhs100034", NotificationTypes.AssignmentAssigned, "/lrn/todo", null, "Assignment", HomeworkAsync);

    [UtFact("UTC117", N, "Phụ huynh của em được giao → /lrn/children")]
    public Task UTC117() => Opens(Ut.Oanh, Homework + " / Caller = oanhtnph100035 (parent of thangtvhs100034)", NotificationTypes.AssignmentAssigned, "/lrn/children", null, "Assignment", HomeworkAsync);

    [UtFact("UTC118", N, "Giáo viên giao bài → /lrn/assigned")]
    public Task UTC118() => Opens(Ut.Kien, Homework + " / Caller = kientdcb100005", NotificationTypes.AssignmentAssigned, "/lrn/assigned", null, "Assignment", HomeworkAsync);

    [UtFact("UTC119", A, "Học sinh không được giao → không còn quyền")]
    public Task UTC119() => Opens(Ut.Hieu, Homework + " / Caller = hieunqhs100038 (not given)", NotificationTypes.AssignmentAssigned, null, Denied, "Assignment", HomeworkAsync);

    [UtFact("UTC120", A, "Phụ huynh của em khác → không còn quyền")]
    public Task UTC120() => Opens(Ut.Vinh, Homework + " / Caller = vinhncph100039 (parent of hieunqhs100038)", NotificationTypes.AssignmentAssigned, null, Denied, "Assignment", HomeworkAsync);

    [UtFact("UTC121", A, "Giáo viên khác → không còn quyền")]
    public Task UTC121() => Opens(Ut.Hanh, Homework + " / Caller = hanhhbcb100023", NotificationTypes.AssignmentAssigned, null, Denied, "Assignment", HomeworkAsync);

    [UtFact("UTC122", A, "Bài tập đã bị xóa → nội dung không còn")]
    public Task UTC122() => Opens(Ut.Thang, "Assignment deleted / Caller = thangtvhs100034", NotificationTypes.AssignmentAssigned, null, Gone, "Assignment", _ => Task.FromResult<long?>(999999));

    // ---- Tin nhắn ----

    private static async Task<long?> ConversationAsync(UtEnv env) => await HubKit.ConversationAsync(env);

    [UtFact("UTC123", N, "Phụ huynh trong hội thoại → mở đúng hộp thư")]
    public Task UTC123() => Opens(Ut.Hau, HubKit.Conv + " / Caller = haudaph100033", NotificationTypes.MessageReceived, "/par/inbox?conversationId=", null, "PAR", ConversationAsync);

    [UtFact("UTC124", A, "Người ngoài hội thoại → không còn quyền")]
    public Task UTC124() => Opens(Ut.Hanh, HubKit.Conv + " / Caller = hanhhbcb100023", NotificationTypes.MessageReceived, null, Denied, "PAR", ConversationAsync);

    [UtFact("UTC125", A, "Hội thoại đã bị xóa → nội dung không còn")]
    public Task UTC125() => Opens(Ut.Hau, "Conversation deleted / Caller = haudaph100033", NotificationTypes.MessageReceived, null, Gone, "PAR", _ => Task.FromResult<long?>(999999));

    // ---- Điểm ----

    [UtFact("UTC126", N, "Học sinh mở thông báo kết quả học kỳ → /grd/my-results")]
    public Task UTC126() => Opens(Ut.Thang, "Caller = thangtvhs100034 (student)", NotificationTypes.TermResultsReady, "/grd/my-results", null);

    [UtFact("UTC127", A, "Giáo viên mở thông báo kết quả năm → không còn quyền")]
    public Task UTC127() => Opens(Ut.Kien, "Caller = kientdcb100005 (teacher)", NotificationTypes.YearResultsReady, null, Denied);

    [UtFact("UTC128", N, "Giáo viên còn sổ thiếu điểm → /grd/gradebook")]
    public Task UTC128() => Opens(Ut.Kien, "Caller = kientdcb100005 (teacher)", NotificationTypes.GradeDeadlineSoon, "/grd/gradebook", null, "Gradebook");

    [UtFact("UTC129", N, "Chủ nhiệm còn em chưa xếp rèn luyện → /grd/conduct")]
    public Task UTC129() => Opens(Ut.Kien, "Caller = kientdcb100005 (homeroom teacher of 6A1)", NotificationTypes.GradeDeadlineSoon, "/grd/conduct", null, "Conduct");

    [UtFact("UTC130", A, "Phụ huynh mở thông báo nhắc nhập điểm → không còn quyền")]
    public Task UTC130() => Opens(Ut.Oanh, "Caller = oanhtnph100035 (parent)", NotificationTypes.GradeDeadlineSoon, null, Denied, "Gradebook");

    [UtFact("UTC131", N, "Giáo viên cần nhập điểm kiểm tra lại → /grd/year-review")]
    public Task UTC131() => Opens(Ut.Kien, "Caller = kientdcb100005 (teacher)", NotificationTypes.RetestEntryNeeded, "/grd/year-review", null);
}

[Trait("Module", "COM")]
[Trait("Function", "PostService.ListAsync")]
public class F21_PostService_ListAsync(ITestOutputHelper output) : UtTest(output)
{
    private const string Pre = "Posts: P1 School, Posted, by kientdcb100005; P2 Internal, Posted, by hanhhbcb100023; P3 School, Hidden, by kientdcb100005 (hidden by the author); P4 Internal, Hidden, by hanhhbcb100023 (hidden by the author)";

    private async Task<(List<string> Titles, List<PostListItemDto> Items)> Lists(int caller, PostQueryDto q, string input, string expected)
    {
        E.Case(Pre, $"caller = {Ut.Who(caller)}, {input}", expected);
        await using var env = await Com.EnvAsync(UtEnv.Nov23, caller);
        await env.ArrangeAsync(db =>
        {
            db.Post.RemoveRange(db.Post);
            void Add(string title, int author, string visibility, bool hidden)
            {
                var p = db.NewPost(author, hidden ? "Hidden" : "Posted", visibility, hidden ? author : null);
                p.Title = title;
                if (title == "P1")
                {
                    p.Content = new string('a', 300);
                    p.PostImage.Add(new PostImage { FilePath = "x.png", OrderNo = 1, FileSizeBytes = 1, UploadedAt = UtArrange.Created });
                }
            }
            Add("P1", Ut.Kien, "School", false);
            Add("P2", Ut.Hanh, "Internal", false);
            Add("P3", Ut.Kien, "School", true);
            Add("P4", Ut.Hanh, "Internal", true);
        });
        var r = await E.ReturnsAsync(() => env.Get<PostService>().ListAsync(q));
        Assert.Equal(r.Items.Count, r.Total);
        return (r.Items.Select(i => i.Title).Order().ToList(), r.Items.ToList());
    }

    [UtFact("UTC132", N, "Học sinh → chỉ thấy bài Toàn trường đang đăng, trích đoạn 200 ký tự")]
    public async Task UTC132()
    {
        var (titles, items) = await Lists(Ut.Thang, new(), "no filter", "P1 only; excerpt cut to 200 characters + \"…\"; 1 image; no edit/hide/delete right");
        Assert.Equal(["P1"], titles);
        Assert.Equal(new string('a', 200) + "…", items[0].Excerpt);
        Assert.Equal(1, items[0].ImageCount);
        Assert.False(items[0].CanEdit || items[0].CanHide || items[0].CanUnhide || items[0].CanDelete);
    }

    [UtFact("UTC133", N, "Giáo viên → thấy cả bài Nội bộ; chỉ sửa được bài của mình")]
    public async Task UTC133()
    {
        var (titles, items) = await Lists(Ut.Kien, new(), "no filter", "P1, P2; CanEdit only on P1");
        Assert.Equal(["P1", "P2"], titles);
        Assert.True(items.Single(i => i.Title == "P1").CanEdit);
        Assert.False(items.Single(i => i.Title == "P2").CanEdit);
    }

    [UtFact("UTC134", N, "Lọc bài Nội bộ → chỉ bài Nội bộ")]
    public async Task UTC134() => Assert.Equal(["P2"], (await Lists(Ut.Kien, new() { Visibility = "Internal" }, "visibility = \"Internal\"", "P2")).Titles);

    [UtFact("UTC135", N, "Giáo viên lọc bài đã ẩn → chỉ bài của mình, được hiện lại")]
    public async Task UTC135()
    {
        var (titles, items) = await Lists(Ut.Kien, new() { Status = "Hidden" }, "status = \"Hidden\"", "P3 only; CanUnhide = True");
        Assert.Equal(["P3"], titles);
        Assert.True(items[0].CanUnhide);
    }

    [UtFact("UTC136", N, "Hiệu trưởng lọc bài đã ẩn → thấy bài đã ẩn của mọi giáo viên")]
    public async Task UTC136() => Assert.Equal(["P3", "P4"], (await Lists(Ut.Trung, new() { Status = "Hidden" }, "status = \"Hidden\"", "P3, P4")).Titles);

    [UtFact("UTC137", A, "Học sinh lọc bài đã ẩn → bộ lọc bị bỏ qua, chỉ thấy bài đang đăng")]
    public async Task UTC137() => Assert.Equal(["P1"], (await Lists(Ut.Thang, new() { Status = "Hidden" }, "status = \"Hidden\"", "P1 (hidden posts not shown)")).Titles);
}

[Trait("Module", "COM")]
[Trait("Function", "PostService.FindImageAsync")]
public class F22_PostService_FindImageAsync(ITestOutputHelper output) : UtTest(output)
{
    private async Task<(UtEnv Env, int Post, int Image)> ArrangeAsync(int caller, string status = "Posted", bool lost = false)
    {
        var env = await Com.EnvAsync(UtEnv.Nov23, caller);
        var p = await Com.PostAsync(env, Ut.Kien, status, status == "Hidden" ? Ut.Kien : null, images: 1);
        if (lost) env.Images.Files.Clear();
        return (env, p.PostId, p.PostImage.Single().PostImageId);
    }

    [UtFact("UTC138", N, "Phụ huynh xem ảnh của bài Toàn trường → trả ảnh PNG")]
    public async Task UTC138()
    {
        E.Case("Post (School, Posted) with 1 PNG image", "caller = oanhtnph100035 (parent)", "Return: the image, content type image/png");
        var (env, post, image) = await ArrangeAsync(Ut.Oanh);
        await using var _ = env;
        var type = await E.ReturnsAsync(async () => (await env.Get<PostService>().FindImageAsync(post, image)).ContentType);
        Assert.Equal("image/png", type);
    }

    private async Task Fails(int caller, string pre, string input, string status = "Posted", bool lost = false, int? imageId = null)
    {
        E.Case(pre, input, $"404 \"{Com.NotVisible}\"");
        var (env, post, image) = await ArrangeAsync(caller, status, lost);
        await using var _ = env;
        await E.ThrowsAsync(404, Com.NotVisible, () => env.Get<PostService>().FindImageAsync(post, imageId ?? image));
    }

    [UtFact("UTC139", A, "Học sinh xem ảnh của bài đã ẩn → 404")]
    public Task UTC139() => Fails(Ut.Thang, "Post (School, Hidden) with 1 image", "caller = thangtvhs100034 (student)", "Hidden");

    [UtFact("UTC140", A, "Ảnh không thuộc bài → 404")]
    public Task UTC140() => Fails(Ut.Thang, "Post (School, Posted) with 1 image", "caller = thangtvhs100034, imageId = 999999 (not in the post)", imageId: 999999);

    [UtFact("UTC141", A, "File ảnh đã mất trên kho → 404")]
    public Task UTC141() => Fails(Ut.Thang, "Post (School, Posted) with 1 image, file missing in storage", "caller = thangtvhs100034", lost: true);
}

[Trait("Module", "COM")]
[Trait("Function", "PostService.AddImagesAsync")]
public class F23_PostService_AddImagesAsync(ITestOutputHelper output) : UtTest(output)
{
    private static FormFileCollection Files(int n, bool bad = false)
    {
        var files = new FormFileCollection();
        for (var i = 1; i <= n; i++) files.Add(UtArrange.File(bad && i == n ? UtArrange.Gif(UtArrange.KB) : UtArrange.Jpg(UtArrange.KB), $"them{i}.jpg", "image/jpeg"));
        return files;
    }

    private async Task Adds(int existing, int added)
    {
        E.Case($"Own post of kientdcb100005 with {existing} image(s)", $"{added} JPG image(s)", $"{existing + added} images, order 1–{existing + added}; UpdatedAt set");
        await using var env = await Com.EnvAsync(UtEnv.Nov23, Ut.Kien);
        var p = await Com.PostAsync(env, Ut.Kien, images: existing);
        var r = await E.ReturnsAsync(() => env.Get<PostService>().AddImagesAsync(p.PostId, Files(added)));
        Assert.Equal(Enumerable.Range(1, existing + added), r.Images.Select(i => i.OrderNo));
        Assert.Equal(UtEnv.Nov23, r.UpdatedAt);
        Assert.Equal(existing + added, env.Images.Files.Count);
    }

    private async Task Fails(int caller, int existing, FormFileCollection? files, string input, int status, string expected)
    {
        E.Case($"Post of kientdcb100005 with {existing} image(s)", $"caller = {Ut.Username(caller)}, {input}", $"{status} \"{expected}\"; images unchanged");
        await using var env = await Com.EnvAsync(UtEnv.Nov23, caller);
        var p = await Com.PostAsync(env, Ut.Kien, images: existing);
        await E.ThrowsAsync(status, expected, () => env.Get<PostService>().AddImagesAsync(p.PostId, files));
        Assert.Equal(existing, (await Com.ReloadAsync(env, p.PostId))!.PostImage.Count);
        Assert.Equal(existing, env.Images.Files.Count);
    }

    [UtFact("UTC142", N, "Bài chưa có ảnh, thêm 1 ảnh → ảnh thứ 1")]
    public Task UTC142() => Adds(0, 1);

    [UtFact("UTC143", B, "Bài có 3 ảnh, thêm 2 → đúng 5 ảnh, đánh số tiếp")]
    public Task UTC143() => Adds(3, 2);

    [UtFact("UTC144", B, "Bài có 4 ảnh, thêm 2 → quá 5 ảnh, 400")]
    public Task UTC144() => Fails(Ut.Kien, 4, Files(2), "2 images", 400, "Mỗi bài tối đa 5 ảnh. Bỏ bớt ảnh rồi thử lại.");

    [UtFact("UTC145", A, "Không chọn ảnh → 400")]
    public Task UTC145() => Fails(Ut.Kien, 1, null, "no file", 400, "Chưa chọn ảnh. Chọn file JPG hoặc PNG rồi tải lên.");

    [UtFact("UTC146", A, "Một ảnh sai định dạng → 400, không lưu ảnh nào")]
    public Task UTC146() => Fails(Ut.Kien, 1, Files(2, bad: true), "1 JPG + 1 GIF named .jpg", 400, "Ảnh ... không phải JPG hoặc PNG...");

    [UtFact("UTC147", A, "Thêm ảnh vào bài của người khác → 404")]
    public Task UTC147() => Fails(Ut.Hanh, 1, Files(1), "1 image", 404, Com.NotOwn);
}

[Trait("Module", "COM")]
[Trait("Function", "PostService.RemoveImageAsync")]
public class F24_PostService_RemoveImageAsync(ITestOutputHelper output) : UtTest(output)
{
    [UtFact("UTC148", N, "Gỡ 1 trong 2 ảnh → còn 1 ảnh, file bị xóa khỏi kho")]
    public async Task UTC148()
    {
        E.Case("Own post of kientdcb100005 with 2 images", "imageId = first image", "1 image left; file post_seed_1.png deleted from storage");
        await using var env = await Com.EnvAsync(UtEnv.Nov23, Ut.Kien);
        var p = await Com.PostAsync(env, Ut.Kien, images: 2);
        var first = p.PostImage.First(i => i.OrderNo == 1).PostImageId;
        var r = await E.ReturnsAsync(() => env.Get<PostService>().RemoveImageAsync(p.PostId, first));
        Assert.Equal(2, Assert.Single(r.Images).OrderNo);
        Assert.Equal(["post_seed_1.png"], env.Images.Deleted);
    }

    private async Task Fails(int caller, bool wrongImage, string input, string expected)
    {
        E.Case("Post of kientdcb100005 with 2 images", input, $"404 \"{expected}\"; no file deleted");
        await using var env = await Com.EnvAsync(UtEnv.Nov23, caller);
        var p = await Com.PostAsync(env, Ut.Kien, images: 2);
        await E.ThrowsAsync(404, expected, () => env.Get<PostService>().RemoveImageAsync(p.PostId, wrongImage ? 999999 : p.PostImage.First().PostImageId));
        Assert.Empty(env.Images.Deleted);
    }

    [UtFact("UTC149", A, "Ảnh không thuộc bài → 404")]
    public Task UTC149() => Fails(Ut.Kien, true, "imageId = 999999 (not in the post)", "Ảnh không tồn tại trong bài đăng này.");

    [UtFact("UTC150", A, "Gỡ ảnh bài của người khác → 404")]
    public Task UTC150() => Fails(Ut.Trung, false, "caller = trungpccb100002 (Principal)", Com.NotOwn);
}
