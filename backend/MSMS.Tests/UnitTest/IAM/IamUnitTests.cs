using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using MSMS.Api.Common.Audit;
using MSMS.Api.Common.Auth;
using MSMS.Api.Data.Entities;
using MSMS.Api.Modules.Iam.Dtos;
using MSMS.Api.Modules.Iam.Services;
using MSMS.Tests.UnitTest.Infrastructure;
using Xunit.Abstractions;
using static MSMS.Tests.UnitTest.Infrastructure.UtType;

// Report-5.1 Unit Test, sheet IAM. Clock cố định 16/11/2026 09:00.
namespace MSMS.Tests.UnitTest.IAM;

internal static class Iam
{
    public static readonly DateTime Now = UtEnv.SeedAt;
    public const string InvalidLogin = "Tên đăng nhập hoặc mật khẩu không đúng...";
    public const string InvalidOtp = "Mã xác nhận không hợp lệ hoặc đã hết hiệu lực...";
    public const string VerificationRequired = "Phiên xác minh không hợp lệ...";
    public const string ResetCode = "PASSWORD_RESET_VERIFICATION_REQUIRED";

    public static Task<UtEnv> EnvAsync() => UtEnv.CreateAsync(Now);

    public static async Task<Account> AccountAsync(UtEnv env, int id)
    {
        await using var db = env.NewDb();
        return await db.Account.Include(a => a.Person).AsNoTracking().FirstAsync(a => a.AccountId == id);
    }

    public static Task SetEmailAsync(UtEnv env, int personId, string? email) =>
        env.ArrangeAsync(async db => (await db.Person.FirstAsync(p => p.PersonId == personId)).Email = email);

    public static Task SetStatusAsync(UtEnv env, int id, string status, bool neverChangedPassword = false) =>
        env.ArrangeAsync(async db =>
        {
            var a = await db.Account.FirstAsync(x => x.AccountId == id);
            a.Status = status;
            // Dữ liệu demo chưa ai đổi mật khẩu (UpdatedAt = null); "đã từng đổi mật khẩu" thì đặt UpdatedAt.
            a.UpdatedAt = neverChangedPassword ? null : a.UpdatedAt ?? UtArrange.Created;
        });
}

[Trait("Module", "IAM")]
[Trait("Function", "AuthService.LoginAsync")]
public class F01_AuthService_LoginAsync(ITestOutputHelper output) : UtTest(output)
{
    private async Task<LoginResponse> LoginOk(UtEnv env, string username, string? password)
    {
        var r = await E.ReturnsAsync(() => env.Get<IAuthService>().LoginAsync(new LoginRequest(username, password!), "xunit"));
        Assert.False(string.IsNullOrEmpty(r.Token));
        Assert.False(string.IsNullOrEmpty(r.RefreshToken));
        await using var db = env.NewDb();
        var account = await db.Account.FirstAsync(a => a.AccountId == r.User.AccountId);
        Assert.Equal(env.Clock.Now, account.LastLoginAt);
        Assert.Equal(1, await db.AccountSession.CountAsync(s => s.AccountId == account.AccountId));
        return r;
    }

    private Task LoginFails(UtEnv env, string username, string? password) =>
        E.ThrowsAsync(401, Iam.InvalidLogin,
            () => env.Get<IAuthService>().LoginAsync(new LoginRequest(username, password!), "xunit"), "INVALID_CREDENTIALS");

    [UtFact("UTC001", N, "Tài khoản Active, đúng mật khẩu → token, refresh token, UserInfo")]
    public async Task UTC001()
    {
        E.Case("Account kientdcb100005 (Trần Đức Kiên) Active, password Msms123#",
            "username = \"kientdcb100005\", password = \"Msms123#\"",
            "Token + refresh token + UserInfo; LastLoginAt = now; new AccountSession");
        await using var env = await Iam.EnvAsync();
        var r = await LoginOk(env, "kientdcb100005", "Msms123#");
        Assert.Equal(Ut.Kien, r.User.AccountId);
    }

    [UtFact("UTC002", A, "Sai mật khẩu → 401 INVALID_CREDENTIALS")]
    public async Task UTC002()
    {
        E.Case("Account kientdcb100005 Active, password Msms123#", "username = \"kientdcb100005\", password = \"Wrong@123\"",
            "401 INVALID_CREDENTIALS \"Tên đăng nhập hoặc mật khẩu không đúng...\"");
        await using var env = await Iam.EnvAsync();
        await LoginFails(env, "kientdcb100005", "Wrong@123");
    }

    [UtFact("UTC003", A, "Tên đăng nhập không tồn tại → 401 INVALID_CREDENTIALS")]
    public async Task UTC003()
    {
        E.Case("N/A", "username = \"khongtontai\", password = \"Msms123#\"", "401 INVALID_CREDENTIALS (same for every failure)");
        await using var env = await Iam.EnvAsync();
        await LoginFails(env, "khongtontai", "Msms123#");
    }

    [UtFact("UTC004", A, "Tài khoản bị khóa → 401 INVALID_CREDENTIALS")]
    public async Task UTC004()
    {
        E.Case("Account phuonghtcb100025 (Hồ Thanh Phương) Locked for the test, password Msms123#",
            "username = \"phuonghtcb100025\", password = \"Msms123#\"", "401 INVALID_CREDENTIALS (same for every failure)");
        await using var env = await Iam.EnvAsync();
        await Iam.SetStatusAsync(env, Ut.PhuongHt, AccountStatuses.Locked);
        await LoginFails(env, "phuonghtcb100025", "Msms123#");
    }

    [UtFact("UTC005", N, "Tài khoản Chờ đổi mật khẩu → đăng nhập được, MustChangePassword = true")]
    public async Task UTC005()
    {
        E.Case("Account thutths100056 (Trịnh Thị Thu) PendingPasswordChange, temporary password Msms123#",
            "username = \"thutths100056\", password = \"Msms123#\"",
            "Token + refresh token + UserInfo; LastLoginAt = now; new AccountSession; UserInfo.MustChangePassword = true");
        await using var env = await Iam.EnvAsync();
        await Iam.SetStatusAsync(env, Ut.Thu, AccountStatuses.PendingPasswordChange, neverChangedPassword: true);
        var r = await LoginOk(env, "thutths100056", "Msms123#");
        Assert.True(r.User.MustChangePassword);
    }

    [UtFact("UTC006", B, "Tên đăng nhập có khoảng trắng đầu/cuối → vẫn đăng nhập được")]
    public async Task UTC006()
    {
        E.Case("Account kientdcb100005 Active, password Msms123#", "username = \"  kientdcb100005  \", password = \"Msms123#\"",
            "Token + refresh token + UserInfo; LastLoginAt = now; new AccountSession");
        await using var env = await Iam.EnvAsync();
        var r = await LoginOk(env, "  kientdcb100005  ", "Msms123#");
        Assert.Equal(Ut.Kien, r.User.AccountId);
    }

    [UtFact("UTC007", B, "Mật khẩu rỗng → 401 INVALID_CREDENTIALS")]
    public async Task UTC007()
    {
        E.Case("Account kientdcb100005 Active", "username = \"kientdcb100005\", password = \"\"", "401 INVALID_CREDENTIALS");
        await using var env = await Iam.EnvAsync();
        await LoginFails(env, "kientdcb100005", "");
    }

    [UtFact("UTC008", A, "Mật khẩu null → 401 INVALID_CREDENTIALS")]
    public async Task UTC008()
    {
        E.Case("Account kientdcb100005 Active", "username = \"kientdcb100005\", password = null", "401 INVALID_CREDENTIALS");
        await using var env = await Iam.EnvAsync();
        await LoginFails(env, "kientdcb100005", null);
    }
}

