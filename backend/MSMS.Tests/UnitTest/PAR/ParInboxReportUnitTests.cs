using Microsoft.EntityFrameworkCore;
using MSMS.Api.Data;
using MSMS.Api.Data.Entities;
using MSMS.Api.Modules.Par.Dtos;
using MSMS.Api.Modules.Par.Services;
using MSMS.Tests.UnitTest.Infrastructure;
using MSMS.Tests.UnitTest.LRN;
using Xunit.Abstractions;
using static MSMS.Tests.UnitTest.Infrastructure.UtType;

// Report-5.1 Unit Test, sheet PAR (bổ sung): danh sách người liên hệ, hội thoại, đơn nghỉ và báo cáo tuần. Clock 16/11/2026 09:00.
namespace MSMS.Tests.UnitTest.PAR;

[Trait("Module", "PAR")]
[Trait("Function", "ConversationService.GetAvailableTeachersAsync")]
public class F11_ConversationService_GetAvailableTeachersAsync(ITestOutputHelper output) : UtTest(output)
{
    private const string Pre = "quynhdkhs100032 in 6A1, linked to haudaph100033; homeroom teacher kientdcb100005 also teaches Toán; 4 other subject teachers (published timetable)";

    private async Task<List<AvailableTeacherDto>> Lists(string pre, string expected, Action<MsmsDbContext>? arrange = null)
    {
        E.Case(pre, "caller = haudaph100033 (Đặng Anh Hậu), studentId = 32", expected);
        await using var env = await Par.EnvAsync(UtEnv.SeedAt, Ut.Hau);
        if (arrange is not null) await env.ArrangeAsync(arrange);
        return await E.ReturnsAsync(() => env.Get<ConversationService>().GetAvailableTeachersAsync(Ut.Quynh));
    }

    [UtFact("UTC075", N, "Phụ huynh xem giáo viên của con → chủ nhiệm đứng đầu, đủ giáo viên bộ môn")]
    public async Task UTC075()
    {
        var r = await Lists(Pre, "5 teachers; first = Trần Đức Kiên \"Giáo viên chủ nhiệm, phụ trách chuyên môn Toán\"; hanhhbcb100023 \"Phụ trách chuyên môn Ngữ văn\"");
        Assert.Equal(5, r.Count);
        Assert.Equal(Ut.Kien, r[0].StaffId);
        Assert.Equal("Giáo viên chủ nhiệm, phụ trách chuyên môn Toán", r[0].RoleDescription);
        Assert.Equal("Phụ trách chuyên môn Ngữ văn", r.Single(t => t.StaffId == Ut.Hanh).RoleDescription);
    }

    [UtFact("UTC076", B, "Chủ nhiệm không dạy môn nào của lớp → vẫn có trong danh sách")]
    public async Task UTC076()
    {
        var r = await Lists(Pre + " / homeroom teacher of 6A1 changed to tuannmcb100018 who teaches no subject there (test data)",
            "6 teachers; first = Ngô Minh Tuấn \"Giáo viên chủ nhiệm\"", db => db.HomeroomAssignment.Single(h => h.Id == Ut.HomeroomKien6A1).StaffId = Ut.Tuan);
        Assert.Equal(6, r.Count);
        Assert.Equal(Ut.Tuan, r[0].StaffId);
        Assert.Equal("Giáo viên chủ nhiệm", r[0].RoleDescription);
    }

    [UtFact("UTC077", A, "Học sinh hiện không thuộc lớp nào → danh sách rỗng")]
    public async Task UTC077() => Assert.Empty(await Lists("quynhdkhs100032 has no enrollment (test data)", "[] (empty list)",
        db => db.Enrollment.RemoveRange(db.Enrollment.Where(e => e.StudentId == Ut.Quynh))));

    [UtFact("UTC078", A, "Phụ huynh không liên kết với học sinh → 403")]
    public async Task UTC078()
    {
        E.Case("oanhtnph100035 is not linked to quynhdkhs100032", "caller = oanhtnph100035, studentId = 32", "403 \"Không có liên kết với học sinh này.\"");
        await using var env = await Par.EnvAsync(UtEnv.SeedAt, Ut.Oanh);
        await E.ThrowsAsync(403, "Không có liên kết với học sinh này.", () => env.Get<ConversationService>().GetAvailableTeachersAsync(Ut.Quynh));
    }
}

