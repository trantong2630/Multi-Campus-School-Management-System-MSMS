using Microsoft.EntityFrameworkCore;
using MSMS.Api.Common.Errors;
using MSMS.Api.Data.Entities;
using MSMS.Api.Modules.Adm.Dtos;
using MSMS.Api.Modules.Adm.Services;
using MSMS.Tests.UnitTest.Infrastructure;
using Xunit.Abstractions;
using static MSMS.Tests.UnitTest.Infrastructure.UtType;

// Report-5.1 Unit Test, sheet ADM. Clock cố định 10/11/2026 09:00 (hàm bổ sung 23/11/2026 09:00).
// ExportRules / ExportService / SchoolReportService đã bị gỡ khỏi code nên không còn test case.
namespace MSMS.Tests.UnitTest.ADM;

internal static class Adm
{

    public static async Task<UtEnv> EnvAsync(DateTime now, int caller)
    {
        var env = await UtEnv.CreateAsync(now);
        env.As(caller);
        return env;
    }

    public static AuditLog Audit(string category, string action, int actor, DateTime at, string? targets = null, string? detail = null) =>
        new() { Category = category, Action = action, ActorPersonId = actor, CreatedAt = at, TargetIds = targets, Detail = detail };
}

[Trait("Module", "ADM")]
[Trait("Function", "AuditLogService.ListAsync")]
public class F01_AuditLogService_ListAsync(ITestOutputHelper output) : UtTest(output)
{
    private const string Pre = "3 entries in category \"UTTest\": 08/11 10:00 by admin123, 09/11 23:59:59 by landtcb100003, 10/11 08:00 by admin123";
    private static readonly DateTime T1 = new(2026, 11, 8, 10, 0, 0), T2 = new(2026, 11, 9, 23, 59, 59), T3 = new(2026, 11, 10, 8, 0, 0);

    private async Task<PagedResult<AuditLogItemDto>> List(int? actor, DateOnly? from, DateOnly? to, int page, int pageSize, string input, string expected)
    {
        E.Case(Pre, input, expected);
        await using var env = await Adm.EnvAsync(UtEnv.Nov10, Ut.Admin);
        await env.ArrangeAsync(db => db.AuditLog.AddRange(
            Adm.Audit("UTTest", "Kiểm thử 1", Ut.Admin, T1), Adm.Audit("UTTest", "Kiểm thử 2", Ut.Lan, T2), Adm.Audit("UTTest", "Kiểm thử 3", Ut.Admin, T3)));
        var r = await E.ReturnsAsync(() => env.Get<AuditLogService>().ListAsync("UTTest", actor, from, to, page, pageSize));
        return r;
    }

    [UtFact("UTC001", N, "Không lọc → 3 bản ghi, mới nhất trước")]
    public async Task UTC001()
    {
        var r = await List(null, null, null, 1, 20, "category = \"UTTest\", actor = (all), from–to = none, page / pageSize = 1 / 20", "3 entries, newest first");
        Assert.Equal(3, r.Total);
        Assert.Equal(new[] { T3, T2, T1 }, r.Items.Select(i => i.CreatedAt));
    }

    [UtFact("UTC002", N, "Lọc người thực hiện landtcb100003 → chỉ bản ghi của người đó")]
    public async Task UTC002()
    {
        var r = await List(Ut.Lan, null, null, 1, 20, "category = \"UTTest\", actor = landtcb100003 (Đinh Thùy Lan), from–to = none, page / pageSize = 1 / 20",
            "Only entries matching actor");
        var only = Assert.Single(r.Items);
        Assert.Equal(T2, only.CreatedAt);
    }

    [UtFact("UTC003", B, "Lọc ngày 09/11 → gồm cả bản ghi 23:59:59")]
    public async Task UTC003()
    {
        var d = new DateOnly(2026, 11, 9);
        var r = await List(null, d, d, 1, 20, "category = \"UTTest\", actor = (all), from–to = 09/11 → 09/11, page / pageSize = 1 / 20",
            "Only entries matching day (end of day 23:59:59 included)");
        var only = Assert.Single(r.Items);
        Assert.Equal(T2, only.CreatedAt);
    }

