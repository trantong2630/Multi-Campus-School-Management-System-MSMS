using Microsoft.EntityFrameworkCore;
using MSMS.Api.Common.Auth;
using MSMS.Api.Common.Notifications;
using MSMS.Api.Common.Rules;
using MSMS.Api.Data;
using MSMS.Api.Data.Entities;
using MSMS.Api.Modules.Par.Dtos;
using MSMS.Api.Modules.Par.Services;
using MSMS.Tests.UnitTest.Infrastructure;
using Xunit.Abstractions;
using static MSMS.Tests.UnitTest.Infrastructure.UtType;

// Report-5.1 Unit Test, sheet PAR. Clock cố định 10/11/2026 09:00 (hàm bổ sung 23/11/2026 09:00).
namespace MSMS.Tests.UnitTest.PAR;

internal static class Par
{
    public const string Nam = "Caller = quangmmph100068 (Mai Minh Quang), linked to datmxhs100067 (Mai Xuân Đạt) (8A1, enrolled)";
    public const string Lan = "Caller = oanhtnph100035 (Trần Ngọc Oanh), linked to thangtvhs100034 (Trần Văn Thắng) (6A1, open enrollment)";
    public const string LeavePre = "Leave of datmxhs100067 (Mai Xuân Đạt) (8A1); homeroom teacher of 8A1 = hanhhbcb100023 (Hồ Bích Hạnh)";
    public const string Homeroom = "Bạn không phải là giáo viên chủ nhiệm hiện tại của lớp này.";
    public const string Conflict = "Ngày ... xung đột với đơn xin nghỉ đã có hoặc với dòng khác trong đơn.";

    public static async Task<UtEnv> EnvAsync(DateTime now, int caller)
    {
        var env = await UtEnv.CreateAsync(now);
        env.As(caller);
        return env;
    }

    public static async Task<LeaveRequest> LeaveAsync(UtEnv env, string status = "Pending")
    {
        LeaveRequest l = null!;
        var d = new DateOnly(2026, 11, 12);
        await env.ArrangeAsync(db => l = db.Leave(Ut.Dat, Ut.QuangMm, Ut.C8A1, d, d, "1,2,3,4,5", status));
        return l;
    }

    public static async Task<LeaveRequest> ReloadAsync(UtEnv env, int id)
    {
        await using var db = env.NewDb();
        return await db.LeaveRequest.AsNoTracking().FirstAsync(l => l.LeaveRequestId == id);
    }
}

[Trait("Module", "PAR")]
[Trait("Function", "LeaveScope.Overlaps")]
public class F01_LeaveScope_Overlaps(ITestOutputHelper output) : UtTest(output)
{
    private static readonly DateOnly D12 = new(2026, 11, 12), D13 = new(2026, 11, 13), D14 = new(2026, 11, 14), D15 = new(2026, 11, 15);

    /// <param name="exSlots">SlotIds của đơn đang có (null = cả ngày; "1,2,3,4,5" = buổi sáng).</param>
    private void Check(string? exSlots, DateOnly from, DateOnly to, int[] slots, bool expected, DateOnly? exFrom = null, DateOnly? exTo = null)
    {
        var f = exFrom ?? D12; var t = exTo ?? D13;
        E.Case($"Existing leave {f:dd/MM} → {t:dd/MM}, SlotIds = {exSlots ?? "empty (all day)"}",
            $"new dates = {from:dd/MM} → {to:dd/MM}; new slotIds = {(slots.Length == 0 ? "[] (all day)" : $"[{string.Join(", ", slots)}]")}",
            $"Return: {expected}");
        var r = E.Returns(() => LeaveScope.Overlaps(from, to, slots, f, t, exSlots));
        Assert.Equal(expected, r);
    }

    [UtFact("UTC001", B, "Chạm ngày cuối đơn cũ, cả hai cả ngày → chồng")]
    public void UTC001() => Check(null, D13, D14, [], true);

    [UtFact("UTC002", N, "Ngày sau, không chạm → không chồng")]
    public void UTC002() => Check(null, D14, D15, [], false);

    [UtFact("UTC003", N, "Cùng ngày nhưng khác buổi (sáng 1–5 và chiều 6–10) → không chồng")]
    public void UTC003() => Check("1,2,3,4,5", D13, D13, [6, 7, 8, 9, 10], false, D13, D13);

    [UtFact("UTC004", N, "Đơn cũ cả ngày, đơn mới buổi chiều → chồng")]
    public void UTC004() => Check(null, D13, D13, [6, 7, 8, 9, 10], true);

    [UtFact("UTC005", N, "Tiết 1,2 và tiết 3,4 cùng ngày → không chồng")]
    public void UTC005() => Check("1,2", D13, D13, [3, 4], false, D13, D13);

    [UtFact("UTC006", B, "Tiết 1,2 và tiết 2,3 cùng ngày → chồng (chung tiết 2)")]
    public void UTC006() => Check("1,2", D13, D13, [2, 3], true, D13, D13);

    [UtFact("UTC007", N, "Buổi sáng và tiết 3,4 cùng ngày → chồng")]
    public void UTC007() => Check("1,2,3,4,5", D13, D13, [3, 4], true, D13, D13);

    [UtFact("UTC008", B, "Đơn mới cả ngày, đơn cũ theo tiết cùng ngày → chồng")]
    public void UTC008() => Check("6", D13, D13, [], true, D13, D13);
}

[Trait("Module", "PAR")]
[Trait("Function", "LeaveRequestService.SubmitAsync")]
public class F02_LeaveRequestService_SubmitAsync(ITestOutputHelper output) : UtTest(output)
{
    private static readonly DateOnly D12 = new(2026, 11, 12);
    private static readonly int[] Morning = [1, 2, 3, 4, 5];

