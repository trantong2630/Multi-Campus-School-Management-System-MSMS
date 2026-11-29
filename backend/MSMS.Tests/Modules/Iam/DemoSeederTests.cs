using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using MSMS.Api.Common.Auth;
using MSMS.Api.Data;
using MSMS.Api.Modules.Iam.Dtos;

namespace MSMS.Tests.Modules.Iam;

/// <summary>
/// Seeder demo: tạo sẵn những người đăng nhập trong kịch bản demo (admin, lãnh đạo, 4 giáo viên, 3 học sinh, 3 phụ huynh) cùng phần nền tối thiểu;
/// mọi tài khoản Hoạt động với cùng mật khẩu; chỉ chạy khi chưa có tài khoản nào.
/// </summary>
public class DemoSeederTests
{
    private static Task Run(AuthTestFixture f)
    {
        var n = 0;
        return DemoSeeder.RunAsync(f.Db, f.Clock, NullLogger.Instance, _ => Task.FromResult(++n));
    }

    [Fact]
    public async Task EmptyDatabase_CreatesTheDemoAccountsAllActiveWithTheSamePassword()
    {
        using var f = new AuthTestFixture();

        await Run(f);

        var accounts = await f.Db.Account.Include(a => a.Person).ToListAsync();
        Assert.Equal(14, accounts.Count);
        Assert.All(accounts, a => Assert.Equal(AccountStatuses.Active, a.Status));   // không bắt đổi mật khẩu
        Assert.All(accounts, a => Assert.NotEqual(DemoSeeder.Password, a.PasswordHash));   // lưu băm, không lưu mật khẩu
        Assert.Equal(1, accounts.Count(a => a.AccountType == AccountTypes.SchoolAdmin));
        Assert.Equal(1, accounts.Count(a => a.AccountType == AccountTypes.Principal));
        Assert.Equal(2, accounts.Count(a => a.AccountType == AccountTypes.VicePrincipal));
        Assert.Equal(4, accounts.Count(a => a.AccountType == AccountTypes.Teacher));
        Assert.Equal(3, accounts.Count(a => a.AccountType == AccountTypes.Student));
        Assert.Equal(3, accounts.Count(a => a.AccountType == AccountTypes.Parent));

        foreach (var a in accounts)
            Assert.NotNull(await f.Auth.LoginAsync(new LoginRequest(a.Username, DemoSeeder.Password), "test-device"));
    }

    [Fact]
    public async Task EmptyDatabase_SeedsOnlyTheGroundworkTheirProfilesNeed()
    {
        using var f = new AuthTestFixture();

        await Run(f);

        Assert.Equal(2, await f.Db.Campus.CountAsync());
        Assert.Equal(3, await f.Db.SubjectDepartment.CountAsync());
        Assert.Equal(0, await f.Db.Subject.CountAsync());
        Assert.Equal("2026-2027", (await f.Db.AcademicYear.SingleAsync()).Name);
        Assert.Equal(["6A1", "9A1"], await f.Db.Class.OrderBy(c => c.Name).Select(c => c.Name).ToListAsync());
        Assert.Equal(7, await f.Db.StaffProfile.CountAsync());
        Assert.Equal(["DUNGPK01", "KHOAMG01", "KIENTD01", "PHUONGLM01"],
            await f.Db.StaffProfile.Where(s => s.TeacherAbbr != null).OrderBy(s => s.TeacherAbbr).Select(s => s.TeacherAbbr!).ToListAsync());
        Assert.Equal(3, await f.Db.Enrollment.CountAsync());
        Assert.Equal(3, await f.Db.ParentStudentLink.CountAsync());
        Assert.Equal(0, await f.Db.CampusLeadership.CountAsync());   // phụ trách, tổ trưởng, chủ nhiệm gán trong demo
        Assert.Equal(0, await f.Db.DepartmentHead.CountAsync());
        Assert.Equal(0, await f.Db.HomeroomAssignment.CountAsync());
    }

    [Fact]
    public async Task ExistingAccount_DoesNothing()
    {
        using var f = new AuthTestFixture();
        await f.AddAccountAsync(AccountTypes.Teacher);

        await Run(f);

        Assert.Equal(1, await f.Db.Account.CountAsync());
        Assert.False(await f.Db.Account.AnyAsync(a => a.Username == DemoSeeder.Username));
    }

    [Fact]
    public async Task RunTwice_DoesNotSeedTwice()
    {
        using var f = new AuthTestFixture();

        await Run(f);
        await Run(f);

        Assert.Equal(14, await f.Db.Account.CountAsync());
    }
}
