using ClosedXML.Excel;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using MSMS.Api.Common.Audit;
using MSMS.Api.Common.Auth;
using MSMS.Api.Common.Email;
using MSMS.Api.Modules.Iam.Dtos;
using MSMS.Api.Modules.Iam.Services;
using MSMS.Tests.UnitTest.Infrastructure;
using Xunit.Abstractions;
using static MSMS.Tests.UnitTest.Infrastructure.UtType;

// Report-5.1 Unit Test, sheet IAM (phần phiên đăng nhập, danh bạ tài khoản, cấp lại mật khẩu, hồ sơ cá nhân, gửi OTP). Clock cố định 16/11/2026 09:00.
namespace MSMS.Tests.UnitTest.IAM;

[Trait("Module", "IAM")]
[Trait("Function", "AuthService.RefreshAsync")]
public class F10_AuthService_RefreshAsync(ITestOutputHelper output) : UtTest(output)
{
    private const string Pre = "Account kientdcb100005 (Trần Đức Kiên) Active, signed in at 16/11/2026 09:00, refresh token R1 valid for 7 days";
    private const string Expired = "Phiên đăng nhập đã hết hạn hoặc không hợp lệ. Đăng nhập lại để tiếp tục.";

    private static async Task<(UtEnv Env, string Token, Guid Session)> SignedInAsync()
    {
        var env = await Iam.EnvAsync();
        var (session, token) = await env.Get<SessionService>().CreateAsync(Ut.Kien, "xunit");
        return (env, token, session.SessionId);
    }

    private static async Task<bool> RevokedAsync(UtEnv env, Guid session)
    {
        await using var db = env.NewDb();
        return (await db.AccountSession.FirstAsync(s => s.SessionId == session)).RevokedAt is not null;
    }

    private Task Fails(UtEnv env, string? token) =>
        E.ThrowsAsync(401, Expired, () => env.Fresh<IAuthService>().RefreshAsync(new RefreshRequest(token)));

    [UtFact("UTC075", N, "Refresh token hợp lệ → cặp token mới, token cũ được thay")]
    public async Task UTC075()
    {
        E.Case(Pre, "refreshToken = R1", "New access token + new refresh token (different from R1); UserInfo of Trần Đức Kiên; session still open");
        var (env, token, session) = await SignedInAsync();
        await using var _ = env;
        var r = await E.ReturnsAsync(() => env.Fresh<IAuthService>().RefreshAsync(new RefreshRequest(token)));
        Assert.False(string.IsNullOrEmpty(r.Token));
        Assert.NotEqual(token, r.RefreshToken);
        Assert.Equal(Ut.Kien, r.User.AccountId);
        Assert.False(await RevokedAsync(env, session));
    }

    [UtFact("UTC076", A, "Dùng lại refresh token đã đổi → 401, cả phiên bị thu hồi")]
    public async Task UTC076()
    {
        E.Case(Pre + " / R1 has already been exchanged for R2", "refreshToken = R1 (reused)", $"401 \"{Expired}\"; session revoked, R2 no longer works");
        var (env, token, session) = await SignedInAsync();
        await using var _ = env;
        var next = await env.Fresh<IAuthService>().RefreshAsync(new RefreshRequest(token));
        await Fails(env, token);
        Assert.True(await RevokedAsync(env, session));
        await Fails(env, next.RefreshToken);
    }

    [UtFact("UTC077", A, "Không gửi refresh token → 401")]
    public async Task UTC077()
    {
        E.Case(Pre, "refreshToken = null", $"401 \"{Expired}\"");
        var (env, _, session) = await SignedInAsync();
        await using var __ = env;
        await Fails(env, null);
        Assert.False(await RevokedAsync(env, session));
    }

    [UtFact("UTC078", A, "Refresh token bịa → 401, phiên thật không bị ảnh hưởng")]
    public async Task UTC078()
    {
        E.Case(Pre, "refreshToken = session id of R1 + forged signature", $"401 \"{Expired}\"; the real session stays open");
        var (env, token, session) = await SignedInAsync();
        await using var _ = env;
        await Fails(env, $"{session:N}.{token.Split('.')[1]}.Zm9yZ2Vk");
        Assert.False(await RevokedAsync(env, session));
    }

