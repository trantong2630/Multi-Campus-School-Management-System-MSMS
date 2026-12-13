using Microsoft.EntityFrameworkCore;
using MSMS.Api.Common.Audit;
using MSMS.Api.Common.Auth;
using MSMS.Api.Common.Rules;
using MSMS.Api.Data.Entities;
using MSMS.Api.Modules.Scd.Dtos;
using MSMS.Api.Modules.Scd.Services;
using MSMS.Tests.UnitTest.Infrastructure;
using Xunit.Abstractions;
using static MSMS.Tests.UnitTest.Infrastructure.UtType;

// Report-5.1 Unit Test, sheet SCD. Clock cố định 10/11/2026 09:00 (hàm bổ sung 23/11/2026 09:00).
namespace MSMS.Tests.UnitTest.SCD;

internal static class Scd
{
    public const string Vice = "Caller = landtcb100003 (Đinh Thùy Lan, Vice Principal leading campus PH1)";
    public const string Head = "Caller = tuannmcb100018 (Ngô Minh Tuấn), current head of Tổ KHTN; trangptcb100019 (Phạm Thùy Trang) belongs to this department";
    public const string Locked = "Chỉ hiệu phó đang phụ trách phân hiệu này...";
    public const string HeadOnly = "Chỉ tổ trưởng đang giữ trách nhiệm mới dùng được chức năng này.";
    public const string DeleteHeadOnly = "Chỉ tổ trưởng đương nhiệm của tổ giáo viên vắng mới xóa được khai báo.";
    public const string Ended = "Tiết đã kết thúc nên bị khóa...";

    public static async Task<UtEnv> EnvAsync(DateTime now, int caller)
    {
        var env = await UtEnv.CreateAsync(now);
        env.As(caller);
        return env;
    }

    public static Task LockAccountAsync(UtEnv env, int id) =>
        env.ArrangeAsync(async db => (await db.Account.FirstAsync(a => a.AccountId == id)).Status = AccountStatuses.Locked);

    public static async Task<TeachingSession> SessionAsync(UtEnv env, long id)
    {
        await using var db = env.NewDb();
        return await db.TeachingSession.AsNoTracking().FirstAsync(s => s.SessionId == id);
    }

    public static async Task<int> AuditAsync(UtEnv env, string action)
    {
        await using var db = env.NewDb();
        return await db.AuditLog.CountAsync(l => l.Action == action);
    }

    public static string Show(TeachingSession s) =>
        $"Status = {s.Status}, Source = {s.Source}, TeacherId = {s.TeacherId?.ToString() ?? "null"}, ChangeNote = \"{s.ChangeNote}\"";
}

[Trait("Module", "SCD")]
[Trait("Function", "SessionLockRules.HasEnded")]
public class F01_SessionLockRules_HasEnded(ITestOutputHelper output) : UtTest(output)
{
    private const string Pre = "Now = 10/11/2026 09:00; slot Morning 1 = 07:00–07:45, slot Morning 4 = 09:45–10:30";
    private static readonly PeriodSlot M1 = new() { SessionOfDay = "Morning", PeriodNo = 1, StartTime = new(7, 0), EndTime = new(7, 45) };
    private static readonly PeriodSlot M4 = new() { SessionOfDay = "Morning", PeriodNo = 4, StartTime = new(9, 45), EndTime = new(10, 30) };

    private void Check(DateTime now, DateOnly date, PeriodSlot slot, string input, bool expected)
    {
        E.Case(Pre, input, $"Return: {expected} ({(expected ? "lesson over / locked" : "still editable")})");
        var r = E.Returns(() => SessionLockRules.HasEnded(new UtClock(now), date, slot.EndTime));
        Assert.Equal(expected, r);
    }

    private static readonly DateTime Now = UtEnv.Nov10;
    private static readonly DateOnly Today = DateOnly.FromDateTime(Now);

    [UtFact("UTC001", N, "Tiết hôm qua (chưa tới giờ trong ngày) → đã kết thúc")]
    public void UTC001() => Check(Now, Today.AddDays(-1), M4, "date = yesterday (09/11), slot = Morning 4 (09:45)", true);

    [UtFact("UTC002", N, "Tiết ngày mai (giờ đã qua trong ngày) → chưa kết thúc")]
    public void UTC002() => Check(Now, Today.AddDays(1), M1, "date = tomorrow (11/11), slot = Morning 1 (ends 07:45 < 09:00)", false);

    [UtFact("UTC003", N, "Hôm nay, tiết đã qua giờ → đã kết thúc")]
    public void UTC003() => Check(Now, Today, M1, "date = today (10/11), slot = Morning 1 (ends 07:45 < 09:00)", true);

    [UtFact("UTC004", B, "Hôm nay, now = đúng giờ kết thúc 07:45 → đã kết thúc")]
    public void UTC004() => Check(Now.Date.AddHours(7).AddMinutes(45), Today, M1, "date = today, now = 07:45 (= end time)", true);

    [UtFact("UTC005", B, "Hôm nay, now = 07:44 (trước giờ kết thúc 1 phút) → chưa kết thúc")]
    public void UTC005() => Check(Now.Date.AddHours(7).AddMinutes(44), Today, M1, "date = today, now = 07:44", false);

    [UtFact("UTC006", N, "Hôm nay, tiết chưa bắt đầu → chưa kết thúc")]
    public void UTC006() => Check(Now, Today, M4, "date = today (10/11), slot = Morning 4 (09:45)", false);
}

[Trait("Module", "SCD")]
[Trait("Function", "ScheduleAdjustmentService.CancelAsync")]
public class F02_ScheduleAdjustmentService_CancelAsync(ITestOutputHelper output) : UtTest(output)
{
    private static readonly DateOnly Today = DateOnly.FromDateTime(UtEnv.Nov10);
    private const string Lesson = "Lesson 8A1 Scheduled today, slot ends 17:45 (not over)";

    /// <summary>Tiết Toán 8A1 hôm nay của Hồ Bích Hạnh (có email).</summary>
    private static async Task<(UtEnv, TeachingSession)> ArrangeAsync(int caller = Ut.Lan, int slot = 10, string status = "Scheduled",
        bool marked = false, DateTime? now = null)
    {
        var env = await Scd.EnvAsync(now ?? UtEnv.Nov10, caller);
        TeachingSession s = null!;
        await env.ArrangeAsync(db =>
        {
            s = db.Lesson(Ut.C8A1, Ut.Toan, Ut.Hanh, Today, slot, status);
            if (marked) db.Mark(s, Ut.Dat, "Present", Ut.Hanh);
        });
        return (env, s);
    }

    private async Task Cancels(UtEnv env, TeachingSession lesson, bool full)
    {
        var r = await E.ReturnsAsync(() => env.Get<ScheduleAdjustmentService>().CancelAsync(lesson.SessionId));
        var s = await Scd.SessionAsync(env, lesson.SessionId);
        E.Actual(Scd.Show(s));
        Assert.Equal("Cancelled", s.Status);
        Assert.Equal("Manual", s.Source);
        Assert.Equal("Hủy tiết", s.ChangeNote);
        if (!full) return;
        Assert.True(r.NotifiedCount > 0);
        var mails = await env.Email.WaitAsync(1);
        E.Actual("E-mails", mails.Select(m => $"{m.To}: {m.Subject}"));
        Assert.Contains(mails, m => m.To == "hanhhb01@msms-demo.vn" && m.Subject.StartsWith("[MSMS] Tiết đã hủy: "));
        Assert.Equal(1, await Scd.AuditAsync(env, AuditActions.CancelSession));
    }

    private async Task Fails(UtEnv env, long id, int status, string expected) =>
        await E.ThrowsAsync(status, expected, () => env.Get<ScheduleAdjustmentService>().CancelAsync(id));

    [UtFact("UTC007", N, "Hủy tiết chưa kết thúc → Cancelled, báo GV và học sinh, email GV, ghi Audit")]
    public async Task UTC007()
    {
        E.Case(Scd.Vice + " / " + Lesson, "sessionId = id of the lesson, now = 09:00",
            "Status = Cancelled, Source = Manual, ChangeNote = \"Hủy tiết\"; Notified > 0; E-mail \"[MSMS] Tiết đã hủy: ...\"; Audit Log \"Hủy tiết\"");
        var (env, s) = await ArrangeAsync();
        await using var _ = env;
        await Cancels(env, s, full: true);
    }

    [UtFact("UTC008", A, "Tiết Chờ xử lý → 400")]
    public async Task UTC008()
    {
        E.Case(Scd.Vice + " / Lesson status Pending", "sessionId = id of the lesson, now = 09:00", "400 \"Tiết đang Chờ xử lý...\"");
        var (env, s) = await ArrangeAsync(status: "Pending");
        await using var _ = env;
        await Fails(env, s.SessionId, 400, "Tiết đang Chờ xử lý...");
    }