[Trait("Module", "IAM")]
[Trait("Function", "AuthService.ChangePasswordAsync")]
public class F02_AuthService_ChangePasswordAsync(ITestOutputHelper output) : UtTest(output)
{
    private const string Pre = "Caller = tuannmcb100018 (Ngô Minh Tuấn), account Active, password Msms123#";

    private async Task Changes(UtEnv env, int accountId, string current, string newPassword, Guid? sessionId = null)
    {
        await E.SucceedsAsync(() => env.Get<IAuthService>()
            .ChangePasswordAsync(accountId, sessionId, new ChangePasswordRequest(current, newPassword)));
        var account = await Iam.AccountAsync(env, accountId);
        Assert.False(AuthService.MatchesPassword(account, current));
        Assert.True(AuthService.MatchesPassword(account, newPassword));
        Assert.Equal(AccountStatuses.Active, account.Status);
        E.Actual($"Old password works = false; new password works = true; Status = {account.Status}");
    }

    private Task Fails(UtEnv env, string current, string? newPassword, string message) =>
        E.ThrowsAsync(400, message, () => env.Get<IAuthService>()
            .ChangePasswordAsync(Ut.Tuan, null, new ChangePasswordRequest(current, newPassword!)));

    [UtFact("UTC009", N, "Đúng mật khẩu hiện tại, mật khẩu mới 9 ký tự → đổi thành công")]
    public async Task UTC009()
    {
        E.Case(Pre, "currentPassword = \"Msms123#\", newPassword = \"NewPass@1\"", "Hash updated (old password no longer works); Status = Active");
        await using var env = await Iam.EnvAsync();
        await Changes(env, Ut.Tuan, "Msms123#", "NewPass@1");
    }

    [UtFact("UTC010", A, "Sai mật khẩu hiện tại → 400")]
    public async Task UTC010()
    {
        E.Case(Pre, "currentPassword = \"Wrong@123\", newPassword = \"NewPass@1\"", "400 \"Mật khẩu hiện tại không đúng...\"");
        await using var env = await Iam.EnvAsync();
        await Fails(env, "Wrong@123", "NewPass@1", "Mật khẩu hiện tại không đúng...");
    }

    [UtFact("UTC011", B, "Mật khẩu mới 7 ký tự → 400 cần ít nhất 8 ký tự")]
    public async Task UTC011()
    {
        E.Case(Pre, "currentPassword = \"Msms123#\", newPassword = \"Abc@123\" (7 characters)", "400 \"Mật khẩu mới cần ít nhất 8 ký tự.\"");
        await using var env = await Iam.EnvAsync();
        await Fails(env, "Msms123#", "Abc@123", "Mật khẩu mới cần ít nhất 8 ký tự.");
    }

    [UtFact("UTC012", B, "Mật khẩu mới đúng 8 ký tự → đổi thành công")]
    public async Task UTC012()
    {
        E.Case(Pre, "currentPassword = \"Msms123#\", newPassword = \"Abcd@123\" (exactly 8 characters)", "Hash updated; Status = Active");
        await using var env = await Iam.EnvAsync();
        await Changes(env, Ut.Tuan, "Msms123#", "Abcd@123");
    }

    [UtFact("UTC013", A, "Mật khẩu mới trùng mật khẩu cũ → 400")]
    public async Task UTC013()
    {
        E.Case(Pre, "currentPassword = \"Msms123#\", newPassword = \"Msms123#\"", "400 \"Mật khẩu mới trùng mật khẩu cũ...\"");
        await using var env = await Iam.EnvAsync();
        await Fails(env, "Msms123#", "Msms123#", "Mật khẩu mới trùng mật khẩu cũ...");
    }

    [UtFact("UTC014", A, "Mật khẩu mới null → 400 cần ít nhất 8 ký tự")]
    public async Task UTC014()
    {
        E.Case(Pre, "currentPassword = \"Msms123#\", newPassword = null", "400 \"Mật khẩu mới cần ít nhất 8 ký tự.\"");
        await using var env = await Iam.EnvAsync();
        await Fails(env, "Msms123#", null, "Mật khẩu mới cần ít nhất 8 ký tự.");
    }

    [UtFact("UTC015", N, "Đổi mật khẩu lần đầu (PendingPasswordChange) → Status = Active")]
    public async Task UTC015()
    {
        E.Case("Caller = trangptcb100019 (Phạm Thùy Trang), account PendingPasswordChange (first login), password Msms123#",
            "currentPassword = \"Msms123#\", newPassword = \"NewPass@1\"", "Hash updated (old password no longer works); Status = Active");
        await using var env = await Iam.EnvAsync();
        await Iam.SetStatusAsync(env, Ut.TrangPt, AccountStatuses.PendingPasswordChange, neverChangedPassword: true);
        await Changes(env, Ut.TrangPt, "Msms123#", "NewPass@1");
    }

    [UtFact("UTC016", N, "Có 2 phiên, đổi từ phiên #1 → phiên #2 bị thu hồi, phiên #1 còn")]
    public async Task UTC016()
    {
        E.Case(Pre + " / tuannmcb100018 has 2 sessions; the call uses session #1",
            "currentPassword = \"Msms123#\", newPassword = \"NewPass@1\"",
            "Hash updated; Status = Active; Session #2 revoked, session #1 still active");
        await using var env = await Iam.EnvAsync();
        AccountSession s1 = null!, s2 = null!;
        await env.ArrangeAsync(db => { s1 = db.Session(Ut.Tuan, Iam.Now); s2 = db.Session(Ut.Tuan, Iam.Now); });
        await Changes(env, Ut.Tuan, "Msms123#", "NewPass@1", s1.SessionId);
        await using var db = env.NewDb();
        var one = await db.AccountSession.FirstAsync(s => s.SessionId == s1.SessionId);
        var two = await db.AccountSession.FirstAsync(s => s.SessionId == s2.SessionId);
        E.Actual($"Session #1 RevokedAt = {one.RevokedAt?.ToString() ?? "null"}; Session #2 RevokedAt = {two.RevokedAt?.ToString() ?? "null"}");
        Assert.Null(one.RevokedAt);
        Assert.NotNull(two.RevokedAt);
    }
}

[Trait("Module", "IAM")]
[Trait("Function", "PasswordResetService.RequestAsync")]
public class F03_PasswordResetService_RequestAsync(ITestOutputHelper output) : UtTest(output)
{
    private const string HoaPre = "Account hanhhbcb100023 (Hồ Bích Hạnh) Active, profile e-mail phuonglm@example.com";

    private async Task NothingSent(UtEnv env, string? username)
    {
        await E.SucceedsAsync(() => env.Get<PasswordResetService>().RequestAsync(new ForgotPasswordRequest(username)));
        E.Actual("E-mails sent", env.Otp.Sent.Count);
        Assert.Empty(env.Otp.Sent);
    }

    [UtFact("UTC017", N, "Tài khoản Active có email → gửi một OTP 6 số, hết hạn sau 10 phút")]
    public async Task UTC017()
    {
        E.Case(HoaPre, "username = \"hanhhbcb100023\"", "One 6-digit OTP sent to the profile e-mail, ExpiresAt = now + 10 min");
        await using var env = await Iam.EnvAsync();
        await Iam.SetEmailAsync(env, Ut.Hanh, "phuonglm@example.com");
        await E.SucceedsAsync(() => env.Get<PasswordResetService>().RequestAsync(new ForgotPasswordRequest("hanhhbcb100023")));
        var sent = Assert.Single(env.Otp.Sent);
        E.Actual($"Sent to {sent.To}, code length {sent.Code.Length}, ExpiresAt = {sent.ExpiresAt}");
        Assert.Equal("phuonglm@example.com", sent.To);
        Assert.Matches("^[0-9]{6}$", sent.Code);
        Assert.Equal(Iam.Now.AddMinutes(10), sent.ExpiresAt);
    }