[Trait("Module", "PAR")]
[Trait("Function", "ConversationService.GetMyTeachingStudentsAsync")]
public class F12_ConversationService_GetMyTeachingStudentsAsync(ITestOutputHelper output) : UtTest(output)
{
    private async Task<List<TeachingStudentDto>> Lists(int caller, string pre, string expected, Action<MsmsDbContext>? arrange = null)
    {
        E.Case(pre, $"caller = {Ut.Who(caller)}", expected);
        await using var env = await Par.EnvAsync(UtEnv.SeedAt, caller);
        if (arrange is not null) await env.ArrangeAsync(arrange);
        return await E.ReturnsAsync(() => env.Get<ConversationService>().GetMyTeachingStudentsAsync());
    }

    [UtFact("UTC079", N, "Giáo viên dạy hai lớp → học sinh cả hai lớp, xếp theo lớp")]
    public async Task UTC079()
    {
        var r = await Lists(Ut.Kien, "kientdcb100005 is homeroom teacher of 6A1 and teaches Toán in 6A1, 7A1 (5 pupils each)", "10 pupils: 6A1 first, then 7A1; no duplicate");
        Assert.Equal(["6A1", "7A1"], r.Select(s => s.ClassName).Distinct());
        Assert.Equal(10, r.Count);
        Assert.Equal(10, r.Select(s => s.StudentId).Distinct().Count());
        Assert.Contains(r, s => s.StudentId == Ut.Quynh);
    }

    [UtFact("UTC080", N, "Giáo viên chỉ dạy một lớp, không chủ nhiệm → học sinh lớp đó")]
    public async Task UTC080()
    {
        var r = await Lists(Ut.PhuongHt, "phuonghtcb100025 teaches Ngữ văn in 6A2 only", "Pupils of 6A2 only");
        Assert.NotEmpty(r);
        Assert.All(r, s => Assert.Equal("6A2", s.ClassName));
    }

    [UtFact("UTC081", A, "Giáo viên chưa được phân công → danh sách rỗng")]
    public async Task UTC081() => Assert.Empty(await Lists(Ut.PhuongHt, "phuonghtcb100025 has no timetable entry and no homeroom class (test data)", "[] (empty list)",
        db => db.TimetableEntry.RemoveRange(db.TimetableEntry.Where(t => t.TeacherId == Ut.PhuongHt))));
}

[Trait("Module", "PAR")]
[Trait("Function", "ConversationService.GetAvailableParentsAsync")]
public class F13_ConversationService_GetAvailableParentsAsync(ITestOutputHelper output) : UtTest(output)
{
    [UtFact("UTC082", N, "Giáo viên bộ môn xem phụ huynh của học sinh → tên, quan hệ, số điện thoại")]
    public async Task UTC082()
    {
        E.Case("hanhhbcb100023 teaches Ngữ văn in 6A1; quynhdkhs100032 (6A1) has one parent", "caller = hanhhbcb100023, studentId = 32",
            "1 parent: Đặng Anh Hậu, Bố, 0537555597");
        await using var env = await Par.EnvAsync(UtEnv.SeedAt, Ut.Hanh);
        var p = Assert.Single(await E.ReturnsAsync(() => env.Get<ConversationService>().GetAvailableParentsAsync(Ut.Quynh)));
        Assert.Equal((Ut.Hau, "Đặng Anh Hậu", "0537555597"), (p.ParentId, p.FullName, p.Phone));
    }

    private async Task Fails(int caller, string pre, int status, string expected, Action<MsmsDbContext>? arrange = null)
    {
        E.Case(pre, $"caller = {Ut.Who(caller)}, studentId = 32", $"{status} \"{expected}\"");
        await using var env = await Par.EnvAsync(UtEnv.SeedAt, caller);
        if (arrange is not null) await env.ArrangeAsync(arrange);
        await E.ThrowsAsync(status, expected, () => env.Get<ConversationService>().GetAvailableParentsAsync(Ut.Quynh));
    }

    [UtFact("UTC083", A, "Giáo viên không dạy lớp của em → 403")]
    public Task UTC083() => Fails(Ut.PhuongHt, "phuonghtcb100025 does not teach 6A1", 403, "Không giảng dạy học sinh này.");

    [UtFact("UTC084", A, "Học sinh hiện không thuộc lớp nào → 400")]
    public Task UTC084() => Fails(Ut.Hanh, "quynhdkhs100032 has no enrollment (test data)", 400, "Học sinh hiện không thuộc lớp nào.",
        db => db.Enrollment.RemoveRange(db.Enrollment.Where(e => e.StudentId == Ut.Quynh)));
}