    [UtFact("UTC009", A, "Tiết đã hủy → 400")]
    public async Task UTC009()
    {
        E.Case(Scd.Vice + " / Lesson already Cancelled", "sessionId = id of the lesson, now = 09:00", "400 \"Tiết này đã hủy rồi.\"");
        var (env, s) = await ArrangeAsync(status: "Cancelled");
        await using var _ = env;
        await Fails(env, s.SessionId, 400, "Tiết này đã hủy rồi.");
    }

    [UtFact("UTC010", A, "Tiết 1 hôm nay đã kết thúc (now 09:00) → 400 bị khóa")]
    public async Task UTC010()
    {
        E.Case(Scd.Vice + " / Lesson today slot 1 (07:00–07:45)", "now = 09:00", "400 \"Tiết đã kết thúc nên bị khóa...\"");
        var (env, s) = await ArrangeAsync(slot: Ut.Morning(1));
        await using var _ = env;
        await Fails(env, s.SessionId, 400, Scd.Ended);
    }

    [UtFact("UTC011", B, "Tiết 1, now = 07:45 → 400 bị khóa")]
    public async Task UTC011()
    {
        E.Case(Scd.Vice + " / Lesson today slot 1 (07:00–07:45)", "now = 07:45", "400 \"Tiết đã kết thúc nên bị khóa...\"");
        var (env, s) = await ArrangeAsync(slot: Ut.Morning(1), now: UtEnv.Nov10.Date.AddHours(7).AddMinutes(45));
        await using var _ = env;
        await Fails(env, s.SessionId, 400, Scd.Ended);
    }

    [UtFact("UTC012", B, "Tiết 1, now = 07:44 → hủy được")]
    public async Task UTC012()
    {
        E.Case(Scd.Vice + " / Lesson today slot 1 (07:00–07:45)", "now = 07:44", "Status = Cancelled, Source = Manual, ChangeNote = \"Hủy tiết\"");
        var (env, s) = await ArrangeAsync(slot: Ut.Morning(1), now: UtEnv.Nov10.Date.AddHours(7).AddMinutes(44));
        await using var _ = env;
        await Cancels(env, s, full: false);
    }

    [UtFact("UTC013", A, "Tiết đã có điểm danh → 400 bị khóa")]
    public async Task UTC013()
    {
        E.Case(Scd.Vice + " / " + Lesson + " / Lesson already has attendance", "now = 09:00", "400 \"Tiết đã có điểm danh nên bị khóa...\"");
        var (env, s) = await ArrangeAsync(marked: true);
        await using var _ = env;
        await Fails(env, s.SessionId, 400, "Tiết đã có điểm danh nên bị khóa...");
    }

    [UtFact("UTC014", A, "Hiệu trưởng hủy tiết → 403")]
    public async Task UTC014()
    {
        E.Case(Lesson, "caller = trungpccb100002 (Phạm Công Trung, Principal)", "403 \"Chỉ hiệu phó đang phụ trách phân hiệu này...\"");
        var (env, s) = await ArrangeAsync(caller: Ut.Trung);
        await using var _ = env;
        await Fails(env, s.SessionId, 403, Scd.Locked);
    }

    [UtFact("UTC015", A, "Tiết không tồn tại → 404")]
    public async Task UTC015()
    {
        E.Case(Scd.Vice, "sessionId = 999999", "404 \"Không tìm thấy tiết.\"");
        await using var env = await Scd.EnvAsync(UtEnv.Nov10, Ut.Lan);
        await Fails(env, 999999, 404, "Không tìm thấy tiết.");
    }
}

[Trait("Module", "SCD")]
[Trait("Function", "ScheduleAdjustmentService.AddMakeUpAsync")]
public class F03_ScheduleAdjustmentService_AddMakeUpAsync(ITestOutputHelper output) : UtTest(output)
{
    private static readonly DateOnly Today = DateOnly.FromDateTime(UtEnv.Nov10);
    private static readonly int Slot = Ut.Afternoon(1);   // 13:30–14:15, chưa qua lúc 09:00

    private static MakeUpRequest Request(DateOnly date, int teacher = Ut.PhuongHt) => new(Ut.C7A1, date, Slot, Ut.Van, teacher);

    private async Task Adds(UtEnv env, DateOnly date, bool full)
    {
        var r = await E.ReturnsAsync(() => env.Get<ScheduleAdjustmentService>().AddMakeUpAsync(Request(date)));
        var s = await Scd.SessionAsync(env, r.SessionId);
        E.Actual(Scd.Show(s) + $", NotifiedCount = {r.NotifiedCount}");
        Assert.Equal("Scheduled", s.Status);
        Assert.Equal("Manual", s.Source);
        Assert.Equal("Tiết bù", s.ChangeNote);
        Assert.True(r.NotifiedCount > 0);
        if (!full) return;
        var mails = await env.Email.WaitAsync(1);
        E.Actual("E-mails", mails.Select(m => $"{m.To}: {m.Subject}"));
        Assert.Contains(mails, m => m.To == "phuonght01@msms-demo.vn" && m.Subject.StartsWith("[MSMS] Phân công dạy tiết bù: "));
        Assert.Equal(1, await Scd.AuditAsync(env, AuditActions.AddMakeUpSession));
    }

    private async Task Fails(UtEnv env, MakeUpRequest r, int status, string expected) =>
        await E.ThrowsAsync(status, expected, () => env.Get<ScheduleAdjustmentService>().AddMakeUpAsync(r));

    private static string Input(string date, string teacher = "9 (phuonghtcb100025, Hồ Thanh Phương, active Teacher)") =>
        $"class = 7A1, subject = Ngữ văn, slot = Afternoon 1, date = {date}, teacherId = {teacher}";

    [UtFact("UTC016", N, "Tiết bù ngày mai → tạo tiết, báo học sinh và GV, email GV, ghi Audit")]
    public async Task UTC016()
    {
        E.Case(Scd.Vice, Input("tomorrow 11/11 (Wed)"),
            "New lesson: Scheduled, Source Manual, ChangeNote \"Tiết bù\", students and teacher notified; E-mail \"[MSMS] Phân công dạy tiết bù: ...\"; Audit Log \"Thêm tiết bù\"");
        await using var env = await Scd.EnvAsync(UtEnv.Nov10, Ut.Lan);
        await Adds(env, Today.AddDays(1), full: true);
    }

    [UtFact("UTC017", B, "Tiết bù hôm nay → tạo tiết")]
    public async Task UTC017()
    {
        E.Case(Scd.Vice, Input("today 10/11"), "New lesson: Scheduled, Source Manual, ChangeNote \"Tiết bù\", students and teacher notified");
        await using var env = await Scd.EnvAsync(UtEnv.Nov10, Ut.Lan);
        await Adds(env, Today, full: false);
    }

    [UtFact("UTC018", A, "Ngày hôm qua → 400")]
    public async Task UTC018()
    {
        E.Case(Scd.Vice, Input("yesterday 09/11"), "400 \"Ngày tiết bù phải từ hôm nay trở đi.\"");
        await using var env = await Scd.EnvAsync(UtEnv.Nov10, Ut.Lan);
        await Fails(env, Request(Today.AddDays(-1)), 400, "Ngày tiết bù phải từ hôm nay trở đi.");
    }

    [UtFact("UTC019", A, "Chủ nhật 15/11 → 400")]
    public async Task UTC019()
    {
        E.Case(Scd.Vice, Input("15/11 (Sunday)"), "400 \"Chủ nhật không có tiết...\"");
        await using var env = await Scd.EnvAsync(UtEnv.Nov10, Ut.Lan);
        await Fails(env, Request(new DateOnly(2026, 11, 15)), 400, "Chủ nhật không có tiết...");
    }

    [UtFact("UTC020", B, "Giữa hai học kỳ 16/01/2027 → 400")]
    public async Task UTC020()
    {
        E.Case(Scd.Vice, Input("16/01/2027 (between semesters)"), "400 \"Ngày này nằm ngoài học kỳ của năm học...\"");
        await using var env = await Scd.EnvAsync(UtEnv.Nov10, Ut.Lan);
        await Fails(env, Request(new DateOnly(2027, 1, 16)), 400, "Ngày này nằm ngoài học kỳ của năm học...");
    }

    [UtFact("UTC021", A, "Ngày nghỉ 13/11 → 400")]
    public async Task UTC021()
    {
        E.Case(Scd.Vice + " / 13/11/2026 declared a school holiday", Input("13/11 (holiday)"), "400 \"Ngày này là ngày nghỉ của phân hiệu...\"");
        await using var env = await Scd.EnvAsync(UtEnv.Nov10, Ut.Lan);
        await env.ArrangeAsync(db => db.Holiday.Add(new Holiday { AcademicYearId = Ut.Year, HolidayDate = new DateOnly(2026, 11, 13),
            Reason = "Nghỉ kiểm thử", CreatedByPersonId = Ut.Admin, CreatedAt = UtArrange.Created }));
        await Fails(env, Request(new DateOnly(2026, 11, 13)), 400, "Ngày này là ngày nghỉ của phân hiệu...");
    }