    [UtFact("UTC018", A, "Tên đăng nhập không tồn tại → không gửi, không lỗi")]
    public async Task UTC018()
    {
        E.Case("N/A", "username = \"khongtontai\"", "Nothing sent, no error (same response as success)");
        await using var env = await Iam.EnvAsync();
        await NothingSent(env, "khongtontai");
    }

    [UtFact("UTC019", A, "Tài khoản bị khóa → không gửi, không lỗi")]
    public async Task UTC019()
    {
        E.Case("Account phuonghtcb100025 (Hồ Thanh Phương) Locked for the test, has e-mail", "username = \"phuonghtcb100025\"",
            "Nothing sent, no error (same response as success)");
        await using var env = await Iam.EnvAsync();
        await Iam.SetStatusAsync(env, Ut.PhuongHt, AccountStatuses.Locked);
        await NothingSent(env, "phuonghtcb100025");
    }

    [UtFact("UTC020", A, "Tài khoản không có email → không gửi, không lỗi")]
    public async Task UTC020()
    {
        E.Case("Account kientdcb100005 (Trần Đức Kiên) Active, no e-mail", "username = \"kientdcb100005\"",
            "Nothing sent, no error (same response as success)");
        await using var env = await Iam.EnvAsync();
        await Iam.SetEmailAsync(env, Ut.Kien, null);
        await NothingSent(env, "kientdcb100005");
    }

    [UtFact("UTC021", A, "Tài khoản Chờ đổi mật khẩu → không gửi, không lỗi")]
    public async Task UTC021()
    {
        E.Case("Account quanmxhs100054 (Mai Xuân Quân) PendingPasswordChange, has e-mail", "username = \"quanmxhs100054\"",
            "Nothing sent, no error (same response as success)");
        await using var env = await Iam.EnvAsync();
        await Iam.SetStatusAsync(env, Ut.Quan, AccountStatuses.PendingPasswordChange, neverChangedPassword: true);
        await NothingSent(env, "quanmxhs100054");
    }

    [UtFact("UTC022", B, "OTP trước gửi cách 59 giây → không gửi lại")]
    public async Task UTC022()
    {
        E.Case(HoaPre + " / Previous OTP sent 59 s earlier", "username = \"hanhhbcb100023\"", "Nothing sent, no error");
        await using var env = await Iam.EnvAsync();
        await env.ArrangeAsync(db => db.Otp(Ut.Hanh, "482913", Iam.Now.AddSeconds(-59)));
        await NothingSent(env, "hanhhbcb100023");
    }

    [UtFact("UTC023", B, "OTP trước gửi cách 60 giây → mã cũ hết hiệu lực, gửi mã mới khác mã cũ")]
    public async Task UTC023()
    {
        E.Case(HoaPre + " / Previous OTP sent 60 s earlier", "username = \"hanhhbcb100023\"", "Old OTP consumed, new different OTP sent");
        await using var env = await Iam.EnvAsync();
        PasswordResetOtp old = null!;
        await env.ArrangeAsync(db => old = db.Otp(Ut.Hanh, "482913", Iam.Now.AddSeconds(-60)));
        await E.SucceedsAsync(() => env.Get<PasswordResetService>().RequestAsync(new ForgotPasswordRequest("hanhhbcb100023")));
        var sent = Assert.Single(env.Otp.Sent);
        await using var db = env.NewDb();
        var oldRow = await db.PasswordResetOtp.FirstAsync(o => o.OtpId == old.OtpId);
        E.Actual($"Old OTP ConsumedAt = {oldRow.ConsumedAt}; new code differs from old = {sent.Code != "482913"}");
        Assert.NotNull(oldRow.ConsumedAt);
        Assert.NotEqual("482913", sent.Code);
    }

    [UtFact("UTC024", A, "SMTP gửi lỗi → OTP bị đánh dấu đã dùng")]
    public async Task UTC024()
    {
        E.Case(HoaPre + " / SMTP send fails", "username = \"hanhhbcb100023\"", "OTP marked consumed so it cannot be used");
        await using var env = await Iam.EnvAsync();
        env.Otp.Fail = true;
        await E.SucceedsAsync(() => env.Get<PasswordResetService>().RequestAsync(new ForgotPasswordRequest("hanhhbcb100023")));
        await using var db = env.NewDb();
        var otp = await db.PasswordResetOtp.SingleAsync(o => o.AccountId == Ut.Hanh);
        E.Actual("OTP ConsumedAt", otp.ConsumedAt);
        Assert.NotNull(otp.ConsumedAt);
    }

    [UtFact("UTC025", B, "Tên đăng nhập rỗng → không gửi, không lỗi")]
    public async Task UTC025()
    {
        E.Case("N/A", "username = \"\" (empty)", "Nothing sent, no error (same response as success)");
        await using var env = await Iam.EnvAsync();
        await NothingSent(env, "");
    }
}

[Trait("Module", "IAM")]
[Trait("Function", "PasswordResetService.VerifyAsync")]
public class F04_PasswordResetService_VerifyAsync(ITestOutputHelper output) : UtTest(output)
{
    private const string Pre = "Account hanhhbcb100023 (Hồ Bích Hạnh) has an unused OTP \"482913\" sent at t0 = 16/11/2026 09:00";
    private static readonly DateTime T0 = Iam.Now;

    private static async Task<(UtEnv Env, PasswordResetOtp Otp)> ArrangeAsync(byte attempts = 0)
    {
        var env = await Iam.EnvAsync();
        PasswordResetOtp otp = null!;
        await env.ArrangeAsync(db => otp = db.Otp(Ut.Hanh, "482913", T0, attempts));
        return (env, otp);
    }

    private async Task Verifies(UtEnv env, string username, string code)
    {
        var r = await E.ReturnsAsync(() => env.Get<PasswordResetService>().VerifyAsync(new VerifyPasswordResetRequest(username, code)));
        Assert.Matches(new Regex("^[0-9A-F]{64}$", RegexOptions.IgnoreCase), r.ResetToken);
        Assert.Equal(T0.AddMinutes(10), r.ExpiresAt);
    }

    private Task Fails(UtEnv env, string username, string code) =>
        E.ThrowsAsync(400, Iam.InvalidOtp, () => env.Get<PasswordResetService>().VerifyAsync(new VerifyPasswordResetRequest(username, code)));

    private async Task AttemptCounted(UtEnv env, PasswordResetOtp otp)
    {
        await using var db = env.NewDb();
        var row = await db.PasswordResetOtp.FirstAsync(o => o.OtpId == otp.OtpId);
        E.Actual("AttemptCount", (int)row.AttemptCount);
        Assert.Equal(1, row.AttemptCount);
    }

    [UtFact("UTC026", N, "Đúng mã sau 1 phút → reset token 64 ký tự hex")]
    public async Task UTC026()
    {
        E.Case(Pre, "username = \"hanhhbcb100023\", code = \"482913\", time = t0 + 1 min", "Reset token (64 hex chars) + ExpiresAt");
        var (env, _) = await ArrangeAsync();
        await using var _env = env;
        env.Clock.Now = T0.AddMinutes(1);
        await Verifies(env, "hanhhbcb100023", "482913");
    }

    [UtFact("UTC027", A, "Sai mã → tăng số lần sai, 400")]
    public async Task UTC027()
    {
        E.Case(Pre, "username = \"hanhhbcb100023\", code = \"111111\", time = t0 + 1 min",
            "Wrong attempt counted (AttemptCount + 1); 400 \"Mã xác nhận không hợp lệ hoặc đã hết hiệu lực...\"");
        var (env, otp) = await ArrangeAsync();
        await using var _env = env;
        env.Clock.Now = T0.AddMinutes(1);
        await Fails(env, "hanhhbcb100023", "111111");
        await AttemptCounted(env, otp);
    }

