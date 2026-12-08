using Microsoft.EntityFrameworkCore;
using MSMS.Tests.Integration.Infrastructure;

namespace MSMS.Tests.Integration.Modules.Grd;

/// <summary>Màn Thời hạn nhập điểm (BR-31): Hiệu trưởng sửa; hiệu phó chỉ xem; School Admin và nhân viên hành chính không vào được.</summary>
[Collection("api")]
public class GradeWindowTests(ApiFactory f)
{
    private World w => f.World;

    [Fact]
    public async Task GRW_01_Principal_opens_and_closes_a_gradebook_vice_only_reads()
    {
        await w.EnsureAsync();
        f.Clock.Reset();
        var cls = await w.NewClassAsync(w.CampusAId, "GW" + World.Uniq(), 7);
        var (semesterId, subjectId) = await f.WithDbAsync(async db => (
            await db.Semester.Where(s => s.AcademicYearId == w.YearId).OrderBy(s => s.SemesterNo).Select(s => s.SemesterId).FirstAsync(),
            await db.Subject.OrderBy(s => s.SubjectId).Select(s => s.SubjectId).FirstAsync()));
        var body = new { classId = cls, subjectId, semesterId, until = World.Iso(f.Clock.Today.AddDays(3)), reason = "Nhập nhầm điểm" };

        // School Admin không còn quyền điểm.
        var admin = await f.LoginAsync(w.SchoolAdmin.Username);
        Assert.Equal(403, (await admin.PostAsync("/api/grd/grade-windows/unlocks", body)).Status);
        Assert.Equal(403, (await admin.GetAsync($"/api/grd/grade-windows?yearId={w.YearId}")).Status);

        // Hiệu trưởng mở sổ, bảng có dòng mới kèm tên người mở.
        var principal = await f.LoginAsync(w.Principal.Username);
        var opened = await principal.PostAsync("/api/grd/grade-windows/unlocks", body);
        Assert.Equal(200, opened.Status);
        var row = opened.Body!["unlocks"]!.AsArray().Single(u => u!["classId"]!.GetValue<int>() == cls);
        Assert.Equal(w.Principal.FullName, row!["unlockedByName"]!.GetValue<string>());
        Assert.True(opened.Body!["canEdit"]!.GetValue<bool>());

        // Hiệu phó phân hiệu A thấy sổ nhưng không sửa được.
        var vice = await f.LoginAsync(w.ViceA.Username);
        var seen = await vice.GetAsync($"/api/grd/grade-windows?yearId={w.YearId}");
        Assert.Equal(200, seen.Status);
        Assert.False(seen.Body!["canEdit"]!.GetValue<bool>());
        Assert.Contains(seen.Body!["unlocks"]!.AsArray(), u => u!["classId"]!.GetValue<int>() == cls);
        Assert.Equal(403, (await vice.PostAsync("/api/grd/grade-windows/unlocks", body)).Status);

        // Hiệu trưởng đóng sổ sớm.
        var closed = await principal.DeleteAsync($"/api/grd/grade-windows/unlocks/{row["gradeUnlockId"]!.GetValue<int>()}");
        Assert.Equal(200, closed.Status);
        Assert.DoesNotContain(closed.Body!["unlocks"]!.AsArray(), u => u!["classId"]!.GetValue<int>() == cls);

        // Mở quá 30 ngày bị từ chối; nhân viên hành chính không còn vào màn này.
        Assert.Equal(400, (await principal.PostAsync("/api/grd/grade-windows/unlocks", body with { until = World.Iso(f.Clock.Today.AddDays(31)) })).Status);
        var office = await f.LoginAsync(w.Office.Username);
        Assert.Equal(403, (await office.GetAsync($"/api/grd/grade-windows?yearId={w.YearId}")).Status);
    }
}
