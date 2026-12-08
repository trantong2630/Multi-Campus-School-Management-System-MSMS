using MSMS.Api.Data.Entities;
using MSMS.Tests.Integration.Infrastructure;

namespace MSMS.Tests.Integration.Modules.Par;

/// <summary>LEV-06: phạm vi nghỉ (cả ngày trong khoảng ngày, buổi / tiết trong một ngày); LEV-09: phụ huynh rút đơn đang chờ.</summary>
[Collection("api")]
public class LeaveMoreTests(ApiFactory f)
{
    private World w => f.World;

    private async Task<(int ClassId, Who Student, Who Parent, Who Homeroom)> FamilyAsync()
    {
        f.Clock.Reset();
        await w.EnsureAsync();
        var cls = await w.NewClassAsync(w.CampusAId, "LM" + World.Uniq(), 6);
        var hr = await w.NewStaffAsync("GVCN " + World.Uniq(), "Teacher", w.CampusAId, null);
        var (student, _) = await w.NewStudentAsync(cls, "HS nhiều ngày " + World.Uniq());
        var parent = await w.NewAccountAsync("PH " + World.Uniq(), "Parent", "Parent", "Active");
        await f.WithDbAsync(async db =>
        {
            db.HomeroomAssignment.Add(new HomeroomAssignment { ClassId = cls, StaffId = hr.PersonId, StartDate = new DateOnly(2026, 9, 5), EndDate = new DateOnly(2027, 5, 31), CreatedAt = f.Clock.Now });
            db.ParentStudentLink.Add(new ParentStudentLink { ParentId = parent.PersonId, StudentId = student.PersonId, Relationship = "Phụ huynh", IsPrimary = true, CreatedAt = f.Clock.Now });
            await db.SaveChangesAsync();
        });
        return (cls, student, parent, hr);
    }

    private static object Day(int studentId, DateOnly d) => new { studentId, reason = "Ốm", fromDate = World.Iso(d), toDate = World.Iso(d), slotIds = (int[]?)null };

    [Fact]
    public async Task LEV_06_All_day_range_and_half_day_only_within_one_day()
    {
        var fam = await FamilyAsync();
        var p = await f.LoginAsync(fam.Parent.Username);
        var d = w.NextMonday();
        var morning = await w.SessionSlotsAsync("Morning");
        var afternoon = await w.SessionSlotsAsync("Afternoon");
        object Range(DateOnly from, DateOnly to, int[]? slots) => new { studentId = fam.Student.PersonId, reason = "Ốm", fromDate = World.Iso(from), toDate = World.Iso(to), slotIds = slots };

        // Cả ngày trong một khoảng: một đơn.
        Assert.Equal(200, (await p.PostAsync("/api/par/leave-requests", Range(d, d.AddDays(2), null))).Status);
        Assert.Equal(1, await f.WithDbAsync(db => db.LeaveRequest.CountAsync(l => l.StudentId == fam.Student.PersonId)));
        // Theo buổi chỉ trong một ngày.
        var multi = await p.PostAsync("/api/par/leave-requests", Range(d.AddDays(7), d.AddDays(8), morning));
        Assert.Equal(400, multi.Status);
        Assert.Equal("Nghỉ theo buổi hoặc theo tiết chỉ chọn một ngày. Nghỉ nhiều ngày thì xin cả ngày.", multi.Message);
        // Buổi sáng của một ngày nằm trong khoảng đã xin cả ngày: chồng.
        Assert.Equal(400, (await p.PostAsync("/api/par/leave-requests", Range(d.AddDays(1), d.AddDays(1), morning))).Status);
        // Sáng và chiều cùng ngày bằng hai đơn: được; cả ngày đó nữa thì chồng.
        Assert.Equal(200, (await p.PostAsync("/api/par/leave-requests", Range(d.AddDays(7), d.AddDays(7), morning))).Status);
        Assert.Equal(200, (await p.PostAsync("/api/par/leave-requests", Range(d.AddDays(7), d.AddDays(7), afternoon))).Status);
        Assert.Equal(400, (await p.PostAsync("/api/par/leave-requests", Range(d.AddDays(7), d.AddDays(7), null))).Status);

        var labels = (await p.GetAsync($"/api/par/leave-requests/student/{fam.Student.PersonId}")).Body!["items"]!.AsArray()
            .Select(x => x!["scopeLabel"]!.GetValue<string>()).ToList();
        Assert.Equal(["Buổi chiều", "Buổi sáng", "Cả ngày"], labels);
        Assert.Equal(3, await f.WithDbAsync(db => db.LeaveRequest.CountAsync(l => l.StudentId == fam.Student.PersonId)));   // các lần lỗi không tạo đơn nào
    }

    [Fact]
    public async Task LEV_09_Parent_withdraws_a_pending_request()
    {
        var fam = await FamilyAsync();
        var p = await f.LoginAsync(fam.Parent.Username);
        var d = f.Clock.Today.AddDays(1);
        Assert.Equal(200, (await p.PostAsync("/api/par/leave-requests", Day(fam.Student.PersonId, d))).Status);
        var id = await f.WithDbAsync(db => db.LeaveRequest.Where(l => l.StudentId == fam.Student.PersonId).Select(l => l.LeaveRequestId).SingleAsync());
        var hr = await f.LoginAsync(fam.Homeroom.Username);
        Assert.Contains(id.ToString(), (await hr.GetAsync($"/api/par/leave-requests/homeroom?classId={fam.ClassId}")).Raw);
        Assert.Equal(204, (await p.PutAsync($"/api/par/leave-requests/{id}/withdraw")).Status);
        Assert.Equal("Withdrawn", await f.WithDbAsync(db => db.LeaveRequest.Where(l => l.LeaveRequestId == id).Select(l => l.Status).SingleAsync()));
        var inbox = (await hr.GetAsync($"/api/par/leave-requests/homeroom?classId={fam.ClassId}")).Body!["items"]!.AsArray().Single(x => x!["leaveRequestId"]!.GetValue<int>() == id)!;
        Assert.Equal("Withdrawn", inbox["status"]!.GetValue<string>());   // hành vi thật: đơn rút vẫn nằm trong hộp thư với trạng thái Đã rút, không còn chờ duyệt
        // đơn đã rút không còn xung đột: gửi lại đúng ngày đó được
        Assert.Equal(200, (await p.PostAsync("/api/par/leave-requests", Day(fam.Student.PersonId, d))).Status);
    }
}