    [UtFact("UTC022", A, "Lớp 7A1 đã có tiết cùng khung → 400")]
    public async Task UTC022()
    {
        E.Case(Scd.Vice + " / Class 7A1 has another lesson at the same date and slot", Input("tomorrow 11/11 (Wed)"),
            "400 \"Lớp đã có tiết cùng ngày ... cùng khung giờ này...\"");
        await using var env = await Scd.EnvAsync(UtEnv.Nov10, Ut.Lan);
        await env.ArrangeAsync(db => db.Lesson(Ut.C7A1, Ut.Tin, Ut.Huy, Today.AddDays(1), Slot));
        await Fails(env, Request(Today.AddDays(1)), 400, "Lớp đã có tiết cùng ngày ... cùng khung giờ này...");
    }

    [UtFact("UTC023", A, "Giáo viên đã dạy 6A1 cùng khung → 400")]
    public async Task UTC023()
    {
        E.Case(Scd.Vice + " / phuonghtcb100025 (Hồ Thanh Phương) already teaches 6A1 at the same date and slot", Input("tomorrow 11/11 (Wed)"),
            "400 \"... đã có tiết ở lớp ... cùng khung giờ. Chọn giáo viên khác.\"");
        await using var env = await Scd.EnvAsync(UtEnv.Nov10, Ut.Lan);
        await env.ArrangeAsync(db => db.Lesson(Ut.C6A1, Ut.Van, Ut.PhuongHt, Today.AddDays(1), Slot));
        await Fails(env, Request(Today.AddDays(1)), 400, "... đã có tiết ở lớp ... cùng khung giờ. Chọn giáo viên khác.");
    }

    [UtFact("UTC024", A, "Giáo viên bị khóa tài khoản → 400")]
    public async Task UTC024()
    {
        E.Case(Scd.Vice + " / Account tuannmcb100018 Locked for the test", Input("tomorrow 11/11 (Wed)", "7 (tuannmcb100018, account Locked)"),
            "400 \"Giáo viên ... không đủ điều kiện dạy...\"");
        await using var env = await Scd.EnvAsync(UtEnv.Nov10, Ut.Lan);
        await Scd.LockAccountAsync(env, Ut.Tuan);
        await Fails(env, Request(Today.AddDays(1), Ut.Tuan), 400, "Giáo viên ... không đủ điều kiện dạy...");
    }

    [UtFact("UTC025", A, "Hiệu trưởng thêm tiết bù → 403")]
    public async Task UTC025()
    {
        E.Case("N/A", "caller = trungpccb100002 (Phạm Công Trung, Principal), " + Input("tomorrow 11/11 (Wed)"),
            "403 \"Chỉ hiệu phó đang phụ trách phân hiệu này...\"");
        await using var env = await Scd.EnvAsync(UtEnv.Nov10, Ut.Trung);
        await Fails(env, Request(Today.AddDays(1)), 403, Scd.Locked);
    }

    [UtFact("UTC026", N, "Ngày 12/11 nghỉ buổi sáng, thêm tiết bù buổi chiều → tạo tiết")]
    public async Task UTC026()
    {
        E.Case(Scd.Vice + " / Test data: holiday on Thu 12/11/2026, morning only", Input("12/11 (Thu), slot Afternoon 1"),
            "New lesson: Scheduled, Source Manual, ChangeNote \"Tiết bù\" (the afternoon is still a school session)");
        await using var env = await Scd.EnvAsync(UtEnv.Nov10, Ut.Lan);
        await env.ArrangeAsync(db => db.Holiday.Add(new Holiday { AcademicYearId = Ut.Year, HolidayDate = Today.AddDays(2), SessionOfDay = "Morning", Reason = "Nghỉ nửa ngày", CreatedAt = UtArrange.Created }));
        await Adds(env, Today.AddDays(2), full: false);
    }

    [UtFact("UTC027", A, "Ngày 12/11 nghỉ buổi chiều, thêm tiết bù buổi chiều → 400")]
    public async Task UTC027()
    {
        E.Case(Scd.Vice + " / Test data: holiday on Thu 12/11/2026, afternoon only", Input("12/11 (Thu), slot Afternoon 1"),
            "400 \"Buổi chiều ngày này là buổi nghỉ của phân hiệu nên không có tiết. Chọn buổi còn lại hoặc ngày khác...\"");
        await using var env = await Scd.EnvAsync(UtEnv.Nov10, Ut.Lan);
        await env.ArrangeAsync(db => db.Holiday.Add(new Holiday { AcademicYearId = Ut.Year, HolidayDate = Today.AddDays(2), SessionOfDay = "Afternoon", Reason = "Nghỉ nửa ngày", CreatedAt = UtArrange.Created }));
        await Fails(env, Request(Today.AddDays(2)), 400, "Buổi chiều ngày này là buổi nghỉ của phân hiệu nên không có tiết. Chọn buổi còn lại hoặc ngày khác...");
    }

    [UtFact("UTC028", A, "Ngày 12/11 nghỉ cả ngày → 400")]
    public async Task UTC028()
    {
        E.Case(Scd.Vice + " / Test data: holiday on Thu 12/11/2026, whole day", Input("12/11 (Thu), slot Afternoon 1"),
            "400 \"Ngày này là ngày nghỉ của phân hiệu nên không có tiết. Chọn ngày học khác.\"");
        await using var env = await Scd.EnvAsync(UtEnv.Nov10, Ut.Lan);
        await env.ArrangeAsync(db => db.Holiday.Add(new Holiday { AcademicYearId = Ut.Year, HolidayDate = Today.AddDays(2), Reason = "Nghỉ", CreatedAt = UtArrange.Created }));
        await Fails(env, Request(Today.AddDays(2)), 400, "Ngày này là ngày nghỉ của phân hiệu nên không có tiết. Chọn ngày học khác.");
    }
}

[Trait("Module", "SCD")]
[Trait("Function", "ScheduleAdjustmentService.ChangeTeacherAsync")]
public class F04_ScheduleAdjustmentService_ChangeTeacherAsync(ITestOutputHelper output) : UtTest(output)
{
    private const string Lesson = "Lesson 6A1 Scheduled on 02/12, teacher kientdcb100005 (Trần Đức Kiên)";
    private static readonly DateOnly Dec2 = new(2026, 12, 2);
    private static readonly DateOnly Today = DateOnly.FromDateTime(UtEnv.Nov23);
    private static readonly int Slot = Ut.Morning(1);

    private static async Task<(UtEnv, TeachingSession)> ArrangeAsync(int caller = Ut.Lan, string status = "Scheduled",
        DateOnly? date = null, int? slot = null, Action<Api.Data.MsmsDbContext>? more = null)
    {
        var env = await Scd.EnvAsync(UtEnv.Nov23, caller);
        TeachingSession s = null!;
        await env.ArrangeAsync(async db =>
        {
            (await db.Person.FirstAsync(p => p.PersonId == Ut.Kien)).Email = "kien.td@example.com";
            s = db.Lesson(Ut.C6A1, Ut.Toan, status == "Pending" ? null : Ut.Kien, date ?? Dec2, slot ?? Slot, status);
            more?.Invoke(db);
        });
        return (env, s);
    }

    private async Task Fails(UtEnv env, long id, int teacher, int status, string expected) =>
        await E.ThrowsAsync(status, expected, () => env.Get<ScheduleAdjustmentService>().ChangeTeacherAsync(id, new ChangeSessionTeacherRequest(teacher)));

    [UtFact("UTC029", N, "Đổi sang giáo viên rảnh → cập nhật, báo GV và học sinh, email cả hai GV, ghi Audit")]
    public async Task UTC029()
    {
        E.Case(Scd.Vice + " / " + Lesson, "teacherId = 25 (phuonghtcb100025, Hồ Thanh Phương, free, eligible)",
            "TeacherId = 25, Source = Manual, ChangeNote = \"Đổi giáo viên: ...\"; NotifiedCount > 0; E-mail \"[MSMS] Phân công dạy thay: ...\" to phuonghtcb100025 and \"[MSMS] Bạn không còn dạy tiết: ...\" to kientdcb100005; Audit Log \"Đổi giáo viên của tiết\"");
        var (env, lesson) = await ArrangeAsync();
        await using var _ = env;
        var r = await E.ReturnsAsync(() => env.Get<ScheduleAdjustmentService>().ChangeTeacherAsync(lesson.SessionId, new ChangeSessionTeacherRequest(Ut.PhuongHt)));
        var s = await Scd.SessionAsync(env, lesson.SessionId);
        var mails = await env.Email.WaitAsync(2);
        E.Actual(Scd.Show(s));
        E.Actual("E-mails", mails.Select(m => $"{m.To}: {m.Subject}"));
        Assert.Equal(Ut.PhuongHt, s.TeacherId);
        Assert.Equal("Manual", s.Source);
        Assert.StartsWith("Đổi giáo viên: ", s.ChangeNote);
        Assert.True(r.NotifiedCount > 0);
        Assert.Contains(mails, m => m.To == "phuonght01@msms-demo.vn" && m.Subject.StartsWith("[MSMS] Phân công dạy thay: "));
        Assert.Contains(mails, m => m.To == "kien.td@example.com" && m.Subject.StartsWith("[MSMS] Bạn không còn dạy tiết: "));
        Assert.Equal(1, await Scd.AuditAsync(env, AuditActions.ChangeSessionTeacher));
    }