    private static CreateLeaveRequestDto Dto(DateOnly from, DateOnly to, int[]? slots = null, int student = Ut.Dat) =>
        new(student, from, to, slots, "Bị ốm");

    private static string Input(CreateLeaveRequestDto d) =>
        $"studentId = {d.StudentId}, from → to = {d.FromDate:dd/MM} → {d.ToDate:dd/MM}, slotIds = {(d.SlotIds is null || d.SlotIds.Count == 0 ? "[] (all day)" : $"[{string.Join(", ", d.SlotIds)}]")}";

    private async Task<LeaveRequest> Saves(CreateLeaveRequestDto d, string? slots)
    {
        E.Case(Par.Nam, Input(d), $"Leave saved: Status Pending, ClassId = 8A1, ParentId = caller, SlotIds = {slots ?? "null (all day)"}");
        await using var env = await Par.EnvAsync(UtEnv.Nov10, Ut.QuangMm);
        var l = await E.ReturnsAsync(async () =>
        {
            var x = await env.Get<LeaveRequestService>().SubmitAsync(d);
            return new { x.LeaveRequestId, x.Status, x.ClassId, x.ParentId, x.SlotIds };
        });
        var row = await Par.ReloadAsync(env, l.LeaveRequestId);
        Assert.Equal("Pending", row.Status);
        Assert.Equal(Ut.C8A1, row.ClassId);
        Assert.Equal(Ut.QuangMm, row.ParentId);
        Assert.Equal(slots, row.SlotIds);
        return row;
    }

    private async Task Fails(CreateLeaveRequestDto d, int status, string expected, Action<MsmsDbContext>? arrange = null, string pre = Par.Nam)
    {
        E.Case(pre, Input(d), $"{status} \"{expected}\"");
        await using var env = await Par.EnvAsync(UtEnv.Nov10, Ut.QuangMm);
        if (arrange is not null) await env.ArrangeAsync(arrange);
        await E.ThrowsAsync(status, expected, () => env.Get<LeaveRequestService>().SubmitAsync(d));
    }

    [UtFact("UTC009", N, "Nghỉ buổi sáng 12/11 (khung 1–5) → lưu đơn Chờ phê duyệt")]
    public Task UTC009() => Saves(Dto(D12, D12, Morning), "1,2,3,4,5");

    [UtFact("UTC010", B, "Nghỉ cả ngày ngay hôm nay 10/11 → lưu đơn")]
    public Task UTC010() => Saves(Dto(new(2026, 11, 10), new(2026, 11, 10)), null);

    [UtFact("UTC011", N, "Nghỉ khung [8, 6] (chiều tiết 3, 1) → lưu \"6,8\"")]
    public Task UTC011() => Saves(Dto(D12, D12, [8, 6]), "6,8");

    [UtFact("UTC012", A, "Học sinh không liên kết → 403")]
    public Task UTC012() => Fails(Dto(D12, D12, student: Ut.Thang), 403, "Bạn không có quyền tạo đơn xin nghỉ cho học sinh này.");

    [UtFact("UTC013", B, "Ngày hôm qua → 400")]
    public Task UTC013() => Fails(Dto(new(2026, 11, 9), new(2026, 11, 9)), 400, "Chỉ xin nghỉ từ hôm nay trở đi.");

    [UtFact("UTC014", A, "Đến ngày trước từ ngày → 400")]
    public Task UTC014() => Fails(Dto(new(2026, 11, 14), new(2026, 11, 13)), 400, "Ngày kết thúc phải từ ngày bắt đầu trở đi.");

    [UtFact("UTC015", A, "Chọn tiết khi nghỉ nhiều ngày → 400")]
    public Task UTC015() => Fails(Dto(D12, D12.AddDays(1), [1]), 400, "Nghỉ theo buổi hoặc theo tiết chỉ chọn một ngày. Nghỉ nhiều ngày thì xin cả ngày.");

    [UtFact("UTC016", N, "Nghỉ nhiều ngày, cả ngày 12/11 → 14/11 → lưu đơn")]
    public Task UTC016() => Saves(Dto(D12, D12.AddDays(2)), null);

    [UtFact("UTC017", B, "Khung 11 (không tồn tại) → 400")]
    public Task UTC017() => Fails(Dto(D12, D12, [1, 11]), 400, "Có tiết không tồn tại hoặc đã ngừng dùng.");

    [UtFact("UTC018", B, "Khung trùng [2, 2] → lưu một lần \"2\"")]
    public Task UTC018() => Saves(Dto(D12, D12, [2, 2]), "2");

    [UtFact("UTC019", A, "Đã có đơn buổi sáng 17/11 đang chờ, xin tiết 2 cùng ngày → 400")]
    public Task UTC019() => Fails(Dto(new(2026, 11, 17), new(2026, 11, 17), [2]), 400, "Có xung đột với đơn xin nghỉ đã tồn tại của học sinh này.",
        db => db.Leave(Ut.Dat, Ut.QuangMm, Ut.C8A1, new(2026, 11, 17), new(2026, 11, 17), "1,2,3,4,5"),
        Par.Nam + " / datmxhs100067 already has a Pending leave on 17/11 for the whole morning (slots 1–5)");