[Trait("Module", "PAR")]
[Trait("Function", "ConversationService.GetMyConversationsAsync")]
public class F14_ConversationService_GetMyConversationsAsync(ITestOutputHelper output) : UtTest(output)
{
    private static readonly DateTime T = new(2026, 11, 15, 20, 0, 0);

    private static Conversation Conv(MsmsDbContext db, int staff, DateTime at, params (int Sender, string Text, bool Read)[] messages)
    {
        var c = new Conversation { ParentId = Ut.Hau, StaffId = staff, StudentId = Ut.Quynh, CreatedAt = UtArrange.Created, LastMessageAt = at };
        var i = 0;
        foreach (var (sender, text, read) in messages)
            c.Message.Add(new Message { SenderPersonId = sender, Content = text, SentAt = at.AddMinutes(++i - messages.Length), ReadAt = read ? at : null });
        db.Conversation.Add(c);
        return c;
    }

    private async Task<List<ConversationItemDto>> Lists(int caller, string pre, string expected, Action<MsmsDbContext>? arrange)
    {
        E.Case(pre, $"caller = {Ut.Who(caller)}", expected);
        await using var env = await Par.EnvAsync(UtEnv.SeedAt, caller);
        if (arrange is not null) await env.ArrangeAsync(arrange);
        return await E.ReturnsAsync(() => env.Get<ConversationService>().GetMyConversationsAsync());
    }

    [UtFact("UTC085", N, "Phụ huynh có hai hội thoại → mới nhất trước, đúng tin cuối, số chưa đọc và vai trò giáo viên")]
    public async Task UTC085()
    {
        var r = await Lists(Ut.Hau, "haudaph100033: conversation with hanhhbcb100023 (yesterday 20:00, 2 unread from the teacher) and with kientdcb100005 (14/11, all read)",
            "Hạnh first: 2 unread, last message \"Cháu học tốt.\"; then Kiên: 0 unread, \"Giáo viên chủ nhiệm, phụ trách chuyên môn Toán\"; neither is read-only", db =>
        {
            Conv(db, Ut.Hanh, T, (Ut.Hau, "Cháu học thế nào ạ?", true), (Ut.Hanh, "Chào anh.", false), (Ut.Hanh, "Cháu học tốt.", false));
            Conv(db, Ut.Kien, T.AddDays(-1), (Ut.Hau, "Cảm ơn thầy.", true));
        });
        Assert.Equal([Ut.Hanh, Ut.Kien], r.Select(c => c.StaffId));
        Assert.Equal((2, "Cháu học tốt.", "6A1"), (r[0].UnreadCount, r[0].LastMessageContent, r[0].ClassName));
        Assert.Equal((0, "Giáo viên chủ nhiệm, phụ trách chuyên môn Toán"), (r[1].UnreadCount, r[1].RoleDescription));
        Assert.All(r, c => Assert.False(c.IsReadOnly));
    }

    [UtFact("UTC086", B, "Giáo viên không còn dạy lớp của em → hội thoại chỉ đọc")]
    public async Task UTC086()
    {
        var c = Assert.Single(await Lists(Ut.PhuongHt, "Old conversation with phuonghtcb100025 who does not teach 6A1", "1 conversation, IsReadOnly = True, role \"Giáo viên\"",
            db => Conv(db, Ut.PhuongHt, T)));
        Assert.True(c.IsReadOnly);
        Assert.Equal("Giáo viên", c.RoleDescription);
    }

    [UtFact("UTC087", B, "Học sinh đã rời lớp → vẫn hiện lớp gần nhất, chỉ đọc")]
    public async Task UTC087()
    {
        var c = Assert.Single(await Lists(Ut.Kien, "quynhdkhs100032 left 6A1 on 31/10/2026 (test data)", "1 conversation, class \"6A1\", IsReadOnly = True", db =>
        {
            Conv(db, Ut.Kien, T);
            db.Enrollment.Single(e => e.StudentId == Ut.Quynh && e.ClassId == Ut.C6A1).EndDate = new DateOnly(2026, 10, 31);
        }));
        Assert.Equal("6A1", c.ClassName);
        Assert.True(c.IsReadOnly);
    }

    [UtFact("UTC088", N, "Chưa có hội thoại → danh sách rỗng")]
    public async Task UTC088() => Assert.Empty(await Lists(Ut.Oanh, "oanhtnph100035 has no conversation", "[] (empty list)", null));
}