    [UtFact("UTC028", A, "Mã có chữ cái → tăng số lần sai, 400")]
    public async Task UTC028()
    {
        E.Case(Pre, "username = \"hanhhbcb100023\", code = \"12a456\", time = t0 + 1 min", "Wrong attempt counted; 400");
        var (env, otp) = await ArrangeAsync();
        await using var _env = env;
        env.Clock.Now = T0.AddMinutes(1);
        await Fails(env, "hanhhbcb100023", "12a456");
        await AttemptCounted(env, otp);
    }

    [UtFact("UTC029", B, "Đúng mã lúc t0 + 9 phút 59 giây → hợp lệ")]
    public async Task UTC029()
    {
        E.Case(Pre, "code = \"482913\", time = t0 + 9 min 59 s", "Reset token (64 hex chars) + ExpiresAt");
        var (env, _) = await ArrangeAsync();
        await using var _env = env;
        env.Clock.Now = T0.AddMinutes(9).AddSeconds(59);
        await Verifies(env, "hanhhbcb100023", "482913");
    }

    [UtFact("UTC030", B, "Đúng mã lúc t0 + 10 phút (hết hạn) → 400")]
    public async Task UTC030()
    {
        E.Case(Pre, "code = \"482913\", time = t0 + 10 min", "400 \"Mã xác nhận không hợp lệ hoặc đã hết hiệu lực...\"");
        var (env, _) = await ArrangeAsync();
        await using var _env = env;
        env.Clock.Now = T0.AddMinutes(10);
        await Fails(env, "hanhhbcb100023", "482913");
    }

    [UtFact("UTC031", B, "Đã sai 4 lần, lần 5 đúng mã → hợp lệ")]
    public async Task UTC031()
    {
        E.Case(Pre + " / 4 wrong attempts already made", "code = \"482913\", time = t0 + 1 min", "Reset token (64 hex chars) + ExpiresAt");
        var (env, _) = await ArrangeAsync(attempts: 4);
        await using var _env = env;
        env.Clock.Now = T0.AddMinutes(1);
        await Verifies(env, "hanhhbcb100023", "482913");
    }

    [UtFact("UTC032", B, "Đã sai 5 lần → đúng mã cũng bị từ chối")]
    public async Task UTC032()
    {
        E.Case(Pre + " / 5 wrong attempts already made", "code = \"482913\", time = t0 + 1 min", "400 \"Mã xác nhận không hợp lệ...\"");
        var (env, _) = await ArrangeAsync(attempts: 5);
        await using var _env = env;
        env.Clock.Now = T0.AddMinutes(1);
        await Fails(env, "hanhhbcb100023", "482913");
    }

    [UtFact("UTC033", A, "Tên đăng nhập không tồn tại → 400")]
    public async Task UTC033()
    {
        E.Case("N/A", "username = \"khongtontai\", code = \"482913\", time = t0 + 1 min", "400 \"Mã xác nhận không hợp lệ...\"");
        var (env, _) = await ArrangeAsync();
        await using var _env = env;
        env.Clock.Now = T0.AddMinutes(1);
        await Fails(env, "khongtontai", "482913");
    }

    [UtFact("UTC034", A, "OTP đã xác minh một lần → xác minh lại bị từ chối")]
    public async Task UTC034()
    {
        E.Case(Pre + " / OTP already verified once", "code = \"482913\", time = t0 + 1 min", "400 \"Mã xác nhận không hợp lệ...\"");
        var (env, _) = await ArrangeAsync();
        await using var _env = env;
        env.Clock.Now = T0.AddMinutes(1);
        await env.Fresh<PasswordResetService>().VerifyAsync(new VerifyPasswordResetRequest("hanhhbcb100023", "482913"));
        await Fails(env, "hanhhbcb100023", "482913");
    }
}

[Trait("Module", "IAM")]
[Trait("Function", "PasswordResetService.ResetAsync")]
public class F05_PasswordResetService_ResetAsync(ITestOutputHelper output) : UtTest(output)
{
    private const string Pre = "Account hanhhbcb100023 (Hồ Bích Hạnh): OTP verified, reset token issued (current password Msms123#)";
    private static readonly DateTime T0 = Iam.Now;

    /// <summary>OTP gửi lúc t0, xác minh lúc t0 + 1 phút; trả về reset token. Hoa có một phiên đăng nhập đang mở.</summary>
    private static async Task<(UtEnv Env, string Token)> VerifiedAsync()
    {
        var env = await Iam.EnvAsync();
        await env.ArrangeAsync(db => { db.Otp(Ut.Hanh, "482913", T0); db.Session(Ut.Hanh, T0); });
        env.Clock.Now = T0.AddMinutes(1);
        var r = await env.Fresh<PasswordResetService>().VerifyAsync(new VerifyPasswordResetRequest("hanhhbcb100023", "482913"));
        return (env, r.ResetToken);
    }

    private static string OtherToken() => Convert.ToHexString(Guid.NewGuid().ToByteArray()) + Convert.ToHexString(Guid.NewGuid().ToByteArray());

    private async Task Resets(UtEnv env, string token, string newPassword)
    {
        await E.SucceedsAsync(() => env.Get<PasswordResetService>()
            .ResetAsync(new ResetPasswordRequest("hanhhbcb100023", token, newPassword)));
        var account = await Iam.AccountAsync(env, Ut.Hanh);
        await using var db = env.NewDb();
        var otp = await db.PasswordResetOtp.SingleAsync(o => o.AccountId == Ut.Hanh);
        var openSessions = await db.AccountSession.CountAsync(s => s.AccountId == Ut.Hanh && s.RevokedAt == null);
        E.Actual($"New password works = {AuthService.MatchesPassword(account, newPassword)}; OTP ConsumedAt = {otp.ConsumedAt}; open sessions = {openSessions}");
        Assert.True(AuthService.MatchesPassword(account, newPassword));
        Assert.NotNull(otp.ConsumedAt);
        Assert.Equal(0, openSessions);
    }

    private Task Fails(UtEnv env, string? token, string newPassword, string message, string? code = null) =>
        E.ThrowsAsync(400, message, () => env.Get<PasswordResetService>()
            .ResetAsync(new ResetPasswordRequest("hanhhbcb100023", token, newPassword)), code);

    [UtFact("UTC035", N, "Đúng reset token, mật khẩu mới hợp lệ → đổi mật khẩu, thu hồi mọi phiên")]
    public async Task UTC035()
    {
        E.Case(Pre, "resetToken = token returned by VerifyAsync, newPassword = \"NewPass@1\", time = before ExpiresAt",
            "Password changed, OTP consumed, all sessions revoked");
        var (env, token) = await VerifiedAsync();
        await using var _env = env;
        await Resets(env, token, "NewPass@1");
    }

    [UtFact("UTC036", A, "Reset token khác (64 hex) → 400 PASSWORD_RESET_VERIFICATION_REQUIRED")]
    public async Task UTC036()
    {
        E.Case(Pre, "resetToken = another 64-hex token, newPassword = \"NewPass@1\"",
            "400 PASSWORD_RESET_VERIFICATION_REQUIRED \"Phiên xác minh không hợp lệ...\"");
        var (env, _) = await VerifiedAsync();
        await using var _env = env;
        await Fails(env, OtherToken(), "NewPass@1", Iam.VerificationRequired, Iam.ResetCode);
    }

    [UtFact("UTC037", A, "Reset token 10 ký tự → 400 PASSWORD_RESET_VERIFICATION_REQUIRED")]
    public async Task UTC037()
    {
        E.Case(Pre, "resetToken = 10 characters, newPassword = \"NewPass@1\"", "400 PASSWORD_RESET_VERIFICATION_REQUIRED");
        var (env, _) = await VerifiedAsync();
        await using var _env = env;
        await Fails(env, "0123456789", "NewPass@1", Iam.VerificationRequired, Iam.ResetCode);
    }

