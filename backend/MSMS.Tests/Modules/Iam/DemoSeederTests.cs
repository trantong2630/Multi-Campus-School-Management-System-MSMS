using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using MSMS.Api.Common.Auth;
using MSMS.Api.Data;
using MSMS.Api.Modules.Iam.Dtos;

namespace MSMS.Tests.Modules.Iam;

/// <summary>
/// Seeder demo: dựng sẵn trường THCS Lạc Sơn (danh mục nền, 27 cán bộ, 45 học sinh, 44 phụ huynh, trách nhiệm), mọi người có tài khoản
/// Hoạt động với cùng mật khẩu; chỉ chạy khi chưa có tài khoản nào.
/// </summary>
public class DemoSeederTests
{
    private static Task Run(AuthTestFixture f)
    {
        var n = 0;
        return DemoSeeder.RunAsync(f.Db, f.Clock, NullLogger.Instance, _ => Task.FromResult(++n));
    }

    [Fact]
    public async Task EmptyDatabase_GivesEveryoneAnActiveAccountWithTheSamePassword()
    {
        using var f = new AuthTestFixture();

        await Run(f);

        var accounts = await f.Db.Account.ToListAsync();
        Assert.Equal(117, accounts.Count);
        Assert.All(accounts, a => Assert.Equal(AccountStatuses.Active, a.Status));   // không bắt đổi mật khẩu
        Assert.All(accounts, a => Assert.NotEqual(DemoSeeder.Password, a.PasswordHash));   // lưu băm, không lưu mật khẩu
        Assert.Equal(1, accounts.Count(a => a.AccountType == AccountTypes.SchoolAdmin));
        Assert.Equal(1, accounts.Count(a => a.AccountType == AccountTypes.Principal));
        Assert.Equal(2, accounts.Count(a => a.AccountType == AccountTypes.VicePrincipal));
        Assert.Equal(24, accounts.Count(a => a.AccountType == AccountTypes.Teacher));
        Assert.Equal(45, accounts.Count(a => a.AccountType == AccountTypes.Student));
        Assert.Equal(44, accounts.Count(a => a.AccountType == AccountTypes.Parent));

        foreach (var username in new[] { DemoSeeder.Username, accounts.First(a => a.AccountType == AccountTypes.Teacher).Username,
                     accounts.First(a => a.AccountType == AccountTypes.Parent).Username })
            Assert.NotNull(await f.Auth.LoginAsync(new LoginRequest(username, DemoSeeder.Password), "test-device"));
    }

    [Fact]
    public async Task EmptyDatabase_SeedsTheGroundworkPlacementsLinksAndResponsibilities()
    {
        using var f = new AuthTestFixture();

        await Run(f);

        Assert.Equal(1, await f.Db.SchoolProfile.CountAsync());
        Assert.Equal(2, await f.Db.Campus.CountAsync());
        Assert.Equal(3, await f.Db.SubjectDepartment.CountAsync());
        Assert.Equal(["KHTN", "TIN", "TOAN", "VAN"], await f.Db.Subject.OrderBy(s => s.Abbreviation).Select(s => s.Abbreviation).ToListAsync());
        Assert.Equal(10, await f.Db.PeriodSlot.CountAsync());
        Assert.Equal("2026-2027", (await f.Db.AcademicYear.SingleAsync(y => y.IsCurrent)).Name);
        Assert.Equal(2, await f.Db.AcademicYear.CountAsync());
        Assert.Equal(4, await f.Db.Semester.CountAsync());
        Assert.Equal(2, await f.Db.Holiday.CountAsync());
        Assert.Equal(9, await f.Db.Class.CountAsync());
        Assert.Equal(27, await f.Db.StaffProfile.CountAsync());
        Assert.Equal(45, await f.Db.Enrollment.CountAsync());
        Assert.Equal(45, await f.Db.ParentStudentLink.CountAsync());
        // phụ huynh Đặng Anh Hậu (cùng số điện thoại) là một người, liên kết hai con
        var hau = await f.Db.Person.SingleAsync(p => p.FullName == "Đặng Anh Hậu");
        Assert.Equal(2, await f.Db.ParentStudentLink.CountAsync(l => l.ParentId == hau.PersonId));
        Assert.Equal(2, await f.Db.CampusLeadership.CountAsync());
        Assert.Equal(3, await f.Db.DepartmentHead.CountAsync());
        Assert.Equal(9, await f.Db.HomeroomAssignment.CountAsync());
        Assert.Equal(0, await f.Db.TimetableVersion.CountAsync());   // thời khóa biểu làm trên giao diện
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

        Assert.Equal(117, await f.Db.Account.CountAsync());
    }
}
