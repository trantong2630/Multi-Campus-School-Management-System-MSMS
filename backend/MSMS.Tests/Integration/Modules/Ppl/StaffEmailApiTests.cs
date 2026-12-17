using MSMS.Tests.Integration.Infrastructure;

namespace MSMS.Tests.Integration.Modules.Ppl;

/// <summary>PPL-01: mỗi cán bộ một email riêng, không phân biệt hoa thường (PPLP-31).</summary>
[Collection("api")]
public class StaffEmailApiTests(ApiFactory f)
{
    private World w => f.World;

    [Fact]
    public async Task PPLP_31_A_staff_email_already_used_by_another_staff_is_refused()
    {
        await w.EnsureAsync();
        f.Clock.Reset();
        var admin = await f.LoginAsync(w.SchoolAdmin.Username);
        var email = $"trung{World.Uniq()}@example.com";
        object Body(string mail) => new
        {
            fullName = "Cán bộ email " + World.Uniq(), dateOfBirth = "1985-05-05", gender = "Male", email = mail, nationalId = "0790" + World.Uniq() + Random.Shared.Next(100, 999),
            primaryCampusId = w.CampusAId, teacherAbbr = "EM" + World.Uniq(),
        };

        var first = await admin.PostAsync("/api/ppl/staff", Body(email));
        Assert.True(first.Status == 200, first.Raw);
        var second = await admin.PostAsync("/api/ppl/staff", Body(email.ToUpperInvariant()));
        Assert.Equal(400, second.Status);
        Assert.Equal("Email này đã được cán bộ khác dùng. Mỗi cán bộ dùng một email riêng.", second.Message);
    }
}