    [UtFact("UTC004", A, "Từ ngày sau đến ngày → 400")]
    public async Task UTC004()
    {
        E.Case(Pre, "category = \"UTTest\", from–to = 10/11 → 09/11 (from > to), page / pageSize = 1 / 20",
            "400 \"Ngày bắt đầu phải trước hoặc bằng ngày kết thúc.\"");
        await using var env = await Adm.EnvAsync(UtEnv.Nov10, Ut.Admin);
        await E.ThrowsAsync(400, "Ngày bắt đầu phải trước hoặc bằng ngày kết thúc.",
            () => env.Get<AuditLogService>().ListAsync("UTTest", null, new DateOnly(2026, 11, 10), new DateOnly(2026, 11, 9), 1, 20));
    }

    [UtFact("UTC005", N, "Trang 2, cỡ 2 → 1 bản ghi, tổng 3")]
    public async Task UTC005()
    {
        var r = await List(null, null, null, 2, 2, "category = \"UTTest\", from–to = none, page / pageSize = 2 / 2", "Page 2 returns 1 entry; Total = 3");
        Assert.Single(r.Items);
        Assert.Equal(3, r.Total);
    }

    [UtFact("UTC006", B, "Cỡ trang 0 → kẹp về 1, tổng 3")]
    public async Task UTC006()
    {
        var r = await List(null, null, null, 1, 0, "category = \"UTTest\", from–to = none, page / pageSize = 1 / 0", "Page size clamped to 1; Total = 3");
        Assert.Single(r.Items);
        Assert.Equal(3, r.Total);
    }
}

[Trait("Module", "ADM")]
[Trait("Function", "DashboardService.GetAsync")]
public class F02_DashboardService_GetAsync(ITestOutputHelper output) : UtTest(output)
{
    private const string Pre = "Campus PH1 (led by landtcb100003) has 6A1, 6A2, 7A1, 8A1, 9A1 and PH2 has 6A3, 7A2, 8A2, 9A2 in the current year (5 pupils each)";
    private const string PhUt = "Campus PH-UT exists, active, no class, not led by landtcb100003";

    private static async Task<(UtEnv, Campus)> ArrangeAsync(int caller)
    {
        var env = await Adm.EnvAsync(UtEnv.Nov10, caller);
        Campus ut = null!;
        await env.ArrangeAsync(db => ut = db.NewCampus("PH-UT", "Phân hiệu kiểm thử"));
        return (env, ut);
    }

    private async Task<DashboardDto> Gets(int caller, bool phUt, int? grade, string pre, string input, string expected, bool usePh1 = true)
    {
        E.Case(pre, input, expected);
        var (env, ut) = await ArrangeAsync(caller);
        await using var _ = env;
        int? campus = phUt ? ut.CampusId : usePh1 ? Ut.PH1 : null;
        var r = await E.ReturnsAsync(async () =>
        {
            var d = await env.Get<DashboardService>().GetAsync(campus, grade);
            return new { d.CampusId, d.CampusCount, d.ClassCount, d.StudentCount, d.GradeOptions, d.GradeLevel, Dto = d };
        });
        return r.Dto;
    }

    [UtFact("UTC007", N, "Hiệu trưởng xem PH1 → 5 lớp, 25 học sinh")]
    public async Task UTC007()
    {
        var d = await Gets(Ut.Trung, false, null, Pre, "caller = trungpccb100002 (Principal), campusId = PH1, gradeLevel = null", "ClassCount = 5, StudentCount = 25 for PH1");
        Assert.Equal(5, d.ClassCount);
        Assert.Equal(25, d.StudentCount);
    }

    [UtFact("UTC008", N, "Hiệu trưởng xem toàn trường (có PH-UT không lớp) → 9 lớp")]
    public async Task UTC008() =>
        Assert.Equal(9, (await Gets(Ut.Trung, false, null, Pre + " / " + PhUt, "caller = trungpccb100002 (Principal), campusId = null (all in scope), gradeLevel = null",
            "ClassCount = 9 (PH1 + PH2; PH-UT has none)", usePh1: false)).ClassCount);