    [UtFact("UTC030", A, "Tiết Chờ xử lý → 400")]
    public async Task UTC030()
    {
        E.Case(Scd.Vice + " / Lesson status Pending", "teacherId = 25", "400 \"Tiết đang Chờ xử lý. Chọn giáo viên dạy thay hoặc hủy tiết.\"");
        var (env, s) = await ArrangeAsync(status: "Pending");
        await using var _ = env;
        await Fails(env, s.SessionId, Ut.PhuongHt, 400, "Tiết đang Chờ xử lý. Chọn giáo viên dạy thay hoặc hủy tiết.");
    }

    [UtFact("UTC031", A, "Tiết đã hủy → 400")]
    public async Task UTC031()
    {
        E.Case(Scd.Vice + " / Lesson status Cancelled", "teacherId = 25", "400 \"Tiết đã hủy nên không đổi giáo viên.\"");
        var (env, s) = await ArrangeAsync(status: "Cancelled");
        await using var _ = env;
        await Fails(env, s.SessionId, Ut.PhuongHt, 400, "Tiết đã hủy nên không đổi giáo viên.");
    }

    [UtFact("UTC032", B, "Tiết 2 hôm nay đã kết thúc 08:35 (now 09:00) → 400")]
    public async Task UTC032()
    {
        E.Case(Scd.Vice + " / Lesson today 23/11 slot 2 (ended 08:35), now 09:00", "teacherId = 25", "400 \"Tiết đã kết thúc nên bị khóa...\"");
        var (env, s) = await ArrangeAsync(date: Today, slot: Ut.Morning(2));
        await using var _ = env;
        await Fails(env, s.SessionId, Ut.PhuongHt, 400, Scd.Ended);
    }

    [UtFact("UTC033", A, "Chọn đúng giáo viên đang dạy → 400")]
    public async Task UTC033()
    {
        E.Case(Scd.Vice + " / " + Lesson, "teacherId = 5 (kientdcb100005, current teacher)", "400 \"Giáo viên này đang dạy tiết này. Chọn giáo viên khác.\"");
        var (env, s) = await ArrangeAsync();
        await using var _ = env;
        await Fails(env, s.SessionId, Ut.Kien, 400, "Giáo viên này đang dạy tiết này. Chọn giáo viên khác.");
    }

    [UtFact("UTC034", A, "Giáo viên bị khóa → 400")]
    public async Task UTC034()
    {
        E.Case(Scd.Vice + " / " + Lesson + " / Account tuannmcb100018 Locked for the test", "teacherId = 18 (tuannmcb100018, account Locked)",
            "400 \"Giáo viên ... không đủ điều kiện dạy: tài khoản đang bị khóa.\"");
        var (env, s) = await ArrangeAsync();
        await using var _ = env;
        await Scd.LockAccountAsync(env, Ut.Tuan);
        await Fails(env, s.SessionId, Ut.Tuan, 400, "Giáo viên ... không đủ điều kiện dạy: tài khoản đang bị khóa.");
    }

    [UtFact("UTC035", A, "Giáo viên đã dạy 7A1 cùng khung → 400")]
    public async Task UTC035()
    {
        E.Case(Scd.Vice + " / " + Lesson + " / phuonghtcb100025 already teaches 7A1 at the same date and slot", "teacherId = 25 (busy)",
            "400 \"... đã có tiết ở lớp 7A1 ... cùng khung giờ. Chọn giáo viên khác.\"");
        var (env, s) = await ArrangeAsync(more: db => db.Lesson(Ut.C7A1, Ut.Van, Ut.PhuongHt, Dec2, Slot));
        await using var _ = env;
        await Fails(env, s.SessionId, Ut.PhuongHt, 400, "... đã có tiết ở lớp 7A1 ... cùng khung giờ. Chọn giáo viên khác.");
    }

    [UtFact("UTC036", A, "Giáo viên có đơn nghỉ đã duyệt phủ 02/12 → 400")]
    public async Task UTC036()
    {
        E.Case(Scd.Vice + " / " + Lesson + " / phuonghtcb100025 has an approved leave covering 02/12", "teacherId = 25 (absent)",
            "400 \"... có đơn nghỉ đã duyệt phủ ngày 02/12/2026 ... Chọn giáo viên khác.\"");
        var (env, s) = await ArrangeAsync(more: db => db.TeacherAbsence.Add(new TeacherAbsence
        {
            TeacherId = Ut.PhuongHt, FromDate = Dec2, ToDate = Dec2, DeclaredByPersonId = Ut.Tuan, CreatedAt = UtArrange.Created,
        }));
        await using var _ = env;
        await Fails(env, s.SessionId, Ut.PhuongHt, 400, "... có đơn nghỉ đã duyệt phủ ngày 02/12/2026 ... Chọn giáo viên khác.");
    }

    [UtFact("UTC037", A, "Hiệu trưởng đổi giáo viên → 403")]
    public async Task UTC037()
    {
        E.Case(Lesson + " / Caller = trungpccb100002 (Phạm Công Trung, Principal) (not leading any campus)", "teacherId = 25",
            "403 \"Chỉ hiệu phó đang phụ trách phân hiệu này mới thao tác được...\"");
        var (env, s) = await ArrangeAsync(caller: Ut.Trung);
        await using var _ = env;
        await Fails(env, s.SessionId, Ut.PhuongHt, 403, "Chỉ hiệu phó đang phụ trách phân hiệu này mới thao tác được...");
    }

    [UtFact("UTC038", A, "Tiết không tồn tại → 404")]
    public async Task UTC038()
    {
        E.Case(Scd.Vice, "teacherId = 25, sessionId = 999999", "404 \"Không tìm thấy tiết.\"");
        await using var env = await Scd.EnvAsync(UtEnv.Nov23, Ut.Lan);
        await Fails(env, 999999, Ut.PhuongHt, 404, "Không tìm thấy tiết.");
    }
}

[Trait("Module", "SCD")]
[Trait("Function", "TeacherAbsenceService.SubmitAsync")]
public class F05_TeacherAbsenceService_SubmitAsync(ITestOutputHelper output) : UtTest(output)
{
    private const string Pre = "Caller = huyhacb100017 (Hoàng Anh Huy), teacher of Tổ KHTN, no leave request yet; now = 23/11/2026 09:00";
    private static readonly DateOnly Today = DateOnly.FromDateTime(UtEnv.Nov23), Dec8 = new(2026, 12, 8);

    private static async Task<UtEnv> EnvAsync(int caller = Ut.Huy) => await Scd.EnvAsync(UtEnv.Nov23, caller);

    private async Task<TeacherAbsence> Submits(UtEnv env, SubmitLeaveRequest r, string? slots)
    {
        var result = await E.ReturnsAsync(() => env.Get<TeacherAbsenceService>().SubmitAsync(r));
        await using var db = env.NewDb();
        var a = await db.TeacherAbsence.FirstAsync(x => x.AbsenceId == result.AbsenceId);
        var toPrincipal = await db.Notification.AnyAsync(n => n.RecipientPersonId == Ut.Trung && n.RefEntityType == "TeacherAbsence" && n.RefEntityId == a.AbsenceId);
        E.Actual($"Status = {a.Status}, FromDate = {a.FromDate}, ToDate = {a.ToDate}, SlotIds = {a.SlotIds ?? "null"}, Principal notified = {toPrincipal}");
        Assert.Equal("Requested", a.Status);
        Assert.Equal(slots, a.SlotIds);
        Assert.Equal(0, result.PendingCount);
        Assert.True(toPrincipal);
        return a;
    }

    private async Task Fails(UtEnv env, SubmitLeaveRequest r, string expected, int status = 400) =>
        await E.ThrowsAsync(status, expected, () => env.Get<TeacherAbsenceService>().SubmitAsync(r));

    [UtFact("UTC039", N, "Xin nghỉ cả ngày 08/12 → đơn Chờ duyệt, báo Hiệu trưởng")]
    public async Task UTC039()
    {
        E.Case(Pre, "fromDate = toDate = 08/12/2026, slotIds = [] (all day), reason = \"Đi khám bệnh\"",
            "Leave request Requested, SlotIds = null (all day), PendingCount = 0; Principal trungpccb100002 notified; lessons unchanged");
        await using var env = await EnvAsync();
        await Submits(env, new(Dec8, Dec8, [], "Đi khám bệnh"), null);
    }

    [UtFact("UTC040", N, "Xin nghỉ tiết 1, 2 buổi sáng 08/12 → SlotIds \"1,2\"")]
    public async Task UTC040()
    {
        E.Case(Pre, "fromDate = toDate = 08/12/2026, slotIds = [2, 1], reason = \"Đi khám bệnh\"", "Leave request Requested, SlotIds = \"1,2\"; Principal notified");
        await using var env = await EnvAsync();
        await Submits(env, new(Dec8, Dec8, [2, 1], "Đi khám bệnh"), "1,2");
    }