[Trait("Module", "PAR")]
[Trait("Function", "HomeroomLeaveService.GetHomeroomInboxAsync")]
public class F15_HomeroomLeaveService_GetHomeroomInboxAsync(ITestOutputHelper output) : UtTest(output)
{
    private const string Pre = "8A1 (homeroom hanhhbcb100023) has 3 leave requests: 20/11 all day, 21/11 periods 1, 2 morning, 23/11 whole morning and whole afternoon; 6A1 has 1";

    private static async Task<UtEnv> EnvAsync(int caller)
    {
        var env = await Par.EnvAsync(UtEnv.SeedAt, caller);
        await env.ArrangeAsync(db =>
        {
            db.LeaveRequest.RemoveRange(db.LeaveRequest);
            void Add(int pupil, int parent, int cls, int day, string? slots, int created)
            {
                var d = new DateOnly(2026, 11, day);
                db.Leave(pupil, parent, cls, d, d, slots).CreatedAt = new DateTime(2026, 11, created, 8, 0, 0);
            }
            Add(Ut.Dat, Ut.QuangMm, Ut.C8A1, 20, null, 10);
            Add(Ut.Dat, Ut.QuangMm, Ut.C8A1, 21, "1,2", 11);
            Add(Ut.Dat, Ut.QuangMm, Ut.C8A1, 23, "1,2,3,4,5,6,7,8,9,10", 12);
            Add(Ut.Thang, Ut.Oanh, Ut.C6A1, 20, null, 13);
        });
        return env;
    }

    [UtFact("UTC089", N, "Chủ nhiệm mở hộp đơn nghỉ → đơn lớp mình, mới gửi trước, nhãn phạm vi đúng")]
    public async Task UTC089()
    {
        E.Case(Pre, "caller = hanhhbcb100023, classId = null", "Total = 3; \"Buổi sáng · Buổi chiều\", \"Tiết 1, 2 sáng\", \"Cả ngày\"");
        await using var env = await EnvAsync(Ut.Hanh);
        var r = await E.ReturnsAsync(() => env.Get<HomeroomLeaveService>().GetHomeroomInboxAsync(null));
        Assert.Equal(3, r.Total);
        Assert.Equal(["Buổi sáng · Buổi chiều", "Tiết 1, 2 sáng", "Cả ngày"], r.Items.Select(i => i.ScopeLabel));
        Assert.Equal([1, 2], r.Items[1].SlotIds);
    }

    [UtFact("UTC090", B, "Trang 2, mỗi trang 2 đơn → còn 1 đơn, Total = 3")]
    public async Task UTC090()
    {
        E.Case(Pre, "caller = hanhhbcb100023, classId = 4 (8A1), page = 2, pageSize = 2", "1 item, Total = 3");
        await using var env = await EnvAsync(Ut.Hanh);
        var r = await E.ReturnsAsync(() => env.Get<HomeroomLeaveService>().GetHomeroomInboxAsync(Ut.C8A1, 2, 2));
        Assert.Equal((1, 3), (r.Items.Count, r.Total));
    }

    [UtFact("UTC091", A, "Xem đơn của lớp không chủ nhiệm → 403")]
    public async Task UTC091()
    {
        E.Case(Pre, "caller = hanhhbcb100023, classId = 1 (6A1)", $"403 \"{Par.Homeroom}\"");
        await using var env = await EnvAsync(Ut.Hanh);
        await E.ThrowsAsync(403, Par.Homeroom, () => env.Get<HomeroomLeaveService>().GetHomeroomInboxAsync(Ut.C6A1));
    }

    [UtFact("UTC092", N, "Giáo viên không chủ nhiệm lớp nào → danh sách rỗng")]
    public async Task UTC092()
    {
        E.Case(Pre, "caller = duyhvcb100009 (no homeroom class), classId = null", "[] (empty list), Total = 0");
        await using var env = await EnvAsync(Ut.Duy);
        var r = await E.ReturnsAsync(() => env.Get<HomeroomLeaveService>().GetHomeroomInboxAsync(null));
        Assert.Equal((0, 0), (r.Items.Count, r.Total));
    }
}