    [UtFact("UTC038", B, "Mật khẩu mới 7 ký tự → 400 cần ít nhất 8 ký tự")]
    public async Task UTC038()
    {
        E.Case(Pre, "resetToken = token returned by VerifyAsync, newPassword = \"Abc@123\" (7 characters)",
            "400 \"Mật khẩu mới cần ít nhất 8 ký tự.\"");
        var (env, token) = await VerifiedAsync();
        await using var _env = env;
        await Fails(env, token, "Abc@123", "Mật khẩu mới cần ít nhất 8 ký tự.");
    }

    [UtFact("UTC039", B, "Mật khẩu mới đúng 8 ký tự → đổi thành công")]
    public async Task UTC039()
    {
        E.Case(Pre, "resetToken = token returned by VerifyAsync, newPassword = \"Abcd@123\" (exactly 8 characters)",
            "Password changed, OTP consumed, all sessions revoked");
        var (env, token) = await VerifiedAsync();
        await using var _env = env;
        await Resets(env, token, "Abcd@123");
    }

    [UtFact("UTC040", A, "Mật khẩu mới trùng mật khẩu hiện tại → 400 PASSWORD_UNCHANGED")]
    public async Task UTC040()
    {
        E.Case(Pre, "resetToken = token returned by VerifyAsync, newPassword = \"Msms123#\" (same as current)",
            "400 PASSWORD_UNCHANGED \"Mật khẩu mới trùng mật khẩu hiện tại...\"");
        var (env, token) = await VerifiedAsync();
        await using var _env = env;
        await Fails(env, token, "Msms123#", "Mật khẩu mới trùng mật khẩu hiện tại...", "PASSWORD_UNCHANGED");
    }

    [UtFact("UTC041", B, "Đặt lại đúng lúc ExpiresAt (t0 + 10 phút) → 400")]
    public async Task UTC041()
    {
        E.Case(Pre, "resetToken = token returned by VerifyAsync, newPassword = \"NewPass@1\", time = ExpiresAt (t0 + 10 min)",
            "400 PASSWORD_RESET_VERIFICATION_REQUIRED");
        var (env, token) = await VerifiedAsync();
        await using var _env = env;
        env.Clock.Now = T0.AddMinutes(10);
        await Fails(env, token, "NewPass@1", Iam.VerificationRequired, Iam.ResetCode);
    }

    [UtFact("UTC042", A, "OTP đã yêu cầu nhưng chưa xác minh → 400")]
    public async Task UTC042()
    {
        E.Case("Account hanhhbcb100023 (Hồ Bích Hạnh): OTP requested but not verified",
            "resetToken = another 64-hex token, newPassword = \"NewPass@1\"", "400 PASSWORD_RESET_VERIFICATION_REQUIRED");
        await using var env = await Iam.EnvAsync();
        await env.ArrangeAsync(db => db.Otp(Ut.Hanh, "482913", T0));
        env.Clock.Now = T0.AddMinutes(1);
        await Fails(env, OtherToken(), "NewPass@1", Iam.VerificationRequired, Iam.ResetCode);
    }
}

[Trait("Module", "IAM")]
[Trait("Function", "ProfileService.UpdateAsync")]
public class F06_ProfileService_UpdateAsync(ITestOutputHelper output) : UtTest(output)
{
    private const string LinhPre = "Caller = datmxhs100067 (Mai Xuân Đạt), student 8A1";
    private const string NamPre = "Caller = quangmmph100068 (Mai Minh Quang), parent, phone on record 0938178057";
    private const string Address = "12 Lê Lợi, Huế";

    private static string Email(int length) => new string('a', length - "@example.com".Length) + "@example.com";

    private async Task<OwnProfileDto> Saves(UtEnv env, string? phone, string? email, string? address)
    {
        var dto = await E.ReturnsAsync(() => env.Get<ProfileService>().UpdateAsync(new UpdateProfileRequest(phone, email, address)));
        await using var db = env.NewDb();
        var p = await db.Person.FirstAsync(x => x.PersonId == dto.PersonId);
        E.Actual($"Saved: Phone = {p.PhoneNumber ?? "NULL"}, Email = {p.Email ?? "NULL"}, Address = {p.Address ?? "NULL"}");
        string? Blank(string? v) => string.IsNullOrWhiteSpace(v) ? null : v;   // bỏ trống = lưu NULL (4.1.28)
        Assert.Equal(Blank(email), dto.Email);
        Assert.Equal(Blank(email), p.Email);
        Assert.Equal(Blank(address), p.Address);
        return dto;
    }

    private async Task Fails(int caller, string? phone, string? email, string? address, string message)
    {
        await using var env = await Iam.EnvAsync();
        env.As(caller);
        await E.ThrowsAsync(400, message, () => env.Get<ProfileService>().UpdateAsync(new UpdateProfileRequest(phone, email, address)));
    }

    [UtFact("UTC043", N, "Học sinh sửa SĐT, email, địa chỉ hợp lệ → lưu, DTO trả giá trị mới")]
    public async Task UTC043()
    {
        E.Case(LinhPre, "phoneNumber = \"0912345678\", email = \"bao@example.com\", address = \"12 Lê Lợi, Huế\"",
            "Profile saved; returned DTO has the new values");
        await using var env = await Iam.EnvAsync();
        env.As(Ut.Dat);
        var dto = await Saves(env, "0912345678", "bao@example.com", Address);
        Assert.Equal("0912345678", dto.PhoneNumber);
    }

    [UtFact("UTC044", A, "Email sai định dạng → 400")]
    public async Task UTC044()
    {
        E.Case(LinhPre, "phoneNumber = \"0912345678\", email = \"abc@x\", address = \"12 Lê Lợi, Huế\"", "400 \"Email chưa đúng định dạng...\"");
        await Fails(Ut.Dat, "0912345678", "abc@x", Address, "Email chưa đúng định dạng...");
    }

    [UtFact("UTC045", B, "Email hợp lệ đúng 150 ký tự → lưu")]
    public async Task UTC045()
    {
        E.Case(LinhPre, "email = \"aaa…a@example.com\" (valid, exactly 150 characters)", "Profile saved; returned DTO has the new values");
        await using var env = await Iam.EnvAsync();
        env.As(Ut.Dat);
        await Saves(env, "0912345678", Email(150), Address);
    }

    [UtFact("UTC046", B, "Email 151 ký tự → 400 tối đa 150 ký tự")]
    public async Task UTC046()
    {
        E.Case(LinhPre, "email = \"aaa…a@example.com\" (151 characters)", "400 \"Email tối đa 150 ký tự...\"");
        await Fails(Ut.Dat, "0912345678", Email(151), Address, "Email tối đa 150 ký tự...");
    }

    [UtFact("UTC047", A, "Phụ huynh đổi SĐT khác hồ sơ → 400")]
    public async Task UTC047()
    {
        E.Case(NamPre, "phoneNumber = \"0912345678\" (different from record), email = \"bao@example.com\"",
            "400 \"Số điện thoại là khóa nhận diện của phụ huynh...\"");
        await Fails(Ut.QuangMm, "0912345678", "bao@example.com", Address, "Số điện thoại là khóa nhận diện của phụ huynh...");
    }

    [UtFact("UTC048", N, "Phụ huynh giữ nguyên SĐT → lưu, SĐT không đổi, CanEditPhone = false")]
    public async Task UTC048()
    {
        E.Case(NamPre, "phoneNumber = \"0938178057\" (same as on record), email = \"bao@example.com\"",
            "Profile saved; Parent phone unchanged, CanEditPhone = false");
        await using var env = await Iam.EnvAsync();
        env.As(Ut.QuangMm);
        var dto = await Saves(env, "0938178057", "bao@example.com", Address);
        Assert.Equal("0938178057", dto.PhoneNumber);
        Assert.False(dto.CanEditPhone);
    }