    [UtFact("UTC041", B, "Xin nghỉ từ hôm nay (23/11) → được")]
    public async Task UTC041()
    {
        E.Case(Pre, "fromDate = toDate = 23/11/2026 (today), slotIds = []", "Leave request Requested; Principal notified");
        await using var env = await EnvAsync();
        await Submits(env, new(Today, Today, [], "Ốm"), null);
    }

    [UtFact("UTC042", B, "Xin nghỉ từ hôm qua (22/11) → 400")]
    public async Task UTC042()
    {
        E.Case(Pre, "fromDate = toDate = 22/11/2026 (yesterday)", "400 \"Chỉ xin nghỉ từ hôm nay trở đi.\"");
        await using var env = await EnvAsync();
        await Fails(env, new(Today.AddDays(-1), Today.AddDays(-1), [], "Ốm"), "Chỉ xin nghỉ từ hôm nay trở đi.");
    }

    [UtFact("UTC043", A, "Ngày kết thúc trước ngày bắt đầu → 400")]
    public async Task UTC043()
    {
        E.Case(Pre, "fromDate = 09/12/2026, toDate = 08/12/2026", "400 \"Ngày kết thúc phải từ ngày bắt đầu trở đi.\"");
        await using var env = await EnvAsync();
        await Fails(env, new(Dec8.AddDays(1), Dec8, [], "Ốm"), "Ngày kết thúc phải từ ngày bắt đầu trở đi.");
    }

    [UtFact("UTC044", A, "Chọn tiết nhưng nghỉ hai ngày → 400")]
    public async Task UTC044()
    {
        E.Case(Pre, "fromDate = 08/12/2026, toDate = 09/12/2026, slotIds = [1]",
            "400 \"Nghỉ theo buổi hoặc theo tiết chỉ chọn một ngày. Nghỉ nhiều ngày thì xin cả ngày.\"");
        await using var env = await EnvAsync();
        await Fails(env, new(Dec8, Dec8.AddDays(1), [1], "Ốm"), "Nghỉ theo buổi hoặc theo tiết chỉ chọn một ngày. Nghỉ nhiều ngày thì xin cả ngày.");
    }

    [UtFact("UTC045", A, "Tiết không tồn tại (99) → 400")]
    public async Task UTC045()
    {
        E.Case(Pre, "fromDate = toDate = 08/12/2026, slotIds = [99]", "400 \"Có tiết không tồn tại hoặc đã ngừng dùng.\"");
        await using var env = await EnvAsync();
        await Fails(env, new(Dec8, Dec8, [99], "Ốm"), "Có tiết không tồn tại hoặc đã ngừng dùng.");
    }

    [UtFact("UTC046", B, "Đơn đúng 90 ngày → được")]
    public async Task UTC046()
    {
        E.Case(Pre + " / Test data: his demo leave (training, already approved) removed so nothing overlaps", "fromDate = 23/11/2026, toDate = 20/02/2027 (90 days)",
            "Leave request Requested; Principal notified");
        await using var env = await EnvAsync();
        await env.ArrangeAsync(db =>
        {
            foreach (var s in db.TeachingSession.Where(s => s.TeacherAbsence != null && s.TeacherAbsence.TeacherId == Ut.Huy).ToList())
            { s.TeacherAbsenceId = null; s.TeacherId = Ut.Huy; s.Status = "Scheduled"; }
            db.TeacherAbsence.RemoveRange(db.TeacherAbsence.Where(a => a.TeacherId == Ut.Huy));
        });
        await Submits(env, new(Today, Today.AddDays(89), [], "Nghỉ chữa bệnh dài ngày"), null);
    }

    [UtFact("UTC047", B, "Đơn 91 ngày → 400")]
    public async Task UTC047()
    {
        E.Case(Pre, "fromDate = 23/11/2026, toDate = 21/02/2027 (91 days)", "400 \"Một đơn tối đa 90 ngày. Chia thành nhiều đơn.\"");
        await using var env = await EnvAsync();
        await Fails(env, new(Today, Today.AddDays(90), [], "Nghỉ chữa bệnh dài ngày"), "Một đơn tối đa 90 ngày. Chia thành nhiều đơn.");
    }

    [UtFact("UTC048", A, "Trùng đơn cả ngày đang chờ duyệt → 400")]
    public async Task UTC048()
    {
        E.Case(Pre + " / huyhacb100017 already has a Requested all-day leave on 08/12", "fromDate = toDate = 08/12/2026, slotIds = [3]",
            "400 \"Đã có đơn nghỉ chờ duyệt hoặc đã duyệt trùng ngày, trùng tiết. Rút đơn cũ hoặc chọn ngày khác.\"");
        await using var env = await EnvAsync();
        await env.ArrangeAsync(db => db.TeacherAbsence.Add(new TeacherAbsence
            { TeacherId = Ut.Huy, FromDate = Dec8, ToDate = Dec8, Reason = "Ốm", Status = "Requested", CreatedAt = UtArrange.Created }));
        await Fails(env, new(Dec8, Dec8, [3], "Ốm"), "Đã có đơn nghỉ chờ duyệt hoặc đã duyệt trùng ngày, trùng tiết. Rút đơn cũ hoặc chọn ngày khác.");
    }

    [UtFact("UTC049", N, "Đơn cũ cùng ngày đã bị từ chối → gửi đơn mới được")]
    public async Task UTC049()
    {
        E.Case(Pre + " / huyhacb100017 has a Rejected all-day leave on 08/12", "fromDate = toDate = 08/12/2026, slotIds = []",
            "Leave request Requested (a rejected request does not block); Principal notified");
        await using var env = await EnvAsync();
        await env.ArrangeAsync(db => db.TeacherAbsence.Add(new TeacherAbsence
            { TeacherId = Ut.Huy, FromDate = Dec8, ToDate = Dec8, Reason = "Ốm", Status = "Rejected", CreatedAt = UtArrange.Created }));
        await Submits(env, new(Dec8, Dec8, [], "Ốm"), null);
    }

    [UtFact("UTC050", N, "Đơn cũ khác tiết cùng ngày → không trùng, gửi được")]
    public async Task UTC050()
    {
        E.Case(Pre + " / huyhacb100017 has a Requested leave on 08/12 for slot Morning 1", "fromDate = toDate = 08/12/2026, slotIds = [2]",
            "Leave request Requested, SlotIds = \"2\" (different slot, no overlap)");
        await using var env = await EnvAsync();
        await env.ArrangeAsync(db => db.TeacherAbsence.Add(new TeacherAbsence
            { TeacherId = Ut.Huy, FromDate = Dec8, ToDate = Dec8, SlotIds = "1", Reason = "Ốm", Status = "Requested", CreatedAt = UtArrange.Created }));
        await Submits(env, new(Dec8, Dec8, [2], "Ốm"), "2");
    }

    [UtFact("UTC051", A, "Lý do để trống → 400")]
    public async Task UTC051()
    {
        E.Case(Pre, "fromDate = toDate = 08/12/2026, reason = \"   \"", "400 \"Lý do không được để trống...\"");
        await using var env = await EnvAsync();
        await Fails(env, new(Dec8, Dec8, [], "   "), "Lý do không được để trống...");
    }

    [UtFact("UTC052", A, "Học sinh gửi đơn nghỉ giáo viên → 403")]
    public async Task UTC052()
    {
        E.Case("Caller = thangtvhs100034 (Trần Văn Thắng, Student)", "fromDate = toDate = 08/12/2026", "403 \"Chỉ giáo viên có hồ sơ cán bộ mới gửi được đơn nghỉ.\"");
        await using var env = await EnvAsync(Ut.Thang);
        await Fails(env, new(Dec8, Dec8, [], "Ốm"), "Chỉ giáo viên có hồ sơ cán bộ mới gửi được đơn nghỉ.", 403);
    }
}

[Trait("Module", "SCD")]
[Trait("Function", "TeacherAbsenceService.ApproveAsync")]
public class F06_TeacherAbsenceService_ApproveAsync(ITestOutputHelper output) : UtTest(output)
{
    private const string Pre = "Caller = trungpccb100002 (Phạm Công Trung, Principal); now = 23/11/2026 09:00";
    private const string Leave = "huyhacb100017 (Hoàng Anh Huy, Tổ KHTN, head tuannmcb100018) has a Requested leave on 08/12 for Afternoon 1–2; "
                                 + "test lessons KHTN 8A1 on 08/12 Afternoon 1 and Afternoon 2 (Scheduled, taught by him)";
    private static readonly DateOnly Today = DateOnly.FromDateTime(UtEnv.Nov23), Dec8 = new(2026, 12, 8);

    private sealed record Arranged(UtEnv Env, TeacherAbsence Absence, TeachingSession A1, TeachingSession A2);