[Trait("Module", "PAR")]
[Trait("Function", "LeaveRequestService.GetParentLeavesAsync")]
public class F16_LeaveRequestService_GetParentLeavesAsync(ITestOutputHelper output) : UtTest(output)
{
    private static async Task<UtEnv> EnvAsync(int caller)
    {
        var env = await Par.EnvAsync(UtEnv.SeedAt, caller);
        await env.ArrangeAsync(db =>
        {
            db.LeaveRequest.RemoveRange(db.LeaveRequest);
            for (var day = 1; day <= 12; day++)
            {
                var d = new DateOnly(2026, 10, day);
                var l = db.Leave(Ut.Thang, Ut.Oanh, Ut.C6A1, d, d, day == 12 ? "6,7" : null, day == 12 ? "Rejected" : "Approved");
                l.CreatedAt = new DateTime(2026, 9, day, 8, 0, 0);
                l.DecidedByPersonId = Ut.Kien;
                l.DecisionNote = day == 12 ? "Lý do chưa rõ." : null;
            }
        });
        return env;
    }

    private const string Pre = "thangtvhs100034 has 12 decided leave requests (01/10 – 12/10); the latest (12/10, periods 1, 2 afternoon) was rejected by kientdcb100005";

    [UtFact("UTC093", N, "Phụ huynh xem đơn nghỉ của con → mới nhất trước, có người và lý do quyết định")]
    public async Task UTC093()
    {
        E.Case(Pre, "caller = oanhtnph100035, studentId = 34, page = 1, pageSize = 5", "5 items, Total = 12; first: Rejected, \"Tiết 1, 2 chiều\", decided by Trần Đức Kiên, note \"Lý do chưa rõ.\"");
        await using var env = await EnvAsync(Ut.Oanh);
        var r = await E.ReturnsAsync(() => env.Get<LeaveRequestService>().GetParentLeavesAsync(Ut.Thang, 1, 5));
        Assert.Equal((5, 12), (r.Items.Count, r.Total));
        var first = r.Items[0];
        Assert.Equal(("Rejected", "Tiết 1, 2 chiều", "Trần Đức Kiên", "Lý do chưa rõ."), (first.Status, first.ScopeLabel, first.DecidedByPersonName, first.DecisionNote));
    }

    [UtFact("UTC094", B, "Xin 100 đơn mỗi trang → giới hạn 10")]
    public async Task UTC094()
    {
        E.Case(Pre, "caller = oanhtnph100035, studentId = 34, pageSize = 100", "10 items (page size capped at 10), Total = 12");
        await using var env = await EnvAsync(Ut.Oanh);
        var r = await E.ReturnsAsync(() => env.Get<LeaveRequestService>().GetParentLeavesAsync(Ut.Thang, 1, 100));
        Assert.Equal((10, 12), (r.Items.Count, r.Total));
    }

    [UtFact("UTC095", A, "Phụ huynh không liên kết → 403")]
    public async Task UTC095()
    {
        const string msg = "Bạn không có quyền xem danh sách xin nghỉ của học sinh này.";
        E.Case(Pre, "caller = haudaph100033 (not linked), studentId = 34", $"403 \"{msg}\"");
        await using var env = await EnvAsync(Ut.Hau);
        await E.ThrowsAsync(403, msg, () => env.Get<LeaveRequestService>().GetParentLeavesAsync(Ut.Thang));
    }
}

[Trait("Module", "PAR")]
[Trait("Function", "LeaveRequestService.GetMyChildrenAsync")]
public class F17_LeaveRequestService_GetMyChildrenAsync(ITestOutputHelper output) : UtTest(output)
{
    private async Task<List<MyChildDto>> Lists(string pre, string expected, Action<MsmsDbContext>? arrange = null)
    {
        E.Case(pre, "caller = haudaph100033 (Đặng Anh Hậu)", expected);
        await using var env = await Par.EnvAsync(UtEnv.SeedAt, Ut.Hau);
        if (arrange is not null) await env.ArrangeAsync(arrange);
        return await E.ReturnsAsync(async () => (await env.Get<LeaveRequestService>().GetMyChildrenAsync()).OrderBy(c => c.StudentId).ToList());
    }

    [UtFact("UTC096", N, "Phụ huynh có hai con → cả hai kèm lớp hiện tại")]
    public async Task UTC096()
    {
        var r = await Lists("Linked to quynhdkhs100032 (6A1) and nghiadhhs100064 (8A1)", "Quỳnh – 6A1; Nghĩa – 8A1");
        Assert.Equal([(Ut.Quynh, "6A1"), (Ut.Nghia, "8A1")], r.Select(c => (c.StudentId, c.ClassName!)));
    }

