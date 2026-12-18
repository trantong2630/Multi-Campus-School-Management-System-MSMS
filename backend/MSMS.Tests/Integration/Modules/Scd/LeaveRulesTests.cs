using MSMS.Api.Data.Entities;
using MSMS.Tests.Integration.Infrastructure;

namespace MSMS.Tests.Integration.Modules.Scd;

/// <summary>SCD-03: phạm vi và điều kiện của đơn nghỉ giáo viên (ADJ-02, 03, 04, 33).</summary>
[Collection("api")]
public class LeaveRulesTests(ApiFactory f)
{
    private World w => f.World;

    private static object Leave(DateOnly from, DateOnly to, int[]? slotIds = null, string reason = "Ốm") =>
        new { fromDate = World.Iso(from), toDate = World.Iso(to), slotIds, reason };

    [Fact]
    public async Task ADJ_02_A_leave_for_chosen_periods_affects_only_those_periods()
    {
        f.Clock.Reset();
        var s = await w.NewScenarioAsync();
        var day = w.NextMonday();
        var first = await w.NewSessionAsync(s.ClassAId, s.SubjectId, s.Absent.PersonId, day, 1);
        var second = await w.NewSessionAsync(s.ClassAId, s.SubjectId, s.Absent.PersonId, day, 2);
        var morning = await w.SessionSlotsAsync("Morning");

        var sent = await (await f.LoginAsync(s.Absent.Username)).PostAsync("/api/scd/absences/mine", Leave(day, day, [morning[1]]));
        Assert.Equal(200, sent.Status);
        var approved = await (await f.LoginAsync(w.Principal.Username)).PostAsync($"/api/scd/absences/requests/{sent.Body!["absenceId"]!.GetValue<int>()}/approve");
        Assert.Equal(200, approved.Status);

        Assert.Equal("Scheduled", (await w.SessionAsync(first)).Status);
        Assert.Equal("Pending", (await w.SessionAsync(second)).Status);
    }

    [Fact]
    public async Task ADJ_03_Leave_request_validations_and_overlap()
    {
        f.Clock.Reset();
        var s = await w.NewScenarioAsync();
        var teacher = await f.LoginAsync(s.Absent.Username);
        var day = w.NextMonday();
        var morning = await w.SessionSlotsAsync("Morning");
        async Task Refused(object body, string? message = null)
        {
            var r = await teacher.PostAsync("/api/scd/absences/mine", body);
            Assert.True(r.Status == 400, r.Raw);
            if (message is not null) Assert.Equal(message, r.Message);
        }

        await Refused(Leave(f.Clock.Today.AddDays(-1), day), "Chỉ xin nghỉ từ ngày mai trở đi.");
        await Refused(Leave(f.Clock.Today, f.Clock.Today), "Chỉ xin nghỉ từ ngày mai trở đi.");
        await Refused(Leave(day.AddDays(1), day), "Ngày kết thúc phải từ ngày bắt đầu trở đi.");
        await Refused(Leave(day, day.AddDays(1), [morning[0]]), "Nghỉ theo buổi hoặc theo tiết chỉ chọn một ngày. Nghỉ nhiều ngày thì xin cả ngày.");
        await Refused(Leave(day, day, [999999]), "Có tiết không tồn tại hoặc đã ngừng dùng.");
        await Refused(Leave(day, day, reason: ""));
        await Refused(Leave(day, day.AddDays(90)), "Một đơn tối đa 90 ngày. Chia thành nhiều đơn.");   // 91 ngày: vượt biên

        // Không có tiết nào phải dạy trong khoảng xin nghỉ thì không nhận đơn.
        await Refused(Leave(day, day.AddDays(89)), "Bạn không có tiết dạy nào trong thời gian xin nghỉ nên không cần gửi đơn.");
        await w.NewSessionAsync(s.ClassAId, s.SubjectId, s.Absent.PersonId, day, 1);
        await Refused(Leave(day.AddDays(1), day.AddDays(1)), "Bạn không có tiết dạy nào trong thời gian xin nghỉ nên không cần gửi đơn.");

        Assert.Equal(200, (await teacher.PostAsync("/api/scd/absences/mine", Leave(day, day.AddDays(89)))).Status);   // đúng 90 ngày
        var overlap = await teacher.PostAsync("/api/scd/absences/mine", Leave(day, day));
        Assert.Equal(400, overlap.Status);
        Assert.StartsWith("Đã có đơn nghỉ chờ duyệt hoặc đã duyệt trùng ngày", overlap.Message);
    }