    private static async Task<Arranged> ArrangeAsync(DateOnly? from = null, DateOnly? to = null, string status = "Requested", string? slots = "6,7",
        bool lessons = true, bool removeHead = false)
    {
        var env = await Scd.EnvAsync(UtEnv.Nov23, Ut.Trung);
        TeacherAbsence a = null!;
        TeachingSession l1 = null!, l2 = null!;
        await env.ArrangeAsync(async db =>
        {
            a = new TeacherAbsence { TeacherId = Ut.Huy, FromDate = from ?? Dec8, ToDate = to ?? Dec8, SlotIds = slots, Reason = "Đi khám bệnh",
                Status = status, DeclaredByPersonId = Ut.Huy, CreatedAt = UtArrange.Created };
            db.TeacherAbsence.Add(a);
            if (lessons)
            {
                l1 = db.Lesson(Ut.C8A1, Ut.Khtn, Ut.Huy, Dec8, Ut.Afternoon(1));
                l2 = db.Lesson(Ut.C8A1, Ut.Khtn, Ut.Huy, Dec8, Ut.Afternoon(2));
            }
            if (removeHead) db.DepartmentHead.Remove(await db.DepartmentHead.FirstAsync(h => h.Id == Ut.HeadTuanKhtn));
        });
        return new Arranged(env, a, l1, l2);
    }

    private async Task<AbsenceStateDto> Approves(UtEnv env, int absenceId)
    {
        var r = await E.ReturnsAsync(() => env.Get<TeacherAbsenceService>().ApproveAsync(absenceId));
        Assert.Equal("Approved", r.Status);
        return r;
    }

    private async Task Fails(UtEnv env, int absenceId, string expected, int status = 400) =>
        await E.ThrowsAsync(status, expected, () => env.Get<TeacherAbsenceService>().ApproveAsync(absenceId));

    [UtFact("UTC053", N, "Duyệt đơn → 2 tiết chuyển Chờ xử lý, báo giáo viên và tổ trưởng, ghi Audit")]
    public async Task UTC053()
    {
        E.Case(Pre + " / " + Leave, "absenceId = that leave",
            "Status = Approved, PendingCount = 2; both lessons Pending, TeacherId = null, linked to the leave; teacher and head tuannmcb100018 notified; Audit Log \"Hiệu trưởng duyệt đơn nghỉ giáo viên\"");
        var (env, a, l1, l2) = await ArrangeAsync();
        await using var _ = env;
        var r = await Approves(env, a.AbsenceId);
        var s1 = await Scd.SessionAsync(env, l1.SessionId);
        var s2 = await Scd.SessionAsync(env, l2.SessionId);
        await using var db = env.NewDb();
        var head = await db.Notification.AnyAsync(n => n.RecipientPersonId == Ut.Tuan && n.RefEntityId == a.AbsenceId);
        var teacher = await db.Notification.AnyAsync(n => n.RecipientPersonId == Ut.Huy && n.RefEntityId == a.AbsenceId);
        E.Actual($"PendingCount = {r.PendingCount}; lesson 1: {Scd.Show(s1)}; lesson 2: {Scd.Show(s2)}; head notified = {head}; teacher notified = {teacher}");
        Assert.Equal(2, r.PendingCount);
        Assert.All(new[] { s1, s2 }, s => { Assert.Equal("Pending", s.Status); Assert.Null(s.TeacherId); Assert.Equal(a.AbsenceId, s.TeacherAbsenceId); });
        Assert.True(head);
        Assert.True(teacher);
        Assert.Equal(1, await Scd.AuditAsync(env, AuditActions.ApproveTeacherLeave));
    }

    [UtFact("UTC054", N, "Tổ không có tổ trưởng → báo hiệu phó phân hiệu có tiết")]
    public async Task UTC054()
    {
        E.Case(Pre + " / " + Leave + " / Test data: Tổ KHTN has no current head", "absenceId = that leave",
            "Status = Approved, PendingCount = 2; Vice Principal landtcb100003 (PH1, campus of 8A1) notified \"Tiết Chờ xử lý\"");
        var (env, a, _, _) = await ArrangeAsync(removeHead: true);
        await using var _env = env;
        var r = await Approves(env, a.AbsenceId);
        await using var db = env.NewDb();
        var vice = await db.Notification.AnyAsync(n => n.RecipientPersonId == Ut.Lan && n.Title == "Tiết Chờ xử lý");
        E.Actual($"PendingCount = {r.PendingCount}; Vice Principal PH1 notified = {vice}");
        Assert.Equal(2, r.PendingCount);
        Assert.True(vice);
    }

    [UtFact("UTC055", N, "Đơn có tiết đã điểm danh → tiết đó giữ nguyên")]
    public async Task UTC055()
    {
        E.Case(Pre + " / " + Leave + " / Attendance already recorded for the Afternoon 2 lesson", "absenceId = that leave",
            "Status = Approved, PendingCount = 1; lesson with attendance stays Scheduled with its teacher");
        var (env, a, l1, l2) = await ArrangeAsync();
        await using var _ = env;
        await env.ArrangeAsync(async db => db.Mark(await db.TeachingSession.FirstAsync(s => s.SessionId == l2.SessionId), Ut.Dat, "Present", Ut.Huy));
        var r = await Approves(env, a.AbsenceId);
        var s2 = await Scd.SessionAsync(env, l2.SessionId);
        E.Actual($"PendingCount = {r.PendingCount}; lesson with attendance: {Scd.Show(s2)}");
        Assert.Equal(1, r.PendingCount);
        Assert.Equal("Scheduled", s2.Status);
        Assert.Equal(Ut.Huy, s2.TeacherId);
    }

    [UtFact("UTC056", N, "Không có tiết trong khoảng nghỉ → Approved, PendingCount = 0")]
    public async Task UTC056()
    {
        E.Case(Pre + " / huyhacb100017 has a Requested leave on 08/12 for Afternoon 1–2 and no lesson at those slots", "absenceId = that leave",
            "Status = Approved, PendingCount = 0; teacher notified");
        var (env, a, _, _) = await ArrangeAsync(lessons: false);
        await using var _env = env;
        var r = await Approves(env, a.AbsenceId);
        E.Actual("PendingCount", r.PendingCount);
        Assert.Equal(0, r.PendingCount);
    }

    [UtFact("UTC057", A, "Đơn đã rút → 400")]
    public async Task UTC057()
    {
        E.Case(Pre + " / huyhacb100017's leave on 08/12 already Withdrawn", "absenceId = that leave", "400 \"Đơn này không còn chờ duyệt. Tải lại danh sách.\"");
        var (env, a, _, _) = await ArrangeAsync(status: "Withdrawn");
        await using var _env = env;
        await Fails(env, a.AbsenceId, "Đơn này không còn chờ duyệt. Tải lại danh sách.");
    }

    [UtFact("UTC058", A, "Đơn không tồn tại → 404")]
    public async Task UTC058()
    {
        E.Case(Pre, "absenceId = 999999 (not existing)", "404 \"Không tìm thấy đơn nghỉ.\"");
        await using var env = await Scd.EnvAsync(UtEnv.Nov23, Ut.Trung);
        await Fails(env, 999999, "Không tìm thấy đơn nghỉ.", 404);
    }

    [UtFact("UTC059", B, "Đơn đã qua (ngày cuối là hôm qua 22/11) → 400")]
    public async Task UTC059()
    {
        E.Case(Pre + " / huyhacb100017 has a Requested leave on 20/11–22/11 (all day)", "absenceId = that leave",
            "400 \"Các ngày xin nghỉ đã qua nên không duyệt được nữa. Từ chối đơn kèm lý do.\"");
        var (env, a, _, _) = await ArrangeAsync(Today.AddDays(-3), Today.AddDays(-1), slots: null, lessons: false);
        await using var _env = env;
        await Fails(env, a.AbsenceId, "Các ngày xin nghỉ đã qua nên không duyệt được nữa. Từ chối đơn kèm lý do.");
    }

    [UtFact("UTC060", B, "Đơn từ hôm qua đến hôm nay → chỉ chuyển tiết hôm nay chưa kết thúc")]
    public async Task UTC060()
    {
        E.Case(Pre + " / huyhacb100017 has a Requested leave on 22/11–23/11 for Morning 1 and Afternoon 1; test lessons on 22/11 Afternoon 1, 23/11 Morning 1 (ended 07:45) and 23/11 Afternoon 1",
            "absenceId = that leave", "Status = Approved, PendingCount = 1: only the lesson today Afternoon 1 becomes Pending; the ended lesson and yesterday's lesson stay Scheduled");
        var (env, a, _, _) = await ArrangeAsync(Today.AddDays(-1), Today, slots: "1,6", lessons: false);
        await using var _env = env;
        TeachingSession yesterday = null!, ended = null!, later = null!;
        await env.ArrangeAsync(db =>
        {
            yesterday = db.Lesson(Ut.C8A1, Ut.Khtn, Ut.Huy, Today.AddDays(-1), Ut.Afternoon(1));
            ended = db.Lesson(Ut.C8A1, Ut.Khtn, Ut.Huy, Today, Ut.Morning(1));
            later = db.Lesson(Ut.C8A1, Ut.Khtn, Ut.Huy, Today, Ut.Afternoon(1));
        });
        // Đơn nhiều ngày theo tiết không gửi được qua SubmitAsync nhưng ApproveAsync vẫn xử lý theo dữ liệu; ở đây chỉ kiểm khoảng ngày.
        var r = await Approves(env, a.AbsenceId);
        var y = await Scd.SessionAsync(env, yesterday.SessionId);
        var e = await Scd.SessionAsync(env, ended.SessionId);
        var l = await Scd.SessionAsync(env, later.SessionId);
        E.Actual($"PendingCount = {r.PendingCount}; yesterday: {y.Status}; today Morning 1: {e.Status}; today Afternoon 1: {l.Status}");
        Assert.Equal(1, r.PendingCount);
        Assert.Equal("Scheduled", y.Status);
        Assert.Equal("Scheduled", e.Status);
        Assert.Equal("Pending", l.Status);
    }
}

