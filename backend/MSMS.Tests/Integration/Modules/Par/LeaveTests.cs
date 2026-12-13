using MSMS.Api.Data.Entities;
using MSMS.Tests.Integration.Infrastructure;

namespace MSMS.Tests.Integration.Modules.Par;

/// <summary>PAR-01: đơn xin nghỉ (BR-19) và nhãn vắng có phép trong điểm danh (BR-18). Tên test bắt đầu bằng mã case (LEV_xx, ATT_xx).</summary>
[Collection("api")]
public class LeaveTests(ApiFactory f)
{
    private World w => f.World;

    private sealed record Family(int ClassId, Who Student, Who Parent, Who Homeroom, Who Other);

    /// <summary>Lớp mới có giáo viên chủ nhiệm, một học sinh, một phụ huynh liên kết và một giáo viên khác không chủ nhiệm.</summary>
    private async Task<Family> FamilyAsync()
    {
        f.Clock.Reset();
        await w.EnsureAsync();
        var cls = await w.NewClassAsync(w.CampusAId, "LV" + World.Uniq(), 6);
        var hr = await w.NewStaffAsync("GVCN " + World.Uniq(), "Teacher", w.CampusAId, null);
        var other = await w.NewStaffAsync("GV khác " + World.Uniq(), "Teacher", w.CampusAId, null);
        var (student, _) = await w.NewStudentAsync(cls, "HS xin nghỉ " + World.Uniq());
        var parent = await w.NewAccountAsync("PH " + World.Uniq(), "Parent", "Parent", "Active");
        await f.WithDbAsync(async db =>
        {
            db.HomeroomAssignment.Add(new HomeroomAssignment { ClassId = cls, StaffId = hr.PersonId, StartDate = new DateOnly(2026, 9, 5), EndDate = new DateOnly(2027, 5, 31), CreatedAt = f.Clock.Now });
            db.ParentStudentLink.Add(new ParentStudentLink { ParentId = parent.PersonId, StudentId = student.PersonId, Relationship = "Phụ huynh", IsPrimary = true, CreatedAt = f.Clock.Now });
            await db.SaveChangesAsync();
        });
        return new Family(cls, student, parent, hr, other);
    }

    private DateOnly Tomorrow => f.Clock.Today.AddDays(1);
    private static object Leave(Who student, DateOnly from, DateOnly to, int[]? slots = null) =>
        new { studentId = student.PersonId, fromDate = World.Iso(from), toDate = World.Iso(to), slotIds = slots, reason = "Ốm" };

    private async Task<int> SubmitAsync(ApiClient parent, Who student, DateOnly from, DateOnly to, int[]? slots = null)
    {
        var r = await parent.PostAsync("/api/par/leave-requests", Leave(student, from, to, slots));
        Assert.Equal(200, r.Status);
        return await f.WithDbAsync(db => db.LeaveRequest.Where(l => l.StudentId == student.PersonId).OrderByDescending(l => l.LeaveRequestId).Select(l => l.LeaveRequestId).FirstAsync());
    }