    [UtFact("UTC020", N, "Đơn buổi sáng 17/11 đang chờ, xin buổi chiều cùng ngày → lưu đơn")]
    public async Task UTC020()
    {
        E.Case(Par.Nam + " / datmxhs100067 already has a Pending leave on 17/11 for the whole morning (slots 1–5)",
            "studentId = 67, from → to = 17/11 → 17/11, slotIds = [6, 7, 8, 9, 10]", "Leave saved: Status Pending, SlotIds = \"6,7,8,9,10\" (no overlap with the morning)");
        await using var env = await Par.EnvAsync(UtEnv.Nov10, Ut.QuangMm);
        await env.ArrangeAsync(db => db.Leave(Ut.Dat, Ut.QuangMm, Ut.C8A1, new(2026, 11, 17), new(2026, 11, 17), "1,2,3,4,5"));
        var x = await E.ReturnsAsync(async () => (await env.Get<LeaveRequestService>().SubmitAsync(Dto(new(2026, 11, 17), new(2026, 11, 17), [6, 7, 8, 9, 10]))).SlotIds);
        Assert.Equal("6,7,8,9,10", x);
    }

    [UtFact("UTC021", N, "Đơn cũ cùng ngày đã bị từ chối → không chặn")]
    public async Task UTC021()
    {
        E.Case(Par.Nam + " / datmxhs100067 has a Rejected all-day leave on 17/11", "studentId = 67, from → to = 17/11 → 17/11, slotIds = [] (all day)",
            "Leave saved: Status Pending (rejected requests do not block)");
        await using var env = await Par.EnvAsync(UtEnv.Nov10, Ut.QuangMm);
        await env.ArrangeAsync(db => db.Leave(Ut.Dat, Ut.QuangMm, Ut.C8A1, new(2026, 11, 17), new(2026, 11, 17), null, "Rejected"));
        var x = await E.ReturnsAsync(async () => (await env.Get<LeaveRequestService>().SubmitAsync(Dto(new(2026, 11, 17), new(2026, 11, 17)))).Status);
        Assert.Equal("Pending", x);
    }

    // Bổ sung 13/12/2026: lý do xin nghỉ bắt buộc, tối đa 500 ký tự (PAR-01, commit de31196).
    private static CreateLeaveRequestDto WithReason(string? reason) => Dto(D12, D12, Morning) with { Reason = reason };

    [UtFact("UTC070", A, "Lý do chỉ có khoảng trắng → 400")]
    public Task UTC070() => FailsReason(WithReason("   "), "\"   \" (whitespace only)", "Lý do không được để trống. Nhập lý do rồi lưu lại.");

    [UtFact("UTC071", B, "Lý do đúng 500 ký tự → lưu đơn")]
    public async Task UTC071()
    {
        E.Case(Par.Nam, Input(WithReason(null)) + ", reason = \"x\" × 500", "Leave saved: Status Pending, Reason length = 500");
        await using var env = await Par.EnvAsync(UtEnv.Nov10, Ut.QuangMm);
        var x = await E.ReturnsAsync(async () =>
        {
            var l = await env.Get<LeaveRequestService>().SubmitAsync(WithReason(new string('x', 500)));
            return new { l.LeaveRequestId, l.Status, ReasonLength = l.Reason?.Length };
        });
        Assert.Equal("Pending", x.Status);
        Assert.Equal(500, x.ReasonLength);
    }

    [UtFact("UTC072", B, "Lý do 501 ký tự → 400")]
    public Task UTC072() => FailsReason(WithReason(new string('x', 501)), "\"x\" × 501", "Lý do tối đa 500 ký tự. Rút gọn rồi lưu lại.");

    private async Task FailsReason(CreateLeaveRequestDto d, string reason, string expected)
    {
        E.Case(Par.Nam, Input(d) + $", reason = {reason}", $"400 \"{expected}\"");
        await using var env = await Par.EnvAsync(UtEnv.Nov10, Ut.QuangMm);
        await E.ThrowsAsync(400, expected, () => env.Get<LeaveRequestService>().SubmitAsync(d));
    }
}

[Trait("Module", "PAR")]
[Trait("Function", "LeaveRequestService.WithdrawAsync")]
public class F03_LeaveRequestService_WithdrawAsync(ITestOutputHelper output) : UtTest(output)
{
    private const string Pre = "Leave of datmxhs100067 (Mai Xuân Đạt) sent by quangmmph100068 (Mai Minh Quang)";

    [UtFact("UTC022", N, "Người gửi rút đơn đang chờ → Withdrawn")]
    public async Task UTC022()
    {
        E.Case(Pre, "leave status = Pending, caller = quangmmph100068 (sender)", "Status = Withdrawn");
        await using var env = await Par.EnvAsync(UtEnv.Nov10, Ut.QuangMm);
        var l = await Par.LeaveAsync(env);
        await E.SucceedsAsync(() => env.Get<LeaveRequestService>().WithdrawAsync(l.LeaveRequestId));
        var row = await Par.ReloadAsync(env, l.LeaveRequestId);
        E.Actual("Status", row.Status);
        Assert.Equal("Withdrawn", row.Status);
    }

    [UtFact("UTC023", A, "Đơn đã duyệt → 400")]
    public async Task UTC023()
    {
        E.Case(Pre, "leave status = Approved, caller = quangmmph100068 (sender)", "400 \"Chỉ có thể rút đơn xin nghỉ ở trạng thái Chờ phê duyệt.\"");
        await using var env = await Par.EnvAsync(UtEnv.Nov10, Ut.QuangMm);
        var l = await Par.LeaveAsync(env, "Approved");
        await E.ThrowsAsync(400, "Chỉ có thể rút đơn xin nghỉ ở trạng thái Chờ phê duyệt.", () => env.Get<LeaveRequestService>().WithdrawAsync(l.LeaveRequestId));
    }

    [UtFact("UTC024", A, "Phụ huynh khác rút → 403")]
    public async Task UTC024()
    {
        E.Case(Pre, "leave status = Pending, caller = oanhtnph100035 (another parent)", "403 \"Bạn không có quyền rút đơn xin nghỉ này.\"");
        await using var env = await Par.EnvAsync(UtEnv.Nov10, Ut.Oanh);
        var l = await Par.LeaveAsync(env);
        await E.ThrowsAsync(403, "Bạn không có quyền rút đơn xin nghỉ này.", () => env.Get<LeaveRequestService>().WithdrawAsync(l.LeaveRequestId));
    }