    [UtFact("UTC009", N, "Hiệu phó PH1 xem phạm vi của mình → 5 lớp")]
    public async Task UTC009() =>
        Assert.Equal(5, (await Gets(Ut.Lan, false, null, Pre, "caller = landtcb100003 (Vice Principal leading PH1), campusId = null, gradeLevel = null",
            "ClassCount = 5 (PH1 only)", usePh1: false)).ClassCount);

    [UtFact("UTC010", N, "Lọc khối 6 ở PH1 → 2 lớp, GradeOptions = [6, 7, 8, 9]")]
    public async Task UTC010()
    {
        var d = await Gets(Ut.Trung, false, 6, Pre, "caller = trungpccb100002 (Principal), campusId = PH1, gradeLevel = 6", "ClassCount = 2 (6A1, 6A2); GradeOptions = [6, 7, 8, 9]");
        Assert.Equal(2, d.ClassCount);
        Assert.Equal([6, 7, 8, 9], d.GradeOptions);
    }

    [UtFact("UTC011", B, "Phân hiệu không có lớp → 0 lớp")]
    public async Task UTC011() =>
        Assert.Equal(0, (await Gets(Ut.Trung, true, null, PhUt, "caller = trungpccb100002 (Principal), campusId = PH-UT, gradeLevel = null",
            "Campus with no class: ClassCount = 0")).ClassCount);

    [UtFact("UTC012", A, "Phân hiệu không tồn tại → 404")]
    public async Task UTC012()
    {
        E.Case("N/A", "caller = trungpccb100002 (Principal), campusId = 999 (not existing), gradeLevel = null",
            "404 \"Không tìm thấy phân hiệu đang hoạt động này.\"");
        await using var env = await Adm.EnvAsync(UtEnv.Nov10, Ut.Trung);
        await E.ThrowsAsync(404, "Không tìm thấy phân hiệu đang hoạt động này.", () => env.Get<DashboardService>().GetAsync(999));
    }

    [UtFact("UTC013", A, "Hiệu phó xem phân hiệu không phụ trách → 403")]
    public async Task UTC013()
    {
        E.Case(PhUt, "caller = landtcb100003 (Vice Principal leading PH1), campusId = PH-UT, gradeLevel = null",
            "403 \"Không có quyền xem dữ liệu của phân hiệu này.\"");
        var (env, ut) = await ArrangeAsync(Ut.Lan);
        await using var _ = env;
        await E.ThrowsAsync(403, "Không có quyền xem dữ liệu của phân hiệu này.", () => env.Get<DashboardService>().GetAsync(ut.CampusId));
    }

    [UtFact("UTC014", N, "Hiệu trưởng xem toàn trường → có khu Học tập học kỳ 1 (sổ điểm, tiến độ nhập điểm)")]
    public async Task UTC014()
    {
        var d = await Gets(Ut.Trung, false, null, Pre + " / Semester 1 grade books: 7 classes have regular and mid-term scores, 6A1 and 6A3 have none",
            "caller = trungpccb100002 (Principal), campusId = null, gradeLevel = null",
            "Study block present: SemesterName = \"Học kỳ 1\", BookCount > 0, 0 < Filled < Required, CompleteBooks < BookCount", usePh1: false);
        E.Actual($"Study: Semester = {d.Study?.SemesterName}, Books = {d.Study?.BookCount}, Complete = {d.Study?.CompleteBooks}, Filled = {d.Study?.Filled}/{d.Study?.Required}");
        Assert.NotNull(d.Study);
        Assert.Equal("Học kỳ 1", d.Study!.SemesterName);
        Assert.True(d.Study.BookCount > 0);
        Assert.InRange(d.Study.Filled, 1, d.Study.Required - 1);
        Assert.True(d.Study.CompleteBooks < d.Study.BookCount);
    }