    [Fact]
    public async Task LEV_01_To_05_Submit_validate_and_conflict_rules()
    {
        var fam = await FamilyAsync();
        var parent = await f.LoginAsync(fam.Parent.Username);
        var morning = await w.SessionSlotsAsync("Morning");
        var afternoon = await w.SessionSlotsAsync("Afternoon");
        // LEV-01: đơn nghỉ buổi sáng một ngày = mọi tiết buổi sáng
        var id = await SubmitAsync(parent, fam.Student, Tomorrow, Tomorrow, morning);
        var mine = await parent.GetAsync($"/api/par/leave-requests/student/{fam.Student.PersonId}");
        Assert.Equal(200, mine.Status);
        Assert.Contains(id.ToString(), mine.Raw);
        Assert.Equal("Buổi sáng", mine.Body!["items"]![0]!["scopeLabel"]!.GetValue<string>());
        var hr = await f.LoginAsync(fam.Homeroom.Username);
        var inbox = await hr.GetAsync($"/api/par/leave-requests/homeroom?classId={fam.ClassId}");
        Assert.Equal(200, inbox.Status);
        Assert.Contains(id.ToString(), inbox.Raw);
        Assert.Equal(0, await f.WithDbAsync(db => db.Notification.CountAsync(n => n.RecipientPersonId == fam.Homeroom.PersonId)));   // đơn nghỉ không sinh thông báo
        // LEV-02: ngày
        var past = await parent.PostAsync("/api/par/leave-requests", Leave(fam.Student, f.Clock.Today.AddDays(-1), f.Clock.Today.AddDays(-1)));
        Assert.Equal(400, past.Status);
        Assert.Equal("Chỉ xin nghỉ từ hôm nay trở đi.", past.Message);
        var reversed = await parent.PostAsync("/api/par/leave-requests", Leave(fam.Student, Tomorrow.AddDays(1), Tomorrow));
        Assert.Equal("Ngày kết thúc phải từ ngày bắt đầu trở đi.", reversed.Message);
        // Lý do bắt buộc
        var noReason = await parent.PostAsync("/api/par/leave-requests",
            new { studentId = fam.Student.PersonId, fromDate = World.Iso(Tomorrow.AddDays(3)), toDate = World.Iso(Tomorrow.AddDays(3)), slotIds = (int[]?)null, reason = "  " });
        Assert.Equal(400, noReason.Status);
        // LEV-03 + LEV-04: xung đột buổi (D sáng đã có)
        var sameMorning = await parent.PostAsync("/api/par/leave-requests", Leave(fam.Student, Tomorrow, Tomorrow, morning));
        Assert.Equal(400, sameMorning.Status);
        Assert.Equal("Có xung đột với đơn xin nghỉ đã tồn tại của học sinh này.", sameMorning.Message);
        Assert.Equal(200, (await parent.PostAsync("/api/par/leave-requests", Leave(fam.Student, Tomorrow, Tomorrow, afternoon))).Status);
        var allDay = await parent.PostAsync("/api/par/leave-requests", Leave(fam.Student, Tomorrow, Tomorrow));
        Assert.Equal(400, allDay.Status);
        // LEV-09 + LEV-05: rút đơn rồi nộp lại ngày đó
        Assert.Equal(204, (await parent.PutAsync($"/api/par/leave-requests/{id}/withdraw")).Status);
        Assert.Equal(200, (await parent.PostAsync("/api/par/leave-requests", Leave(fam.Student, Tomorrow, Tomorrow, morning))).Status);
    }

    [Fact]
    public async Task LEV_03_Period_validations()
    {
        var fam = await FamilyAsync();
        var parent = await f.LoginAsync(fam.Parent.Username);
        var morning = await w.SessionSlotsAsync("Morning");
        async Task<ApiResult> One(int[]? slots, DateOnly from, DateOnly to) => await parent.PostAsync("/api/par/leave-requests", Leave(fam.Student, from, to, slots));
        Assert.Equal("Nghỉ theo buổi hoặc theo tiết chỉ chọn một ngày. Nghỉ nhiều ngày thì xin cả ngày.", (await One([morning[0]], Tomorrow, Tomorrow.AddDays(1))).Message);
        Assert.Equal("Có tiết không tồn tại hoặc đã ngừng dùng.", (await One([0], Tomorrow, Tomorrow)).Message);
        Assert.Equal("Có tiết không tồn tại hoặc đã ngừng dùng.", (await One([999999], Tomorrow, Tomorrow)).Message);
        var two = await parent.PostAsync("/api/par/leave-requests", Leave(fam.Student, Tomorrow.AddDays(2), Tomorrow.AddDays(2), [morning[1], morning[0], morning[0]]));
        Assert.Equal(200, two.Status);
        var item = (await parent.GetAsync($"/api/par/leave-requests/student/{fam.Student.PersonId}")).Body!["items"]![0]!;
        Assert.Equal("Tiết 1, 2 sáng", item["scopeLabel"]!.GetValue<string>());
        Assert.Equal(2, item["slotIds"]!.AsArray().Count);
    }