    [UtFact("UTC079", B, "Phiên còn 1 giây tới hạn 7 ngày → vẫn đổi được token")]
    public async Task UTC079()
    {
        E.Case(Pre + " / now = 23/11/2026 08:59:59", "refreshToken = R1", "New token pair returned");
        var (env, token, _) = await SignedInAsync();
        await using var __ = env;
        env.Clock.Now = Iam.Now.AddDays(7).AddSeconds(-1);
        var r = await E.ReturnsAsync(() => env.Fresh<IAuthService>().RefreshAsync(new RefreshRequest(token)));
        Assert.Equal(Ut.Kien, r.User.AccountId);
    }

    [UtFact("UTC080", B, "Phiên đúng thời điểm hết hạn 7 ngày → 401")]
    public async Task UTC080()
    {
        E.Case(Pre + " / now = 23/11/2026 09:00:00", "refreshToken = R1", $"401 \"{Expired}\"");
        var (env, token, _) = await SignedInAsync();
        await using var __ = env;
        env.Clock.Now = Iam.Now.AddDays(7);
        await Fails(env, token);
    }

    [UtFact("UTC081", A, "Tài khoản bị khóa trong lúc còn phiên → 401 ACCOUNT_LOCKED, phiên bị thu hồi")]
    public async Task UTC081()
    {
        E.Case("Account kientdcb100005 (Trần Đức Kiên) Locked, its session is still open", "refreshToken = R1",
            "401 \"Tài khoản đã bị khóa. Liên hệ quản trị để được hỗ trợ.\"; session revoked");
        var (env, token, session) = await SignedInAsync();
        await using var _ = env;
        await Iam.SetStatusAsync(env, Ut.Kien, AccountStatuses.Locked);
        await E.ThrowsAsync(401, "Tài khoản đã bị khóa. Liên hệ quản trị để được hỗ trợ.",
            () => env.Fresh<IAuthService>().RefreshAsync(new RefreshRequest(token)));
        Assert.True(await RevokedAsync(env, session));
    }
}

[Trait("Module", "IAM")]
[Trait("Function", "AuthService.LogoutAsync")]
public class F11_AuthService_LogoutAsync(ITestOutputHelper output) : UtTest(output)
{
    [UtFact("UTC082", N, "Đăng xuất một thiết bị → chỉ phiên đó bị thu hồi")]
    public async Task UTC082()
    {
        E.Case("kientdcb100005 (Trần Đức Kiên) is signed in on 2 devices: S1 and S2", "sessionId = S1", "S1 no longer active, S2 still active");
        await using var env = await Iam.EnvAsync();
        var (s1, _) = await env.Get<SessionService>().CreateAsync(Ut.Kien, "web");
        var (s2, _) = await env.Get<SessionService>().CreateAsync(Ut.Kien, "mobile");
        await E.SucceedsAsync(() => env.Get<IAuthService>().LogoutAsync(s1.SessionId));
        var sessions = env.Fresh<SessionService>();
        var (a1, a2) = (await sessions.IsActiveAsync(s1.SessionId, Ut.Kien), await sessions.IsActiveAsync(s2.SessionId, Ut.Kien));
        E.Actual($"S1 active = {a1}, S2 active = {a2}");
        Assert.False(a1);
        Assert.True(a2);
    }

    [UtFact("UTC083", A, "Đăng xuất phiên không tồn tại → không lỗi, không đụng phiên khác")]
    public async Task UTC083()
    {
        E.Case("kientdcb100005 (Trần Đức Kiên) is signed in on device S1", "sessionId = a random id", "No error; S1 still active");
        await using var env = await Iam.EnvAsync();
        var (s1, _) = await env.Get<SessionService>().CreateAsync(Ut.Kien, "web");
        await E.SucceedsAsync(() => env.Get<IAuthService>().LogoutAsync(Guid.NewGuid()));
        Assert.True(await env.Fresh<SessionService>().IsActiveAsync(s1.SessionId, Ut.Kien));
    }
}

[Trait("Module", "IAM")]
[Trait("Function", "AuthService.GetMeAsync")]
public class F12_AuthService_GetMeAsync(ITestOutputHelper output) : UtTest(output)
{
    [UtFact("UTC084", N, "Giáo viên đang hoạt động → thông tin tài khoản, không phải đổi mật khẩu")]
    public async Task UTC084()
    {
        E.Case("kientdcb100005 (Trần Đức Kiên), Teacher, Active", "accountId = 5", "FullName = Trần Đức Kiên, AccountType = Teacher, MustChangePassword = false");
        await using var env = await Iam.EnvAsync();
        await Iam.SetStatusAsync(env, Ut.Kien, AccountStatuses.Active);
        var me = await E.ReturnsAsync(() => env.Get<IAuthService>().GetMeAsync(Ut.Kien));
        Assert.Equal("Trần Đức Kiên", me.FullName);
        Assert.Equal(AccountTypes.Teacher, me.AccountType);
        Assert.False(me.MustChangePassword);
    }

