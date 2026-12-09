using Microsoft.EntityFrameworkCore;
using MSMS.Api.Common.Audit;
using MSMS.Api.Common.Auth;
using MSMS.Api.Common.Rules;
using MSMS.Api.Data;
using MSMS.Api.Data.Entities;
using MSMS.Api.Modules.Att.Dtos;
using MSMS.Api.Modules.Att.Services;
using MSMS.Tests.UnitTest.Infrastructure;
using Xunit.Abstractions;
using static MSMS.Tests.UnitTest.Infrastructure.UtType;

// Report-5.1 Unit Test, sheet ATT. Clock cố định 11/11/2026 09:00.
namespace MSMS.Tests.UnitTest.ATT;

internal static class Att
{
    public static readonly DateTime Now = UtEnv.Nov11;
    public static readonly DateOnly Today = DateOnly.FromDateTime(Now);
    public const string Range62 = "Chỉ xem tối đa 62 ngày mỗi lần...";
    public const string RangeOrder = "Ngày kết thúc phải sau ngày bắt đầu.";

    /// <summary>Ghi chú chung cho mọi Pre-conditions của sheet ATT.</summary>
    public const string Clean = "Test data: demo lessons, attendance and leave requests of the current year removed; the test adds its own lessons";

    public static async Task<UtEnv> EnvAsync(int caller, DateTime? now = null)
    {
        var env = await UtEnv.CreateAsync(now ?? Now);
        // Dữ liệu demo có sẵn thời khóa biểu và điểm danh cả học kỳ; các ca ATT đếm đúng số tiết nên chỉ giữ tiết do test tự thêm.
        await env.ArrangeAsync(db =>
        {
            db.AttendanceRecord.RemoveRange(db.AttendanceRecord);
            db.TeachingSession.RemoveRange(db.TeachingSession.Where(s => s.Class.AcademicYearId == Ut.Year));
            db.LeaveRequest.RemoveRange(db.LeaveRequest);
        });
        env.As(caller);
        return env;
    }

    /// <summary>Khung 08:00–08:45 ("lesson starts 08:00 unless stated otherwise").</summary>
    public static PeriodSlot Slot0800(MsmsDbContext db) => db.NewSlot("Morning", 6, new(8, 0), new(8, 45));

    /// <summary>
    /// Dữ liệu chuyên cần của Mai Xuân Đạt (8A1), 05–07/11, giáo viên Hoàng Anh Huy:
    /// Có mặt, Vắng + đơn đã duyệt, Vắng, chưa điểm danh, Muộn, và một tiết Đã hủy.
    /// </summary>
    public static List<TeachingSession> LinhWeek(MsmsDbContext db)
    {
        var d5 = new DateOnly(2026, 11, 5); var d6 = new DateOnly(2026, 11, 6); var d7 = new DateOnly(2026, 11, 7);
        var present = db.Lesson(Ut.C8A1, Ut.Tin, Ut.Huy, d5, Ut.Morning(1));
        var excused = db.Lesson(Ut.C8A1, Ut.Tin, Ut.Huy, d5, Ut.Morning(2));
        var absent = db.Lesson(Ut.C8A1, Ut.Tin, Ut.Huy, d6, Ut.Morning(1));
        var unmarked = db.Lesson(Ut.C8A1, Ut.Tin, Ut.Huy, d6, Ut.Morning(2));
        var late = db.Lesson(Ut.C8A1, Ut.Tin, Ut.Huy, d7, Ut.Morning(1));
        var cancelled = db.Lesson(Ut.C8A1, Ut.Tin, Ut.Huy, d7, Ut.Morning(2), "Cancelled");
        db.Mark(present, Ut.Dat, AttendanceStatuses.Present, Ut.Huy);
        db.Mark(excused, Ut.Dat, AttendanceStatuses.Absent, Ut.Huy);
        db.Mark(absent, Ut.Dat, AttendanceStatuses.Absent, Ut.Huy);
        db.Mark(late, Ut.Dat, AttendanceStatuses.Late, Ut.Huy);
        db.Leave(Ut.Dat, Ut.QuangMm, Ut.C8A1, d5, d5, "2", "Approved");
        return [present, excused, absent, unmarked, late, cancelled];
    }

    public static string Counts(AttendanceCountsDto c) =>
        $"Present {c.Present}, Late {c.Late}, ExcusedAbsent {c.ExcusedAbsent}, UnexcusedAbsent {c.UnexcusedAbsent}, NotMarked {c.NotMarked}";

    public static void OnePerLabel(AttendanceCountsDto c)
    {
        Assert.Equal(1, c.Present);
        Assert.Equal(1, c.Late);
        Assert.Equal(1, c.ExcusedAbsent);
        Assert.Equal(1, c.UnexcusedAbsent);
        Assert.Equal(1, c.NotMarked);
    }
}

[Trait("Module", "ATT")]
[Trait("Function", "AttendanceRules.WriteBlockReason")]
public class F01_AttendanceRules_WriteBlockReason(ITestOutputHelper output) : UtTest(output)
{
    private const string Pre = "now = 11/11/2026 09:00; lesson starts 08:00 unless stated otherwise";
    private const int Caller = Ut.Huy, Other = Ut.Kien;

    private void Check(string type, string status, int? teacher, int dayOffset, string? expected, TimeOnly? start = null)
    {
        var startTime = start ?? new TimeOnly(8, 0);
        E.Case(Pre, $"accountType = {type}, sessionStatus = {status}, sessionTeacherId = {(teacher == Caller ? "= caller" : teacher is null ? "none" : "another teacher")}, " +
                    $"sessionDate = today{(dayOffset == 0 ? "" : dayOffset > 0 ? $" + {dayOffset}" : $" - {-dayOffset}")}, startTime = {startTime:HH\\:mm}",
            expected is null ? "Return: null (allowed)" : $"Return: \"{expected}\"");
        var r = E.Returns(() => AttendanceRules.WriteBlockReason(type, status, teacher, Att.Today.AddDays(dayOffset), startTime, Caller, Att.Now));
        if (expected is null) Assert.Null(r);
        else UtEvidence.AssertMessage(expected, Assert.IsType<string>(r));
    }

    [UtFact("UTC001", N, "Giáo viên của tiết, hôm nay → được ghi")]
    public void UTC001() => Check(AccountTypes.Teacher, "Scheduled", Caller, 0, null);

    [UtFact("UTC002", A, "Giáo viên, tiết hôm qua → qua ngày")]
    public void UTC002() => Check(AccountTypes.Teacher, "Scheduled", Caller, -1, "Tiết đã qua ngày, giáo viên không sửa được nữa...");

    [UtFact("UTC003", A, "Giáo viên, tiết ngày mai → chưa tới ngày")]
    public void UTC003() => Check(AccountTypes.Teacher, "Scheduled", Caller, 1, "Tiết chưa tới ngày...");

    [UtFact("UTC004", A, "Giáo viên khác → chỉ giáo viên của tiết")]
    public void UTC004() => Check(AccountTypes.Teacher, "Scheduled", Other, 0, "Chỉ giáo viên của tiết mới điểm danh được...");

    [UtFact("UTC005", A, "Tiết Chờ xử lý → chặn")]
    public void UTC005() => Check(AccountTypes.Teacher, "Pending", null, 0, "Tiết đang Chờ xử lý...");

    [UtFact("UTC006", A, "Tiết đã hủy → chặn")]
    public void UTC006() => Check(AccountTypes.Teacher, "Cancelled", Caller, 0, "Tiết đã hủy nên không điểm danh.");

