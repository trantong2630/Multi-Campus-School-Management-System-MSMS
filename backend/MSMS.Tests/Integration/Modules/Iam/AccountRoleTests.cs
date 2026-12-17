using MSMS.Api.Data.Entities;
using MSMS.Tests.Integration.Infrastructure;

namespace MSMS.Tests.Integration.Modules.Iam;

/// <summary>IAM-02: tối đa một Hiệu trưởng chưa khóa (ACC-23) và tài khoản Nhân viên hành chính (ACC-24).</summary>
[Collection("api")]
public class AccountRoleTests(ApiFactory f)
{
    private World w => f.World;

    private Task<int> NewProfileAsync(string name) => f.WithDbAsync(async db =>
    {
        var p = new Person { PersonType = "Staff", PersonCode = "CB7" + World.Uniq(), FullName = name, DateOfBirth = new DateOnly(1980, 1, 1), Gender = "Male", CreatedAt = f.Clock.Now };
        db.Person.Add(p);
        db.StaffProfile.Add(new StaffProfile { Staff = p, PrimaryCampusId = w.CampusAId, IsActive = true, HireDate = new DateOnly(2015, 9, 1) });
        await db.SaveChangesAsync();
        return p.PersonId;
    });

    [Fact]
    public async Task ACC_23_A_second_unlocked_principal_account_is_refused()
    {
        await w.EnsureAsync();
        f.Clock.Reset();
        var admin = await f.LoginAsync(w.SchoolAdmin.Username);
        var personId = await NewProfileAsync("Hiệu trưởng thứ hai " + World.Uniq());

        var r = await admin.PostAsync("/api/iam/accounts", new { personId, accountType = "Principal" });
        Assert.True(r.Status == 400, r.Raw);
        Assert.Contains($"Trường đã có hiệu trưởng ({w.Principal.FullName})", r.Raw);
        Assert.False(await f.WithDbAsync(db => db.Account.AnyAsync(a => a.PersonId == personId)));
    }

    [Fact]
    public async Task ACC_24_The_school_admin_creates_an_office_staff_account()
    {
        await w.EnsureAsync();
        f.Clock.Reset();
        var admin = await f.LoginAsync(w.SchoolAdmin.Username);
        var personId = await NewProfileAsync("Giáo vụ mới " + World.Uniq());

        var r = await admin.PostAsync("/api/iam/accounts", new { personId, accountType = "OfficeStaff" });
        Assert.True(r.Status == 200, r.Raw);
        var account = await f.WithDbAsync(db => db.Account.Where(a => a.PersonId == personId).Select(a => new { a.AccountType, a.Status }).SingleAsync());
        Assert.Equal("OfficeStaff", account.AccountType);
        Assert.Equal("PendingPasswordChange", account.Status);
    }
}