    [UtFact("UTC015", N, "Hiệu phó PH1 → có thêm việc của hiệu phó (Vice), hiệu trưởng thì không")]
    public async Task UTC015()
    {
        var vice = await Gets(Ut.Lan, false, null, Pre, "caller = landtcb100003 (Vice Principal leading PH1), campusId = null", "Vice tasks block present for the Vice Principal", usePh1: false);
        E.Actual($"Vice block present = {vice.Vice is not null}");
        Assert.NotNull(vice.Vice);
    }

    [UtFact("UTC016", N, "Hiệu trưởng → không có khối việc hiệu phó")]
    public async Task UTC016()
    {
        var d = await Gets(Ut.Trung, false, null, Pre, "caller = trungpccb100002 (Principal), campusId = PH1", "Vice = null (only Vice Principals get it)");
        E.Actual($"Vice block present = {d.Vice is not null}");
        Assert.Null(d.Vice);
    }
}

[Trait("Module", "ADM")]
[Trait("Function", "AuditLogService.GetAsync")]
public class F03_AuditLogService_GetAsync(ITestOutputHelper output) : UtTest(output)
{
    private const string Pre = "Caller = admin123 (Quản trị demo, School Admin)";

    private async Task<AuditLogDetailDto> Gets(AuditLog entry, string pre, string expected)
    {
        E.Case(pre, "auditId = id of the entry in Pre-conditions", expected);
        await using var env = await Adm.EnvAsync(UtEnv.Nov23, Ut.Admin);
        await env.ArrangeAsync(db => db.AuditLog.Add(entry));
        return await E.ReturnsAsync(() => env.Get<AuditLogService>().GetAsync(entry.AuditId));
    }

    private static readonly DateTime At = new(2026, 11, 20, 10, 0, 0);

    [UtFact("UTC017", N, "Khóa tài khoản → đối tượng Account, nhãn \"tên (tên đăng nhập)\"")]
    public async Task UTC017()
    {
        var d = await Gets(Adm.Audit("Tài khoản", "Khóa tài khoản", Ut.Admin, At, $"[{Ut.Kien}]", "{\"pendingSessions\":2}"),
            Pre + " / Entry \"Tài khoản\" / \"Khóa tài khoản\", target = account of kientdcb100005",
            "TargetKind = Account, target label \"name (username)\", field pendingSessions = 2");
        Assert.Equal("Account", d.TargetKind);
        Assert.Equal("Trần Đức Kiên (kientdcb100005)", Assert.Single(d.Targets).Label);
        Assert.Equal("2", d.Fields.Single(f => f.Key == "pendingSessions").Value);
    }

    [UtFact("UTC018", N, "Đổi giáo viên của tiết → TeachingSession, classId hiện \"6A1\", teacherId hiện tên")]
    public async Task UTC018()
    {
        var d = await Gets(Adm.Audit("Điều chỉnh lịch", "Đổi giáo viên của tiết", Ut.Lan, At, "[123]", $"{{\"classId\":{Ut.C6A1},\"teacherId\":{Ut.PhuongHt}}}"),
            Pre + " / Entry \"Điều chỉnh lịch\" / \"Đổi giáo viên của tiết\" with teacherId and classId",
            "TargetKind = TeachingSession, classId shown as \"6A1\", teacherId shown as teacher name");
        Assert.Equal("TeachingSession", d.TargetKind);
        Assert.Equal("6A1", d.Fields.Single(f => f.Key == "classId").Value);
        Assert.Equal("Hồ Thanh Phương", d.Fields.Single(f => f.Key == "teacherId").Value);
    }

    [UtFact("UTC019", N, "Phát hành thời khóa biểu → TimetableVersion, chỉ hiện ID")]
    public async Task UTC019()
    {
        var d = await Gets(Adm.Audit("Phát hành thời khóa biểu", "Phát hành thời khóa biểu", Ut.Lan, At, "[7]"),
            Pre + " / Entry \"Phát hành thời khóa biểu\" / \"Phát hành thời khóa biểu\"", "TargetKind = TimetableVersion, target shown by ID only");
        Assert.Equal("TimetableVersion", d.TargetKind);
        var t = Assert.Single(d.Targets);
        Assert.Equal(7, t.Id);
        Assert.Null(t.Label);
    }