    [Fact]
    public async Task LEV_07_And_08_Only_the_linked_parent_can_submit_and_read()
    {
        var fam = await FamilyAsync();
        var stranger = await w.NewAccountAsync("PH lạ " + World.Uniq(), "Parent", "Parent", "Active");
        var sc = await f.LoginAsync(stranger.Username);
        var r1 = await sc.PostAsync("/api/par/leave-requests", new { studentId = fam.Student.PersonId, fromDate = World.Iso(Tomorrow), toDate = World.Iso(Tomorrow), slotIds = (int[]?)null });
        Assert.Equal(403, r1.Status);
        Assert.Equal("Bạn không có quyền tạo đơn xin nghỉ cho học sinh này.", r1.Message);
        var r2 = await sc.GetAsync($"/api/par/leave-requests/student/{fam.Student.PersonId}");
        Assert.Equal(403, r2.Status);
        Assert.Equal("Bạn không có quyền xem danh sách xin nghỉ của học sinh này.", r2.Message);
        // học sinh không thuộc lớp nào (đã rời lớp)
        var left = await f.WithDbAsync(async db => { var e = await db.Enrollment.SingleAsync(x => x.StudentId == fam.Student.PersonId); e.EndDate = f.Clock.Today.AddDays(-1); await db.SaveChangesAsync(); return 0; });
        var pc = await f.LoginAsync(fam.Parent.Username);
        var r3 = await pc.PostAsync("/api/par/leave-requests", new { studentId = fam.Student.PersonId, fromDate = World.Iso(Tomorrow), toDate = World.Iso(Tomorrow), slotIds = (int[]?)null });
        Assert.Equal(400, r3.Status);
        Assert.Equal("Học sinh hiện không thuộc lớp nào. Không thể tạo đơn xin nghỉ.", r3.Message);
        Assert.Equal(0, left);
    }

    [Fact]
    public async Task LEV_10_To_16_Withdraw_decide_and_role_rules()
    {
        var fam = await FamilyAsync();
        var parent = await f.LoginAsync(fam.Parent.Username);
        var hr = await f.LoginAsync(fam.Homeroom.Username);
        var other = await f.LoginAsync(fam.Other.Username);
        var r1 = await SubmitAsync(parent, fam.Student, Tomorrow, Tomorrow);
        var r2 = await SubmitAsync(parent, fam.Student, Tomorrow.AddDays(1), Tomorrow.AddDays(1));
        var r3 = await SubmitAsync(parent, fam.Student, Tomorrow.AddDays(2), Tomorrow.AddDays(2));
        // LEV-15: giáo viên không chủ nhiệm
        var notHr = await other.PutAsync($"/api/par/leave-requests/{r1}/approve", new { decisionNote = "x" });
        Assert.Equal(403, notHr.Status);
        Assert.Equal("Bạn không phải là giáo viên chủ nhiệm hiện tại của lớp này.", notHr.Message);
        // LEV-12: duyệt
        Assert.Equal(204, (await hr.PutAsync($"/api/par/leave-requests/{r1}/approve", new { decisionNote = "Đồng ý" })).Status);
        var item = (await parent.GetAsync($"/api/par/leave-requests/student/{fam.Student.PersonId}")).Body!["items"]!.AsArray().Single(x => x!["leaveRequestId"]!.GetValue<int>() == r1)!;
        Assert.Equal("Approved", item["status"]!.GetValue<string>());
        Assert.Equal(fam.Homeroom.PersonId, item["decidedByPersonId"]!.GetValue<int>());
        // LEV-13: từ chối cần lý do
        var noReason = await hr.PutAsync($"/api/par/leave-requests/{r2}/reject", new { decisionNote = "" });
        Assert.Equal(400, noReason.Status);
        Assert.Equal("Vui lòng nhập lý do từ chối đơn xin nghỉ.", noReason.Message);
        var tooLong = await hr.PutAsync($"/api/par/leave-requests/{r2}/reject", new { decisionNote = new string('x', 256) });
        Assert.Equal(400, tooLong.Status);   // cột lý do từ chối tối đa 255 ký tự: báo lỗi rõ, không vỡ máy chủ
        Assert.Contains("Lý do từ chối", tooLong.Message);
        Assert.Equal(204, (await hr.PutAsync($"/api/par/leave-requests/{r2}/reject", new { decisionNote = "Chưa hợp lý" })).Status);
        // LEV-14: chỉ duyệt đơn đang chờ
        Assert.Equal("Chỉ có thể duyệt đơn xin nghỉ ở trạng thái Chờ phê duyệt.", (await hr.PutAsync($"/api/par/leave-requests/{r1}/approve", new { decisionNote = "x" })).Message);
        Assert.Equal("Chỉ có thể từ chối đơn xin nghỉ ở trạng thái Chờ phê duyệt.", (await hr.PutAsync($"/api/par/leave-requests/{r2}/reject", new { decisionNote = "x" })).Message);
        // LEV-10: rút đơn đã duyệt; phụ huynh khác rút
        Assert.Equal("Chỉ có thể rút đơn xin nghỉ ở trạng thái Chờ phê duyệt.", (await parent.PutAsync($"/api/par/leave-requests/{r1}/withdraw")).Message);
        var stranger = await w.NewAccountAsync("PH ngoài " + World.Uniq(), "Parent", "Parent", "Active");
        Assert.Equal("Bạn không có quyền rút đơn xin nghỉ này.", (await (await f.LoginAsync(stranger.Username)).PutAsync($"/api/par/leave-requests/{r3}/withdraw")).Message);
        // LEV-16: ma trận vai trò
        Assert.Equal(403, (await (await f.LoginAsync(fam.Homeroom.Username)).PostAsync("/api/par/leave-requests", Leave(fam.Student, Tomorrow, Tomorrow))).Status);
        foreach (var user in new[] { w.ViceA.Username, w.SchoolAdmin.Username, fam.Parent.Username })
            Assert.Equal(403, (await (await f.LoginAsync(user)).PutAsync($"/api/par/leave-requests/{r3}/approve", new { decisionNote = "x" })).Status);
        // LEV-15 (b): giáo viên chủ nhiệm cũ đã hết trách nhiệm từ hôm qua
        await f.WithDbAsync(async db => { (await db.HomeroomAssignment.SingleAsync(h => h.ClassId == fam.ClassId)).EndDate = f.Clock.Today.AddDays(-1); await db.SaveChangesAsync(); });
        Assert.Equal(403, (await hr.PutAsync($"/api/par/leave-requests/{r3}/approve", new { decisionNote = "x" })).Status);
    }