    [UtFact("UTC007", N, "School Admin, tiết hôm qua → được ghi (nhập bù)")]
    public void UTC007() => Check(AccountTypes.SchoolAdmin, "Scheduled", Other, -1, null);

    [UtFact("UTC008", B, "School Admin, tiết hôm nay → được ghi")]
    public void UTC008() => Check(AccountTypes.SchoolAdmin, "Scheduled", Other, 0, null);

    [UtFact("UTC009", B, "School Admin, tiết ngày mai → chưa diễn ra")]
    public void UTC009() => Check(AccountTypes.SchoolAdmin, "Scheduled", Other, 1, "Tiết chưa diễn ra. Chỉ nhập bù...");

    [UtFact("UTC010", A, "School Admin, tiết Chờ xử lý → chặn")]
    public void UTC010() => Check(AccountTypes.SchoolAdmin, "Pending", null, -1, "Tiết đang Chờ xử lý...");

    [UtFact("UTC011", A, "Hiệu trưởng → chỉ xem")]
    public void UTC011() => Check(AccountTypes.Principal, "Scheduled", Other, 0, "Chỉ xem số liệu, không sửa điểm danh.");

    [UtFact("UTC012", B, "Tiết bắt đầu 09:10, mở lúc 09:00 = now → được ghi")]
    public void UTC012() => Check(AccountTypes.Teacher, "Scheduled", Caller, 0, null, new TimeOnly(9, 10));

    [UtFact("UTC013", B, "Tiết bắt đầu 09:11, mở lúc 09:01 → chưa tới giờ")]
    public void UTC013() => Check(AccountTypes.Teacher, "Scheduled", Caller, 0,
        "Tiết chưa tới giờ. Điểm danh được từ 10 phút trước giờ bắt đầu tiết (09:01).", new TimeOnly(9, 11));

    [UtFact("UTC014", N, "School Admin, tiết bắt đầu 09:30 → được ghi (giới hạn 10 phút chỉ cho giáo viên)")]
    public void UTC014() => Check(AccountTypes.SchoolAdmin, "Scheduled", Other, 0, null, new TimeOnly(9, 30));
}

[Trait("Module", "ATT")]
[Trait("Function", "AttendanceRules.IsExcused")]
public class F02_AttendanceRules_IsExcused(ITestOutputHelper output) : UtTest(output)
{
    private const string Pre = "Approved leave of the student 09/11–11/11";
    private static readonly DateOnly From = new(2026, 11, 9), To = new(2026, 11, 11);

    /// <param name="slots">SlotIds của đơn: null = cả ngày; "1,2,3,4,5" = buổi sáng; "6,...,10" = buổi chiều; còn lại theo tiết.</param>
    private void Check(bool hasLeave, string? slots, int day, int slotId, bool expected, int leaveStudent = Ut.Dat, string pre = Pre,
        DateOnly? from = null, DateOnly? to = null)
    {
        var leaves = hasLeave ? new[] { new ApprovedLeave(leaveStudent, from ?? From, to ?? To, slots) } : [];
        E.Case(pre, $"leave.SlotIds = {slots ?? "empty (all day)"}, lesson date = {day:D2}/11, lesson periodSlotId = {slotId} ({(slotId <= 5 ? $"Morning {slotId}" : $"Afternoon {slotId - 5}")})",
            $"Return: {expected} ({(expected ? "Vắng có phép" : "Vắng không phép")})");
        var r = E.Returns(() => AttendanceRules.IsExcused(Ut.Dat, new DateOnly(2026, 11, day), slotId, leaves));
        Assert.Equal(expected, r);
    }

    [UtFact("UTC015", N, "Đơn cả ngày, tiết chiều trong khoảng → có phép")]
    public void UTC015() => Check(true, null, 10, Ut.Afternoon(1), true);

    [UtFact("UTC016", N, "Đơn buổi sáng (khung 1–5), tiết sáng 1 → có phép")]
    public void UTC016() => Check(true, "1,2,3,4,5", 10, Ut.Morning(1), true, pre: "Approved leave of the student on 10/11, morning (slots 1–5)", from: new(2026, 11, 10), to: new(2026, 11, 10));

    [UtFact("UTC017", A, "Đơn buổi sáng, tiết chiều 1 → không phép")]
    public void UTC017() => Check(true, "1,2,3,4,5", 10, Ut.Afternoon(1), false, pre: "Approved leave of the student on 10/11, morning (slots 1–5)", from: new(2026, 11, 10), to: new(2026, 11, 10));

    [UtFact("UTC018", B, "Tiết đúng ngày bắt đầu đơn → có phép")]
    public void UTC018() => Check(true, null, 9, Ut.Morning(1), true);

    [UtFact("UTC019", B, "Tiết ngày sau ngày kết thúc đơn → không phép")]
    public void UTC019() => Check(true, null, 12, Ut.Morning(1), false);

    [UtFact("UTC020", N, "Đơn theo khung \"1,3\", tiết sáng 3 → có phép")]
    public void UTC020() => Check(true, "1,3", 10, Ut.Morning(3), true, pre: "Approved leave of the student on 10/11, slots 1 and 3", from: new(2026, 11, 10), to: new(2026, 11, 10));

    [UtFact("UTC021", A, "Đơn theo khung \"1,3\", tiết sáng 2 → không phép")]
    public void UTC021() => Check(true, "1,3", 10, Ut.Morning(2), false, pre: "Approved leave of the student on 10/11, slots 1 and 3", from: new(2026, 11, 10), to: new(2026, 11, 10));

    [UtFact("UTC022", A, "Đơn của học sinh khác → không phép")]
    public void UTC022() => Check(true, null, 10, Ut.Morning(1), false, Ut.Nghia, "Approved leave belongs to another student");

    [UtFact("UTC023", A, "Không có đơn → không phép")]
    public void UTC023() => Check(false, null, 10, Ut.Morning(1), false, pre: "No approved leave");

    [UtFact("UTC024", N, "Đơn theo khung chiều \"6,7\", tiết chiều 2 (khung 7) → có phép")]
    public void UTC024() => Check(true, "6,7", 10, Ut.Afternoon(2), true, pre: "Approved leave of the student on 10/11, slots 6 and 7 (Afternoon 1–2)", from: new(2026, 11, 10), to: new(2026, 11, 10));

    [UtFact("UTC025", B, "Đơn khung \"1\" nhưng tiết ngày khác (11/11) → không phép")]
    public void UTC025() => Check(true, "1", 11, Ut.Morning(1), false, pre: "Approved leave of the student on 10/11, slot 1", from: new(2026, 11, 10), to: new(2026, 11, 10));
}

[Trait("Module", "ATT")]
[Trait("Function", "AttendanceRules.Label")]
public class F03_AttendanceRules_Label(ITestOutputHelper output) : UtTest(output)
{
    private void Check(string? status, bool excused, string expected)
    {
        E.Case("N/A", $"status = {UtEvidence.Format(status)}, excused = {excused}", $"Return: {expected}");
        var r = E.Returns(() => AttendanceRules.Label(status, excused));
        Assert.Equal(expected, r);
    }

    [UtFact("UTC026", N, "Present → Present")]
    public void UTC026() => Check("Present", false, AttendanceLabels.Present);

    [UtFact("UTC027", N, "Late → Late")]
    public void UTC027() => Check("Late", false, AttendanceLabels.Late);