    [UtFact("UTC025", A, "Đơn không tồn tại → 404")]
    public async Task UTC025()
    {
        E.Case("N/A", "caller = quangmmph100068, leaveRequestId = 999999", "404 \"Không tìm thấy đơn xin nghỉ.\"");
        await using var env = await Par.EnvAsync(UtEnv.Nov10, Ut.QuangMm);
        await E.ThrowsAsync(404, "Không tìm thấy đơn xin nghỉ.", () => env.Get<LeaveRequestService>().WithdrawAsync(999999));
    }
}

[Trait("Module", "PAR")]
[Trait("Function", "HomeroomLeaveService.ApproveAsync")]
public class F04_HomeroomLeaveService_ApproveAsync(ITestOutputHelper output) : UtTest(output)
{
    private async Task Fails(int caller, string status, string callerLabel, int code, string expected)
    {
        E.Case(Par.LeavePre, $"leave status = {status}, caller = {callerLabel}", $"{code} \"{expected}\"");
        await using var env = await Par.EnvAsync(UtEnv.Nov10, caller);
        var l = await Par.LeaveAsync(env, status);
        await E.ThrowsAsync(code, expected, () => env.Get<HomeroomLeaveService>().ApproveAsync(l.LeaveRequestId));
    }

    [UtFact("UTC026", N, "Chủ nhiệm 8A1 duyệt đơn chờ → Approved, ghi người và giờ duyệt")]
    public async Task UTC026()
    {
        E.Case(Par.LeavePre, "leave status = Pending, caller = hanhhbcb100023 (homeroom of 8A1)", "Status = Approved; DecidedBy = hanhhbcb100023; DecidedAt = now");
        await using var env = await Par.EnvAsync(UtEnv.Nov10, Ut.Hanh);
        var l = await Par.LeaveAsync(env);
        await E.SucceedsAsync(() => env.Get<HomeroomLeaveService>().ApproveAsync(l.LeaveRequestId));
        var row = await Par.ReloadAsync(env, l.LeaveRequestId);
        E.Actual($"Status = {row.Status}; DecidedBy = {row.DecidedByPersonId}; DecidedAt = {row.DecidedAt}");
        Assert.Equal("Approved", row.Status);
        Assert.Equal(Ut.Hanh, row.DecidedByPersonId);
        Assert.Equal(UtEnv.Nov10, row.DecidedAt);
    }

    [UtFact("UTC027", A, "Chủ nhiệm 7A1 duyệt → 403")]
    public Task UTC027() => Fails(Ut.Huy, "Pending", "huyhacb100017 (homeroom of 7A1)", 403, Par.Homeroom);

    [UtFact("UTC028", A, "Đơn đã duyệt → 400")]
    public Task UTC028() => Fails(Ut.Hanh, "Approved", "hanhhbcb100023 (homeroom of 8A1)", 400, "Chỉ có thể duyệt đơn xin nghỉ ở trạng thái Chờ phê duyệt.");

    [UtFact("UTC029", A, "Đơn đã rút → 400")]
    public Task UTC029() => Fails(Ut.Hanh, "Withdrawn", "hanhhbcb100023 (homeroom of 8A1)", 400, "Chỉ có thể duyệt đơn xin nghỉ ở trạng thái Chờ phê duyệt.");

    [UtFact("UTC030", A, "Đơn không tồn tại → 404")]
    public async Task UTC030()
    {
        E.Case("N/A", "caller = hanhhbcb100023, leaveRequestId = 999999", "404 \"Không tìm thấy đơn xin nghỉ.\"");
        await using var env = await Par.EnvAsync(UtEnv.Nov10, Ut.Hanh);
        await E.ThrowsAsync(404, "Không tìm thấy đơn xin nghỉ.", () => env.Get<HomeroomLeaveService>().ApproveAsync(999999));
    }
}

[Trait("Module", "PAR")]
[Trait("Function", "HomeroomLeaveService.RejectAsync")]
public class F05_HomeroomLeaveService_RejectAsync(ITestOutputHelper output) : UtTest(output)
{
    private async Task Fails(int caller, string status, string? note, string label, int code, string expected)
    {
        E.Case(Par.LeavePre, $"decisionNote = {UtEvidence.Format(note)}, leave status = {status}, caller = {label}", $"{code} \"{expected}\"");
        await using var env = await Par.EnvAsync(UtEnv.Nov10, caller);
        var l = await Par.LeaveAsync(env, status);
        await E.ThrowsAsync(code, expected, () => env.Get<HomeroomLeaveService>().RejectAsync(l.LeaveRequestId, new DecideLeaveRequestDto(note)));
    }

    [UtFact("UTC031", N, "Từ chối có lý do (có khoảng trắng) → Rejected, lý do đã trim")]
    public async Task UTC031()
    {
        E.Case(Par.LeavePre, "decisionNote = \"  Không đủ lý do  \", leave status = Pending, caller = hanhhbcb100023",
            "Status = Rejected; DecisionNote = \"Không đủ lý do\"; DecidedBy = hanhhbcb100023");
        await using var env = await Par.EnvAsync(UtEnv.Nov10, Ut.Hanh);
        var l = await Par.LeaveAsync(env);
        await E.SucceedsAsync(() => env.Get<HomeroomLeaveService>().RejectAsync(l.LeaveRequestId, new DecideLeaveRequestDto("  Không đủ lý do  ")));
        var row = await Par.ReloadAsync(env, l.LeaveRequestId);
        E.Actual($"Status = {row.Status}; DecisionNote = \"{row.DecisionNote}\"; DecidedBy = {row.DecidedByPersonId}");
        Assert.Equal("Rejected", row.Status);
        Assert.Equal("Không đủ lý do", row.DecisionNote);
        Assert.Equal(Ut.Hanh, row.DecidedByPersonId);
    }

