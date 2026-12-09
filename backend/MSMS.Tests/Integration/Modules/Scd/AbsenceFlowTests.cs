using MSMS.Tests.Integration.Infrastructure;

namespace MSMS.Tests.Integration.Modules.Scd;

/// <summary>
/// SCD-03 qua HTTP thật: giáo viên gửi đơn nghỉ, Hiệu trưởng duyệt hoặc từ chối, tổ trưởng xử lý từng tiết của đơn đã duyệt (BR-16).
/// Tên test bắt đầu bằng mã case trong báo cáo (ADJ_xx) để đối chiếu kết quả.
/// </summary>
[Collection("api")]
public class AbsenceFlowTests(ApiFactory f)
{
    private World w => f.World;

    private sealed record Flow(Scenario S, ApiClient Teacher, DateOnly Date, int AbsenceId, long SessA1, long SessA2, long SessB1);

    /// <summary>Giáo viên vắng gửi đơn nghỉ Thứ Hai tuần sau: 2 tiết ở phân hiệu A, 1 tiết ở phân hiệu B (đều thuộc môn của tổ).</summary>
    private async Task<Flow> SubmittedAsync()
    {
        f.Clock.Reset();
        var s = await w.NewScenarioAsync();
        var date = w.NextMonday();
        var a1 = await w.NewSessionAsync(s.ClassAId, s.SubjectId, s.Absent.PersonId, date, 1);
        var a2 = await w.NewSessionAsync(s.ClassAId, s.SubjectId, s.Absent.PersonId, date, 2);
        var b1 = await w.NewSessionAsync(s.ClassBId, s.SubjectId, s.Absent.PersonId, date, 3);
        var teacher = await f.LoginAsync(s.Absent.Username);
        var r = await teacher.PostAsync("/api/scd/absences/mine", new { fromDate = World.Iso(date), toDate = World.Iso(date), reason = "Ốm" });
        Assert.Equal(200, r.Status);
        return new Flow(s, teacher, date, r.Body!["absenceId"]!.GetValue<int>(), a1, a2, b1);
    }

    private async Task<Flow> ApprovedAsync()
    {
        var x = await SubmittedAsync();
        var principal = await f.LoginAsync(w.Principal.Username);
        Assert.Equal(200, (await principal.PostAsync($"/api/scd/absences/requests/{x.AbsenceId}/approve")).Status);
        return x;
    }

    [Fact]
    public async Task ADJ_01_Teacher_submits_and_the_schedule_waits_for_the_principal()
    {
        var x = await SubmittedAsync();
        foreach (var id in new[] { x.SessA1, x.SessA2, x.SessB1 })
            Assert.Equal("Scheduled", (await w.SessionAsync(id)).Status);
        var mine = await x.Teacher.GetAsync("/api/scd/absences/mine");
        Assert.Equal("Requested", mine.Body!.AsArray().Single(a => a!["absenceId"]!.GetValue<int>() == x.AbsenceId)!["status"]!.GetValue<string>());
        var principal = await f.LoginAsync(w.Principal.Username);
        Assert.Contains((await principal.GetAsync("/api/scd/absences/requests")).Body!.AsArray(), a => a!["absenceId"]!.GetValue<int>() == x.AbsenceId);
    }

    [Fact]
    public async Task ADJ_01_A_waiting_request_previews_the_sessions_approval_would_affect()
    {
        var x = await SubmittedAsync();
        var principal = await f.LoginAsync(w.Principal.Username);
        var url = $"/api/scd/absences/requests/{x.AbsenceId}/sessions";
        var rows = (await principal.GetAsync(url)).Body!.AsArray();
        Assert.Equal(new[] { x.SessA1, x.SessA2, x.SessB1 }.Order(), rows.Select(r => r!["sessionId"]!.GetValue<long>()).Order());
        Assert.All(rows, r => Assert.Equal("Scheduled", r!["status"]!.GetValue<string>()));
        Assert.Equal(200, (await principal.PostAsync($"/api/scd/absences/requests/{x.AbsenceId}/reject", new { reason = "Trùng lịch thi" })).Status);
        Assert.Empty((await principal.GetAsync(url)).Body!.AsArray());
    }