    [UtFact("UTC020", B, "Không có đối tượng và nội dung → danh sách rỗng")]
    public async Task UTC020()
    {
        var d = await Gets(Adm.Audit("Tài khoản", "Mở khóa tài khoản", Ut.Admin, At), Pre + " / Entry without targets and detail", "Targets = [], Fields = []");
        Assert.Empty(d.Targets);
        Assert.Empty(d.Fields);
    }

    [UtFact("UTC021", B, "Nội dung có danh sách rỗng và giá trị null → chỉ còn trường reason")]
    public async Task UTC021()
    {
        var d = await Gets(Adm.Audit("Trách nhiệm", "Kết thúc trách nhiệm", Ut.Admin, At, null, "{\"reason\":\"Nghỉ việc\",\"items\":[],\"note\":null}"),
            Pre + " / Entry detail with an empty list and a null value", "Only field \"reason\" returned (empty list and null left out)");
        var f = Assert.Single(d.Fields);
        Assert.Equal("reason", f.Key);
    }

    [UtFact("UTC022", A, "Bản ghi không tồn tại → 404")]
    public async Task UTC022()
    {
        E.Case(Pre, "auditId = 999999 (not existing)", "404 \"Không tìm thấy bản ghi nhật ký.\"");
        await using var env = await Adm.EnvAsync(UtEnv.Nov23, Ut.Admin);
        await E.ThrowsAsync(404, "Không tìm thấy bản ghi nhật ký.", () => env.Get<AuditLogService>().GetAsync(999999));
    }
}

[Trait("Module", "ADM")]
[Trait("Function", "HomeroomOverviewService.GetAsync")]
public class F04_HomeroomOverviewService_GetAsync(ITestOutputHelper output) : UtTest(output)
{
    private const string TuanPre = "Caller = kientdcb100005 (Trần Đức Kiên), homeroom of 6A1";
    private const string HomeroomOnly = "Chỉ giáo viên đang chủ nhiệm mới xem được màn hình này.";

    private async Task Overview(int? classId, string input)
    {
        E.Case(TuanPre, input, "Overview of 6A1, StudentCount = 5");
        await using var env = await Adm.EnvAsync(UtEnv.Nov23, Ut.Kien);
        var r = await E.ReturnsAsync(async () =>
        {
            var d = await env.Get<HomeroomOverviewService>().GetAsync(classId);
            return new { d.ClassId, d.ClassName, d.GradeLevel, d.StudentCount, d.Classes };
        });
        Assert.Equal(Ut.C6A1, r.ClassId);
        Assert.Equal("6A1", r.ClassName);
        Assert.Equal(5, r.StudentCount);
    }

    private async Task Fails(int caller, int? classId, string pre, string input, string expected, bool endHoaToday = false)
    {
        E.Case(pre, input, $"403 \"{expected}\"");
        await using var env = await Adm.EnvAsync(UtEnv.Nov23, caller);
        if (endHoaToday)
            await env.ArrangeAsync(async db =>
            {
                var h = await db.HomeroomAssignment.FirstAsync(x => x.Id == Ut.HomeroomHanh8A1);
                h.EndDate = DateOnly.FromDateTime(UtEnv.Nov23);
                h.EndedAt = UtEnv.Nov23.AddHours(-1);
            });
        await E.ThrowsAsync(403, expected, () => env.Get<HomeroomOverviewService>().GetAsync(classId));
    }

    [UtFact("UTC023", N, "Không chọn lớp → lớp chủ nhiệm đầu tiên 6A1, sĩ số 5")]
    public Task UTC023() => Overview(null, "classId = (empty → first homeroom class)");

    [UtFact("UTC024", N, "Chọn 6A1 → tổng quan 6A1, sĩ số 5")]
    public Task UTC024() => Overview(Ut.C6A1, "classId = 6A1");

    [UtFact("UTC025", A, "Chọn lớp không chủ nhiệm 8A1 → 403")]
    public Task UTC025() => Fails(Ut.Kien, Ut.C8A1, TuanPre, "classId = 8A1 (not own class)", "Không có quyền xem lớp này. Bạn không phải chủ nhiệm của lớp.");

