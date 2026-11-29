using Microsoft.EntityFrameworkCore;
using MSMS.Api.Common.Auth;
using MSMS.Api.Common.Time;
using MSMS.Api.Data.Entities;
using MSMS.Api.Modules.Iam.Services;

namespace MSMS.Api.Data;

/// <summary>
/// Seeder cho demo: cơ sở dữ liệu trống chỉ có MỘT School Admin (admin123 / Msms123#), không có phân hiệu, lớp, cán bộ hay học sinh nào;
/// phần còn lại được thiết lập ngay trên giao diện và import Excel. Chỉ chạy ở Development khi đặt <c>Seed:Demo=true</c> (biến môi trường <c>Seed__Demo</c>), thay cho <see cref="DevSeeder"/>
/// (hai seeder đều chỉ chạy khi chưa có tài khoản nào, nên chỉ cái chạy trước có tác dụng).
/// Tài khoản ở trạng thái Hoạt động nên đăng nhập được ngay, không bắt đổi mật khẩu. Chỉ tạo Person và Account, không có hồ sơ cán bộ
/// vì hồ sơ cần một phân hiệu mà lúc này chưa có.
/// </summary>
public static class DemoSeeder
{
    public const string Username = "admin123";
    public const string Password = "Msms123#";
    public const string FullName = "Quản trị demo";

    /// <param name="nextPersonNumber">Số kế tiếp của dãy mã hồ sơ; mặc định lấy từ dbo.seq_PersonCode (chỉ có trên SQL Server).</param>
    public static async Task RunAsync(MsmsDbContext db, IClock clock, ILogger logger, Func<MsmsDbContext, Task<int>>? nextPersonNumber = null)
    {
        if (await db.Account.AnyAsync())
        {
            logger.LogInformation("DemoSeeder: đã có tài khoản nên không tạo admin demo.");
            return;
        }

        var number = await (nextPersonNumber ?? DefaultNextPersonNumber)(db);
        var person = new Person { PersonType = "Staff", PersonCode = $"CB{number}", FullName = FullName, CreatedAt = clock.Now };
        var account = new Account
        {
            Person = person, Username = Username, AccountType = AccountTypes.SchoolAdmin,
            Status = AccountStatuses.Active, CreatedAt = clock.Now, PasswordHash = "",
        };
        account.PasswordHash = AuthService.HashPassword(account, Password);
        db.Person.Add(person);
        db.Account.Add(account);
        await db.SaveChangesAsync();
        logger.LogInformation("DemoSeeder: đã tạo School Admin {Username}.", Username);
    }

    // NEXT VALUE FOR không dùng được trong subquery nên không gọi thêm toán tử LINQ nào sau SqlQuery.
    private static async Task<int> DefaultNextPersonNumber(MsmsDbContext db) =>
        (await db.Database.SqlQuery<int>($"SELECT NEXT VALUE FOR dbo.seq_PersonCode AS Value").ToListAsync())[0];
}