    [UtFact("UTC085", N, "Tài khoản chờ đổi mật khẩu → MustChangePassword = true")]
    public async Task UTC085()
    {
        E.Case("datmxhs100067 (Mai Xuân Đạt), Student, PendingPasswordChange", "accountId = 67", "MustChangePassword = true");
        await using var env = await Iam.EnvAsync();
        await Iam.SetStatusAsync(env, Ut.Dat, AccountStatuses.PendingPasswordChange, neverChangedPassword: true);
        var me = await E.ReturnsAsync(() => env.Get<IAuthService>().GetMeAsync(Ut.Dat));
        Assert.True(me.MustChangePassword);
    }
}

[Trait("Module", "IAM")]
[Trait("Function", "AccountService.DirectoryAsync")]
public class F13_AccountService_DirectoryAsync(ITestOutputHelper output) : UtTest(output)
{
    private const string Pre = "Caller = admin123 (School Admin) / Demo school, today = 16/11/2026";

    private async Task<IReadOnlyList<AccountDirectoryItem>> Directory(UtEnv env, string type, string? search, int? classId)
    {
        env.As(Ut.Admin);
        var r = await E.ReturnsAsync(() => env.Get<AccountService>().DirectoryAsync(type, search, classId, 1, 200));
        return r.Items;
    }

    [UtFact("UTC086", N, "Danh bạ cán bộ tìm \"kien\" không dấu → hai thầy Trần Đức Kiên kèm phân hiệu")]
    public async Task UTC086()
    {
        E.Case(Pre + " / Two staff named Trần Đức Kiên (PH1 and PH2)", "personType = Staff, search = \"tran duc kien\"",
            "2 rows, each with its campus, HasAccount = true, ClassName empty");
        await using var env = await Iam.EnvAsync();
        var items = await Directory(env, "Staff", "tran duc kien", null);
        Assert.Equal(new[] { Ut.Kien, Ut.Kien02 }, items.Select(i => i.PersonId).Order());
        Assert.All(items, i => Assert.True(i.HasAccount && i.CampusName is not null && i.ClassName is null));
        Assert.Equal(2, items.Select(i => i.CampusName).Distinct().Count());
    }

    [UtFact("UTC087", N, "Danh bạ học sinh lọc lớp 6A1 → đúng 5 em kèm tên lớp")]
    public async Task UTC087()
    {
        E.Case(Pre + " / 6A1 has 5 pupils", "personType = Student, classId = 6A1", "5 rows, ClassName = 6A1");
        await using var env = await Iam.EnvAsync();
        var items = await Directory(env, "Student", null, Ut.C6A1);
        Assert.Equal(5, items.Count);
        Assert.Contains(items, i => i.PersonId == Ut.Quynh);
        Assert.All(items, i => Assert.Equal("6A1", i.ClassName));
    }

    [UtFact("UTC088", B, "Lọc classId = 0 → chỉ học sinh chưa xếp lớp")]
    public async Task UTC088()
    {
        E.Case(Pre + " / Đặng Khánh Quỳnh is in 6A1; new grade 6 pupils are waiting for a class", "personType = Student, classId = 0",
            "Only pupils without a current class, ClassName empty; Đặng Khánh Quỳnh not listed");
        await using var env = await Iam.EnvAsync();
        var items = await Directory(env, "Student", null, 0);
        Assert.NotEmpty(items);
        Assert.All(items, i => Assert.Null(i.ClassName));
        Assert.DoesNotContain(items, i => i.PersonId == Ut.Quynh);
    }

    [UtFact("UTC089", N, "Danh bạ phụ huynh lọc lớp 8A1 → phụ huynh có hai con hiện cả hai lớp")]
    public async Task UTC089()
    {
        E.Case(Pre + " / Đặng Anh Hậu has two children: Quỳnh (6A1) and Nghĩa (8A1)", "personType = Parent, classId = 8A1",
            "Đặng Anh Hậu listed, ClassName = \"6A1, 8A1\"");
        await using var env = await Iam.EnvAsync();
        var items = await Directory(env, "Parent", null, Ut.C8A1);
        Assert.Equal("6A1, 8A1", items.Single(i => i.PersonId == Ut.Hau).ClassName);
        Assert.DoesNotContain(items, i => i.PersonId == Ut.Oanh);
    }