    [UtFact("UTC028", N, "Absent + có phép → ExcusedAbsent")]
    public void UTC028() => Check("Absent", true, AttendanceLabels.ExcusedAbsent);

    [UtFact("UTC029", N, "Absent + không phép → UnexcusedAbsent")]
    public void UTC029() => Check("Absent", false, AttendanceLabels.UnexcusedAbsent);

    [UtFact("UTC030", B, "Không có bản ghi → NotMarked")]
    public void UTC030() => Check(null, false, AttendanceLabels.NotMarked);

    [UtFact("UTC031", B, "Present + có đơn → vẫn Present")]
    public void UTC031() => Check("Present", true, AttendanceLabels.Present);

    [UtFact("UTC032", B, "Không có bản ghi + có đơn → NotMarked")]
    public void UTC032() => Check(null, true, AttendanceLabels.NotMarked);
}

[Trait("Module", "ATT")]
[Trait("Function", "AttendanceService.TodayAsync")]
public class F04_AttendanceService_TodayAsync(ITestOutputHelper output) : UtTest(output)
{
    [UtFact("UTC033", N, "Hai tiết hôm nay ở 6A1 (một tiết đã điểm danh) → sắp theo giờ, sĩ số và số đã ghi đúng")]
    public async Task UTC033()
    {
        E.Case("phuonghtcb100025 (Hồ Thanh Phương) has 2 Scheduled lessons today in 6A1 (one already marked)", "caller = phuonghtcb100025",
            "Today's lessons ordered by time, RosterCount = enrolled students, MarkedCount = records");
        await using var env = await Att.EnvAsync(Ut.PhuongHt);
        await env.ArrangeAsync(db =>
        {
            db.Lesson(Ut.C6A1, Ut.Van, Ut.PhuongHt, Att.Today, Ut.Afternoon(1));
            var marked = db.Lesson(Ut.C6A1, Ut.Van, Ut.PhuongHt, Att.Today, Ut.Morning(1));
            db.Mark(marked, Ut.Thang, "Present", Ut.PhuongHt);
            db.Mark(marked, Ut.Hieu, "Present", Ut.PhuongHt);
            db.Mark(marked, Ut.ThaoVh, "Late", Ut.PhuongHt);
        });
        var list = await E.ReturnsAsync(() => env.Get<AttendanceService>().TodayAsync());
        Assert.Equal(2, list.Count);
        Assert.True(list[0].StartTime < list[1].StartTime);
        Assert.All(list, s => Assert.Equal(5, s.RosterCount));   // 6A1 có 5 học sinh
        Assert.Equal(3, list[0].MarkedCount);
        Assert.Equal(0, list[1].MarkedCount);
    }

    [UtFact("UTC034", N, "Tiết hôm nay đã hủy → có trong danh sách, Cancelled, CanWrite = false")]
    public async Task UTC034()
    {
        E.Case("phuonghtcb100025 (Hồ Thanh Phương) has a Cancelled lesson today", "caller = phuonghtcb100025",
            "Cancelled lesson listed with Status = Cancelled, CanWrite = false");
        await using var env = await Att.EnvAsync(Ut.PhuongHt);
        await env.ArrangeAsync(db => db.Lesson(Ut.C6A1, Ut.Van, Ut.PhuongHt, Att.Today, Ut.Afternoon(1), "Cancelled"));
        var list = await E.ReturnsAsync(() => env.Get<AttendanceService>().TodayAsync());
        var s = Assert.Single(list);
        Assert.Equal("Cancelled", s.Status);
        Assert.False(s.CanWrite);
    }

    [UtFact("UTC035", B, "Tiết hôm qua → không có trong danh sách")]
    public async Task UTC035()
    {
        E.Case("phuonghtcb100025 (Hồ Thanh Phương) has a lesson yesterday", "caller = phuonghtcb100025", "Yesterday's lesson not listed");
        await using var env = await Att.EnvAsync(Ut.PhuongHt);
        await env.ArrangeAsync(db => db.Lesson(Ut.C6A1, Ut.Van, Ut.PhuongHt, Att.Today.AddDays(-1), Ut.Morning(1)));
        var list = await E.ReturnsAsync(() => env.Get<AttendanceService>().TodayAsync());
        Assert.Empty(list);
    }

    [UtFact("UTC036", A, "Giáo viên không có tiết hôm nay → danh sách rỗng")]
    public async Task UTC036()
    {
        E.Case("trangptcb100019 (Phạm Thùy Trang) has no lesson today", "caller = trangptcb100019", "Empty list");
        await using var env = await Att.EnvAsync(Ut.TrangPt);
        var list = await E.ReturnsAsync(() => env.Get<AttendanceService>().TodayAsync());
        Assert.Empty(list);
    }
}

[Trait("Module", "ATT")]
[Trait("Function", "AttendanceService.GetSheetAsync")]
public class F05_AttendanceService_GetSheetAsync(ITestOutputHelper output) : UtTest(output)
{
    private const string Pre = "Lesson 8A1 Scheduled today, teacher = huyhacb100017 (Hoàng Anh Huy)";

    private static async Task<(UtEnv, TeachingSession)> ArrangeAsync(int caller, int dayOffset = 0, Action<MsmsDbContext, TeachingSession>? more = null)
    {
        var env = await Att.EnvAsync(caller);
        TeachingSession s = null!;
        await env.ArrangeAsync(db =>
        {
            s = db.Lesson(Ut.C8A1, Ut.Tin, Ut.Huy, Att.Today.AddDays(dayOffset), Ut.Morning(2));
            more?.Invoke(db, s);
        });
        return (env, s);
    }

    private async Task ReadOnly(int caller, string callerLabel)
    {
        E.Case(Pre, $"caller = {callerLabel}, sessionId = id of the lesson", "Read-only, ReadOnlyReason returned");
        var (env, s) = await ArrangeAsync(caller);
        await using var _ = env;
        var sheet = await E.ReturnsAsync(() => env.Get<AttendanceService>().GetSheetAsync(s.SessionId));
        Assert.NotNull(sheet.ReadOnlyReason);
        Assert.False(sheet.IsAdminMode);
    }

    [UtFact("UTC037", N, "Giáo viên của tiết → bảng sửa được, 5 học sinh")]
    public async Task UTC037()
    {
        E.Case(Pre, "caller = huyhacb100017 (teacher of the lesson)", "Sheet editable: ReadOnlyReason = null, IsAdminMode = false, 5 students");
        var (env, s) = await ArrangeAsync(Ut.Huy);
        await using var _ = env;
        var sheet = await E.ReturnsAsync(() => env.Get<AttendanceService>().GetSheetAsync(s.SessionId));
        Assert.Null(sheet.ReadOnlyReason);
        Assert.False(sheet.IsAdminMode);
        Assert.Equal(5, sheet.Students.Count);
    }

    [UtFact("UTC038", N, "School Admin mở tiết hôm qua → chế độ nhập bù")]
    public async Task UTC038()
    {
        E.Case("Lesson 8A1 dated yesterday", "caller = admin123 (School Admin)", "IsAdminMode = true (backfill banner)");
        var (env, s) = await ArrangeAsync(Ut.Admin, -1);
        await using var _ = env;
        var sheet = await E.ReturnsAsync(() => env.Get<AttendanceService>().GetSheetAsync(s.SessionId));
        Assert.True(sheet.IsAdminMode);
    }

    [UtFact("UTC039", N, "Hiệu trưởng → chỉ đọc")]
    public Task UTC039() => ReadOnly(Ut.Trung, "trungpccb100002 (Principal)");