    [UtFact("UTC026", A, "Giáo viên không chủ nhiệm → 403")]
    public Task UTC026() => Fails(Ut.PhuongHt, null, "Caller = phuonghtcb100025 (Hồ Thanh Phương), no homeroom", "classId = (empty → first homeroom class)", HomeroomOnly);

    [UtFact("UTC027", A, "Hiệu trưởng → 403")]
    public Task UTC027() => Fails(Ut.Trung, Ut.C6A1, "Caller = trungpccb100002 (Phạm Công Trung, Principal)", "classId = 6A1", HomeroomOnly);

    [UtFact("UTC028", B, "Chủ nhiệm 8A1 kết thúc hôm nay → 403")]
    public Task UTC028() => Fails(Ut.Hanh, Ut.C8A1, "Caller = hanhhbcb100023 (Hồ Bích Hạnh), homeroom of 8A1 ended today", "classId = 8A1", HomeroomOnly, endHoaToday: true);

    [UtFact("UTC029", B, "Lớp 6A1 chưa có điểm học kỳ 1 → khu Học tập: 0 ô đã nhập, mọi môn chưa đủ, không em nào cần chú ý")]
    public async Task UTC029()
    {
        E.Case(TuanPre + " / 6A1 has no Semester 1 score yet", "classId = 6A1",
            "Study: Filled = 0, Incomplete = every subject (rate 0), AtRisk empty");
        await using var env = await Adm.EnvAsync(UtEnv.Nov23, Ut.Kien);
        var d = await E.ReturnsAsync(() => env.Get<HomeroomOverviewService>().GetAsync(Ut.C6A1));
        var s = d.Study!;
        E.Actual($"Filled = {s.Filled}/{s.Required}, SubjectCount = {s.SubjectCount}, Incomplete = {s.Incomplete.Count}, AtRisk = {s.AtRisk.Count}");
        Assert.Equal(0, s.Filled);
        Assert.Equal(s.SubjectCount, s.Incomplete.Count);
        Assert.Empty(s.AtRisk);
    }

    [UtFact("UTC030", N, "Lớp 8A1 → Mai Xuân Đạt cần chú ý môn Toán (trung bình dưới 5)")]
    public async Task UTC030()
    {
        E.Case("Caller = hanhhbcb100023 (Hồ Bích Hạnh), homeroom of 8A1 / datmxhs100067 (Mai Xuân Đạt) has Toán scores averaging below 5", "classId = 8A1",
            "Study.AtRisk contains Mai Xuân Đạt with Toán average < 5");
        await using var env = await Adm.EnvAsync(UtEnv.Nov23, Ut.Hanh);
        var d = await E.ReturnsAsync(() => env.Get<HomeroomOverviewService>().GetAsync(Ut.C8A1));
        var dat = Assert.Single(d.Study!.AtRisk, p => p.Name == "Mai Xuân Đạt");
        var math = Assert.Single(dat.Marks, m => m.SubjectName == "Toán");
        E.Actual($"Mai Xuân Đạt: Toán average = {math.Average}");
        Assert.True(math.Average < 5.0m);
    }
}

[Trait("Module", "ADM")]
[Trait("Function", "AdminDashboardService.GetAsync")]
public class F05_AdminDashboardService_GetAsync(ITestOutputHelper output) : UtTest(output)
{
    private const string Pre = "Caller = admin123 (Quản trị demo, School Admin) / demo school: 2 active campuses, 9 classes in 2026-2027; 75 pupil profiles with status Studying (45 placed in classes, the rest waiting for placement)";

    private async Task<AdminDashboardDto> Gets(string input, string expected, string pre = Pre, Action<MSMS.Api.Data.MsmsDbContext>? arrange = null)
    {
        E.Case(pre, input, expected);
        await using var env = await Adm.EnvAsync(UtEnv.Nov23, Ut.Admin);
        if (arrange is not null) await env.ArrangeAsync(arrange);
        return await E.ReturnsAsync(() => env.Get<AdminDashboardService>().GetAsync());
    }