    [UtFact("UTC049", N, "Bỏ trống cả ba trường → lưu NULL")]
    public async Task UTC049()
    {
        E.Case(LinhPre, "phoneNumber = \"\", email = \"\", address = \"\"", "Blank fields saved as NULL");
        await using var env = await Iam.EnvAsync();
        env.As(Ut.Dat);
        var dto = await Saves(env, "", "", "");
        Assert.Null(dto.PhoneNumber);
        Assert.Null(dto.Email);
        Assert.Null(dto.Address);
    }

    [UtFact("UTC050", B, "Địa chỉ 256 ký tự → 400 tối đa 255 ký tự")]
    public async Task UTC050()
    {
        E.Case(LinhPre, "address = \"A\" × 256", "400 \"Địa chỉ tối đa 255 ký tự...\"");
        await Fails(Ut.Dat, "0912345678", "bao@example.com", new string('A', 256), "Địa chỉ tối đa 255 ký tự...");
    }

    [UtFact("UTC051", B, "SĐT 21 ký tự → 400 tối đa 20 ký tự")]
    public async Task UTC051()
    {
        E.Case(LinhPre, "phoneNumber = \"091234567890123456789\" (21 characters)", "400 \"Số điện thoại tối đa 20 ký tự...\"");
        await Fails(Ut.Dat, "091234567890123456789", "bao@example.com", Address, "Số điện thoại tối đa 20 ký tự...");
    }

    [UtFact("UTC052", A, "SĐT sai đầu số → 400")]
    public async Task UTC052()
    {
        E.Case(LinhPre, "phoneNumber = \"0123456789\" (wrong prefix)",
            "400 \"Số điện thoại di động phải gồm đúng 10 chữ số, đầu số 03, 05, 07, 08 hoặc 09.\"");
        await Fails(Ut.Dat, "0123456789", "bao@example.com", Address,
            "Số điện thoại di động phải gồm đúng 10 chữ số, đầu số 03, 05, 07, 08 hoặc 09.");
    }

    [UtFact("UTC053", A, "Cán bộ đổi email trùng email cán bộ khác → 400")]
    public async Task UTC053()
    {
        E.Case("Caller = kientdcb100005 (Trần Đức Kiên), teacher / khoamgcb100006 (Mai Gia Khoa) uses e-mail khoamg01@msms-demo.vn",
            "phoneNumber = \"0540557616\", email = \"KHOAMG01@msms-demo.vn\" (same as another staff, different case)",
            "400 \"Email này đã được cán bộ khác dùng. Mỗi cán bộ dùng một email riêng.\"");
        await Fails(Ut.Kien, "0540557616", "KHOAMG01@msms-demo.vn", Address, "Email này đã được cán bộ khác dùng. Mỗi cán bộ dùng một email riêng.");
    }

    [UtFact("UTC054", N, "Phụ huynh dùng email trùng cán bộ → vẫn lưu (ràng buộc chỉ áp cho cán bộ)")]
    public async Task UTC054()
    {
        E.Case(NamPre + " / khoamgcb100006 (Mai Gia Khoa) uses e-mail khoamg01@msms-demo.vn",
            "phoneNumber = \"0938178057\" (same as on record), email = \"khoamg01@msms-demo.vn\"",
            "Profile saved; e-mail khoamg01@msms-demo.vn stored for the parent");
        await using var env = await Iam.EnvAsync();
        env.As(Ut.QuangMm);
        await Saves(env, "0938178057", "khoamg01@msms-demo.vn", Address);
    }
}

[Trait("Module", "IAM")]
[Trait("Function", "ProfileService.SetAvatarAsync")]
public class F07_ProfileService_SetAvatarAsync(ITestOutputHelper output) : UtTest(output)
{
    private const string Pre = "Caller = datmxhs100067 (Mai Xuân Đạt), no avatar yet";

    private async Task<UtEnv> EnvAsync()
    {
        var env = await Iam.EnvAsync();
        env.As(Ut.Dat);
        return env;
    }

    private async Task Stores(UtEnv env, byte[] bytes, string name)
    {
        var dto = await E.ReturnsAsync(() => env.Get<ProfileService>().SetAvatarAsync(UtArrange.File(bytes, name)));
        Assert.True(dto.HasAvatar);
        Assert.NotNull(dto.AvatarVersion);
        await using var db = env.NewDb();
        var path = (await db.Person.FirstAsync(p => p.PersonId == Ut.Dat)).AvatarPath;
        E.Actual($"AvatarPath = {path}; file stored = {env.Images.Files.ContainsKey($"avatars/{path}")}");
        Assert.NotNull(path);
        Assert.True(env.Images.Files.ContainsKey($"avatars/{path}"));
    }

    private async Task Fails(byte[] bytes, string name, string message)
    {
        await using var env = await EnvAsync();
        await E.ThrowsAsync(400, message, () => env.Get<ProfileService>().SetAvatarAsync(UtArrange.File(bytes, name)));
    }

    [UtFact("UTC055", N, "PNG 1 KB → lưu ảnh, HasAvatar = true")]
    public async Task UTC055()
    {
        E.Case(Pre, "file = \"avatar.png\" (PNG, 1 KB)", "Avatar stored; HasAvatar = true; AvatarVersion set");
        await using var env = await EnvAsync();
        await Stores(env, UtArrange.Png(UtArrange.KB), "avatar.png");
    }

    [UtFact("UTC056", N, "JPG 1 KB → lưu ảnh, HasAvatar = true")]
    public async Task UTC056()
    {
        E.Case(Pre, "file = \"avatar.jpg\" (JPG, 1 KB)", "Avatar stored; HasAvatar = true; AvatarVersion set");
        await using var env = await EnvAsync();
        await Stores(env, UtArrange.Jpg(UtArrange.KB), "avatar.jpg");
    }

    [UtFact("UTC057", N, "Đã có ảnh, tải ảnh mới → lưu ảnh mới, xóa file ảnh cũ")]
    public async Task UTC057()
    {
        E.Case("datmxhs100067 (Mai Xuân Đạt) already has an avatar", "file = \"avatar.png\" (PNG, 1 KB)",
            "Avatar stored; HasAvatar = true; AvatarVersion set; Previous avatar file deleted from storage");
        await using var env = await EnvAsync();
        env.Images.Files["avatars/old_avatar.png"] = UtArrange.Png(UtArrange.KB);
        await env.ArrangeAsync(async db => (await db.Person.FirstAsync(p => p.PersonId == Ut.Dat)).AvatarPath = "old_avatar.png");
        await Stores(env, UtArrange.Png(UtArrange.KB), "avatar.png");
        E.Actual("Deleted files", env.Images.Deleted);
        Assert.Contains("old_avatar.png", env.Images.Deleted);
    }

    [UtFact("UTC058", A, "File 0 byte → 400 File rỗng")]
    public async Task UTC058()
    {
        E.Case(Pre, "file = \"empty.png\" (0 bytes)", "400 \"File rỗng. Chọn lại ảnh đại diện.\"");
        await Fails([], "empty.png", "File rỗng. Chọn lại ảnh đại diện.");
    }

    [UtFact("UTC059", B, "PNG đúng 2 MB → lưu ảnh")]
    public async Task UTC059()
    {
        E.Case(Pre, "file = \"big.png\" (PNG, exactly 2 MB = 2 097 152 B)", "Avatar stored; HasAvatar = true; AvatarVersion set");
        await using var env = await EnvAsync();
        await Stores(env, UtArrange.Png(UtArrange.MB2), "big.png");
    }