    [UtFact("UTC090", B, "Phụ huynh lọc classId = 0 → chỉ phụ huynh không có con đang học lớp nào")]
    public async Task UTC090()
    {
        E.Case(Pre + " / Trần Ngọc Oanh's only child is in 6A1", "personType = Parent, classId = 0", "Only parents whose children have no current class");
        await using var env = await Iam.EnvAsync();
        var items = await Directory(env, "Parent", null, 0);
        Assert.All(items, i => Assert.Null(i.ClassName));
        Assert.DoesNotContain(items, i => i.PersonId == Ut.Oanh);
    }

    [UtFact("UTC091", A, "Loại hồ sơ lạ → 400")]
    public async Task UTC091()
    {
        E.Case(Pre, "personType = \"Guest\"", "400 \"Loại hồ sơ không hợp lệ.\"");
        await using var env = await Iam.EnvAsync();
        env.As(Ut.Admin);
        await E.ThrowsAsync(400, "Loại hồ sơ không hợp lệ.", () => env.Get<AccountService>().DirectoryAsync("Guest", null, null, 1, 20));
    }
}

[Trait("Module", "IAM")]
[Trait("Function", "AccountService.ResetPasswordAsync")]
public class F14_AccountService_ResetPasswordAsync(ITestOutputHelper output) : UtTest(output)
{
    private const string Pre = "Caller = admin123 (School Admin)";

    [UtFact("UTC092", N, "Cấp lại mật khẩu → mật khẩu tạm dùng được, mật khẩu cũ hết tác dụng, phiên bị hủy, ghi Audit")]
    public async Task UTC092()
    {
        E.Case(Pre + " / trangptcb100019 (Phạm Thùy Trang) Active, has an open session", "accountId = 19",
            "Temp password of 12 characters; status PendingPasswordChange; old password rejected; sessions revoked; Audit Log written without the password");
        await using var env = await Iam.EnvAsync();
        env.As(Ut.Admin);
        await env.ArrangeAsync(db => db.Session(Ut.TrangPt, Iam.Now));
        var r = await E.ReturnsAsync(() => env.Get<AccountService>().ResetPasswordAsync(Ut.TrangPt));
        Assert.Equal("trangptcb100019", r.Username);
        Assert.Equal(12, r.TempPassword.Length);
        var account = await Iam.AccountAsync(env, Ut.TrangPt);
        Assert.Equal(AccountStatuses.PendingPasswordChange, account.Status);
        Assert.Null(account.UpdatedAt);
        Assert.True(AuthService.MatchesPassword(account, r.TempPassword));
        Assert.False(AuthService.MatchesPassword(account, Ut.Password));
        await using var db = env.NewDb();
        Assert.Equal(0, await db.AccountSession.CountAsync(s => s.AccountId == Ut.TrangPt && s.RevokedAt == null));
        var log = await db.AuditLog.SingleAsync(l => l.Action == AuditActions.ResetPassword);
        Assert.DoesNotContain(r.TempPassword, log.Detail ?? "");
    }

    [UtFact("UTC093", A, "Cán bộ đã ngừng hoạt động → 400, mật khẩu cũ giữ nguyên")]
    public async Task UTC093()
    {
        E.Case(Pre + " / Staff profile of Phạm Thùy Trang is inactive", "accountId = 19", "400 \"Hồ sơ cán bộ đã ngừng hoạt động. Kích hoạt lại hồ sơ trước.\"");
        await using var env = await Iam.EnvAsync();
        env.As(Ut.Admin);
        await env.ArrangeAsync(async db => (await db.StaffProfile.FirstAsync(s => s.StaffId == Ut.TrangPt)).IsActive = false);
        await E.ThrowsAsync(400, "Hồ sơ cán bộ đã ngừng hoạt động. Kích hoạt lại hồ sơ trước.", () => env.Get<AccountService>().ResetPasswordAsync(Ut.TrangPt));
        Assert.True(AuthService.MatchesPassword(await Iam.AccountAsync(env, Ut.TrangPt), Ut.Password));
    }

    [UtFact("UTC094", A, "Tài khoản không tồn tại → 404")]
    public async Task UTC094()
    {
        E.Case(Pre, "accountId = 99999", "404 \"Không tìm thấy tài khoản.\"");
        await using var env = await Iam.EnvAsync();
        env.As(Ut.Admin);
        await E.ThrowsAsync(404, "Không tìm thấy tài khoản.", () => env.Get<AccountService>().ResetPasswordAsync(99999));
    }
}