    [UtFact("UTC031", N, "Bảng School Admin → năm 2026-2027, học kỳ 1, 2 phân hiệu, 9 lớp, 75 học sinh Đang học")]
    public async Task UTC031()
    {
        var d = await Gets("(none)", "AcademicYearName = 2026-2027, SemesterName = Học kỳ 1, CampusCount = 2, ClassCount = 9, StudentCount = 75 (status Studying)");
        Assert.Equal("2026-2027", d.AcademicYearName);
        Assert.Equal("Học kỳ 1", d.SemesterName);
        Assert.Equal(2, d.CampusCount);
        Assert.Equal(9, d.ClassCount);
        Assert.Equal(75, d.StudentCount);
    }

    [UtFact("UTC032", N, "Đếm tài khoản theo loại → có đúng 1 Hiệu trưởng, 2 Hiệu phó, 1 Nhân viên văn phòng")]
    public async Task UTC032()
    {
        var d = await Gets("(none)", "Accounts: Principal total 1, VicePrincipal total 2, OfficeStaff total 1");
        E.Actual("Accounts", d.Accounts.Select(a => $"{a.AccountType}: {a.Total}"));
        Assert.Equal(1, d.Accounts.Single(a => a.AccountType == "Principal").Total);
        Assert.Equal(2, d.Accounts.Single(a => a.AccountType == "VicePrincipal").Total);
        Assert.Equal(1, d.Accounts.Single(a => a.AccountType == "OfficeStaff").Total);
    }

    [UtFact("UTC033", B, "Khóa 1 tài khoản giáo viên → cột Locked của Teacher = 1")]
    public async Task UTC033()
    {
        var d = await Gets("(none)", "Accounts: Teacher Locked = 1", Pre + " / Test data: kientdcb100005 account Locked",
            db => db.Account.Single(a => a.AccountId == Ut.Kien).Status = "Locked");
        var t = d.Accounts.Single(a => a.AccountType == "Teacher");
        E.Actual($"Teacher: Total {t.Total}, Locked {t.Locked}");
        Assert.Equal(1, t.Locked);
    }

    [UtFact("UTC034", B, "Ngừng phân hiệu PH2 → chỉ còn 1 phân hiệu, 5 lớp")]
    public async Task UTC034()
    {
        var d = await Gets("(none)", "CampusCount = 1, ClassCount = 5 (classes of an inactive campus are not counted)", Pre + " / Test data: campus PH2 inactive",
            db => db.Campus.Single(c => c.CampusId == Ut.PH2).IsActive = false);
        Assert.Equal(1, d.CampusCount);
        Assert.Equal(5, d.ClassCount);
    }
}

[Trait("Module", "ADM")]
[Trait("Function", "DepartmentBoardService.GetAsync")]
public class F06_DepartmentBoardService_GetAsync(ITestOutputHelper output) : UtTest(output)
{
    private async Task<DepartmentBoardDto> Gets(int caller, string pre, string expected)
    {
        E.Case(pre, "(none)", expected);
        await using var env = await Adm.EnvAsync(UtEnv.Nov23, caller);
        return await E.ReturnsAsync(() => env.Get<DepartmentBoardService>().GetAsync());
    }

    [UtFact("UTC035", N, "Tổ trưởng Toán – Tin → bảng của tổ, có thành viên và khu Học tập")]
    public async Task UTC035()
    {
        var d = await Gets(Ut.Khoa, "Caller = khoamgcb100006 (Mai Gia Khoa), current head of Tổ Toán – Tin",
            "Departments = [Tổ Toán – Tin]; Members include kientdcb100005 (Trần Đức Kiên); Study block present with teachers of the department");
        E.Actual($"Departments = {string.Join(", ", d.Departments.Select(x => x.Name))}; members = {d.Members.Count}; Study teachers = {d.Study?.Teachers.Count}");
        Assert.Equal("Tổ Toán – Tin", Assert.Single(d.Departments).Name);
        Assert.Contains(d.Members, m => m.StaffId == Ut.Kien);
        Assert.NotNull(d.Study);
        Assert.NotEmpty(d.Study!.Teachers);
    }