    [Fact]
    public async Task ADJ_04_Approval_leaves_attended_sessions_and_other_teachers_untouched()
    {
        f.Clock.Reset();
        var s = await w.NewScenarioAsync();
        var day = w.NextMonday();
        var attended = await w.NewSessionAsync(s.ClassAId, s.SubjectId, s.Absent.PersonId, day, 1);
        var plain = await w.NewSessionAsync(s.ClassAId, s.SubjectId, s.Absent.PersonId, day, 2);
        var other = await w.NewSessionAsync(s.ClassBId, s.SubjectId, s.Sub.PersonId, day, 3);
        var (pupil, _) = await w.NewStudentAsync(s.ClassAId, "HS đã điểm danh " + World.Uniq());
        await f.WithDbAsync(async db =>
        {
            db.AttendanceRecord.Add(new AttendanceRecord { SessionId = attended, StudentId = pupil.PersonId, Status = "Present", RecordedByPersonId = s.Absent.PersonId, RecordedAt = f.Clock.Now });
            await db.SaveChangesAsync();
        });

        var sent = await (await f.LoginAsync(s.Absent.Username)).PostAsync("/api/scd/absences/mine", Leave(day, day));
        var id = sent.Body!["absenceId"]!.GetValue<int>();
        Assert.Equal(200, (await (await f.LoginAsync(w.Principal.Username)).PostAsync($"/api/scd/absences/requests/{id}/approve")).Status);

        Assert.Equal("Scheduled", (await w.SessionAsync(attended)).Status);
        Assert.Equal("Pending", (await w.SessionAsync(plain)).Status);
        Assert.Equal("Scheduled", (await w.SessionAsync(other)).Status);
    }

    [Fact]
    public async Task ADJ_33_A_decided_or_outdated_request_cannot_be_approved()
    {
        f.Clock.Reset();
        var s = await w.NewScenarioAsync();
        var day = w.NextMonday();
        var teacher = await f.LoginAsync(s.Absent.Username);
        var principal = await f.LoginAsync(w.Principal.Username);
        await w.NewSessionAsync(s.ClassAId, s.SubjectId, s.Absent.PersonId, day, 1);
        await w.NewSessionAsync(s.ClassAId, s.SubjectId, s.Absent.PersonId, day.AddDays(1), 1);
        var first = (await teacher.PostAsync("/api/scd/absences/mine", Leave(day, day))).Body!["absenceId"]!.GetValue<int>();
        Assert.Equal(200, (await principal.PostAsync($"/api/scd/absences/requests/{first}/approve")).Status);
        var again = await principal.PostAsync($"/api/scd/absences/requests/{first}/approve");
        Assert.Equal(400, again.Status);
        Assert.Equal("Đơn này không còn chờ duyệt. Tải lại danh sách.", again.Message);
        Assert.Equal(400, (await principal.PostAsync($"/api/scd/absences/requests/{first}/reject", new { reason = "x" })).Status);

        var second = (await teacher.PostAsync("/api/scd/absences/mine", Leave(day.AddDays(1), day.AddDays(1)))).Body!["absenceId"]!.GetValue<int>();
        await f.WithDbAsync(async db =>
        {
            var a = await db.TeacherAbsence.FindAsync(second);
            (a!.FromDate, a.ToDate) = (f.Clock.Today.AddDays(-1), f.Clock.Today.AddDays(-1));
            await db.SaveChangesAsync();
        });
        var late = await principal.PostAsync($"/api/scd/absences/requests/{second}/approve");
        Assert.Equal(400, late.Status);
        Assert.StartsWith("Các ngày xin nghỉ đã qua", late.Message);
    }
}