[Trait("Module", "SCD")]
[Trait("Function", "TeacherAbsenceService.ResolveAsync")]
public class F07_TeacherAbsenceService_ResolveAsync(ITestOutputHelper output) : UtTest(output)
{
    private const string Pending = "Lesson KHTN 6A1 Pending on 04/12/2026 Afternoon 1 (no teacher; its teacher's account was locked, no leave request)";
    private static readonly DateOnly Dec4 = new(2026, 12, 4);

    /// <summary>Tiết KHTN 6A1 Chờ xử lý 04/12 chiều tiết 1; tùy chọn gắn với đơn nghỉ đã duyệt của Trang (tổ KHTN có tổ trưởng Tuấn).</summary>
    private static async Task<(UtEnv, TeachingSession)> ArrangeAsync(int caller = Ut.Lan, string status = "Pending", bool withAbsence = false,
        bool removeHead = false, DateOnly? date = null, int? slot = null)
    {
        var env = await Scd.EnvAsync(UtEnv.Nov23, caller);
        TeachingSession s = null!;
        await env.ArrangeAsync(async db =>
        {
            s = db.Lesson(Ut.C6A1, Ut.Khtn, status == "Pending" ? null : Ut.Huy, date ?? Dec4, slot ?? Ut.Afternoon(1), status);
            if (withAbsence)
                s.TeacherAbsence = new TeacherAbsence { TeacherId = Ut.Huy, FromDate = date ?? Dec4, ToDate = date ?? Dec4, Reason = "Ốm",
                    Status = "Approved", DeclaredByPersonId = Ut.Huy, CreatedAt = UtArrange.Created };
            if (removeHead) db.DepartmentHead.Remove(await db.DepartmentHead.FirstAsync(h => h.Id == Ut.HeadTuanKhtn));
        });
        return (env, s);
    }

    private async Task Fails(UtEnv env, long id, ResolvePendingRequest r, int status, string expected) =>
        await E.ThrowsAsync(status, expected, () => env.Get<TeacherAbsenceService>().ResolveAsync(id, r));

    private async Task<TeachingSession> Resolves(UtEnv env, long id, ResolvePendingRequest r)
    {
        var result = await E.ReturnsAsync(() => env.Get<TeacherAbsenceService>().ResolveAsync(id, r));
        var s = await Scd.SessionAsync(env, id);
        E.Actual(Scd.Show(s) + $", NotifiedCount = {result.NotifiedCount}");
        return s;
    }

    [UtFact("UTC061", N, "Dạy thay bằng giáo viên rảnh → Scheduled, email GV dạy thay, ghi Audit")]
    public async Task UTC061()
    {
        E.Case(Scd.Vice + " / " + Pending, "action = Substitute, teacherId = 25 (phuonghtcb100025, Hồ Thanh Phương, free, eligible)",
            "Status = Scheduled, TeacherId = 25, ChangeNote = \"Dạy thay: ...\"; e-mail \"[MSMS] Phân công dạy thay: ...\" to phuonght01@msms-demo.vn; Audit Log \"Xử lý tiết chờ: dạy thay\"");
        var (env, lesson) = await ArrangeAsync();
        await using var _ = env;
        var s = await Resolves(env, lesson.SessionId, new ResolvePendingRequest("Substitute", Ut.PhuongHt));
        Assert.Equal("Scheduled", s.Status);
        Assert.Equal(Ut.PhuongHt, s.TeacherId);
        Assert.StartsWith("Dạy thay: ", s.ChangeNote);
        var mails = await env.Email.WaitAsync(1);
        E.Actual("E-mails", mails.Select(m => $"{m.To}: {m.Subject}"));
        Assert.Contains(mails, m => m.To == "phuonght01@msms-demo.vn" && m.Subject.StartsWith("[MSMS] Phân công dạy thay: "));
        Assert.Equal(1, await Scd.AuditAsync(env, AuditActions.ResolvePendingSubstitute));
    }

    [UtFact("UTC062", N, "Hủy tiết Chờ xử lý → Cancelled, báo học sinh, ghi Audit")]
    public async Task UTC062()
    {
        E.Case(Scd.Vice + " / " + Pending, "action = Cancel", "Status = Cancelled; students of the class notified; Audit Log \"Xử lý tiết chờ: hủy tiết\"");
        var (env, lesson) = await ArrangeAsync();
        await using var _ = env;
        var s = await Resolves(env, lesson.SessionId, new ResolvePendingRequest("Cancel", null));
        Assert.Equal("Cancelled", s.Status);
        await using var db = env.NewDb();
        Assert.True(await db.Notification.AnyAsync(n => n.RecipientPersonId == Ut.Thang));
        Assert.Equal(1, await Scd.AuditAsync(env, AuditActions.ResolvePendingCancel));
    }

    [UtFact("UTC063", A, "Tiết Đã xếp lịch → 400")]
    public async Task UTC063()
    {
        E.Case(Scd.Vice + " / Lesson KHTN 6A1 Scheduled on 04/12/2026 Afternoon 1", "action = Cancel", "400 \"Tiết này không còn ở trạng thái Chờ xử lý. Tải lại danh sách.\"");
        var (env, s) = await ArrangeAsync(status: "Scheduled");
        await using var _ = env;
        await Fails(env, s.SessionId, new("Cancel", null), 400, "Tiết này không còn ở trạng thái Chờ xử lý. Tải lại danh sách.");
    }

    [UtFact("UTC064", A, "Dạy thay không chọn giáo viên → 400")]
    public async Task UTC064()
    {
        E.Case(Scd.Vice + " / " + Pending, "action = Substitute, teacherId = (empty)", "400 \"Chọn giáo viên dạy thay.\"");
        var (env, s) = await ArrangeAsync();
        await using var _ = env;
        await Fails(env, s.SessionId, new("Substitute", null), 400, "Chọn giáo viên dạy thay.");
    }

    [UtFact("UTC065", A, "Cách xử lý \"Move\" → 400")]
    public async Task UTC065()
    {
        E.Case(Scd.Vice + " / " + Pending, "action = \"Move\" (unknown)", "400 \"Chọn một trong hai cách xử lý: giáo viên dạy thay hoặc hủy tiết.\"");
        var (env, s) = await ArrangeAsync();
        await using var _ = env;
        await Fails(env, s.SessionId, new("Move", null), 400, "Chọn một trong hai cách xử lý: giáo viên dạy thay hoặc hủy tiết.");
    }

    [UtFact("UTC066", A, "Giáo viên dạy thay bị khóa → 400")]
    public async Task UTC066()
    {
        E.Case(Scd.Vice + " / " + Pending + " / Account tuannmcb100018 Locked for the test", "action = Substitute, teacherId = 18 (account Locked)",
            "400 \"Giáo viên ... không đủ điều kiện dạy: tài khoản đang bị khóa.\"");
        var (env, s) = await ArrangeAsync();
        await using var _ = env;
        await Scd.LockAccountAsync(env, Ut.Tuan);
        await Fails(env, s.SessionId, new("Substitute", Ut.Tuan), 400, "Giáo viên ... không đủ điều kiện dạy: tài khoản đang bị khóa.");
    }

    [UtFact("UTC067", B, "Tiết Chờ xử lý hôm nay tiết 2 đã kết thúc 08:35 → 400")]
    public async Task UTC067()
    {
        E.Case(Scd.Vice + " / Lesson Pending today (23/11) Morning 2 (ended 08:35)", "action = Cancel", "400 \"Tiết đã kết thúc nên bị khóa...\"");
        var (env, s) = await ArrangeAsync(date: DateOnly.FromDateTime(UtEnv.Nov23), slot: Ut.Morning(2));
        await using var _ = env;
        await Fails(env, s.SessionId, new("Cancel", null), 400, Scd.Ended);
    }

    [UtFact("UTC068", A, "Hiệu trưởng xử lý → 403")]
    public async Task UTC068()
    {
        E.Case(Pending + " / Caller = trungpccb100002 (Phạm Công Trung, Principal)", "action = Cancel", "403 \"Chỉ hiệu phó đang phụ trách phân hiệu này mới thao tác được...\"");
        var (env, s) = await ArrangeAsync(caller: Ut.Trung);
        await using var _ = env;
        await Fails(env, s.SessionId, new("Cancel", null), 403, "Chỉ hiệu phó đang phụ trách phân hiệu này mới thao tác được...");
    }