    [UtFact("UTC036", A, "Giáo viên không phải tổ trưởng → 403")]
    public async Task UTC036()
    {
        E.Case("Caller = kientdcb100005 (Trần Đức Kiên), teacher, not a department head", "(none)",
            "403 \"Chỉ tổ trưởng đang giữ trách nhiệm mới xem được màn hình này.\"");
        await using var env = await Adm.EnvAsync(UtEnv.Nov23, Ut.Kien);
        await E.ThrowsAsync(403, "Chỉ tổ trưởng đang giữ trách nhiệm mới xem được màn hình này.", () => env.Get<DepartmentBoardService>().GetAsync());
    }

    [UtFact("UTC037", B, "Tổ trưởng đã kết thúc trách nhiệm hôm qua → 403")]
    public async Task UTC037()
    {
        E.Case("Caller = khoamgcb100006 (Mai Gia Khoa); test data: his head duty of Tổ Toán – Tin ended yesterday (22/11)", "(none)",
            "403 \"Chỉ tổ trưởng đang giữ trách nhiệm mới xem được màn hình này.\"");
        await using var env = await Adm.EnvAsync(UtEnv.Nov23, Ut.Khoa);
        await env.ArrangeAsync(db => db.DepartmentHead.Single(h => h.Id == Ut.HeadKhoaToanTin).EndDate = new DateOnly(2026, 11, 22));
        await E.ThrowsAsync(403, "Chỉ tổ trưởng đang giữ trách nhiệm mới xem được màn hình này.", () => env.Get<DepartmentBoardService>().GetAsync());
    }

    [UtFact("UTC038", N, "Tổ trưởng Ngữ văn → chỉ thấy tổ của mình")]
    public async Task UTC038()
    {
        var d = await Gets(Ut.Khanh, "Caller = khanhnacb100024 (Ngô Anh Khánh), current head of Tổ Ngữ văn", "Departments = [Tổ Ngữ văn]; members do not include Tổ Toán – Tin teachers");
        Assert.Equal("Tổ Ngữ văn", Assert.Single(d.Departments).Name);
        Assert.DoesNotContain(d.Members, m => m.StaffId == Ut.Khoa);
    }

    // Bổ sung 13/12/2026: chỉ đơn nghỉ đã duyệt mới tính vắng hôm nay (ADM-01, commit bea1cd1).
    private async Task AbsentToday(string status, bool expected)
    {
        E.Case($"Caller = khoamgcb100006 (Mai Gia Khoa), current head of Tổ Toán – Tin; test data: kientdcb100005 (Trần Đức Kiên) has a full-day leave on 23/11 with Status = {status}",
            "(none)", $"Member kientdcb100005: AbsentToday = {expected}; {(expected ? "listed" : "not listed")} in AbsentToday of the board");
        await using var env = await Adm.EnvAsync(UtEnv.Nov23, Ut.Khoa);
        var today = DateOnly.FromDateTime(UtEnv.Nov23);
        await env.ArrangeAsync(db => db.TeacherAbsence.Add(new TeacherAbsence
            { TeacherId = Ut.Kien, FromDate = today, ToDate = today, Reason = "Ốm", Status = status, CreatedAt = UtArrange.Created }));
        var d = await E.ReturnsAsync(async () =>
        {
            var b = await env.Get<DepartmentBoardService>().GetAsync();
            return new { Kien = b.Members.Single(m => m.StaffId == Ut.Kien).AbsentToday, b.AbsentToday };
        });
        Assert.Equal(expected, d.Kien);
        Assert.Equal(expected, d.AbsentToday.Contains("Trần Đức Kiên"));
    }

    [UtFact("UTC039", A, "Giáo viên trong tổ có đơn nghỉ hôm nay đang chờ duyệt → không tính vắng")]
    public Task UTC039() => AbsentToday("Requested", false);

    [UtFact("UTC040", N, "Giáo viên trong tổ có đơn nghỉ hôm nay đã duyệt → tính vắng")]
    public Task UTC040() => AbsentToday("Approved", true);
}