    [UtFact("UTC032", A, "Lý do trống → 400")]
    public Task UTC032() => Fails(Ut.Hanh, "Pending", "   ", "hanhhbcb100023 (homeroom of 8A1)", 400, "Vui lòng nhập lý do từ chối đơn xin nghỉ.");

    [UtFact("UTC033", A, "Đơn đã duyệt → 400")]
    public Task UTC033() => Fails(Ut.Hanh, "Approved", "  Không đủ lý do  ", "hanhhbcb100023 (homeroom of 8A1)", 400,
        "Chỉ có thể từ chối đơn xin nghỉ ở trạng thái Chờ phê duyệt.");

    [UtFact("UTC034", A, "Không phải chủ nhiệm 8A1 → 403")]
    public Task UTC034() => Fails(Ut.Huy, "Pending", "  Không đủ lý do  ", "huyhacb100017 (not homeroom of 8A1)", 403, Par.Homeroom);

    // Bổ sung 13/12/2026: lý do từ chối tối đa 255 ký tự như cột DecisionNote (PAR-01, commit de31196).
    [UtFact("UTC073", B, "Lý do từ chối đúng 255 ký tự → Rejected")]
    public async Task UTC073()
    {
        E.Case(Par.LeavePre, "decisionNote = \"x\" × 255, leave status = Pending, caller = hanhhbcb100023",
            "Status = Rejected; DecisionNote length = 255");
        await using var env = await Par.EnvAsync(UtEnv.Nov10, Ut.Hanh);
        var l = await Par.LeaveAsync(env);
        await E.SucceedsAsync(() => env.Get<HomeroomLeaveService>().RejectAsync(l.LeaveRequestId, new DecideLeaveRequestDto(new string('x', 255))));
        var row = await Par.ReloadAsync(env, l.LeaveRequestId);
        E.Actual($"Status = {row.Status}; DecisionNote length = {row.DecisionNote?.Length}");
        Assert.Equal("Rejected", row.Status);
        Assert.Equal(255, row.DecisionNote?.Length);
    }

    [UtFact("UTC074", B, "Lý do từ chối 256 ký tự → 400")]
    public async Task UTC074()
    {
        const string expected = "Lý do từ chối tối đa 255 ký tự. Rút gọn rồi lưu lại.";
        E.Case(Par.LeavePre, "decisionNote = \"x\" × 256, leave status = Pending, caller = hanhhbcb100023 (homeroom of 8A1)", $"400 \"{expected}\"");
        await using var env = await Par.EnvAsync(UtEnv.Nov10, Ut.Hanh);
        var l = await Par.LeaveAsync(env);
        await E.ThrowsAsync(400, expected, () => env.Get<HomeroomLeaveService>().RejectAsync(l.LeaveRequestId, new DecideLeaveRequestDto(new string('x', 256))));
    }
}

[Trait("Module", "PAR")]
[Trait("Function", "ConversationAccess.IsParticipant")]
public class F06_ConversationAccess_IsParticipant(ITestOutputHelper output) : UtTest(output)
{
    private const string Pre = "Conversation: parent = 15 (quangmmph100068, Mai Minh Quang), staff = 5 (hanhhbcb100023, Hồ Bích Hạnh)";

    private void Check(string type, int person, bool expected)
    {
        E.Case(Pre, $"accountType = {type}, personId = {person}", $"Return: {expected}");
        var r = E.Returns(() => ConversationAccess.IsParticipant(type, person, Ut.QuangMm, Ut.Hanh));
        Assert.Equal(expected, r);
    }

    [UtFact("UTC035", N, "Phụ huynh của hội thoại → true")]
    public void UTC035() => Check(AccountTypes.Parent, Ut.QuangMm, true);

    [UtFact("UTC036", N, "Giáo viên của hội thoại → true")]
    public void UTC036() => Check(AccountTypes.Teacher, Ut.Hanh, true);

    [UtFact("UTC037", A, "Phụ huynh khác (99) → false")]
    public void UTC037() => Check(AccountTypes.Parent, 99, false);

    [UtFact("UTC038", A, "Giáo viên khác (99) → false")]
    public void UTC038() => Check(AccountTypes.Teacher, 99, false);

    [UtFact("UTC039", B, "Loại Parent nhưng id của giáo viên → false")]
    public void UTC039() => Check(AccountTypes.Parent, Ut.Hanh, false);

    [UtFact("UTC040", A, "School Admin → false")]
    public void UTC040() => Check(AccountTypes.SchoolAdmin, Ut.Hanh, false);
}

[Trait("Module", "PAR")]
[Trait("Function", "ConversationService.CreateOrGetConversationAsync")]
public class F07_ConversationService_CreateOrGetConversationAsync(ITestOutputHelper output) : UtTest(output)
{
    private const string Pre = "datmxhs100067 (8A1) linked to quangmmph100068; homeroom 8A1 = hanhhbcb100023; published timetable (demo): tuannmcb100018 teaches KHTN in 8A1; huyhacb100017 does not teach 8A1";

    private static async Task<UtEnv> EnvAsync(int caller) => await Par.EnvAsync(UtEnv.Nov10, caller);

    private async Task<int> Creates(UtEnv env, CreateConversationDto dto)
    {
        var id = await E.ReturnsAsync(() => env.Fresh<ConversationService>().CreateOrGetConversationAsync(dto));
        Assert.True(id > 0);
        return id;
    }