    [UtFact("UTC040", N, "Hiệu phó phụ trách PH1 → chỉ đọc")]
    public Task UTC040() => ReadOnly(Ut.Lan, "landtcb100003 (Vice Principal leading PH1)");

    [UtFact("UTC041", N, "Chủ nhiệm 8A1 → chỉ đọc")]
    public Task UTC041() => ReadOnly(Ut.Hanh, "hanhhbcb100023 (homeroom teacher of 8A1)");

    [UtFact("UTC042", A, "Giáo viên không liên quan → 403")]
    public async Task UTC042()
    {
        E.Case(Pre, "caller = kientdcb100005 (unrelated teacher)", "403 \"Không có quyền xem điểm danh của tiết này.\"");
        var (env, s) = await ArrangeAsync(Ut.Kien);
        await using var _ = env;
        await E.ThrowsAsync(403, "Không có quyền xem điểm danh của tiết này.", () => env.Get<AttendanceService>().GetSheetAsync(s.SessionId));
    }

    [UtFact("UTC043", A, "Tiết không tồn tại → 404")]
    public async Task UTC043()
    {
        E.Case("N/A", "caller = admin123, sessionId = 999999", "404 \"Không tìm thấy tiết học.\"");
        await using var env = await Att.EnvAsync(Ut.Admin);
        await E.ThrowsAsync(404, "Không tìm thấy tiết học.", () => env.Get<AttendanceService>().GetSheetAsync(999999));
    }

    [UtFact("UTC044", B, "Học sinh vào 8A1 từ ngày mai → không có trong bảng hôm nay")]
    public async Task UTC044()
    {
        E.Case(Pre + " / thangtvhs100034 (Trần Văn Thắng) enrolled in 8A1 from tomorrow only (test data)", "caller = huyhacb100017",
            "Roster follows enrollment on the lesson date");
        var (env, s) = await ArrangeAsync(Ut.Huy, more: (db, _) => db.Enrollment.Add(new Enrollment
        {
            StudentId = Ut.Thang, ClassId = Ut.C8A1, StartDate = Att.Today.AddDays(1), CreatedAt = UtArrange.Created,
        }));
        await using var _ = env;
        var sheet = await E.ReturnsAsync(() => env.Get<AttendanceService>().GetSheetAsync(s.SessionId));
        Assert.DoesNotContain(sheet.Students, r => r.StudentId == Ut.Thang);
        Assert.Equal(5, sheet.Students.Count);
    }

    [UtFact("UTC045", N, "Vắng + đơn nghỉ buổi sáng đã duyệt → ExcusedAbsent")]
    public async Task UTC045()
    {
        E.Case(Pre + " / nghiadhhs100064 (Đặng Hữu Nghĩa) marked Absent, approved leave today for the whole morning (slots 1-5)", "caller = huyhacb100017",
            "nghiadhhs100064's label = ExcusedAbsent");
        var (env, s) = await ArrangeAsync(Ut.Huy, more: (db, lesson) =>
        {
            db.Mark(lesson, Ut.Nghia, "Absent", Ut.Huy);
            db.Leave(Ut.Nghia, Ut.QuangMm, Ut.C8A1, Att.Today, Att.Today, "1,2,3,4,5", "Approved");
        });
        await using var _ = env;
        var sheet = await E.ReturnsAsync(() => env.Get<AttendanceService>().GetSheetAsync(s.SessionId));
        Assert.Equal(AttendanceLabels.ExcusedAbsent, sheet.Students.Single(r => r.StudentId == Ut.Nghia).Label);
    }
}

[Trait("Module", "ATT")]
[Trait("Function", "AttendanceService.SaveAsync")]
public class F06_AttendanceService_SaveAsync(ITestOutputHelper output) : UtTest(output)
{
    private const string Pre = "now = 11/11/2026 09:00; today's lesson starts 08:00 unless stated otherwise";
    private const string Lesson = "Lesson 8A1 Scheduled, date = today, teacher = huyhacb100017 (Hoàng Anh Huy)";
    private const string ThreeItems = "datmxhs100067: Present; nghiadhhs100064: Late; dunghkhs100065: Absent";

    private static readonly SaveAttendanceRequest Three = new([
        new(Ut.Dat, "Present", null), new(Ut.Nghia, "Late", null), new(Ut.DungHk, "Absent", null)]);

    private static async Task<(UtEnv, TeachingSession)> ArrangeAsync(int caller, int dayOffset = 0, string status = "Scheduled",
        TimeOnly? start = null, bool teacherMarked = false)
    {
        var env = await Att.EnvAsync(caller);
        TeachingSession s = null!;
        await env.ArrangeAsync(db =>
        {
            var slot = start is { } t ? db.NewSlot("Morning", 7, t, t.AddMinutes(45)) : Att.Slot0800(db);
            s = new TeachingSession { ClassId = Ut.C8A1, SubjectId = Ut.Tin, TeacherId = status == "Pending" ? null : Ut.Huy,
                SessionDate = Att.Today.AddDays(dayOffset), PeriodSlot = slot, Status = status, Source = "Timetable", CreatedAt = UtArrange.Created };
            db.TeachingSession.Add(s);
            if (teacherMarked)
            {
                db.Mark(s, Ut.Dat, "Present", Ut.Huy);
                db.Mark(s, Ut.Nghia, "Late", Ut.Huy);
                db.Mark(s, Ut.DungHk, "Absent", Ut.Huy);
            }
        });
        return (env, s);
    }

    private static async Task<List<AttendanceRecord>> RecordsAsync(UtEnv env, long id)
    {
        await using var db = env.NewDb();
        return await db.AttendanceRecord.AsNoTracking().Where(a => a.SessionId == id).ToListAsync();
    }

    private static async Task<List<AuditLog>> AuditAsync(UtEnv env)
    {
        await using var db = env.NewDb();
        return await db.AuditLog.AsNoTracking().Where(l => l.Action == AuditActions.CorrectAttendance).ToListAsync();
    }

    private async Task TeacherSaves(UtEnv env, TeachingSession s, SaveAttendanceRequest r, int expectedRows)
    {
        await E.ReturnsAsync(() => env.Get<AttendanceService>().SaveAsync(s.SessionId, r));
        var rows = await RecordsAsync(env, s.SessionId);
        var audit = await AuditAsync(env);
        E.Actual($"Records = {rows.Count}; IsBackfilled = [{string.Join(", ", rows.Select(x => x.IsBackfilled))}]; RecordedBy = [{string.Join(", ", rows.Select(x => x.RecordedByPersonId))}]; audit entries = {audit.Count}");
        Assert.Equal(expectedRows, rows.Count);
        Assert.All(rows, x => { Assert.False(x.IsBackfilled); Assert.Equal(Ut.Huy, x.RecordedByPersonId); });
        Assert.Empty(audit);
    }

    private async Task Fails(UtEnv env, TeachingSession s, SaveAttendanceRequest r, int status, string expected) =>
        await E.ThrowsAsync(status, expected, () => env.Get<AttendanceService>().SaveAsync(s.SessionId, r));

    [UtFact("UTC046", N, "Giáo viên của tiết lưu 3 học sinh → mỗi em một bản ghi, không ghi Audit")]
    public async Task UTC046()
    {
        E.Case(Pre + " / " + Lesson, "caller = huyhacb100017 (teacher of the lesson), items = " + ThreeItems,
            "One record per student, IsBackfilled = false, RecordedBy = caller; No Audit Log entry for the teacher's own save");
        var (env, s) = await ArrangeAsync(Ut.Huy);
        await using var _ = env;
        await TeacherSaves(env, s, Three, 3);
    }