    // ------------------------------------------------------------------ Vắng có phép (BR-18)

    private async Task<(long Session, ApiClient Teacher)> SessionWithAbsentStudentAsync(Family fam, DateOnly day, int slotNo, string leaveSession, int[]? leaveSlots, string leaveOutcome)
    {
        var s = await w.NewScenarioAsync();
        var sessionId = await w.NewSessionAsync(fam.ClassId, s.SubjectId, s.Absent.PersonId, day, slotNo);
        var parent = await f.LoginAsync(fam.Parent.Username);
        // Buổi và số tiết trong buổi -> mã khung giờ (đơn nghỉ buổi = mọi tiết của buổi).
        int[]? slots = null;
        if (leaveSession != "AllDay")
        {
            var ofSession = await w.SessionSlotsAsync(leaveSession);
            slots = leaveSlots is null ? ofSession : leaveSlots.Select(n => ofSession[n - 1]).ToArray();
        }
        var id = await SubmitAsync(parent, fam.Student, day, day, slots);
        if (leaveOutcome == "Approved") Assert.Equal(204, (await (await f.LoginAsync(fam.Homeroom.Username)).PutAsync($"/api/par/leave-requests/{id}/approve", new { decisionNote = "ok" })).Status);
        if (leaveOutcome == "Rejected") Assert.Equal(204, (await (await f.LoginAsync(fam.Homeroom.Username)).PutAsync($"/api/par/leave-requests/{id}/reject", new { decisionNote = "không" })).Status);
        if (leaveOutcome == "Withdrawn") Assert.Equal(204, (await parent.PutAsync($"/api/par/leave-requests/{id}/withdraw")).Status);
        var teacher = await f.LoginAsync(s.Absent.Username);
        f.Clock.Set(day.ToDateTime(new TimeOnly(7, 0)));
        return (sessionId, teacher);
    }

    private async Task<string> LabelAsync(ApiClient teacher, long session, int studentId)
    {
        Assert.Equal(200, (await teacher.PutAsync($"/api/att/sessions/{session}", new { items = new[] { new { studentId, status = "Absent", note = (string?)null } } })).Status);
        var sheet = await teacher.GetAsync($"/api/att/sessions/{session}");
        return sheet.Body!["students"]!.AsArray().Single(x => x!["studentId"]!.GetValue<int>() == studentId)!["label"]!.GetValue<string>();
    }

