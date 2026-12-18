using MSMS.Tests.Integration.Infrastructure;

namespace MSMS.Tests.Integration.Modules.Security;

/// <summary>Ma trận quyền của vai trò Nhân viên hành chính (TC-SEC-050) và các thao tác duyệt chỉ dành cho Hiệu trưởng (TC-SEC-051).</summary>
[Collection("api")]
public class OfficeStaffPolicyTests(ApiFactory f)
{
    private World w => f.World;

    [Fact]
    public async Task TC_SEC_050_Office_staff_manage_pupil_records_but_nothing_of_grades_timetable_or_accounts()
    {
        await w.EnsureAsync();
        f.Clock.Reset();
        var office = await f.LoginAsync(w.Office.Username);
        foreach (var url in new[] { "/api/ppl/students", "/api/ppl/guardians", "/api/sch/campuses" })
            Assert.True((await office.GetAsync(url)).Status == 200, url);
        foreach (var url in new[]
        {
            "/api/iam/accounts", "/api/grd/classes?yearId=" + w.YearId, $"/api/grd/years/{w.YearId}/review",
            "/api/scd/timetable/versions?campusId=" + w.CampusAId, "/api/scd/absences/requests", "/api/sch/enrollments/waiting-counts?yearId=" + w.YearId,
        })
        {
            var r = await office.GetAsync(url);
            Assert.True(r.Status == 403, $"{url}: {r.Status}");
        }
        Assert.Equal(403, (await office.PostAsync("/api/ppl/staff", new { })).Status);
        Assert.Equal(403, (await office.PostAsync("/api/sch/enrollments/apply-plan", new { })).Status);   // chia lớp đầu năm: hiệu phó
        Assert.NotEqual(403, (await office.PostAsync("/api/sch/classes/1/enrollments", new { })).Status);   // xếp bổ sung: được, body rỗng thì 400
    }

    [Fact]
    public async Task TC_SEC_051_Approvals_are_for_the_principal_only()
    {
        var roles = await f.LoginAllAsync();
        roles["OfficeStaff"] = await f.LoginAsync(w.Office.Username);
        var urls = new[]
        {
            $"/api/grd/years/{w.YearId}/approve", $"/api/grd/years/{w.YearId}/approve-summer", $"/api/grd/years/{w.YearId}/cancel-approval",
            "/api/scd/absences/requests/1/approve",
        };
        foreach (var url in urls)
            foreach (var (role, client) in roles.Where(x => x.Key != Roles.Principal))
            {
                var r = await client.PostAsync(url);
                Assert.True(r.Status == 403, $"{url} as {role}: {r.Status}");
            }
    }
}
