using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using MSMS.Api.Common.Auth;
using MSMS.Api.Data;
using MSMS.Api.Modules.Iam.Dtos;

namespace MSMS.Tests.Modules.Iam;

/// <summary>Seeder demo: DB trống chỉ có một School Admin cố định, đăng nhập được ngay; chỉ chạy khi chưa có tài khoản nào.</summary>
public class DemoSeederTests
{
    private static Task Run(AuthTestFixture f) =>
        DemoSeeder.RunAsync(f.Db, f.Clock, NullLogger.Instance, _ => Task.FromResult(1));

    [Fact]
    public async Task EmptyDatabase_CreatesOnlyAnActiveSchoolAdminWhoCanLogInImmediately()
    {
        using var f = new AuthTestFixture();

        await Run(f);

        var account = await f.Db.Account.Include(a => a.Person).SingleAsync();
        Assert.Equal("admin123", account.Username);
        Assert.Equal(AccountTypes.SchoolAdmin, account.AccountType);
        Assert.Equal(AccountStatuses.Active, account.Status);   // không bắt đổi mật khẩu
        Assert.Equal("CB1", account.Person.PersonCode);
        Assert.NotEqual("Msms123#", account.PasswordHash);      // lưu băm, không lưu mật khẩu
        Assert.Equal(1, await f.Db.Person.CountAsync());        // không có cán bộ, học sinh hay phụ huynh nào khác
        Assert.Equal(0, await f.Db.Campus.CountAsync());
        Assert.Equal(0, await f.Db.Class.CountAsync());

        Assert.NotNull(await f.Auth.LoginAsync(new LoginRequest("admin123", "Msms123#"), "test-device"));
    }

    [Fact]
    public async Task ExistingAccount_DoesNothing()
    {
        using var f = new AuthTestFixture();
        await f.AddAccountAsync(AccountTypes.Teacher);

        await Run(f);

        Assert.Equal(1, await f.Db.Account.CountAsync());
        Assert.False(await f.Db.Account.AnyAsync(a => a.Username == "admin123"));
    }

    [Fact]
    public async Task RunTwice_DoesNotCreateSecondAdmin()
    {
        using var f = new AuthTestFixture();

        await Run(f);
        await Run(f);

        Assert.Equal(1, await f.Db.Account.CountAsync());
    }
}