    [Fact]
    public async Task ADJ_01_Leave_notifications_open_for_the_principal_and_the_requesting_teacher()
    {
        var x = await SubmittedAsync();
        var principal = await f.LoginAsync(w.Principal.Username);

        async Task<string?> OpenLatestAsync(ApiClient client, int personId)
        {
            var id = await f.WithDbAsync(db => db.Notification
                .Where(n => n.RecipientPersonId == personId && n.RefEntityType == "TeacherAbsence" && n.RefEntityId == x.AbsenceId)
                .OrderByDescending(n => n.NotificationId).Select(n => n.NotificationId).FirstAsync());
            var r = await client.PostAsync($"/api/com/notifications/{id}/open");
            Assert.True(r.Body!["canAccess"]!.GetValue<bool>(), r.Raw);
            return r.Body["targetRoute"]!.GetValue<string>();
        }

        Assert.Equal("/scd/absences", await OpenLatestAsync(principal, w.Principal.PersonId));
        Assert.Equal(200, (await principal.PostAsync($"/api/scd/absences/requests/{x.AbsenceId}/approve")).Status);
        Assert.Equal("/scd/my-leave", await OpenLatestAsync(x.Teacher, x.S.Absent.PersonId));
    }

    [Fact]
    public async Task ADJ_05_Only_teachers_submit_and_only_the_principal_decides()
    {
        var x = await SubmittedAsync();
        var body = new { fromDate = World.Iso(x.Date), toDate = World.Iso(x.Date), reason = "Ốm" };
        foreach (var user in new[] { w.SchoolAdmin.Username, w.Principal.Username, w.ViceA.Username })
            Assert.Equal(403, (await (await f.LoginAsync(user)).PostAsync("/api/scd/absences/mine", body)).Status);
        foreach (var user in new[] { w.ViceA.Username, x.S.Head.Username })
            Assert.Equal(403, (await (await f.LoginAsync(user)).PostAsync($"/api/scd/absences/requests/{x.AbsenceId}/approve")).Status);
    }

    [Fact]
    public async Task ADJ_25_Principal_approves_and_every_session_becomes_pending_for_the_head()
    {
        var x = await ApprovedAsync();
        foreach (var id in new[] { x.SessA1, x.SessA2, x.SessB1 })
        {
            var s = await w.SessionAsync(id);
            Assert.Equal("Pending", s.Status);
            Assert.Null(s.TeacherId);
            Assert.Equal(x.AbsenceId, s.TeacherAbsenceId);
        }
        var head = await f.LoginAsync(x.S.Head.Username);
        var pending = await head.GetAsync("/api/scd/absences/department/pending");
        Assert.Equal(3, pending.Body!.AsArray().Count(p => p!["absenceId"]?.GetValue<int>() == x.AbsenceId));
    }

    [Fact]
    public async Task ADJ_27_Principal_rejects_with_a_reason_and_the_schedule_stays()
    {
        var x = await SubmittedAsync();
        var principal = await f.LoginAsync(w.Principal.Username);
        Assert.Equal(400, (await principal.PostAsync($"/api/scd/absences/requests/{x.AbsenceId}/reject", new { reason = "" })).Status);
        Assert.Equal(200, (await principal.PostAsync($"/api/scd/absences/requests/{x.AbsenceId}/reject", new { reason = "Trùng lịch thi" })).Status);
        Assert.Equal("Scheduled", (await w.SessionAsync(x.SessA1)).Status);
        var mine = (await x.Teacher.GetAsync("/api/scd/absences/mine")).Body!.AsArray().Single(a => a!["absenceId"]!.GetValue<int>() == x.AbsenceId)!;
        Assert.Equal("Rejected", mine["status"]!.GetValue<string>());
        Assert.Equal("Trùng lịch thi", mine["rejectReason"]!.GetValue<string>());
    }

    [Fact]
    public async Task ADJ_29_Teacher_withdraws_only_a_waiting_request()
    {
        var x = await SubmittedAsync();
        Assert.Equal(200, (await x.Teacher.PostAsync($"/api/scd/absences/mine/{x.AbsenceId}/withdraw")).Status);
        Assert.Equal(400, (await x.Teacher.PostAsync($"/api/scd/absences/mine/{x.AbsenceId}/withdraw")).Status);
    }