    [UtFact("UTC060", B, "PNG 2 MB + 1 byte → 400 tối đa 2 MB")]
    public async Task UTC060()
    {
        E.Case(Pre, "file = \"big.png\" (PNG, 2 MB + 1 byte)", "400 \"Ảnh đại diện tối đa 2 MB...\"");
        await Fails(UtArrange.Png(UtArrange.MB2 + 1), "big.png", "Ảnh đại diện tối đa 2 MB...");
    }

    [UtFact("UTC061", A, "Ảnh GIF → 400 chỉ nhận JPG hoặc PNG")]
    public async Task UTC061()
    {
        E.Case(Pre, "file = \"avatar.gif\" (GIF image)", "400 \"Ảnh đại diện chỉ nhận JPG hoặc PNG...\"");
        await Fails(UtArrange.Gif(UtArrange.KB), "avatar.gif", "Ảnh đại diện chỉ nhận JPG hoặc PNG...");
    }

    [UtFact("UTC062", A, "File văn bản đổi đuôi .png → 400 chỉ nhận JPG hoặc PNG")]
    public async Task UTC062()
    {
        E.Case(Pre, "file = \"note.png\" (text file renamed to .png)", "400 \"Ảnh đại diện chỉ nhận JPG hoặc PNG...\"");
        await Fails(UtArrange.Text(UtArrange.KB), "note.png", "Ảnh đại diện chỉ nhận JPG hoặc PNG...");
    }
}

[Trait("Module", "IAM")]
[Trait("Function", "AccountService.LockAsync")]
public class F08_AccountService_LockAsync(ITestOutputHelper output) : UtTest(output)
{
    private const string Pre = "Caller = admin123 (Quản trị demo, School Admin)";
    private static readonly DateOnly Today = DateOnly.FromDateTime(Iam.Now);

    private static async Task<UtEnv> EnvAsync()
    {
        var env = await Iam.EnvAsync();
        env.As(Ut.Admin);
        return env;
    }

    private async Task Locks(UtEnv env, int accountId)
    {
        await E.SucceedsAsync(() => env.Get<AccountService>().LockAsync(accountId));
        await using var db = env.NewDb();
        var a = await db.Account.FirstAsync(x => x.AccountId == accountId);
        var open = await db.AccountSession.CountAsync(s => s.AccountId == accountId && s.RevokedAt == null);
        E.Actual($"Status = {a.Status}; open sessions = {open}");
        Assert.Equal(AccountStatuses.Locked, a.Status);
        Assert.Equal(0, open);
    }

    private async Task AuditWritten(UtEnv env, string action, int accountId)
    {
        await using var db = env.NewDb();
        var log = await db.AuditLog.Where(l => l.Action == action).ToListAsync();
        E.Actual($"Audit Log \"{action}\" entries = {log.Count}");
        Assert.Contains(log, l => l.Category == AuditCategories.Account && (l.TargetIds ?? "").Contains(accountId.ToString()));
    }

    [UtFact("UTC063", N, "Khóa giáo viên có tiết tương lai → tiết chưa điểm danh chuyển Chờ xử lý, ghi Audit")]
    public async Task UTC063()
    {
        E.Case(Pre + " / trangptcb100019 (Phạm Thùy Trang) has a future Scheduled lesson without attendance and one with attendance / The target account has an active session",
            "accountId = 19 (trangptcb100019, Phạm Thùy Trang)",
            "Status = Locked; all sessions revoked; Future lesson without attendance → Pending, teacher cleared; lesson with attendance unchanged; Audit Log \"Khóa tài khoản\"");
        await using var env = await EnvAsync();
        TeachingSession free = null!, marked = null!;
        await env.ArrangeAsync(db =>
        {
            free = db.Lesson(Ut.C8A1, Ut.Khtn, Ut.TrangPt, Today.AddDays(1), Ut.Morning(1));
            marked = db.Lesson(Ut.C8A1, Ut.Khtn, Ut.TrangPt, Today.AddDays(1), Ut.Morning(2));
            db.Mark(marked, Ut.Dat, "Present", Ut.TrangPt);
            db.Session(Ut.TrangPt, Iam.Now);
        });
        await Locks(env, Ut.TrangPt);
        await using var db = env.NewDb();
        var a = await db.TeachingSession.FirstAsync(s => s.SessionId == free.SessionId);
        var b = await db.TeachingSession.FirstAsync(s => s.SessionId == marked.SessionId);
        E.Actual($"Lesson without attendance: {a.Status}, teacher {a.TeacherId?.ToString() ?? "null"}; lesson with attendance: {b.Status}, teacher {b.TeacherId}");
        Assert.Equal("Pending", a.Status);
        Assert.Null(a.TeacherId);
        Assert.Equal("Scheduled", b.Status);
        Assert.Equal(Ut.TrangPt, b.TeacherId);
        await AuditWritten(env, AuditActions.LockAccount, Ut.TrangPt);
    }

    [UtFact("UTC064", N, "Khóa giáo viên chủ nhiệm → trách nhiệm chủ nhiệm kết thúc hôm nay")]
    public async Task UTC064()
    {
        E.Case(Pre + " / kientdcb100005 (Trần Đức Kiên) is homeroom teacher of 6A1", "accountId = 5 (kientdcb100005)",
            "Status = Locked; all sessions revoked; Active homeroom duty ends today");
        await using var env = await EnvAsync();
        await Locks(env, Ut.Kien);
        await using var db = env.NewDb();
        var h = await db.HomeroomAssignment.FirstAsync(x => x.ClassId == Ut.C6A1 && x.StaffId == Ut.Kien);
        E.Actual("Homeroom 6A1 EndDate", h.EndDate);
        Assert.Equal(Today, h.EndDate);
    }

    [UtFact("UTC065", N, "Khóa học sinh có phiên đăng nhập → Locked, thu hồi phiên")]
    public async Task UTC065()
    {
        E.Case(Pre + " / The target account has an active session", "accountId = 64 (nghiadhhs100064, Đặng Hữu Nghĩa)",
            "Status = Locked; all sessions revoked");
        await using var env = await EnvAsync();
        await env.ArrangeAsync(db => db.Session(Ut.Nghia, Iam.Now));
        await Locks(env, Ut.Nghia);
    }

    [UtFact("UTC066", A, "Tự khóa tài khoản đang đăng nhập → 400")]
    public async Task UTC066()
    {
        E.Case(Pre, "accountId = 1 (admin123, the caller)", "400 \"Không khóa được tài khoản đang đăng nhập.\"");
        await using var env = await EnvAsync();
        await E.ThrowsAsync(400, "Không khóa được tài khoản đang đăng nhập.", () => env.Get<AccountService>().LockAsync(Ut.Admin));
    }

    [UtFact("UTC067", A, "Khóa tài khoản đã bị khóa → 400")]
    public async Task UTC067()
    {
        E.Case(Pre + " / Account thutths100056 Locked", "accountId = 56 (thutths100056, already Locked)", "400 \"Tài khoản đã bị khóa từ trước.\"");
        await using var env = await EnvAsync();
        await Iam.SetStatusAsync(env, Ut.Thu, AccountStatuses.Locked);
        await E.ThrowsAsync(400, "Tài khoản đã bị khóa từ trước.", () => env.Get<AccountService>().LockAsync(Ut.Thu));
    }

    [UtFact("UTC068", N, "Giáo viên có lịch chủ nhiệm chưa bắt đầu → lịch đó bị hủy, không phải kết thúc")]
    public async Task UTC068()
    {
        E.Case(Pre + " / trangptcb100019 (Phạm Thùy Trang) has a homeroom record that starts next week (not started yet)",
            "accountId = 19 (trangptcb100019)",
            "Status = Locked; all sessions revoked; the not-yet-started homeroom record is cancelled, not ended; Audit Log \"Khóa tài khoản\"");
        await using var env = await EnvAsync();
        HomeroomAssignment upcoming = null!;
        await env.ArrangeAsync(db =>
        {
            var cls = db.NewClass("8A9", 8);
            upcoming = new HomeroomAssignment { Class = cls, StaffId = Ut.TrangPt, StartDate = Today.AddDays(7), EndDate = Ut.YearEnd, CreatedAt = UtArrange.Created };
            db.HomeroomAssignment.Add(upcoming);
        });
        await Locks(env, Ut.TrangPt);
        await using var db = env.NewDb();
        var still = await db.HomeroomAssignment.AnyAsync(x => x.Id == upcoming.Id);
        E.Actual($"Upcoming homeroom record still exists = {still}");
        Assert.False(still);
        await AuditWritten(env, AuditActions.LockAccount, Ut.TrangPt);
    }
}