[Trait("Module", "IAM")]
[Trait("Function", "AccountService.BuildTempPasswordSheetAsync")]
public class F15_AccountService_BuildTempPasswordSheetAsync(ITestOutputHelper output) : UtTest(output)
{
    private const string Pre = "Caller = admin123 (School Admin) / Accounts have just been issued";
    private const string Limit = "Chỉ tải danh sách vừa cấp, từ 1 đến 200 tài khoản.";

    private static TempPasswordItem Item(int id) => Ut.Accounts.Where(a => a.Id == id)
        .Select(a => new TempPasswordItem(a.Id, "MS" + a.Id, a.Name, a.Username, a.AccountType, "Tmp" + a.Id)).Single();

    private async Task<List<List<string>>> Sheet(UtEnv env, params TempPasswordItem[] items)
    {
        env.As(Ut.Admin);
        var file = await E.ReturnsAsync(() => env.Get<AccountService>().BuildTempPasswordSheetAsync(new TempPasswordSheetRequest(items)));
        using var wb = new XLWorkbook(new MemoryStream(file.FileContents));
        var ws = wb.Worksheet("Mat_khau_tam");
        var rows = ws.RowsUsed().Select(r => Enumerable.Range(1, ws.LastColumnUsed()!.ColumnNumber()).Select(c => r.Cell(c).GetString()).ToList()).ToList();
        E.Actual(string.Join(" | ", rows[0]));
        return rows;
    }

    [UtFact("UTC095", N, "Danh sách cán bộ → có cột Phân hiệu, Email, không có cột Lớp")]
    public async Task UTC095()
    {
        E.Case(Pre, "items = Trần Đức Kiên, Nguyễn Thị Hòa (staff)",
            "Columns STT, Mã hồ sơ, Họ và tên, Tên đăng nhập, Loại tài khoản, Phân hiệu, Email, Mật khẩu tạm; account types in Vietnamese");
        await using var env = await Iam.EnvAsync();
        var rows = await Sheet(env, Item(Ut.Kien), Item(Ut.Hoa));
        Assert.Equal(["STT", "Mã hồ sơ", "Họ và tên", "Tên đăng nhập", "Loại tài khoản", "Phân hiệu", "Email", "Mật khẩu tạm"], rows[0]);
        Assert.Equal(new[] { "Giáo viên", "Nhân viên hành chính" }, rows.Skip(1).Select(r => r[4]).Order());
        Assert.Equal("Tmp5", rows.Single(r => r[2] == "Trần Đức Kiên")[7]);
    }

    [UtFact("UTC096", N, "Danh sách học sinh → sắp theo khối, lớp rồi họ tên")]
    public async Task UTC096()
    {
        E.Case(Pre, "items = Mai Xuân Đạt (8A1), Mai Xuân Quân (7A1), Đặng Khánh Quỳnh (6A1)", "Order 6A1 → 7A1 → 8A1; columns Lớp and Phân hiệu filled");
        await using var env = await Iam.EnvAsync();
        var rows = await Sheet(env, Item(Ut.Dat), Item(Ut.Quan), Item(Ut.Quynh));
        Assert.Equal(["Lớp", "Phân hiệu", "Mật khẩu tạm"], rows[0].Skip(5));
        Assert.Equal(["6A1", "7A1", "8A1"], rows.Skip(1).Select(r => r[5]));
        Assert.All(rows.Skip(1), r => Assert.NotEqual("", r[6]));
    }

    [UtFact("UTC097", N, "Phụ huynh có hai con → cột Con – Lớp ghi đủ hai em")]
    public async Task UTC097()
    {
        E.Case(Pre + " / Đặng Anh Hậu: Đặng Khánh Quỳnh (6A1), Đặng Hữu Nghĩa (8A1)", "items = Đặng Anh Hậu",
            "Con – Lớp = \"Đặng Khánh Quỳnh (6A1); Đặng Hữu Nghĩa (8A1)\"");
        await using var env = await Iam.EnvAsync();
        var rows = await Sheet(env, Item(Ut.Hau));
        Assert.Equal("Con – Lớp", rows[0][5]);
        Assert.Equal("Đặng Khánh Quỳnh (6A1); Đặng Hữu Nghĩa (8A1)", rows[1][5]);
    }