    [UtFact("UTC097", B, "Một con chưa được xếp lớp → vẫn hiện, lớp để trống")]
    public async Task UTC097()
    {
        var r = await Lists("nghiadhhs100064 has no enrollment (test data)", "Quỳnh – 6A1; Nghĩa – class null",
            db => db.Enrollment.RemoveRange(db.Enrollment.Where(e => e.StudentId == Ut.Nghia)));
        Assert.Equal(2, r.Count);
        Assert.Null(r[1].ClassName);
        Assert.Null(r[1].ClassId);
    }
}

[Trait("Module", "PAR")]
[Trait("Function", "WeeklyReportService.ComputeWeeklyReportAsync")]
public class F18_WeeklyReportService_ComputeWeeklyReportAsync(ITestOutputHelper output) : UtTest(output)
{
    private static readonly DateOnly Mon = new(2026, 11, 9);

    /// <summary>Bỏ tiết, đơn nghỉ và bài tập có sẵn của em Thắng trong hai tuần để số đếm chỉ do ca test tạo ra.</summary>
    private static async Task<UtEnv> EnvAsync(Action<MsmsDbContext> arrange)
    {
        var env = await Par.EnvAsync(UtEnv.SeedAt, Ut.Oanh);
        await env.ArrangeAsync(db =>
        {
            var from = Mon; var to = Mon.AddDays(13);
            var lessons = db.TeachingSession.Where(s => (s.ClassId == Ut.C6A1 || s.ClassId == Ut.C6A2) && s.SessionDate >= from && s.SessionDate <= to).ToList();
            var ids = lessons.Select(s => s.SessionId).ToHashSet();
            db.AttendanceRecord.RemoveRange(db.AttendanceRecord.Where(a => ids.Contains(a.SessionId)));
            db.TeachingSession.RemoveRange(lessons);
            db.LeaveRequest.RemoveRange(db.LeaveRequest.Where(l => l.StudentId == Ut.Thang));
            db.AssignmentRecipient.RemoveRange(db.AssignmentRecipient.Where(r => r.StudentId == Ut.Thang));
        });
        await env.ArrangeAsync(arrange);
        return env;
    }

    private static TeachingSession L(MsmsDbContext db, int dayOffset, int slot, int cls = Ut.C6A1, string status = "Scheduled") =>
        db.Lesson(cls, Ut.Toan, status == "Pending" ? null : Ut.Kien, Mon.AddDays(dayOffset), Ut.Morning(slot), status);

    private static void At(MsmsDbContext db, int dayOffset, int slot, string mark, int cls = Ut.C6A1) => db.Mark(L(db, dayOffset, slot, cls), Ut.Thang, mark, Ut.Kien);

    private Task<WeeklyReportDto> Run(UtEnv env, DateOnly? week) => E.ReturnsAsync(() => env.Get<WeeklyReportService>().ComputeWeeklyReportAsync(Ut.Thang, week));

    [UtFact("UTC098", N, "Tuần trước có đủ 5 tình trạng điểm danh → đếm đúng, bỏ tiết hủy và tiết chờ xử lý")]
    public async Task UTC098()
    {
        E.Case("6A1, week 09/11: Mon P1 present, Mon P2 late, Tue P1 absent with approved leave, Wed P1 absent without leave, Thu P1 not marked, Thu P2 cancelled, Fri P1 pending",
            "studentId = 34, weekStart = 09/11/2026", "Total 5; present 1; late 1; excused 1; unexcused 1; not marked 1; class 6A1");
        await using var env = await EnvAsync(db =>
        {
            At(db, 0, 1, "Present");
            At(db, 0, 2, "Late");
            At(db, 1, 1, "Absent");
            At(db, 2, 1, "Absent");
            L(db, 3, 1);
            L(db, 3, 2, status: "Cancelled");
            L(db, 4, 1, status: "Pending");
            db.Leave(Ut.Thang, Ut.Oanh, Ut.C6A1, Mon.AddDays(1), Mon.AddDays(1), null, "Approved");
        });
        var r = await Run(env, Mon);
        Assert.Equal(new AttendanceSummaryDto(5, 1, 1, 1, 1, 1), r.Attendance);
        Assert.Equal(("6A1", Mon, Mon.AddDays(6)), (r.ClassName, r.WeekStart, r.WeekEnd));
    }