    private async Task Fails(int caller, CreateConversationDto dto, string input, int code, string expected)
    {
        E.Case(Pre, input, $"{code} \"{expected}\"");
        await using var env = await EnvAsync(caller);
        await E.ThrowsAsync(code, expected, () => env.Get<ConversationService>().CreateOrGetConversationAsync(dto));
    }

    [UtFact("UTC041", N, "Phụ huynh mở hội thoại với chủ nhiệm → tạo, trả id")]
    public async Task UTC041()
    {
        E.Case(Pre, "caller = quangmmph100068, staffId = 23 (hanhhbcb100023), studentId = 67", "Conversation id returned (created)");
        await using var env = await EnvAsync(Ut.QuangMm);
        await Creates(env, new(Ut.Dat, Ut.Hanh, null));
    }

    [UtFact("UTC042", B, "Gọi lần hai → trả cùng id, không tạo trùng")]
    public async Task UTC042()
    {
        E.Case(Pre, "caller = quangmmph100068, staffId = 23, studentId = 67 (called twice)", "Second call returns the same id (no duplicate)");
        await using var env = await EnvAsync(Ut.QuangMm);
        var first = await Creates(env, new(Ut.Dat, Ut.Hanh, null));
        var second = await Creates(env, new(Ut.Dat, Ut.Hanh, null));
        await using var db = env.NewDb();
        Assert.Equal(first, second);
        Assert.Equal(1, await db.Conversation.CountAsync(c => c.ParentId == Ut.QuangMm && c.StaffId == Ut.Hanh && c.StudentId == Ut.Dat));
    }

    [UtFact("UTC043", N, "Phụ huynh mở hội thoại với giáo viên bộ môn → tạo, trả id")]
    public async Task UTC043()
    {
        E.Case(Pre, "caller = quangmmph100068, staffId = 18 (tuannmcb100018), studentId = 67", "Conversation id returned (created)");
        await using var env = await EnvAsync(Ut.QuangMm);
        await Creates(env, new(Ut.Dat, Ut.Tuan, null));
    }

    [UtFact("UTC044", A, "Giáo viên không dạy 8A1 → 400")]
    public Task UTC044() => Fails(Ut.QuangMm, new(Ut.Dat, Ut.Huy, null), "caller = quangmmph100068, staffId = 17 (huyhacb100017), studentId = 67",
        400, "Quan hệ giảng dạy không hợp lệ hoặc đã kết thúc.");

    [UtFact("UTC045", A, "Thiếu staffId → 400")]
    public Task UTC045() => Fails(Ut.QuangMm, new(Ut.Dat, null, null), "caller = quangmmph100068, staffId = null (missing)", 400, "Vui lòng chọn giáo viên.");

    [UtFact("UTC046", N, "Giáo viên mở hội thoại với phụ huynh → tạo; gọi lại trả cùng id")]
    public async Task UTC046()
    {
        E.Case(Pre, "caller = hanhhbcb100023, parentId = 68 (quangmmph100068), studentId = 67", "Conversation id returned (created); Second call returns the same id (no duplicate)");
        await using var env = await EnvAsync(Ut.Hanh);
        var first = await Creates(env, new(Ut.Dat, null, Ut.QuangMm));
        var second = await Creates(env, new(Ut.Dat, null, Ut.QuangMm));
        Assert.Equal(first, second);
    }

    [UtFact("UTC047", A, "Thiếu parentId → 400")]
    public Task UTC047() => Fails(Ut.Hanh, new(Ut.Dat, null, null), "caller = hanhhbcb100023, parentId = null (missing)", 400, "Vui lòng chọn phụ huynh.");

    [UtFact("UTC048", A, "Học sinh dùng hộp thư → 403")]
    public Task UTC048() => Fails(Ut.Dat, new(Ut.Dat, Ut.Hanh, null), "caller = datmxhs100067 (student), staffId = 23, studentId = 67",
        403, "Chỉ giáo viên và phụ huynh được truy cập hộp thư.");
}

[Trait("Module", "PAR")]
[Trait("Function", "ConversationService.SendMessageAsync")]
public class F08_ConversationService_SendMessageAsync(ITestOutputHelper output) : UtTest(output)
{
    private const string Pre = "Conversation quangmmph100068 (Mai Minh Quang) – hanhhbcb100023 (Hồ Bích Hạnh) about datmxhs100067 (Mai Xuân Đạt)";

    private static async Task<(UtEnv, Conversation)> ArrangeAsync(int caller, bool unlink = false)
    {
        var env = await Par.EnvAsync(UtEnv.Nov10, caller);
        Conversation c = null!;
        await env.ArrangeAsync(async db =>
        {
            c = new Conversation { ParentId = Ut.QuangMm, StaffId = Ut.Hanh, StudentId = Ut.Dat, CreatedAt = UtArrange.Created };
            db.Conversation.Add(c);
            if (unlink) db.ParentStudentLink.Remove(await db.ParentStudentLink.FirstAsync(l => l.ParentId == Ut.QuangMm && l.StudentId == Ut.Dat));
        });
        return (env, c);
    }

    private async Task Sends(int caller, string content, string callerLabel, string contentLabel, bool notify = true)
    {
        E.Case(Pre, $"caller = {callerLabel}, content = {contentLabel}",
            "Message saved (trimmed); LastMessageAt = now" + (notify ? "; Receiver gets a MessageReceived notification" : ""));
        var (env, c) = await ArrangeAsync(caller);
        await using var _ = env;
        await E.ReturnsAsync(() => env.Get<ConversationService>().SendMessageAsync(c.ConversationId, content));
        await using var db = env.NewDb();
        var m = await db.Message.SingleAsync(x => x.ConversationId == c.ConversationId);
        var conv = await db.Conversation.FirstAsync(x => x.ConversationId == c.ConversationId);
        var receiver = caller == Ut.QuangMm ? Ut.Hanh : Ut.QuangMm;
        var notified = await db.Notification.AnyAsync(n => n.RecipientPersonId == receiver && n.NotificationType == NotificationTypes.MessageReceived);
        E.Actual($"Saved content length = {m.Content.Length}; LastMessageAt = {conv.LastMessageAt}; receiver notified = {notified}");
        Assert.Equal(content.Trim(), m.Content);
        Assert.Equal(UtEnv.Nov10, conv.LastMessageAt);
        if (notify) Assert.True(notified);
    }