[Trait("Module", "IAM")]
[Trait("Function", "AccountService.UnlockAsync")]
public class F09_AccountService_UnlockAsync(ITestOutputHelper output) : UtTest(output)
{
    private const string Pre = "Caller = admin123 (Quản trị demo, School Admin)";
    private static readonly DateOnly Today = DateOnly.FromDateTime(Iam.Now);

    private async Task Unlocks(UtEnv env, int accountId, string expected)
    {
        await E.SucceedsAsync(() => env.Get<AccountService>().UnlockAsync(accountId));
        await using var db = env.NewDb();
        var a = await db.Account.FirstAsync(x => x.AccountId == accountId);
        var audit = await db.AuditLog.CountAsync(l => l.Action == AuditActions.UnlockAccount);
        E.Actual($"Status = {a.Status}; Audit Log \"Mở khóa tài khoản\" entries = {audit}");
        Assert.Equal(expected, a.Status);
        Assert.True(audit >= 1);
    }

    [UtFact("UTC069", N, "Mở khóa tài khoản đã từng đổi mật khẩu → Active")]
    public async Task UTC069()
    {
        E.Case(Pre + " / Account thutths100056 (Trịnh Thị Thu) Locked, user has changed password before", "accountId = 56 (thutths100056)",
            "Status = Active; Audit Log \"Mở khóa tài khoản\"");
        await using var env = await Iam.EnvAsync();
        env.As(Ut.Admin);
        await Iam.SetStatusAsync(env, Ut.Thu, AccountStatuses.Locked);
        await Unlocks(env, Ut.Thu, AccountStatuses.Active);
    }

    [UtFact("UTC070", N, "Mở khóa tài khoản chưa từng đổi mật khẩu tạm → PendingPasswordChange")]
    public async Task UTC070()
    {
        E.Case(Pre + " / Account thutths100056 Locked, user never changed the temporary password", "accountId = 56 (thutths100056)",
            "Status = PendingPasswordChange; Audit Log \"Mở khóa tài khoản\"");
        await using var env = await Iam.EnvAsync();
        env.As(Ut.Admin);
        await Iam.SetStatusAsync(env, Ut.Thu, AccountStatuses.Locked, neverChangedPassword: true);
        await Unlocks(env, Ut.Thu, AccountStatuses.PendingPasswordChange);
    }

    [UtFact("UTC071", A, "Mở khóa tài khoản đang Active → 400")]
    public async Task UTC071()
    {
        E.Case(Pre, "accountId = 23 (hanhhbcb100023, Hồ Bích Hạnh, Active)", "400 \"Tài khoản không ở trạng thái Đã khóa.\"");
        await using var env = await Iam.EnvAsync();
        env.As(Ut.Admin);
        await E.ThrowsAsync(400, "Tài khoản không ở trạng thái Đã khóa.", () => env.Get<AccountService>().UnlockAsync(Ut.Hanh));
    }

    [UtFact("UTC072", N, "Mở khóa sau khi khóa → Active, chủ nhiệm và tiết Chờ xử lý không được khôi phục")]
    public async Task UTC072()
    {
        E.Case(Pre + " / trangptcb100019 (Phạm Thùy Trang) has changed password before and was locked: homeroom ended and future lessons moved to Pending at that time",
            "accountId = 19 (trangptcb100019)",
            "Status = Active; the homeroom stays ended and the lessons stay Pending (nothing restored); Audit Log \"Mở khóa tài khoản\"");
        await using var env = await Iam.EnvAsync();
        env.As(Ut.Admin);
        HomeroomAssignment homeroom = null!;
        TeachingSession lesson = null!;
        await env.ArrangeAsync(db =>
        {
            var cls = db.NewClass("8A9", 8);
            homeroom = new HomeroomAssignment { Class = cls, StaffId = Ut.TrangPt, StartDate = Ut.YearStart, EndDate = Ut.YearEnd, CreatedAt = UtArrange.Created };
            db.HomeroomAssignment.Add(homeroom);
            lesson = db.Lesson(Ut.C8A1, Ut.Khtn, Ut.TrangPt, Today.AddDays(1), Ut.Morning(1));
            db.Account.Single(a => a.AccountId == Ut.TrangPt).UpdatedAt = UtArrange.Created;
        });
        await env.Fresh<AccountService>().LockAsync(Ut.TrangPt);
        await Unlocks(env, Ut.TrangPt, AccountStatuses.Active);
        await using var db = env.NewDb();
        var h = await db.HomeroomAssignment.FirstAsync(x => x.Id == homeroom.Id);
        var s = await db.TeachingSession.FirstAsync(x => x.SessionId == lesson.SessionId);
        E.Actual($"Homeroom EndDate = {h.EndDate}; lesson Status = {s.Status}, teacher = {s.TeacherId?.ToString() ?? "null"}");
        Assert.Equal(Today, h.EndDate);
        Assert.Equal("Pending", s.Status);
        Assert.Null(s.TeacherId);
    }

    [UtFact("UTC073", A, "Mở khóa Hiệu trưởng cũ khi trường đã có Hiệu trưởng khác → 400 (BR-01)")]
    public async Task UTC073()
    {
        E.Case(Pre + " / Former principal account (created for the test, Locked) / trungpccb100002 (Phạm Công Trung) is the active Principal",
            "accountId = former principal (Locked)",
            "400 \"Trường đã có hiệu trưởng (Phạm Công Trung). Khóa hoặc đổi loại tài khoản của người này trước.\"; account stays Locked");
        await using var env = await Iam.EnvAsync();
        env.As(Ut.Admin);
        Account old = null!;
        await env.ArrangeAsync(db =>
        {
            var p = new Person { PersonType = "Staff", PersonCode = "CB999001", FullName = "Nguyễn Văn Cũ", CreatedAt = UtArrange.Created };
            old = new Account { Person = p, Username = "cunvcb999001", AccountType = AccountTypes.Principal, Status = AccountStatuses.Locked, PasswordHash = "x", CreatedAt = UtArrange.Created };
            db.Account.Add(old);
        });
        await E.ThrowsAsync(400, "Trường đã có hiệu trưởng (Phạm Công Trung). Khóa hoặc đổi loại tài khoản của người này trước.",
            () => env.Get<AccountService>().UnlockAsync(old.AccountId));
        var a = await Iam.AccountAsync(env, old.AccountId);
        E.Actual("Status", a.Status);
        Assert.Equal(AccountStatuses.Locked, a.Status);
    }

    [UtFact("UTC074", N, "Mở khóa Hiệu trưởng khi Hiệu trưởng hiện tại đã bị khóa → Active")]
    public async Task UTC074()
    {
        E.Case(Pre + " / trungpccb100002 (Phạm Công Trung, Principal) Locked; no other unlocked Principal", "accountId = 2 (trungpccb100002)",
            "Status = Active; Audit Log \"Mở khóa tài khoản\"");
        await using var env = await Iam.EnvAsync();
        env.As(Ut.Admin);
        await Iam.SetStatusAsync(env, Ut.Trung, AccountStatuses.Locked);
        await Unlocks(env, Ut.Trung, AccountStatuses.Active);
    }
}