    [UtFact("UTC099", B, "Tuần hiện tại, sáng thứ Hai 09:00 → chỉ tính tiết đã kết thúc")]
    public async Task UTC099()
    {
        E.Case("6A1 on Monday 16/11: P1 (already ended) present, P5 (not started); Tuesday 17/11: P1. Now = 16/11 09:00", "studentId = 34, weekStart = null (this week)",
            "weekStart = 16/11; Total 1; present 1");
        await using var env = await EnvAsync(db =>
        {
            At(db, 7, 1, "Present");
            L(db, 7, 5);
            L(db, 8, 1);
        });
        var r = await Run(env, null);
        Assert.Equal(Mon.AddDays(7), r.WeekStart);
        Assert.Equal(new AttendanceSummaryDto(1, 1, 0, 0, 0, 0), r.Attendance);
    }

    [UtFact("UTC100", B, "Chuyển lớp giữa tuần → mỗi ngày tính theo lớp của ngày đó, sổ ghi lớp mới")]
    public async Task UTC100()
    {
        E.Case("thangtvhs100034 moved from 6A2 to 6A1 on Wed 11/11; Monday: one lesson in 6A2 (present) and one in 6A1; Wednesday: one lesson in 6A1 (late)",
            "studentId = 34, weekStart = 09/11/2026", "class 6A1; Total 2; present 1; late 1 (Monday's lesson of 6A1 not counted)");
        await using var env = await EnvAsync(db =>
        {
            var e = db.Enrollment.Single(x => x.StudentId == Ut.Thang && x.ClassId == Ut.C6A1);
            e.StartDate = Mon.AddDays(2);
            db.Enrollment.Add(new Enrollment { StudentId = Ut.Thang, ClassId = Ut.C6A2, StartDate = Ut.YearStart, EndDate = Mon.AddDays(1), Reason = "ClassTransfer", CreatedAt = UtArrange.Created });
            At(db, 0, 1, "Present", Ut.C6A2);
            L(db, 0, 1);
            At(db, 2, 1, "Late");
        });
        var r = await Run(env, Mon);
        Assert.Equal("6A1", r.ClassName);
        Assert.Equal(new AttendanceSummaryDto(2, 1, 1, 0, 0, 0), r.Attendance);
    }

    [UtFact("UTC101", B, "Rời lớp giữa tuần → vẫn có báo cáo, ghi lớp đã học")]
    public async Task UTC101()
    {
        E.Case("thangtvhs100034 left 6A1 on Wed 11/11 (test data); one lesson on Tuesday (present), one on Friday", "studentId = 34, weekStart = 09/11/2026", "class 6A1; Total 1");
        await using var env = await EnvAsync(db =>
        {
            db.Enrollment.Single(x => x.StudentId == Ut.Thang && x.ClassId == Ut.C6A1).EndDate = Mon.AddDays(2);
            At(db, 1, 1, "Present");
            L(db, 4, 1);
        });
        var r = await Run(env, Mon);
        Assert.Equal(("6A1", 1), (r.ClassName, r.Attendance.TotalSessions));
    }

    [UtFact("UTC102", N, "Bài tập có hạn trong tuần → đếm đúng đã nộp, chưa nộp, quá hạn; chỉ bài đã nộp có điểm")]
    public async Task UTC102()
    {
        E.Case("Assignments of thangtvhs100034 due this week: A due 18/11 submitted 10 points, B due 18/11 not submitted, C due 16/11 08:00 not submitted; D due 25/11 (next week)",
            "studentId = 34, weekStart = 16/11/2026", "Assigned 3; submitted 1 (score 10); unsubmitted 1; missed 1");
        await using var env = await EnvAsync(_ => { });
        var week = Mon.AddDays(7);
        var d18 = new DateTime(2026, 11, 18, 21, 0, 0);
        var a = await Quiz.CreateAsync(env, due: d18);
        await a.SubmissionAsync(env, Ut.Thang, UtEnv.SeedAt.AddHours(-3), UtEnv.SeedAt.AddHours(-2), "A", "AC");
        var b = await Quiz.CreateAsync(env, due: d18);
        var c = await Quiz.CreateAsync(env, due: new DateTime(2026, 11, 16, 8, 0, 0));
        await Quiz.CreateAsync(env, due: new DateTime(2026, 11, 25, 21, 0, 0));
        var r = (await Run(env, week)).Assignments;
        Assert.Equal((3, 1, 1, 1), (r.AssignedCount, r.SubmittedCount, r.UnsubmittedCount, r.MissedCount));
        var by = r.Items.ToDictionary(i => i.AssignmentId);
        Assert.Equal(("Submitted", 10m), (by[a.Id].Status, by[a.Id].Score!.Value));
        Assert.Equal(("Unsubmitted", (decimal?)null), (by[b.Id].Status, by[b.Id].Score));
        Assert.Equal(("Missed", (decimal?)null), (by[c.Id].Status, by[c.Id].Score));
    }