    [UtFact("UTC098", A, "Học sinh chưa xếp lớp, phụ huynh chưa liên kết con → ghi chữ báo rõ")]
    public async Task UTC098()
    {
        E.Case(Pre + " / Đặng Khánh Quỳnh has left her class; Trần Ngọc Oanh has no linked pupil", "items = Trần Ngọc Oanh, Đặng Khánh Quỳnh, Trần Đức Kiên",
            "Order staff → pupil → parent; pupil \"Chưa xếp lớp\"; parent \"Chưa liên kết học sinh\"");
        await using var env = await Iam.EnvAsync();
        await env.ArrangeAsync(async db =>
        {
            db.Enrollment.RemoveRange(await db.Enrollment.Where(e => e.StudentId == Ut.Quynh).ToListAsync());
            db.ParentStudentLink.RemoveRange(await db.ParentStudentLink.Where(l => l.ParentId == Ut.Oanh).ToListAsync());
        });
        var rows = await Sheet(env, Item(Ut.Oanh), Item(Ut.Quynh), Item(Ut.Kien));
        Assert.Equal(["Giáo viên", "Học sinh", "Phụ huynh"], rows.Skip(1).Select(r => r[4]));
        Assert.Equal("Chưa xếp lớp", rows[2][5]);
        Assert.Equal("Chưa liên kết học sinh", rows[3][rows[0].IndexOf("Con – Lớp")]);
    }

    [UtFact("UTC099", B, "Danh sách rỗng → 400")]
    public async Task UTC099()
    {
        E.Case(Pre, "items = []", $"400 \"{Limit}\"");
        await using var env = await Iam.EnvAsync();
        env.As(Ut.Admin);
        await E.ThrowsAsync(400, Limit, () => env.Get<AccountService>().BuildTempPasswordSheetAsync(new TempPasswordSheetRequest([])));
    }

    [UtFact("UTC100", B, "Đúng 200 tài khoản → tải được file")]
    public async Task UTC100()
    {
        E.Case(Pre, "items = 200 accounts", "File with 200 rows");
        await using var env = await Iam.EnvAsync();
        var rows = await Sheet(env, [.. Enumerable.Range(1, 200).Select(i => Item(Ut.Kien) with { PersonCode = "MS" + i })]);
        Assert.Equal(201, rows.Count);
    }

    [UtFact("UTC101", B, "201 tài khoản → 400")]
    public async Task UTC101()
    {
        E.Case(Pre, "items = 201 accounts", $"400 \"{Limit}\"");
        await using var env = await Iam.EnvAsync();
        env.As(Ut.Admin);
        var items = Enumerable.Repeat(Item(Ut.Kien), 201).ToList();
        await E.ThrowsAsync(400, Limit, () => env.Get<AccountService>().BuildTempPasswordSheetAsync(new TempPasswordSheetRequest(items)));
    }
}

[Trait("Module", "IAM")]
[Trait("Function", "ProfileService.GetAsync")]
public class F16_ProfileService_GetAsync(ITestOutputHelper output) : UtTest(output)
{
    private async Task<OwnProfileDto> Get(UtEnv env, int who)
    {
        env.As(who);
        return await E.ReturnsAsync(() => env.Get<ProfileService>().GetAsync());
    }

    [UtFact("UTC102", N, "Giáo viên chủ nhiệm → trách nhiệm Chủ nhiệm 6A1")]
    public async Task UTC102()
    {
        E.Case("Caller = kientdcb100005 (Trần Đức Kiên), homeroom teacher of 6A1", "(no input)", "Responsibilities = Chủ nhiệm 6A1; CanEditPhone = true");
        await using var env = await Iam.EnvAsync();
        var dto = await Get(env, Ut.Kien);
        var duty = Assert.Single(dto.ActiveResponsibilities);
        Assert.Equal(("Chủ nhiệm", "6A1"), (duty.Kind, duty.TargetName));
        Assert.True(dto.CanEditPhone);
    }

    [UtFact("UTC103", N, "Tổ trưởng chuyên môn → trách nhiệm Tổ trưởng")]
    public async Task UTC103()
    {
        E.Case("Caller = khoamgcb100006 (Mai Gia Khoa), head of Toán – Tin", "(no input)", "Responsibilities include Tổ trưởng");
        await using var env = await Iam.EnvAsync();
        var dto = await Get(env, Ut.Khoa);
        Assert.Contains(dto.ActiveResponsibilities, r => r.Kind == "Tổ trưởng" && r.TargetName == "Tổ Toán – Tin");
    }

