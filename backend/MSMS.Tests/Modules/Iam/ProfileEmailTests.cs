using Moq;
using MSMS.Api.Common.Auth;
using MSMS.Api.Common.Errors;
using MSMS.Api.Common.Rules;
using MSMS.Api.Common.Storage;
using MSMS.Api.Modules.Iam.Dtos;
using MSMS.Api.Modules.Iam.Services;

namespace MSMS.Tests.Modules.Iam;

/// <summary>4.1.28: email cán bộ nhận mã OTP nên tự sửa hồ sơ cá nhân cũng không được dùng chung email với cán bộ khác.</summary>
public class ProfileEmailTests
{
    private static ProfileService Profile(AccountTestFixture f, int personId, string type = AccountTypes.Teacher) =>
        new(f.Db, AccountTestFixture.User(type, personId), f.Clock, Mock.Of<IImageStorage>());

    [Theory(DisplayName = "IAM | Hồ sơ cá nhân | Email trùng cán bộ khác | bị từ chối, không phân biệt hoa thường, hồ sơ giữ nguyên")]
    [InlineData("dung@school.vn")]
    [InlineData("DUNG@School.vn")]
    public async Task EmailOfAnotherStaff_IsRejected(string email)
    {
        using var f = new AccountTestFixture();
        f.AddAccount(5, AccountTypes.Teacher);
        f.AddAccount(6, AccountTypes.Teacher);
        f.Db.Person.Find(6)!.Email = "dung@school.vn";
        f.Db.SaveChanges();

        var ex = await Assert.ThrowsAsync<ApiException>(() => Profile(f, 5).UpdateAsync(new UpdateProfileRequest(null, email, null)));

        Assert.Equal(StaffEmailRules.TakenMessage, ex.Message);
        Assert.Null(f.Db.Person.Find(5)!.Email);
    }

    [Fact(DisplayName = "IAM | Hồ sơ cá nhân | Lưu lại chính email của mình | không bị tính là trùng")]
    public async Task KeepingOwnEmail_IsAllowed()
    {
        using var f = new AccountTestFixture();
        f.AddAccount(5, AccountTypes.Teacher);

        await Profile(f, 5).UpdateAsync(new UpdateProfileRequest(null, "toi@school.vn", null));
        await Profile(f, 5).UpdateAsync(new UpdateProfileRequest("0912345678", "toi@school.vn", "Địa chỉ mới"));

        Assert.Equal("toi@school.vn", f.Db.Person.Find(5)!.Email);
    }

    [Fact(DisplayName = "IAM | Hồ sơ cá nhân | Email chưa ai dùng hoặc để trống | lưu được")]
    public async Task FreeOrEmptyEmail_IsSaved()
    {
        using var f = new AccountTestFixture();
        f.AddAccount(5, AccountTypes.Teacher);

        await Profile(f, 5).UpdateAsync(new UpdateProfileRequest(null, "moi@school.vn", null));
        Assert.Equal("moi@school.vn", f.Db.Person.Find(5)!.Email);

        await Profile(f, 5).UpdateAsync(new UpdateProfileRequest(null, null, null));
        Assert.Null(f.Db.Person.Find(5)!.Email);
    }

    [Fact(DisplayName = "IAM | Hồ sơ cá nhân | Phụ huynh dùng email của cán bộ | không bị chặn vì ràng buộc chỉ áp cho cán bộ")]
    public async Task ParentMayUseAStaffEmail()
    {
        using var f = new AccountTestFixture();
        f.AddAccount(5, AccountTypes.Parent);
        f.AddAccount(6, AccountTypes.Teacher);
        f.Db.Person.Find(6)!.Email = "chung@school.vn";
        f.Db.Person.Find(5)!.PhoneNumber = null;
        f.Db.SaveChanges();

        await Profile(f, 5, AccountTypes.Parent).UpdateAsync(new UpdateProfileRequest(null, "chung@school.vn", null));

        Assert.Equal("chung@school.vn", f.Db.Person.Find(5)!.Email);
    }
}