    [UtFact("UTC069", A, "Tiết thuộc đơn nghỉ đã duyệt, tổ có tổ trưởng → 400 tổ trưởng xử lý")]
    public async Task UTC069()
    {
        E.Case(Scd.Vice + " / Lesson KHTN 6A1 Pending on 04/12 from huyhacb100017's approved leave; Tổ KHTN has a current head (tuannmcb100018)",
            "action = Cancel", "400 \"Tiết này thuộc đơn nghỉ đã duyệt của giáo viên có tổ trưởng: tổ trưởng sắp xếp người dạy thay hoặc hủy tiết.\"");
        var (env, s) = await ArrangeAsync(withAbsence: true);
        await using var _ = env;
        await Fails(env, s.SessionId, new("Cancel", null), 400,
            "Tiết này thuộc đơn nghỉ đã duyệt của giáo viên có tổ trưởng: tổ trưởng sắp xếp người dạy thay hoặc hủy tiết.");
    }

    [UtFact("UTC070", N, "Tiết thuộc đơn nghỉ đã duyệt, tổ không có tổ trưởng → hiệu phó hủy được")]
    public async Task UTC070()
    {
        E.Case(Scd.Vice + " / Lesson KHTN 6A1 Pending on 04/12 from huyhacb100017's approved leave; test data: Tổ KHTN has no current head",
            "action = Cancel", "Status = Cancelled; Audit Log \"Xử lý tiết chờ: hủy tiết\"");
        var (env, lesson) = await ArrangeAsync(withAbsence: true, removeHead: true);
        await using var _ = env;
        var s = await Resolves(env, lesson.SessionId, new ResolvePendingRequest("Cancel", null));
        Assert.Equal("Cancelled", s.Status);
        Assert.Equal(1, await Scd.AuditAsync(env, AuditActions.ResolvePendingCancel));
    }
}

[Trait("Module", "SCD")]
[Trait("Function", "ScheduleSupport.WeekdayLabel")]
public class F08_ScheduleSupport_WeekdayLabel(ITestOutputHelper output) : UtTest(output)
{
    private void Check(DateOnly date, string label, string expected)
    {
        E.Case("None (pure function)", $"date = {date:dd/MM/yyyy} ({label})", $"Return: \"{expected}\"");
        var r = E.Returns(() => ScheduleSupport.WeekdayLabel(date));
        Assert.Equal(expected, r);
    }

    [UtFact("UTC071", N, "Thứ Hai 23/11/2026 → \"Thứ 2\"")]
    public void UTC071() => Check(new(2026, 11, 23), "Monday", "Thứ 2");

    [UtFact("UTC072", N, "Thứ Tư 25/11/2026 → \"Thứ 4\"")]
    public void UTC072() => Check(new(2026, 11, 25), "Wednesday", "Thứ 4");

    [UtFact("UTC073", B, "Thứ Bảy 28/11/2026 → \"Thứ 7\"")]
    public void UTC073() => Check(new(2026, 11, 28), "Saturday", "Thứ 7");

    [UtFact("UTC074", B, "Chủ nhật 29/11/2026 → \"CN\"")]
    public void UTC074() => Check(new(2026, 11, 29), "Sunday", "CN");

    [UtFact("UTC075", B, "Thứ Sáu 01/01/2027 → \"Thứ 6\"")]
    public void UTC075() => Check(new(2027, 1, 1), "Friday, new year", "Thứ 6");
}

[Trait("Module", "SCD")]
[Trait("Function", "AbsenceQueries.JoinSlots")]
public class F09_AbsenceQueries_JoinSlots(ITestOutputHelper output) : UtTest(output)
{
    private void Check(int[] slots, string? expected)
    {
        E.Case("None (pure function)", $"slotIds = [{string.Join(", ", slots)}]", $"Return: {UtEvidence.Format(expected)}");
        var r = E.Returns(() => AbsenceQueries.JoinSlots(slots));
        Assert.Equal(expected, r);
    }

    [UtFact("UTC076", N, "[3, 1, 2] → \"1,2,3\"")]
    public void UTC076() => Check([3, 1, 2], "1,2,3");

    [UtFact("UTC077", N, "[2, 2, 5] → \"2,5\"")]
    public void UTC077() => Check([2, 2, 5], "2,5");

    [UtFact("UTC078", B, "[] → null (cả ngày)")]
    public void UTC078() => Check([], null);

    [UtFact("UTC079", B, "[7] → \"7\"")]
    public void UTC079() => Check([7], "7");

    [UtFact("UTC080", B, "[10, 9] → \"9,10\"")]
    public void UTC080() => Check([10, 9], "9,10");
}

[Trait("Module", "SCD")]
[Trait("Function", "TeacherAbsenceService.RejectAsync")]
public class F10_TeacherAbsenceService_RejectAsync(ITestOutputHelper output) : UtTest(output)
{
    private const string Pre = "Caller = trungpccb100002 (Phạm Công Trung, Principal) / huyhacb100017 has a Requested leave on 08/12/2026 (all day)";
    private static readonly DateOnly Dec8 = new(2026, 12, 8);

    private static async Task<(UtEnv, TeacherAbsence)> ArrangeAsync(string status = "Requested")
    {
        var env = await Scd.EnvAsync(UtEnv.Nov23, Ut.Trung);
        TeacherAbsence a = null!;
        await env.ArrangeAsync(db => db.TeacherAbsence.Add(a = new TeacherAbsence { TeacherId = Ut.Huy, FromDate = Dec8, ToDate = Dec8,
            Reason = "Việc gia đình", Status = status, DeclaredByPersonId = Ut.Huy, CreatedAt = UtArrange.Created }));
        return (env, a);
    }

    private async Task Rejects(string reason)
    {
        var (env, a) = await ArrangeAsync();
        await using var _ = env;
        var r = await E.ReturnsAsync(() => env.Get<TeacherAbsenceService>().RejectAsync(a.AbsenceId, new RejectLeaveRequest(reason)));
        await using var db = env.NewDb();
        var row = await db.TeacherAbsence.SingleAsync(x => x.AbsenceId == a.AbsenceId);
        var notified = await db.Notification.AnyAsync(n => n.RecipientPersonId == Ut.Huy && n.RefEntityId == a.AbsenceId);
        E.Actual($"Status = {row.Status}, RejectReason length = {row.RejectReason?.Length}, teacher notified = {notified}, audit = {await Scd.AuditAsync(env, AuditActions.RejectTeacherLeave)}");
        Assert.Equal("Rejected", r.Status);
        Assert.Equal(reason, row.RejectReason);
        Assert.True(notified);
        Assert.Equal(1, await Scd.AuditAsync(env, AuditActions.RejectTeacherLeave));
    }

    private async Task Fails(string reason, string expected, string status = "Requested", string pre = Pre)
    {
        E.Case(pre, $"reason = {(reason.Length > 30 ? $"{reason.Length} characters" : $"\"{reason}\"")}", $"400 \"{expected}\"");
        var (env, a) = await ArrangeAsync(status);
        await using var _ = env;
        await E.ThrowsAsync(400, expected, () => env.Get<TeacherAbsenceService>().RejectAsync(a.AbsenceId, new RejectLeaveRequest(reason)));
    }

    [UtFact("UTC081", N, "Từ chối kèm lý do → Rejected, báo giáo viên, ghi Audit (BR-16.2)")]
    public async Task UTC081()
    {
        E.Case(Pre, "reason = \"Trùng lịch kiểm tra học kỳ\"", "Status = Rejected, RejectReason saved; teacher notified; Audit Log \"Hiệu trưởng từ chối đơn nghỉ giáo viên\"; lessons unchanged");
        await Rejects("Trùng lịch kiểm tra học kỳ");
    }

    [UtFact("UTC082", B, "Lý do đúng 300 ký tự → từ chối được")]
    public async Task UTC082()
    {
        E.Case(Pre, "reason = 300 characters", "Status = Rejected, RejectReason saved (300 characters)");
        await Rejects(new string('a', 300));
    }

    [UtFact("UTC083", B, "Lý do 301 ký tự → 400 (BR-16.2: tối đa 300)")]
    public Task UTC083() => Fails(new string('a', 301), "Lý do từ chối tối đa 300 ký tự. Rút gọn rồi lưu lại.");

    [UtFact("UTC084", A, "Lý do để trống → 400")]
    public Task UTC084() => Fails("  ", "Lý do từ chối không được để trống. Nhập lý do từ chối rồi lưu lại.");

    [UtFact("UTC085", A, "Đơn đã duyệt → 400")]
    public Task UTC085() => Fails("Trùng lịch", "Đơn này không còn chờ duyệt. Tải lại danh sách.", "Approved",
        "Caller = trungpccb100002 (Principal) / huyhacb100017's leave on 08/12/2026 already Approved");
}