    [UtFact("UTC104", N, "Hiệu phó → trách nhiệm Phụ trách phân hiệu")]
    public async Task UTC104()
    {
        E.Case("Caller = landtcb100003 (Đinh Thùy Lan), Vice Principal of PH1", "(no input)", "Responsibilities = Phụ trách phân hiệu (1 campus)");
        await using var env = await Iam.EnvAsync();
        var dto = await Get(env, Ut.Lan);
        Assert.Equal("Phụ trách phân hiệu", Assert.Single(dto.ActiveResponsibilities).Kind);
    }

    [UtFact("UTC105", N, "Phụ huynh → không có trách nhiệm, không được tự sửa số điện thoại")]
    public async Task UTC105()
    {
        E.Case("Caller = haudaph100033 (Đặng Anh Hậu), Parent", "(no input)", "Responsibilities empty; CanEditPhone = false; Qualification empty");
        await using var env = await Iam.EnvAsync();
        var dto = await Get(env, Ut.Hau);
        Assert.Empty(dto.ActiveResponsibilities);
        Assert.False(dto.CanEditPhone);
        Assert.Null(dto.Qualification);
    }

    [UtFact("UTC106", B, "Chủ nhiệm kết thúc hôm qua → không còn hiện trách nhiệm")]
    public async Task UTC106()
    {
        E.Case("Caller = kientdcb100005 (Trần Đức Kiên) / Homeroom of 6A1 ended on 15/11/2026, today = 16/11/2026", "(no input)", "Responsibilities empty");
        await using var env = await Iam.EnvAsync();
        await env.ArrangeAsync(async db => (await db.HomeroomAssignment.FirstAsync(h => h.StaffId == Ut.Kien)).EndDate = new DateOnly(2026, 11, 15));
        Assert.Empty((await Get(env, Ut.Kien)).ActiveResponsibilities);
    }
}

[Trait("Module", "IAM")]
[Trait("Function", "ProfileService.RemoveAvatarAsync")]
public class F17_ProfileService_RemoveAvatarAsync(ITestOutputHelper output) : UtTest(output)
{
    [UtFact("UTC107", N, "Đang có ảnh → gỡ ảnh và xóa file")]
    public async Task UTC107()
    {
        E.Case("Caller = datmxhs100067 (Mai Xuân Đạt) has an avatar", "(no input)", "HasAvatar = false; the file is deleted");
        await using var env = await Iam.EnvAsync();
        env.As(Ut.Dat);
        await env.Get<ProfileService>().SetAvatarAsync(UtArrange.File(UtArrange.Png(UtArrange.KB), "anh.png"));
        var dto = await E.ReturnsAsync(() => env.Fresh<ProfileService>().RemoveAvatarAsync());
        E.Actual($"files left = {env.Images.Files.Count}");
        Assert.False(dto.HasAvatar);
        Assert.Empty(env.Images.Files);
    }

    [UtFact("UTC108", B, "Chưa có ảnh → không lỗi, không xóa file nào")]
    public async Task UTC108()
    {
        E.Case("Caller = datmxhs100067 (Mai Xuân Đạt) has no avatar", "(no input)", "HasAvatar = false; no file deleted");
        await using var env = await Iam.EnvAsync();
        env.As(Ut.Dat);
        var dto = await E.ReturnsAsync(() => env.Get<ProfileService>().RemoveAvatarAsync());
        Assert.False(dto.HasAvatar);
        Assert.Empty(env.Images.Deleted);
    }
}

[Trait("Module", "IAM")]
[Trait("Function", "ProfileService.FindAvatarAsync")]
public class F18_ProfileService_FindAvatarAsync(ITestOutputHelper output) : UtTest(output)
{
    [UtFact("UTC109", N, "Người có ảnh → trả ảnh đúng loại")]
    public async Task UTC109()
    {
        E.Case("Mai Xuân Đạt has a PNG avatar", "personId = 67", "Image returned, content type image/png");
        await using var env = await Iam.EnvAsync();
        env.As(Ut.Dat);
        await env.Get<ProfileService>().SetAvatarAsync(UtArrange.File(UtArrange.Png(UtArrange.KB), "anh.png"));
        var image = await env.Fresh<ProfileService>().FindAvatarAsync(Ut.Dat);
        E.Actual($"image = {(image is null ? "null" : image.ContentType)}");
        Assert.Equal("image/png", image!.ContentType);
    }

