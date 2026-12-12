using MSMS.Api.Common.Auth;
using MSMS.Api.Common.Errors;
using MSMS.Api.Data;
using MSMS.Api.Modules.Ppl.Dtos;
using MSMS.Api.Modules.Ppl.Services;
using static MSMS.Tests.Modules.Sch.SchTestSupport;

namespace MSMS.Tests.Modules.Ppl;

/// <summary>Email cán bộ là nơi nhận mã OTP khi quên mật khẩu (BR-04): email sai thì không được lưu, kể cả khi chỉ có dấu @.</summary>
public class StaffEmailTests
{
    private static (MsmsDbContext Db, StaffService Service) Create()
    {
        var db = NewDb();
        AddCampus(db, 1, "Phân hiệu 1");
        var user = UserOf(AccountTypes.SchoolAdmin, 900);
        return (db, new StaffService(db, ClockAt(), user, new ScopeResolver(db, user, ClockAt()),
            new MSMS.Api.Modules.Iam.Services.AccountService(db, user, ClockAt(), new MSMS.Api.Common.Audit.AuditWriter(db, user, ClockAt()),
                new MSMS.Api.Modules.Iam.Services.SessionService(db, ClockAt(), Microsoft.Extensions.Options.Options.Create(new MSMS.Api.Common.Auth.JwtOptions())), new MSMS.Api.Common.Notifications.NotificationSender(db, ClockAt()))));
    }

    private static StaffRequest Request(string? email) =>
        new("Nguyễn Văn An", new DateOnly(1985, 3, 2), "012345678901", "Male", null, email, 1, null, null, null);

    [Theory]
    [InlineData("nguyenvana@")]
    [InlineData("an dang@gmail.com")]
    [InlineData("an@@school.vn")]
    [InlineData("an@gmail")]
    public async Task AMalformedEmail_IsRejected_AndNothingIsSaved(string email)
    {
        var (db, svc) = Create();

        var ex = await Assert.ThrowsAsync<ApiException>(() => svc.CreateAsync(Request(email)));

        Assert.Contains("Email", ex.Message);
        Assert.Empty(db.Person);
    }
}

/// <summary>Hai cán bộ không dùng chung một email (không phân biệt hoa thường), khi tạo mới và khi sửa hồ sơ.</summary>
public class StaffEmailUniqueTests
{
    private static StaffRequest Request(string email, string nid = "222222222222") =>
        new("Nguyễn Văn A", new DateOnly(1990, 1, 1), nid, "Nam", "0912345678", email, PplEnv.Campus1, PplEnv.Dept1, "NEW1", "Giáo viên");

    private static PplEnv WithTakenEmail()
    {
        var e = new PplEnv();
        e.Db.Person.Find(PplEnv.OtherTeacher)!.Email = "da.co@school.vn";
        e.Db.SaveChanges();
        return e;
    }

    [Fact(DisplayName = "PPL | Cán bộ | Tạo mới với email đã có | bị từ chối, không phân biệt hoa thường")]
    public async Task Create_WithAnExistingEmail_IsRejected()
    {
        using var e = WithTakenEmail();
        await PplEnv.Rejects(() => e.Staff.CreateAsync(Request("DA.CO@School.vn")), "email riêng");
    }

    [Fact(DisplayName = "PPL | Cán bộ | Sửa sang email của người khác | bị từ chối, hồ sơ giữ nguyên")]
    public async Task Update_ToAnotherStaffsEmail_IsRejected()
    {
        using var e = WithTakenEmail();
        var before = e.Db.Person.Find(PplEnv.Teacher)!.Email;

        await PplEnv.Rejects(() => e.Staff.UpdateAsync(PplEnv.Teacher, Request("da.co@school.vn")), "email riêng");

        Assert.Equal(before, e.Db.Person.Find(PplEnv.Teacher)!.Email);
    }

    [Fact(DisplayName = "PPL | Cán bộ | Sửa giữ nguyên email của chính mình | không bị tính là trùng")]
    public async Task Update_KeepingOwnEmail_IsAllowed()
    {
        using var e = new PplEnv();
        e.Db.Person.Find(PplEnv.Teacher)!.Email = "toi@school.vn";
        e.Db.SaveChanges();

        await e.Staff.UpdateAsync(PplEnv.Teacher, Request("TOI@school.vn", PplEnv.ExistingNid));

        Assert.Equal("TOI@school.vn", e.Db.Person.Find(PplEnv.Teacher)!.Email);
    }
}