    [UtFact("UTC047", N, "Sửa bản ghi đã có (Present → Late) → cập nhật, không thêm dòng")]
    public async Task UTC047()
    {
        E.Case(Pre + " / " + Lesson + " / Records already saved by the teacher", "caller = huyhacb100017, items = datmxhs100067: Present → Late",
            "Existing record updated (UpdatedBy, UpdatedAt), no new row");
        var (env, s) = await ArrangeAsync(Ut.Huy, teacherMarked: true);
        await using var _ = env;
        await E.ReturnsAsync(() => env.Get<AttendanceService>().SaveAsync(s.SessionId, new([new(Ut.Dat, "Late", null)])));
        var rows = await RecordsAsync(env, s.SessionId);
        var linh = rows.Single(x => x.StudentId == Ut.Dat);
        E.Actual($"Records = {rows.Count}; Linh: {linh.Status}, UpdatedBy = {linh.UpdatedByPersonId}, UpdatedAt = {linh.UpdatedAt}");
        Assert.Equal(3, rows.Count);
        Assert.Equal("Late", linh.Status);
        Assert.Equal(Ut.Huy, linh.UpdatedByPersonId);
        Assert.Equal(Att.Now, linh.UpdatedAt);
    }

    [UtFact("UTC048", A, "Giáo viên lưu tiết hôm qua → 400")]
    public async Task UTC048()
    {
        E.Case(Pre + " / Lesson dated yesterday", "caller = huyhacb100017, items = " + ThreeItems, "400 \"Tiết đã qua ngày, giáo viên không sửa được nữa...\"");
        var (env, s) = await ArrangeAsync(Ut.Huy, -1);
        await using var _ = env;
        await Fails(env, s, Three, 400, "Tiết đã qua ngày, giáo viên không sửa được nữa...");
    }

    [UtFact("UTC049", A, "Giáo viên khác lưu → 403")]
    public async Task UTC049()
    {
        E.Case(Pre + " / " + Lesson, "caller = kientdcb100005 (another teacher), items = " + ThreeItems,
            "403 \"Chỉ giáo viên của tiết mới điểm danh được tiết này.\"");
        var (env, s) = await ArrangeAsync(Ut.Kien);
        await using var _ = env;
        await Fails(env, s, Three, 403, "Chỉ giáo viên của tiết mới điểm danh được tiết này.");
    }

    [UtFact("UTC050", A, "Tiết Chờ xử lý → 400")]
    public async Task UTC050()
    {
        E.Case(Pre + " / Lesson status Pending (no teacher)", "caller = huyhacb100017, items = " + ThreeItems, "400 \"Tiết đang Chờ xử lý...\"");
        var (env, s) = await ArrangeAsync(Ut.Huy, status: "Pending");
        await using var _ = env;
        await Fails(env, s, Three, 400, "Tiết đang Chờ xử lý...");
    }

    [UtFact("UTC051", A, "Tiết đã hủy → 400")]
    public async Task UTC051()
    {
        E.Case(Pre + " / Lesson status Cancelled", "caller = huyhacb100017, items = " + ThreeItems, "400 \"Tiết đã hủy nên không điểm danh.\"");
        var (env, s) = await ArrangeAsync(Ut.Huy, status: "Cancelled");
        await using var _ = env;
        await Fails(env, s, Three, 400, "Tiết đã hủy nên không điểm danh.");
    }

    [UtFact("UTC052", A, "Trạng thái \"Excused\" → 400")]
    public async Task UTC052()
    {
        E.Case(Pre + " / " + Lesson, "caller = huyhacb100017, items = datmxhs100067: status \"Excused\"",
            "400 \"Trạng thái điểm danh chỉ nhận Có mặt, Muộn hoặc Vắng.\"");
        var (env, s) = await ArrangeAsync(Ut.Huy);
        await using var _ = env;
        await Fails(env, s, new([new(Ut.Dat, "Excused", null)]), 400, "Trạng thái điểm danh chỉ nhận Có mặt, Muộn hoặc Vắng.");
    }

    [UtFact("UTC053", A, "Học sinh không thuộc 8A1 → 400")]
    public async Task UTC053()
    {
        E.Case(Pre + " / " + Lesson, "caller = huyhacb100017, items = 10 (thangtvhs100034, 6A1, not in the 8A1 roster): Present",
            "400 \"Có học sinh không thuộc lớp vào ngày của tiết...\"");
        var (env, s) = await ArrangeAsync(Ut.Huy);
        await using var _ = env;
        await Fails(env, s, new([new(Ut.Thang, "Present", null)]), 400, "Có học sinh không thuộc lớp vào ngày của tiết...");
    }

    [UtFact("UTC054", A, "Một học sinh xuất hiện hai lần → 400")]
    public async Task UTC054()
    {
        E.Case(Pre + " / " + Lesson, "caller = huyhacb100017, items = datmxhs100067: Present; datmxhs100067: Late",
            "400 \"Một học sinh xuất hiện hai lần trong bảng...\"");
        var (env, s) = await ArrangeAsync(Ut.Huy);
        await using var _ = env;
        await Fails(env, s, new([new(Ut.Dat, "Present", null), new(Ut.Dat, "Late", null)]), 400, "Một học sinh xuất hiện hai lần trong bảng...");
    }

    [UtFact("UTC055", B, "Danh sách rỗng → 400")]
    public async Task UTC055()
    {
        E.Case(Pre + " / " + Lesson, "caller = huyhacb100017, items = [] (empty list)", "400 \"Chưa có học sinh nào được điểm danh...\"");
        var (env, s) = await ArrangeAsync(Ut.Huy);
        await using var _ = env;
        await Fails(env, s, new([]), 400, "Chưa có học sinh nào được điểm danh...");
    }

    [UtFact("UTC056", N, "School Admin nhập bù tiết hôm qua → IsBackfilled = true, ghi Audit điểm danh")]
    public async Task UTC056()
    {
        E.Case(Pre + " / Lesson dated yesterday", "caller = admin123 (School Admin), items = " + ThreeItems,
            "Records saved with IsBackfilled = true, RecordedBy = School Admin; Audit Log \"Nhập bù hoặc sửa điểm danh\" (category \"Điểm danh\") with the number of backfilled records");
        var (env, s) = await ArrangeAsync(Ut.Admin, -1);
        await using var _ = env;
        await E.ReturnsAsync(() => env.Get<AttendanceService>().SaveAsync(s.SessionId, Three));
        var rows = await RecordsAsync(env, s.SessionId);
        var audit = Assert.Single(await AuditAsync(env));
        E.Actual($"Records = {rows.Count}; audit category = {audit.Category}; detail = {audit.Detail}");
        Assert.Equal(3, rows.Count);
        Assert.All(rows, x => { Assert.True(x.IsBackfilled); Assert.Equal(Ut.Admin, x.RecordedByPersonId); });
        Assert.Equal(AuditCategories.Attendance, audit.Category);
        Assert.Contains("3", audit.Detail ?? "");
    }

    [UtFact("UTC057", B, "School Admin nhập tiết ngày mai → 400")]
    public async Task UTC057()
    {
        E.Case(Pre + " / Lesson dated tomorrow", "caller = admin123 (School Admin), items = " + ThreeItems, "400 \"Tiết chưa diễn ra. Chỉ nhập bù...\"");
        var (env, s) = await ArrangeAsync(Ut.Admin, 1);
        await using var _ = env;
        await Fails(env, s, Three, 400, "Tiết chưa diễn ra. Chỉ nhập bù...");
    }

