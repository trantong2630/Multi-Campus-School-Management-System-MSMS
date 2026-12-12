using MSMS.Tests.Integration.Infrastructure;

namespace MSMS.Tests.Integration.Modules.Ppl;

/// <summary>PPL-01: ngừng hồ sơ cán bộ thì khóa tài khoản và đăng xuất; kích hoạt lại không tự mở khóa.</summary>
[Collection("api")]
public class StaffDeactivateTests(ApiFactory f)
{
    private World w => f.World;

    [Fact]
    public async Task PPL_Deactivating_a_staff_profile_locks_the_account_and_ends_its_sessions()
    {
        await w.EnsureAsync();
        f.Clock.Reset();
        var admin = await f.LoginAsync(w.SchoolAdmin.Username);
        var staff = await w.NewStaffAsync("Cán bộ nghỉ " + World.Uniq(), "OfficeStaff", w.CampusBId, null);
        var open = await f.LoginAsync(staff.Username);
        Assert.Equal(200, (await open.GetAsync("/api/auth/me")).Status);
        Task<string> Status() => f.WithDbAsync(db => db.Account.Where(a => a.PersonId == staff.PersonId).Select(a => a.Status).SingleAsync());
        var url = $"/api/ppl/staff/{staff.PersonId}/active";

        var off = await admin.PutAsync(url, new { isActive = false });
        Assert.True(off.Ok, off.Raw);
        Assert.Equal("Locked", await Status());
        Assert.Equal(401, (await open.GetAsync("/api/auth/me")).Status);

        // Hồ sơ còn ngừng thì không mở khóa, cấp lại mật khẩu hay đổi loại được.
        var accountId = await f.WithDbAsync(db => db.Account.Where(a => a.PersonId == staff.PersonId).Select(a => a.AccountId).SingleAsync());
        var account = $"/api/iam/accounts/{accountId}";
        foreach (var refused in new[]
                 {
                     await admin.PutAsync($"{account}/unlock", new { }),
                     await admin.PostAsync($"{account}/reset-password", new { }),
                     await admin.PutAsync($"{account}/type", new { accountType = "Teacher" }),
                 })
        {
            Assert.Equal(400, refused.Status);
            Assert.Contains("đã ngừng hoạt động", refused.Message);
        }
        Assert.Equal("Locked", await Status());

        Assert.True((await admin.PutAsync(url, new { isActive = true })).Ok);
        Assert.Equal("Locked", await Status());   // quản trị mở khóa bằng tay
        Assert.Equal(204, (await admin.PutAsync($"{account}/unlock", new { })).Status);

        var actions = await f.WithDbAsync(db => db.AuditLog.Where(a => a.TargetIds == $"[{accountId}]").Select(a => a.Action).ToListAsync());
        Assert.Contains("Ngừng hoạt động hồ sơ cán bộ", actions);
        Assert.Contains("Kích hoạt lại hồ sơ cán bộ", actions);
    }

    [Fact]
    public async Task PPL_The_serving_principal_cannot_be_deactivated()
    {
        await w.EnsureAsync();
        f.Clock.Reset();
        var admin = await f.LoginAsync(w.SchoolAdmin.Username);

        var refused = await admin.PutAsync($"/api/ppl/staff/{w.Principal.PersonId}/active", new { isActive = false });

        Assert.Equal(400, refused.Status);
        Assert.Contains("Hiệu trưởng đang tại chức", refused.Message);
        Assert.True(await f.WithDbAsync(db => db.StaffProfile.Where(s => s.StaffId == w.Principal.PersonId).Select(s => s.IsActive).SingleAsync()));
    }
}