    [UtFact("UTC110", A, "Người chưa có ảnh → null")]
    public async Task UTC110()
    {
        E.Case("Đặng Khánh Quỳnh has no avatar", "personId = 32", "null");
        await using var env = await Iam.EnvAsync();
        env.As(Ut.Dat);
        var image = await env.Get<ProfileService>().FindAvatarAsync(Ut.Quynh);
        E.Actual($"image = {(image is null ? "null" : "not null")}");
        Assert.Null(image);
    }
}

[Trait("Module", "IAM")]
[Trait("Function", "GmailOtpSender.SendAsync")]
public class F19_GmailOtpSender_SendAsync(ITestOutputHelper output) : UtTest(output)
{
    private static GmailOtpSender Sender(string username, string password) => new(Options.Create(new SmtpOptions
    {
        Host = "127.0.0.1", Port = 1, Username = username, AppPassword = password,   // cổng không có dịch vụ: giả SMTP không liên lạc được
    }), NullLogger<GmailOtpSender>.Instance);

    private static readonly DateTime Expires = Iam.Now.AddMinutes(10);

    [UtFact("UTC111", A, "Chưa cấu hình SMTP → false, không ném lỗi")]
    public async Task UTC111()
    {
        E.Case("SMTP username and app password are empty", "recipient = \"gv@example.com\", code = \"482913\"", "Return: false");
        Assert.False(await E.ReturnsAsync(() => Sender("", "").SendAsync("gv@example.com", "482913", Expires)));
    }

    [UtFact("UTC112", A, "Máy chủ SMTP không liên lạc được → false, không ném lỗi")]
    public async Task UTC112()
    {
        E.Case("SMTP configured, server unreachable", "recipient = \"gv@example.com\", code = \"482913\"", "Return: false");
        Assert.False(await E.ReturnsAsync(() => Sender("truong@example.com", "app password").SendAsync("gv@example.com", "482913", Expires)));
    }

    [UtFact("UTC113", A, "Địa chỉ người nhận sai định dạng → false, không ném lỗi")]
    public async Task UTC113()
    {
        E.Case("SMTP configured", "recipient = \"<<sai>>\", code = \"482913\"", "Return: false");
        Assert.False(await E.ReturnsAsync(() => Sender("truong@example.com", "app password").SendAsync("<<sai>>", "482913", Expires)));
    }

    [UtFact("UTC114", A, "Yêu cầu bị hủy giữa chừng → ném OperationCanceledException")]
    public async Task UTC114()
    {
        E.Case("SMTP configured / The request is already cancelled", "recipient = \"gv@example.com\", ct = cancelled", "OperationCanceledException");
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();
        var ex = await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => Sender("truong@example.com", "app password").SendAsync("gv@example.com", "482913", Expires, cts.Token));
        E.Actual("OperationCanceledException thrown");
        Assert.NotNull(ex);
    }
}

[Trait("Module", "IAM")]
[Trait("Function", "AccountService.RecordStaffActiveAsync")]
public class F20_AccountService_RecordStaffActiveAsync(ITestOutputHelper output) : UtTest(output)
{
    private async Task Records(bool isActive, string action)
    {
        await using var env = await Iam.EnvAsync();
        env.As(Ut.Admin);
        await E.SucceedsAsync(async () =>
        {
            await env.Get<AccountService>().RecordStaffActiveAsync(Ut.TrangPt, isActive);
            await env.Db.SaveChangesAsync();
        });
        await using var db = env.NewDb();
        var log = await db.AuditLog.SingleAsync(l => l.Action == action);
        E.Actual($"Audit Log: {log.Action}, target = {log.TargetIds}");
        Assert.Contains("19", log.TargetIds);
        Assert.Contains("Phạm Thùy Trang", log.Detail);
    }

    [UtFact("UTC115", N, "Ngừng hồ sơ cán bộ → ghi nhật ký kèm tên cán bộ")]
    public Task UTC115()
    {
        E.Case("Caller = admin123 (School Admin)", "personId = 19 (Phạm Thùy Trang), isActive = false", "One Audit Log entry of deactivating the staff member, with the name");
        return Records(false, AuditActions.DeactivateStaff);
    }

    [UtFact("UTC116", N, "Kích hoạt lại hồ sơ cán bộ → ghi nhật ký")]
    public Task UTC116()
    {
        E.Case("Caller = admin123 (School Admin)", "personId = 19 (Phạm Thùy Trang), isActive = true", "One Audit Log entry of reactivating the staff member, with the name");
        return Records(true, AuditActions.ReactivateStaff);
    }
}