    [UtFact("UTC058", B, "Ghi chú 255 ký tự → lưu")]
    public async Task UTC058()
    {
        E.Case(Pre + " / " + Lesson, "caller = huyhacb100017, items = datmxhs100067: Present, note = 255 characters",
            "One record per student, IsBackfilled = false, RecordedBy = caller");
        var (env, s) = await ArrangeAsync(Ut.Huy);
        await using var _ = env;
        await TeacherSaves(env, s, new([new(Ut.Dat, "Present", new string('n', 255))]), 1);
    }

    [UtFact("UTC059", B, "Ghi chú 256 ký tự → 400")]
    public async Task UTC059()
    {
        E.Case(Pre + " / " + Lesson, "caller = huyhacb100017, items = datmxhs100067: Present, note = 256 characters", "400 \"Ghi chú tối đa 255 ký tự...\"");
        var (env, s) = await ArrangeAsync(Ut.Huy);
        await using var _ = env;
        await Fails(env, s, new([new(Ut.Dat, "Present", new string('n', 256))]), 400, "Ghi chú tối đa 255 ký tự...");
    }

    [UtFact("UTC060", N, "School Admin sửa bản ghi của giáo viên (Có mặt → Muộn) → cập nhật, Audit ghi trước → sau")]
    public async Task UTC060()
    {
        E.Case(Pre + " / Lesson dated yesterday / Records already saved by the teacher", "caller = admin123 (School Admin), items = datmxhs100067: Present → Late",
            "Existing record updated (UpdatedBy, UpdatedAt), no new row; Audit Log \"Nhập bù hoặc sửa điểm danh\" with old → new value (Có mặt → Muộn)");
        var (env, s) = await ArrangeAsync(Ut.Admin, -1, teacherMarked: true);
        await using var _ = env;
        await E.ReturnsAsync(() => env.Get<AttendanceService>().SaveAsync(s.SessionId, new([new(Ut.Dat, "Late", null)])));
        var rows = await RecordsAsync(env, s.SessionId);
        var linh = rows.Single(x => x.StudentId == Ut.Dat);
        var audit = Assert.Single(await AuditAsync(env));
        E.Actual($"Records = {rows.Count}; Linh {linh.Status}, UpdatedBy {linh.UpdatedByPersonId}; audit detail = {audit.Detail}");
        Assert.Equal(3, rows.Count);
        Assert.Equal("Late", linh.Status);
        Assert.Equal(Ut.Admin, linh.UpdatedByPersonId);
        Assert.NotNull(linh.UpdatedAt);
        Assert.Contains("Có mặt → Muộn", audit.Detail ?? "");
    }

    [UtFact("UTC061", B, "Tiết bắt đầu 09:15 (mở 09:05), now 09:00 → 400 chưa tới giờ")]
    public async Task UTC061()
    {
        E.Case(Pre + " / " + Lesson + ", starts 09:15 (window opens 09:05)", "caller = huyhacb100017, items = " + ThreeItems,
            "400 \"Tiết chưa tới giờ. Điểm danh được từ 10 phút trước giờ bắt đầu tiết (09:05).\"");
        var (env, s) = await ArrangeAsync(Ut.Huy, start: new TimeOnly(9, 15));
        await using var _ = env;
        await Fails(env, s, Three, 400, "Tiết chưa tới giờ. Điểm danh được từ 10 phút trước giờ bắt đầu tiết (09:05).");
    }

    [UtFact("UTC062", B, "Tiết bắt đầu 09:10 (mở 09:00 = now) → lưu được")]
    public async Task UTC062()
    {
        E.Case(Pre + " / " + Lesson + ", starts 09:10 (window opens 09:00 = now)", "caller = huyhacb100017, items = " + ThreeItems,
            "One record per student, IsBackfilled = false, RecordedBy = caller; No Audit Log entry");
        var (env, s) = await ArrangeAsync(Ut.Huy, start: new TimeOnly(9, 10));
        await using var _ = env;
        await TeacherSaves(env, s, Three, 3);
    }
}

[Trait("Module", "ATT")]
[Trait("Function", "AttendanceService.ClassSessionsAsync")]
public class F07_AttendanceService_ClassSessionsAsync(ITestOutputHelper output) : UtTest(output)
{
    private const string Pre = "Class 7A1 has 5 lessons 05/11–11/11: past unmarked, past marked, today unmarked, past Pending, past Cancelled";
    private static readonly DateOnly From = new(2026, 11, 5);

    private static async Task<(UtEnv, TeachingSession Missing)> ArrangeAsync(int caller)
    {
        var env = await Att.EnvAsync(caller);
        TeachingSession missing = null!;
        await env.ArrangeAsync(db =>
        {
            missing = db.Lesson(Ut.C7A1, Ut.Van, Ut.PhuongHt, new(2026, 11, 5), Ut.Morning(1));
            var marked = db.Lesson(Ut.C7A1, Ut.Van, Ut.PhuongHt, new(2026, 11, 6), Ut.Morning(1));
            db.Mark(marked, Ut.Quan, "Present", Ut.PhuongHt);
            db.Lesson(Ut.C7A1, Ut.Van, Ut.PhuongHt, Att.Today, Ut.Afternoon(1));
            db.Lesson(Ut.C7A1, Ut.Van, null, new(2026, 11, 9), Ut.Morning(1), "Pending");
            db.Lesson(Ut.C7A1, Ut.Van, Ut.PhuongHt, new(2026, 11, 10), Ut.Morning(1), "Cancelled");
        });
        return (env, missing);
    }

    private async Task Lists(int caller, string callerLabel, bool missing, DateOnly from, string range, bool boundary = false)
    {
        E.Case(Pre, $"caller = {callerLabel}, classId = 7A1, from–to = {range}, missing = {missing}",
            missing ? "Only the past Scheduled lesson with no record (1 lesson), IsMissing = true" : "All 5 lessons in range");
        var (env, m) = await ArrangeAsync(caller);
        await using var _ = env;
        var list = await E.ReturnsAsync(() => env.Get<AttendanceService>().ClassSessionsAsync(Ut.C7A1, from, Att.Today, missing));
        if (missing)
        {
            var only = Assert.Single(list);
            Assert.Equal(m.SessionId, only.SessionId);
            Assert.True(only.IsMissing);
        }
        else Assert.Equal(5, list.Count);
    }

    private async Task Fails(int classId, DateOnly from, DateOnly to, string range, int status, string expected)
    {
        E.Case("N/A", $"caller = admin123 (School Admin), classId = {classId}, from–to = {range}, missing = false", $"{status} \"{expected}\"");
        await using var env = await Att.EnvAsync(Ut.Admin);
        await E.ThrowsAsync(status, expected, () => env.Get<AttendanceService>().ClassSessionsAsync(classId, from, to, false));
    }

    [UtFact("UTC063", N, "School Admin, chỉ tiết thiếu điểm danh → 1 tiết")]
    public Task UTC063() => Lists(Ut.Admin, "admin123 (School Admin)", true, From, "05/11 → 11/11");

    [UtFact("UTC064", N, "School Admin, tất cả → 5 tiết")]
    public Task UTC064() => Lists(Ut.Admin, "admin123 (School Admin)", false, From, "05/11 → 11/11");