    [Fact]
    public async Task ATT_09_To_12_Absent_with_an_approved_leave_is_excused_otherwise_unexcused()
    {
        try
        {
            var fam = await FamilyAsync();
            var day = Tomorrow;
            // ATT-09: cả ngày được duyệt
            var a = await SessionWithAbsentStudentAsync(fam, day, 1, "AllDay", null, "Approved");
            Assert.Equal("ExcusedAbsent", await LabelAsync(a.Teacher, a.Session, fam.Student.PersonId));
            // ATT-10: nghỉ buổi sáng -> tiết sáng có phép, tiết chiều thì không
            f.Clock.Reset();
            var fam2 = await FamilyAsync();
            var m = await SessionWithAbsentStudentAsync(fam2, day, 1, "Morning", null, "Approved");
            Assert.Equal("ExcusedAbsent", await LabelAsync(m.Teacher, m.Session, fam2.Student.PersonId));
            // ATT-11: nghỉ theo tiết 2,3: tiết 1 không có phép
            f.Clock.Reset();
            var fam3 = await FamilyAsync();
            var p1 = await SessionWithAbsentStudentAsync(fam3, day, 1, "Morning", [2, 3], "Approved");
            Assert.Equal("UnexcusedAbsent", await LabelAsync(p1.Teacher, p1.Session, fam3.Student.PersonId));
            var s2 = await w.NewScenarioAsync();
            var session2 = await w.NewSessionAsync(fam3.ClassId, s2.SubjectId, s2.Absent.PersonId, day, 2);
            f.Clock.Set(day.ToDateTime(new TimeOnly(7, 45)));
            Assert.Equal("ExcusedAbsent", await LabelAsync(await f.LoginAsync(s2.Absent.Username), session2, fam3.Student.PersonId));
            // ATT-12: đơn chờ / từ chối / rút không có phép
            foreach (var outcome in new[] { "Pending", "Rejected", "Withdrawn" })
            {
                f.Clock.Reset();
                var fam4 = await FamilyAsync();
                var x = await SessionWithAbsentStudentAsync(fam4, day, 1, "AllDay", null, outcome);
                Assert.Equal("UnexcusedAbsent", await LabelAsync(x.Teacher, x.Session, fam4.Student.PersonId));
            }
        }
        finally { f.Clock.Reset(); }
    }

    [Fact]
    public async Task ATT_13_And_14_Late_is_never_excused_and_a_later_approval_changes_the_label()
    {
        try
        {
            var fam = await FamilyAsync();
            var day = Tomorrow;
            var s = await w.NewScenarioAsync();
            var session = await w.NewSessionAsync(fam.ClassId, s.SubjectId, s.Absent.PersonId, day, 1);
            var parent = await f.LoginAsync(fam.Parent.Username);
            var id = await SubmitAsync(parent, fam.Student, day, day);
            var teacher = await f.LoginAsync(s.Absent.Username);
            f.Clock.Set(day.ToDateTime(new TimeOnly(7, 0)));
            Assert.Equal(200, (await teacher.PutAsync($"/api/att/sessions/{session}", new { items = new[] { new { studentId = fam.Student.PersonId, status = "Late", note = (string?)null } } })).Status);
            await (await f.LoginAsync(fam.Homeroom.Username)).PutAsync($"/api/par/leave-requests/{id}/approve", new { decisionNote = "ok" });
            var sheet = await teacher.GetAsync($"/api/att/sessions/{session}");
            Assert.Equal("Late", sheet.Body!["students"]!.AsArray().Single()!["label"]!.GetValue<string>());   // ATT-13
            // ATT-14: Vắng lưu trước, duyệt đơn sau -> nhãn tính lại khi đọc
            f.Clock.Reset();
            var fam2 = await FamilyAsync();
            var s2 = await w.NewScenarioAsync();
            var session2 = await w.NewSessionAsync(fam2.ClassId, s2.SubjectId, s2.Absent.PersonId, day, 1);
            var parent2 = await f.LoginAsync(fam2.Parent.Username);
            var id2 = await SubmitAsync(parent2, fam2.Student, day, day);
            var teacher2 = await f.LoginAsync(s2.Absent.Username);
            f.Clock.Set(day.ToDateTime(new TimeOnly(7, 0)));
            Assert.Equal("UnexcusedAbsent", await LabelAsync(teacher2, session2, fam2.Student.PersonId));
            await (await f.LoginAsync(fam2.Homeroom.Username)).PutAsync($"/api/par/leave-requests/{id2}/approve", new { decisionNote = "ok" });
            var after = await teacher2.GetAsync($"/api/att/sessions/{session2}");
            Assert.Equal("ExcusedAbsent", after.Body!["students"]!.AsArray().Single()!["label"]!.GetValue<string>());
        }
        finally { f.Clock.Reset(); }
    }
}