    [Fact]
    public async Task ADJ_30_The_head_resolves_at_once_and_the_vice_principal_cannot_while_a_head_exists()
    {
        var x = await ApprovedAsync();
        var head = await f.LoginAsync(x.S.Head.Username);
        var viceA = await f.LoginAsync(w.ViceA.Username);

        Assert.Equal(400, (await viceA.PostAsync($"/api/scd/absences/pending/{x.SessA2}/resolve", new { action = "Cancel" })).Status);
        Assert.Equal(200, (await head.PostAsync($"/api/scd/absences/department/pending/{x.SessA1}/resolve", new { action = "Substitute", teacherId = x.S.Sub.PersonId })).Status);
        Assert.Equal(200, (await head.PostAsync($"/api/scd/absences/department/pending/{x.SessA2}/resolve", new { action = "Cancel" })).Status);
        var a1 = await w.SessionAsync(x.SessA1);
        Assert.Equal("Scheduled", a1.Status);
        Assert.Equal(x.S.Sub.PersonId, a1.TeacherId);
        Assert.Equal("Cancelled", (await w.SessionAsync(x.SessA2)).Status);

        // tổ trưởng tổ khác không xử lý được
        var other = await w.NewScenarioAsync();
        var otherHead = await f.LoginAsync(other.Head.Username);
        Assert.Equal(403, (await otherHead.PostAsync($"/api/scd/absences/department/pending/{x.SessB1}/resolve", new { action = "Cancel" })).Status);
    }

    [Fact]
    public async Task ADJ_30_A_department_without_a_head_is_handled_by_the_vice_principal()
    {
        var x = await ApprovedAsync();
        await f.WithDbAsync(async db =>
        {
            (await db.DepartmentHead.SingleAsync(h => h.StaffId == x.S.Head.PersonId)).EndDate = f.Clock.Today.AddDays(-1);
            await db.SaveChangesAsync();
        });
        var r = await (await f.LoginAsync(w.ViceA.Username)).PostAsync($"/api/scd/absences/pending/{x.SessA1}/resolve", new { action = "Cancel" });
        Assert.Equal(200, r.Status);
    }

    [Fact]
    public async Task ADJ_32_When_the_head_is_the_one_on_leave_the_vice_principal_handles_the_sessions()
    {
        f.Clock.Reset();
        var s = await w.NewScenarioAsync();
        var date = w.NextMonday();
        var sess = await w.NewSessionAsync(s.ClassAId, s.SubjectId, s.Head.PersonId, date, 1);
        var head = await f.LoginAsync(s.Head.Username);
        var sent = await head.PostAsync("/api/scd/absences/mine", new { fromDate = World.Iso(date), toDate = World.Iso(date), reason = "Việc gia đình" });
        Assert.Equal(200, sent.Status);
        var principal = await f.LoginAsync(w.Principal.Username);
        Assert.Equal(200, (await principal.PostAsync($"/api/scd/absences/requests/{sent.Body!["absenceId"]!.GetValue<int>()}/approve")).Status);

        // Tổ trưởng không tự xử lý tiết của mình; tiết không còn ở trạng thái chờ tổ trưởng nên hiệu phó xử lý được.
        Assert.DoesNotContain((await head.GetAsync("/api/scd/absences/department/pending")).Body!.AsArray(), p => p!["sessionId"]!.GetValue<long>() == sess);
        Assert.Equal(403, (await head.PostAsync($"/api/scd/absences/department/pending/{sess}/resolve", new { action = "Cancel" })).Status);
        var viceA = await f.LoginAsync(w.ViceA.Username);
        var pending = (await viceA.GetAsync($"/api/scd/absences/pending?campusId={w.CampusAId}")).Body!.AsArray().Single(p => p!["sessionId"]!.GetValue<long>() == sess)!;
        Assert.False(pending["awaitingHead"]!.GetValue<bool>());
        Assert.Equal(200, (await viceA.PostAsync($"/api/scd/absences/pending/{sess}/resolve", new { action = "Cancel" })).Status);
        Assert.Equal("Cancelled", (await w.SessionAsync(sess)).Status);
    }

    [Fact]
    public async Task ADJ_31_Sessions_of_a_leave_stay_viewable_with_their_current_state()
    {
        var x = await ApprovedAsync();
        var head = await f.LoginAsync(x.S.Head.Username);
        await head.PostAsync($"/api/scd/absences/department/pending/{x.SessA1}/resolve", new { action = "Substitute", teacherId = x.S.Sub.PersonId });

        var viceA = await f.LoginAsync(w.ViceA.Username);
        var rows = (await viceA.GetAsync($"/api/scd/absences/{x.AbsenceId}/sessions?campusId={w.CampusAId}")).Body!.AsArray();
        Assert.Equal(2, rows.Count);
        Assert.Equal(x.S.Sub.FullName, rows.Single(r => r!["sessionId"]!.GetValue<long>() == x.SessA1)!["teacherName"]!.GetValue<string>());
        Assert.Equal(403, (await viceA.GetAsync($"/api/scd/absences/{x.AbsenceId}/sessions?campusId={w.CampusBId}")).Status);
        Assert.Equal(3, (await x.Teacher.GetAsync($"/api/scd/absences/requests/{x.AbsenceId}/sessions")).Body!.AsArray().Count);
    }
}