    [UtFact("UTC065", N, "Hiệu phó PH1, tất cả → 5 tiết")]
    public Task UTC065() => Lists(Ut.Lan, "landtcb100003 (Vice Principal leading PH1)", false, From, "05/11 → 11/11");

    [UtFact("UTC066", N, "Hiệu trưởng, chỉ tiết thiếu → 1 tiết")]
    public Task UTC066() => Lists(Ut.Trung, "trungpccb100002 (Principal)", true, From, "05/11 → 11/11");

    [UtFact("UTC067", B, "Khoảng 62 ngày → 5 tiết")]
    public Task UTC067() => Lists(Ut.Admin, "admin123 (School Admin)", false, Att.Today.AddDays(-62), "62 days (to = from + 62: 10/09 → 11/11)");

    [UtFact("UTC068", B, "Khoảng 63 ngày → 400")]
    public Task UTC068() => Fails(Ut.C7A1, Att.Today.AddDays(-63), Att.Today, "63 days (to = from + 63: 09/09 → 11/11)", 400, Att.Range62);

    [UtFact("UTC069", A, "Ngày kết thúc trước ngày bắt đầu → 400")]
    public Task UTC069() => Fails(Ut.C7A1, Att.Today, From, "to < from (11/11 → 05/11)", 400, Att.RangeOrder);

    [UtFact("UTC070", A, "Lớp không tồn tại → 404")]
    public Task UTC070() => Fails(999999, From, Att.Today, "05/11 → 11/11", 404, "Không tìm thấy lớp.");
}

[Trait("Module", "ATT")]
[Trait("Function", "AttendanceService.ChildAsync")]
public class F08_AttendanceService_ChildAsync(ITestOutputHelper output) : UtTest(output)
{
    private const string Pre = "Caller = quangmmph100068 (Mai Minh Quang), linked to datmxhs100067 (Mai Xuân Đạt) (8A1)";
    private static readonly DateOnly D5 = new(2026, 11, 5), D7 = new(2026, 11, 7);

    private static async Task<UtEnv> EnvAsync(DateTime? now = null)
    {
        return await Att.EnvAsync(Ut.QuangMm, now);
    }

    private async Task Fails(int student, DateOnly from, DateOnly to, string range, int status, string expected, string pre = Pre)
    {
        E.Case(pre, $"studentId = {student}, from–to = {range}", $"{status} \"{expected}\"");
        await using var env = await EnvAsync();
        await E.ThrowsAsync(status, expected, () => env.Get<AttendanceService>().ChildAsync(student, from, to));
    }

    [UtFact("UTC071", N, "Tuần 05–07/11 → 5 mục (bỏ tiết hủy), mỗi nhãn đếm 1")]
    public async Task UTC071()
    {
        E.Case(Pre + " / datmxhs100067 05–07/11: Present, Absent + approved leave, Absent, not marked, Late, one Cancelled lesson",
            "studentId = 67, from–to = 05/11 → 07/11",
            "5 items (Cancelled excluded) with labels Present, ExcusedAbsent, UnexcusedAbsent, NotMarked, Late; Counts = 1 for each of the five labels");
        await using var env = await EnvAsync();
        await env.ArrangeAsync(db => Att.LinhWeek(db));
        var r = await E.ReturnsAsync(() => env.Get<AttendanceService>().ChildAsync(Ut.Dat, D5, D7));
        E.Actual("Counts: " + Att.Counts(r.Counts));
        Assert.Equal(5, r.Items.Count);
        Assert.Equal(
            new[] { AttendanceLabels.Present, AttendanceLabels.ExcusedAbsent, AttendanceLabels.UnexcusedAbsent, AttendanceLabels.NotMarked, AttendanceLabels.Late }.Order(),
            r.Items.Select(i => i.Label).Order());
        Att.OnePerLabel(r.Counts);
    }

    [UtFact("UTC072", N, "Vắng 14/11 chiều, đơn đang chờ rồi được duyệt → nhãn đổi sang có phép ngay")]
    public async Task UTC072()
    {
        E.Case(Pre + " / datmxhs100067 Absent 14/11 afternoon with a Pending leave, approved later", "studentId = 67, from–to = 14/11 → 14/11",
            "Label changes UnexcusedAbsent → ExcusedAbsent right after approval");
        await using var env = await EnvAsync(new DateTime(2026, 11, 14, 18, 0, 0));
        var d14 = new DateOnly(2026, 11, 14);
        LeaveRequest leave = null!;
        await env.ArrangeAsync(db =>
        {
            var s = db.Lesson(Ut.C8A1, Ut.Tin, Ut.Huy, d14, Ut.Afternoon(1));
            db.Mark(s, Ut.Dat, "Absent", Ut.Huy);
            leave = db.Leave(Ut.Dat, Ut.QuangMm, Ut.C8A1, d14, d14, "6,7,8,9,10");
        });
        var before = (await env.Fresh<AttendanceService>().ChildAsync(Ut.Dat, d14, d14)).Items.Single().Label;
        await env.ArrangeAsync(async db => (await db.LeaveRequest.FirstAsync(l => l.LeaveRequestId == leave.LeaveRequestId)).Status = "Approved");
        var after = (await env.Fresh<AttendanceService>().ChildAsync(Ut.Dat, d14, d14)).Items.Single().Label;
        E.Actual($"Label before approval = {before}; after approval = {after}");
        Assert.Equal(AttendanceLabels.UnexcusedAbsent, before);
        Assert.Equal(AttendanceLabels.ExcusedAbsent, after);
    }

    [UtFact("UTC073", B, "Tiết tương lai 13/11 chưa điểm danh → có trong danh sách, mọi số đếm = 0")]
    public async Task UTC073()
    {
        E.Case(Pre + " / Future lesson 13/11 (not marked)", "studentId = 67, from–to = 13/11 → 13/11", "Future lesson listed but all counts = 0");
        await using var env = await EnvAsync();
        var d13 = new DateOnly(2026, 11, 13);
        await env.ArrangeAsync(db => db.Lesson(Ut.C8A1, Ut.Tin, Ut.Huy, d13, Ut.Morning(1)));
        var r = await E.ReturnsAsync(() => env.Get<AttendanceService>().ChildAsync(Ut.Dat, d13, d13));
        Assert.Single(r.Items);
        Assert.Equal(new AttendanceCountsDto(0, 0, 0, 0, 0), r.Counts);
    }

    [UtFact("UTC074", A, "Học sinh không liên kết → 403")]
    public Task UTC074() => Fails(Ut.Thang, D5, D7, "05/11 → 07/11", 403, "Học sinh này không được liên kết với tài khoản phụ huynh này.", "N/A");

    [UtFact("UTC075", B, "Khoảng 62 ngày → chấp nhận")]
    public async Task UTC075()
    {
        E.Case(Pre, "studentId = 67, from–to = 62 days (to = from + 62)", "Request accepted");
        await using var env = await EnvAsync();
        await E.ReturnsAsync(() => env.Get<AttendanceService>().ChildAsync(Ut.Dat, Att.Today.AddDays(-62), Att.Today));
    }

    [UtFact("UTC076", B, "Khoảng 63 ngày → 400")]
    public Task UTC076() => Fails(Ut.Dat, Att.Today.AddDays(-63), Att.Today, "63 days (to = from + 63)", 400, Att.Range62);

    [UtFact("UTC077", A, "Ngày kết thúc trước ngày bắt đầu → 400")]
    public Task UTC077() => Fails(Ut.Dat, D7, D5, "to < from", 400, Att.RangeOrder);
}