    private async Task Fails(int caller, string content, string label, int code, string expected, bool unlink = false, string pre = Pre, int? id = null)
    {
        E.Case(pre, label, $"{code} \"{expected}\"");
        var (env, c) = await ArrangeAsync(caller, unlink);
        await using var _ = env;
        await E.ThrowsAsync(code, expected, () => env.Get<ConversationService>().SendMessageAsync(id ?? c.ConversationId, content));
    }

    [UtFact("UTC049", N, "Phụ huynh gửi \"  Chào cô  \" → lưu đã trim, báo người nhận")]
    public Task UTC049() => Sends(Ut.QuangMm, "  Chào cô  ", "quangmmph100068", "\"  Chào cô  \"");

    [UtFact("UTC050", N, "Giáo viên gửi → lưu đã trim, báo người nhận")]
    public Task UTC050() => Sends(Ut.Hanh, "  Chào cô  ", "hanhhbcb100023", "\"  Chào cô  \"");

    [UtFact("UTC051", A, "Nội dung trống → 400")]
    public Task UTC051() => Fails(Ut.QuangMm, "   ", "caller = quangmmph100068, content = blank", 400, "Nội dung tin nhắn không được để trống.");

    [UtFact("UTC052", B, "Nội dung 2000 ký tự → lưu")]
    public Task UTC052() => Sends(Ut.QuangMm, new string('x', 2000), "quangmmph100068", "2000 chars", notify: false);

    [UtFact("UTC053", B, "Nội dung 2001 ký tự → 400")]
    public Task UTC053() => Fails(Ut.QuangMm, new string('x', 2001), "caller = quangmmph100068, content = 2001 chars", 400, "Nội dung tin nhắn không được vượt quá 2.000 ký tự.");

    [UtFact("UTC054", A, "Giáo viên không thuộc hội thoại → 403")]
    public Task UTC054() => Fails(Ut.Huy, "  Chào cô  ", "caller = huyhacb100017 (not a member)", 403, "Bạn không phải thành viên của cuộc hội thoại này.");

    [UtFact("UTC055", A, "Hội thoại không tồn tại → 404")]
    public Task UTC055() => Fails(Ut.QuangMm, "  Chào cô  ", "caller = quangmmph100068, conversationId = 999999", 404, "Không tìm thấy cuộc hội thoại.", pre: "N/A", id: 999999);

    [UtFact("UTC056", A, "Liên kết phụ huynh – học sinh đã bỏ → 400 chỉ đọc")]
    public Task UTC056() => Fails(Ut.QuangMm, "  Chào cô  ", "caller = quangmmph100068, content = \"  Chào cô  \"", 400,
        "Quan hệ giảng dạy đã kết thúc. Hộp thư đã chuyển sang chế độ chỉ đọc.", unlink: true,
        pre: Pre + " / Parent–student link quangmmph100068 – datmxhs100067 removed (relationship over)");
}

[Trait("Module", "PAR")]
[Trait("Function", "LeaveScope.Validate")]
public class F09_LeaveScope_Validate(ITestOutputHelper output) : UtTest(output)
{
    private const string Pre = "Today = 23/11/2026; active slots 1–10 (Morning 1–5 = 1–5, Afternoon 1–5 = 6–10); slot 11 exists but inactive";
    private static readonly DateOnly Today = new(2026, 11, 23);
    private static readonly List<LeaveSlot> Slots = Enumerable.Range(1, 11)
        .Select(i => new LeaveSlot(i, i <= 5 ? "Morning" : "Afternoon", (byte)(i <= 5 ? i : i - 5), i <= 10)).ToList();

    private static string Input(DateOnly from, DateOnly to, int[]? slots) =>
        $"from = {from:dd/MM}, to = {to:dd/MM}, slotIds = {(slots is null ? "null" : $"[{string.Join(", ", slots)}]")}";

    private void Ok(DateOnly from, DateOnly to, int[]? slots, int[] expected)
    {
        E.Case(Pre, Input(from, to, slots), $"Return: [{string.Join(", ", expected)}]{(expected.Length == 0 ? " (all day)" : "")}");
        var r = E.Returns(() => LeaveScope.Validate(from, to, slots, Today, Slots));
        Assert.Equal(expected, r);
    }

    private void Fails(DateOnly from, DateOnly to, int[]? slots, string expected)
    {
        E.Case(Pre, Input(from, to, slots), $"400 \"{expected}\"");
        E.Throws(400, expected, () => LeaveScope.Validate(from, to, slots, Today, Slots));
    }

    [UtFact("UTC057", N, "Cả ngày 24/11 → 25/11 → danh sách rỗng (cả ngày)")]
    public void UTC057() => Ok(Today.AddDays(1), Today.AddDays(2), null, []);

    [UtFact("UTC058", N, "Một ngày, khung [3, 1, 3] → sắp xếp, bỏ trùng [1, 3]")]
    public void UTC058() => Ok(Today.AddDays(1), Today.AddDays(1), [3, 1, 3], [1, 3]);

    [UtFact("UTC059", B, "Từ hôm nay → hợp lệ")]
    public void UTC059() => Ok(Today, Today, [], []);