    [UtFact("UTC103", B, "Bài 30 phút đã bắt đầu 08:00 mà chưa nộp → hết giờ làm nên là quá hạn dù hạn nộp còn")]
    public async Task UTC103()
    {
        E.Case("Assignment of 30 minutes due 18/11, started at 16/11 08:00, not submitted; now = 16/11 09:00", "studentId = 34, weekStart = 16/11/2026", "Missed 1; unsubmitted 0");
        await using var env = await EnvAsync(_ => { });
        var a = await Quiz.CreateAsync(env, due: new DateTime(2026, 11, 18, 21, 0, 0), duration: 30);
        await a.SubmissionAsync(env, Ut.Thang, new DateTime(2026, 11, 16, 8, 0, 0), null, "A", null);
        var r = (await Run(env, Mon.AddDays(7))).Assignments;
        Assert.Equal((1, 0, 1), (r.AssignedCount, r.UnsubmittedCount, r.MissedCount));
    }

    private async Task Fails(string pre, DateOnly week, string expected, Action<MsmsDbContext>? arrange = null)
    {
        E.Case(pre, $"studentId = 34, weekStart = {week:dd/MM/yyyy}", $"400 \"{expected}\"");
        await using var env = await Par.EnvAsync(UtEnv.SeedAt, Ut.Oanh);
        if (arrange is not null) await env.ArrangeAsync(arrange);
        await E.ThrowsAsync(400, expected, () => env.Get<WeeklyReportService>().ComputeWeeklyReportAsync(Ut.Thang, week));
    }

    [UtFact("UTC104", A, "Ngày bắt đầu tuần không phải thứ Hai → 400")]
    public Task UTC104() => Fails("thangtvhs100034 in 6A1", Mon.AddDays(1), "Ngày bắt đầu tuần phải là Thứ 2.");

    [UtFact("UTC105", A, "Không có năm học hiện hành → 400")]
    public Task UTC105() => Fails("No academic year marked current", Mon, "Chưa có năm học hiện hành.", db => { foreach (var y in db.AcademicYear) y.IsCurrent = false; });

    [UtFact("UTC106", A, "Tuần em chưa thuộc lớp nào → 400")]
    public Task UTC106() => Fails("thangtvhs100034 enrolled in 6A1 from 23/11/2026 (test data)", Mon, "Học sinh không thuộc lớp nào trong tuần này.",
        db => db.Enrollment.Single(e => e.StudentId == Ut.Thang && e.ClassId == Ut.C6A1).StartDate = new DateOnly(2026, 11, 23));
}

[Trait("Module", "PAR")]
[Trait("Function", "WeeklyReportService.GetHomeroomStudentsAsync")]
public class F19_WeeklyReportService_GetHomeroomStudentsAsync(ITestOutputHelper output) : UtTest(output)
{
    [UtFact("UTC107", N, "Chủ nhiệm 6A1 → đủ 5 học sinh của lớp")]
    public async Task UTC107()
    {
        E.Case("kientdcb100005 is homeroom teacher of 6A1 (5 pupils)", "caller = kientdcb100005", "5 pupils, all of class 6A1");
        await using var env = await Par.EnvAsync(UtEnv.SeedAt, Ut.Kien);
        var r = await E.ReturnsAsync(() => env.Get<WeeklyReportService>().GetHomeroomStudentsAsync());
        Assert.Equal(5, r.Count);
        Assert.All(r, s => Assert.Equal("6A1", s.ClassName));
    }

    [UtFact("UTC108", A, "Giáo viên không chủ nhiệm → danh sách rỗng")]
    public async Task UTC108()
    {
        E.Case("duyhvcb100009 has no homeroom class", "caller = duyhvcb100009", "[] (empty list)");
        await using var env = await Par.EnvAsync(UtEnv.SeedAt, Ut.Duy);
        Assert.Empty(await E.ReturnsAsync(() => env.Get<WeeklyReportService>().GetHomeroomStudentsAsync()));
    }
}