[Trait("Module", "ATT")]
[Trait("Function", "AttendanceService.MineAsync")]
public class F09_AttendanceService_MineAsync(ITestOutputHelper output) : UtTest(output)
{
    private const string Pre = "Caller = datmxhs100067 (Mai Xuân Đạt) (8A1) with lessons 05–07/11 as in ChildAsync";
    private static readonly DateOnly D5 = new(2026, 11, 5), D7 = new(2026, 11, 7);

    [UtFact("UTC078", N, "Tuần 05–07/11 → chỉ dữ liệu của mình, mỗi nhãn đếm 1")]
    public async Task UTC078()
    {
        E.Case(Pre, "from–to = 05/11 → 07/11", "Own items only (StudentId = Linh), counts 1 per label");
        await using var env = await Att.EnvAsync(Ut.Dat);
        await env.ArrangeAsync(db =>
        {
            var lessons = Att.LinhWeek(db);
            db.Mark(lessons[0], Ut.Nghia, "Absent", Ut.Huy);   // dữ liệu của bạn khác không được lẫn vào
        });
        var r = await E.ReturnsAsync(() => env.Get<AttendanceService>().MineAsync(D5, D7));
        E.Actual("Counts: " + Att.Counts(r.Counts));
        Assert.Equal(Ut.Dat, r.StudentId);
        Att.OnePerLabel(r.Counts);
    }

    [UtFact("UTC079", B, "Khoảng 63 ngày → 400")]
    public async Task UTC079()
    {
        E.Case(Pre, "from–to = 63 days (to = from + 63)", $"400 \"{Att.Range62}\"");
        await using var env = await Att.EnvAsync(Ut.Dat);
        await E.ThrowsAsync(400, Att.Range62, () => env.Get<AttendanceService>().MineAsync(Att.Today.AddDays(-63), Att.Today));
    }

    [UtFact("UTC080", A, "Ngày kết thúc trước ngày bắt đầu → 400")]
    public async Task UTC080()
    {
        E.Case(Pre, "from–to = to < from", $"400 \"{Att.RangeOrder}\"");
        await using var env = await Att.EnvAsync(Ut.Dat);
        await E.ThrowsAsync(400, Att.RangeOrder, () => env.Get<AttendanceService>().MineAsync(D7, D5));
    }
}

[Trait("Module", "ATT")]
[Trait("Function", "AttendanceService.ClassSummaryAsync")]
public class F10_AttendanceService_ClassSummaryAsync(ITestOutputHelper output) : UtTest(output)
{
    private const string Pre = "8A1 has lessons 05–07/11 incl. one Cancelled (datmxhs100067, Mai Xuân Đạt's data)";
    private static readonly DateOnly D5 = new(2026, 11, 5), D7 = new(2026, 11, 7);

    private async Task<ClassAttendanceDto> Summary(int caller, string callerLabel, Action<MsmsDbContext>? more = null, string pre = Pre,
        string expected = "Roster with labels per lesson and counts; Cancelled lesson excluded")
    {
        E.Case(pre, $"caller = {callerLabel}, classId = 8A1, from–to = 05/11 → 07/11", expected);
        await using var env = await Att.EnvAsync(caller);
        List<TeachingSession> lessons = null!;
        await env.ArrangeAsync(db => { lessons = Att.LinhWeek(db); more?.Invoke(db); });
        var r = await E.ReturnsAsync(() => env.Get<AttendanceService>().ClassSummaryAsync(Ut.C8A1, D5, D7));
        Assert.Equal(5, r.Sessions.Count);
        Assert.DoesNotContain(r.Sessions, s => s.SessionId == lessons[5].SessionId);
        Att.OnePerLabel(r.Students.Single(s => s.StudentId == Ut.Dat).Counts);
        return r;
    }

    [UtFact("UTC081", N, "Chủ nhiệm 8A1 → bảng chuyên cần, bỏ tiết hủy")]
    public Task UTC081() => Summary(Ut.Hanh, "hanhhbcb100023 (homeroom teacher of 8A1)");

    [UtFact("UTC082", A, "Chủ nhiệm 7A1 xem 8A1 → 403")]
    public async Task UTC082()
    {
        E.Case(Pre, "caller = huyhacb100017 (homeroom teacher of 7A1), classId = 8A1, from–to = 05/11 → 07/11",
            "403 \"Không có quyền xem chuyên cần của lớp này.\"");
        await using var env = await Att.EnvAsync(Ut.Huy);
        await E.ThrowsAsync(403, "Không có quyền xem chuyên cần của lớp này.", () => env.Get<AttendanceService>().ClassSummaryAsync(Ut.C8A1, D5, D7));
    }

    [UtFact("UTC083", N, "Hiệu phó PH1 → bảng chuyên cần")]
    public Task UTC083() => Summary(Ut.Lan, "landtcb100003 (Vice Principal leading PH1)");

    [UtFact("UTC084", N, "School Admin → bảng chuyên cần")]
    public Task UTC084() => Summary(Ut.Admin, "admin123 (School Admin)");

    [UtFact("UTC085", N, "Hiệu trưởng → bảng chuyên cần")]
    public Task UTC085() => Summary(Ut.Trung, "trungpccb100002 (Principal)");

    [UtFact("UTC086", B, "Học sinh chỉ ghi danh 8A1 ngày 06/11 → chỉ có nhãn các tiết 06/11")]
    public async Task UTC086()
    {
        var r = await Summary(Ut.Hanh, "hanhhbcb100023 (homeroom teacher of 8A1)",
            db => db.Enrollment.Add(new Enrollment { StudentId = Ut.Thang, ClassId = Ut.C8A1, StartDate = new(2026, 11, 6), EndDate = new(2026, 11, 6), CreatedAt = UtArrange.Created }),
            Pre + " / thangtvhs100034 (Trần Văn Thắng) enrolled in 8A1 only on 06/11 (test data)", "thangtvhs100034 has labels only for lessons on 06/11");
        var bao = r.Students.Single(s => s.StudentId == Ut.Thang);
        var dates = r.Sessions.Where(s => bao.Labels.ContainsKey(s.SessionId)).Select(s => s.Date).Distinct().ToList();
        E.Actual($"thangtvhs100034 label dates = [{string.Join(", ", dates)}]");
        Assert.Equal([new DateOnly(2026, 11, 6)], dates);
    }

    [UtFact("UTC087", A, "Lớp không tồn tại → 404")]
    public async Task UTC087()
    {
        E.Case("N/A", "caller = admin123 (School Admin), classId = 999999, from–to = 05/11 → 07/11", "404 \"Không tìm thấy lớp.\"");
        await using var env = await Att.EnvAsync(Ut.Admin);
        await E.ThrowsAsync(404, "Không tìm thấy lớp.", () => env.Get<AttendanceService>().ClassSummaryAsync(999999, D5, D7));
    }

    [UtFact("UTC088", B, "Khoảng 63 ngày → 400")]
    public async Task UTC088()
    {
        E.Case("N/A", "caller = hanhhbcb100023 (homeroom teacher of 8A1), classId = 8A1, from–to = 63 days (to = from + 63)", $"400 \"{Att.Range62}\"");
        await using var env = await Att.EnvAsync(Ut.Hanh);
        await E.ThrowsAsync(400, Att.Range62, () => env.Get<AttendanceService>().ClassSummaryAsync(Ut.C8A1, Att.Today.AddDays(-63), Att.Today));
    }
}