    [UtFact("UTC060", B, "Từ hôm qua → 400")]
    public void UTC060() => Fails(Today.AddDays(-1), Today, null, "Chỉ xin nghỉ từ hôm nay trở đi.");

    [UtFact("UTC061", A, "Đến ngày trước từ ngày → 400")]
    public void UTC061() => Fails(Today.AddDays(2), Today.AddDays(1), null, "Ngày kết thúc phải từ ngày bắt đầu trở đi.");

    [UtFact("UTC062", A, "Chọn khung khi nghỉ hai ngày → 400")]
    public void UTC062() => Fails(Today.AddDays(1), Today.AddDays(2), [1], "Nghỉ theo buổi hoặc theo tiết chỉ chọn một ngày. Nghỉ nhiều ngày thì xin cả ngày.");

    [UtFact("UTC063", B, "Khung 11 đã ngừng dùng → 400")]
    public void UTC063() => Fails(Today.AddDays(1), Today.AddDays(1), [10, 11], "Có tiết không tồn tại hoặc đã ngừng dùng.");

    [UtFact("UTC064", B, "Khung 10 (chiều tiết 5, khung cuối còn dùng) → hợp lệ")]
    public void UTC064() => Ok(Today.AddDays(1), Today.AddDays(1), [10], [10]);
}

[Trait("Module", "PAR")]
[Trait("Function", "WeeklyReportService.GetValidWeeksAsync")]
public class F10_WeeklyReportService_GetValidWeeksAsync(ITestOutputHelper output) : UtTest(output)
{
    private const string Year = "Current year 2026-2027: 05/09/2026 – 31/05/2027 (week 1 = 31/08)";

    private async Task<IReadOnlyList<ReportWeekDto>> Weeks(int student, string pre, string expected, Action<MsmsDbContext>? arrange = null)
    {
        E.Case(pre, $"studentId = {student}", expected);
        await using var env = await Par.EnvAsync(UtEnv.Nov23, Ut.Oanh);
        if (arrange is not null) await env.ArrangeAsync(arrange);
        var r = await E.ReturnsAsync(async () => (IReadOnlyList<ReportWeekDto>)
            (await env.Get<WeeklyReportService>().GetValidWeeksAsync(student)).ToList());
        E.Actual($"Weeks = {r.Count}; first = {r.FirstOrDefault()?.Label}; last = {r.LastOrDefault()?.Label}; current = {r.FirstOrDefault(w => w.IsCurrent)?.Label ?? "none"}");
        return r;
    }

    [UtFact("UTC065", N, "Ghi danh cả năm → 40 tuần, tuần hiện tại là Tuần 13")]
    public async Task UTC065()
    {
        var r = await Weeks(Ut.Thang, Year + " / thangtvhs100034 enrolled in 6A1 from 05/09/2026, open",
            "40 weeks (31/08/2026 – 06/06/2027), current = \"Tuần 13 (23/11 - 29/11)\"");
        Assert.Equal(40, r.Count);
        Assert.Equal(new DateOnly(2026, 8, 31), r[0].WeekStart);
        Assert.Equal(new DateOnly(2027, 6, 6), r[^1].WeekEnd);
        Assert.Equal("Tuần 13 (23/11 - 29/11)", r.Single(w => w.IsCurrent).Label);
    }

    [UtFact("UTC066", B, "Ghi danh từ 25/11 → 28 tuần, bắt đầu tuần 13")]
    public async Task UTC066()
    {
        var r = await Weeks(Ut.Hieu, Year + " / hieunqhs100038 enrolled in 6A1 from 25/11/2026 (test data)", "28 weeks, first = week 13 (23/11)",
            db => db.Enrollment.First(e => e.StudentId == Ut.Hieu).StartDate = new DateOnly(2026, 11, 25));
        Assert.Equal(28, r.Count);
        Assert.Equal(13, r[0].WeekNumber);
        Assert.Equal(new DateOnly(2026, 11, 23), r[0].WeekStart);
    }

    [UtFact("UTC067", B, "Ghi danh kết thúc 15/10 → 7 tuần, không có tuần hiện tại")]
    public async Task UTC067()
    {
        var r = await Weeks(Ut.ThaoVh, Year + " / thaovhhs100040's enrollment ended 15/10/2026 (test data)", "7 weeks (week 1 – week 7, 12/10), no current week",
            db => db.Enrollment.First(e => e.StudentId == Ut.ThaoVh).EndDate = new DateOnly(2026, 10, 15));
        Assert.Equal(7, r.Count);
        Assert.Equal(new DateOnly(2026, 10, 12), r[^1].WeekStart);
        Assert.DoesNotContain(r, w => w.IsCurrent);
    }

    [UtFact("UTC068", A, "Chưa có ghi danh → danh sách rỗng")]
    public async Task UTC068()
    {
        var r = await Weeks(Ut.Thu, Year + " / thutths100056 has no enrollment (test data)", "[] (empty list)",
            db => db.Enrollment.RemoveRange(db.Enrollment.Where(e => e.StudentId == Ut.Thu)));
        Assert.Empty(r);
    }

    [UtFact("UTC069", A, "Không có năm học hiện hành → 400")]
    public async Task UTC069()
    {
        E.Case("No academic year marked current", "studentId = 34", "400 \"Chưa có năm học hiện hành.\"");
        await using var env = await Par.EnvAsync(UtEnv.Nov23, Ut.Oanh);
        await env.ArrangeAsync(db => db.AcademicYear.First().IsCurrent = false);
        await E.ThrowsAsync(400, "Chưa có năm học hiện hành.", () => env.Get<WeeklyReportService>().GetValidWeeksAsync(Ut.Thang));
    }
}
