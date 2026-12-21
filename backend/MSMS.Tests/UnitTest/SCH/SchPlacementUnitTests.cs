using Microsoft.EntityFrameworkCore;
using MSMS.Api.Common.Auth;
using MSMS.Api.Common.Rules;
using MSMS.Api.Data.Entities;
using MSMS.Api.Modules.Sch.Dtos;
using MSMS.Api.Modules.Sch.Services;
using MSMS.Tests.UnitTest.Infrastructure;
using Xunit.Abstractions;
using static MSMS.Tests.UnitTest.Infrastructure.UtType;

// Report-5.1 Unit Test, sheet SCH (phần xếp lớp, rời lớp, thời hạn nhập điểm, sửa năm học, sửa danh mục). Clock cố định 16/11/2026 09:00.
namespace MSMS.Tests.UnitTest.SCH;

/// <summary>Dữ liệu demo có sẵn 12 học sinh khối 6 chờ xếp lớp ở PH1 và 6 em ở PH2; PH1 có 6A1, 6A2 (mỗi lớp 5 em), PH2 có 6A3.</summary>
internal static class Placement
{
    public const string Pre = "Caller = landtcb100003 (Đinh Thùy Lan, Vice Principal of PH1) / 12 grade 6 pupils waiting at PH1; 6A1 and 6A2 have 5 pupils each";
    public static readonly DateOnly Today = DateOnly.FromDateTime(UtEnv.SeedAt);
    public static readonly DateOnly Dec1 = new(2026, 12, 1);

    public static async Task<UtEnv> EnvAsync(int caller = Ut.Lan)
    {
        var env = await UtEnv.CreateAsync(UtEnv.SeedAt);
        env.As(caller);
        return env;
    }

    public static async Task<int> PupilAsync(UtEnv env, string name)
    {
        await using var db = env.NewDb();
        return (await db.Person.SingleAsync(p => p.FullName == name && p.PersonType == "Student")).PersonId;
    }

    public static async Task<List<Enrollment>> EnrollmentsAsync(UtEnv env, int studentId)
    {
        await using var db = env.NewDb();
        return await db.Enrollment.AsNoTracking().Include(e => e.Class).Where(e => e.StudentId == studentId).OrderBy(e => e.StartDate).ToListAsync();
    }

    public static async Task<StudentProfile> ProfileAsync(UtEnv env, int studentId)
    {
        await using var db = env.NewDb();
        return await db.StudentProfile.AsNoTracking().SingleAsync(s => s.StudentId == studentId);
    }

    public static Enrollment Enroll(this MSMS.Api.Data.MsmsDbContext db, int studentId, int classId, DateOnly start, DateOnly? end = null, string? reason = null)
    {
        var e = new Enrollment { StudentId = studentId, ClassId = classId, StartDate = start, EndDate = end, Reason = reason, CreatedAt = UtArrange.Created };
        db.Enrollment.Add(e);
        return e;
    }
}

[Trait("Module", "SCH")]
[Trait("Function", "EnrollmentService.FindCandidatesAsync")]
public class F10_EnrollmentService_FindCandidatesAsync(ITestOutputHelper output) : UtTest(output)
{
    [UtFact("UTC066", N, "Khối 6 tại PH1 → đủ 12 em đang chờ xếp lớp, kèm điểm khảo sát")]
    public async Task UTC066()
    {
        E.Case(Placement.Pre, "year = 2026-2027, grade = 6, campus = PH1", "12 pupils, all pending for grade 6, with entrance scores; pupils of PH2 not listed");
        await using var env = await Placement.EnvAsync();
        var r = await E.ReturnsAsync(() => env.Get<EnrollmentService>().FindCandidatesAsync(Ut.Year, null, gradeLevel: 6, campusId: Ut.PH1));
        Assert.Equal(12, r.Count);
        Assert.All(r, s => { Assert.Equal((byte?)6, s.PendingGradeLevel); Assert.NotNull(s.EntranceScore); Assert.False(s.Retained); });
        Assert.DoesNotContain(r, s => s.FullName == "Hà Văn Phong");
    }

    [UtFact("UTC067", N, "Tìm theo tên không dấu → đúng em chưa có lớp")]
    public async Task UTC067()
    {
        E.Case(Placement.Pre, "search = \"bao ngoc\"", "1 pupil: Hoàng Bảo Ngọc");
        await using var env = await Placement.EnvAsync();
        var r = await E.ReturnsAsync(() => env.Get<EnrollmentService>().FindCandidatesAsync(Ut.Year, "bao ngoc"));
        Assert.Equal("Hoàng Bảo Ngọc", Assert.Single(r).FullName);
    }

    [UtFact("UTC068", A, "Học sinh đã có lớp trong năm → không nằm trong danh sách")]
    public async Task UTC068()
    {
        E.Case(Placement.Pre + " / Đặng Khánh Quỳnh is in 6A1", "search = \"Đặng Khánh Quỳnh\"", "Empty list");
        await using var env = await Placement.EnvAsync();
        Assert.Empty(await E.ReturnsAsync(() => env.Get<EnrollmentService>().FindCandidatesAsync(Ut.Year, "Đặng Khánh Quỳnh")));
    }

    [UtFact("UTC069", A, "Chỉ chọn khối, thiếu phân hiệu → 400")]
    public async Task UTC069()
    {
        E.Case(Placement.Pre, "grade = 6, campus = null", "400 \"Chọn cả khối và phân hiệu để xem danh sách chờ xếp lớp.\"");
        await using var env = await Placement.EnvAsync();
        await E.ThrowsAsync(400, "Chọn cả khối và phân hiệu để xem danh sách chờ xếp lớp.",
            () => env.Get<EnrollmentService>().FindCandidatesAsync(Ut.Year, null, gradeLevel: 6));
    }

    [UtFact("UTC070", A, "Hiệu phó PH1 xem danh sách chờ của PH2 → 403")]
    public async Task UTC070()
    {
        E.Case(Placement.Pre, "grade = 6, campus = PH2", "403 \"Chỉ hiệu phó đang phụ trách phân hiệu này...\"");
        await using var env = await Placement.EnvAsync();
        await E.ThrowsAsync(403, "Chỉ hiệu phó đang phụ trách phân hiệu này...",
            () => env.Get<EnrollmentService>().FindCandidatesAsync(Ut.Year, null, gradeLevel: 6, campusId: Ut.PH2));
    }

    [UtFact("UTC071", B, "limit = 0 → vẫn trả 1 kết quả (tối thiểu 1)")]
    public async Task UTC071()
    {
        E.Case(Placement.Pre, "search = null, limit = 0", "1 pupil (limit is raised to 1)");
        await using var env = await Placement.EnvAsync();
        Assert.Single(await E.ReturnsAsync(() => env.Get<EnrollmentService>().FindCandidatesAsync(Ut.Year, null, limit: 0)));
    }
}

[Trait("Module", "SCH")]
[Trait("Function", "EnrollmentService.AutoPlanAsync")]
public class F11_EnrollmentService_AutoPlanAsync(ITestOutputHelper output) : UtTest(output)
{
    private static AutoPlacementRequest Req(params int[] classIds) => new(Ut.Year, Ut.PH1, 6, [.. classIds]);

    private async Task Fails(UtEnv env, AutoPlacementRequest r, string message, int status = 400) =>
        await E.ThrowsAsync(status, message, () => env.Get<EnrollmentService>().AutoPlanAsync(r));

    [UtFact("UTC072", N, "Chia 12 em vào 6A1 và 6A2 → mỗi lớp thêm 6 em, chưa lưu gì")]
    public async Task UTC072()
    {
        E.Case(Placement.Pre, "classes = 6A1, 6A2; balance score and gender on", "6 pupils added to each class; boys + girls = class size; nothing saved");
        await using var env = await Placement.EnvAsync();
        var plan = await E.ReturnsAsync(() => env.Get<EnrollmentService>().AutoPlanAsync(Req(Ut.C6A1, Ut.C6A2)));
        Assert.Equal(["6A1", "6A2"], plan.Select(p => p.ClassName));
        Assert.All(plan, p => { Assert.Equal(5, p.Existing); Assert.Equal(6, p.Added.Count); Assert.Equal(11, p.Male + p.Female); });
        Assert.Equal(12, plan.SelectMany(p => p.Added).Select(a => a.StudentId).Distinct().Count());
        await using var db = env.NewDb();
        Assert.Equal(5, await db.Enrollment.CountAsync(e => e.ClassId == Ut.C6A1));
    }

    [UtFact("UTC073", N, "Tắt chia đều học lực → xét theo họ tên, không theo điểm")]
    public async Task UTC073()
    {
        E.Case(Placement.Pre, "classes = 6A1; balance score off, gender off", "12 pupils added in name order, the highest score is not first");
        await using var env = await Placement.EnvAsync();
        var plan = await E.ReturnsAsync(() => env.Get<EnrollmentService>().AutoPlanAsync(Req(Ut.C6A1) with { BalanceScore = false, BalanceGender = false }));
        var names = Assert.Single(plan).Added.Select(a => a.FullName).ToList();
        Assert.Equal(names.Order(StringComparer.Ordinal), names);
        Assert.Equal(12, names.Count);
    }

    [UtFact("UTC074", A, "Không chọn lớp nào → 400")]
    public async Task UTC074()
    {
        E.Case(Placement.Pre, "classes = []", "400 \"Chọn ít nhất một lớp để chia.\"");
        await using var env = await Placement.EnvAsync();
        await Fails(env, Req(), "Chọn ít nhất một lớp để chia.");
    }

    [UtFact("UTC075", A, "Chọn lẫn lớp khối 7 → 400")]
    public async Task UTC075()
    {
        E.Case(Placement.Pre, "grade = 6, classes = 6A1, 7A1", "400 \"Chỉ chọn lớp khối 6 của phân hiệu và năm học đang xem.\"");
        await using var env = await Placement.EnvAsync();
        await Fails(env, Req(Ut.C6A1, Ut.C7A1), "Chỉ chọn lớp khối 6 của phân hiệu và năm học đang xem.");
    }

    [UtFact("UTC076", A, "Lớp đã ngừng hoạt động → 400 nêu tên lớp")]
    public async Task UTC076()
    {
        E.Case(Placement.Pre + " / 6A2 is inactive", "classes = 6A1, 6A2", "400 \"Lớp 6A2 đã ngừng hoạt động. Bỏ lớp này khỏi danh sách.\"");
        await using var env = await Placement.EnvAsync();
        await env.ArrangeAsync(async db => (await db.Class.FirstAsync(c => c.ClassId == Ut.C6A2)).IsActive = false);
        await Fails(env, Req(Ut.C6A1, Ut.C6A2), "Lớp 6A2 đã ngừng hoạt động. Bỏ lớp này khỏi danh sách.");
    }

    [UtFact("UTC077", B, "Không còn em nào chờ → 400")]
    public async Task UTC077()
    {
        E.Case("Caller = landtcb100003 (Đinh Thùy Lan) / No grade 6 pupil is waiting at PH1", "classes = 6A1", "400 \"Không còn học sinh khối 6 nào chờ xếp lớp ở phân hiệu này.\"");
        await using var env = await Placement.EnvAsync();
        await env.ArrangeAsync(async db =>
        {
            foreach (var s in await db.StudentProfile.Where(s => s.PendingCampusId == Ut.PH1).ToListAsync()) (s.PendingCampusId, s.PendingGradeLevel) = (null, null);
        });
        await Fails(env, Req(Ut.C6A1), "Không còn học sinh khối 6 nào chờ xếp lớp ở phân hiệu này.");
    }

    [UtFact("UTC078", A, "Giáo viên chia lớp → 403")]
    public async Task UTC078()
    {
        E.Case("Caller = kientdcb100005 (Trần Đức Kiên, Teacher)", "classes = 6A1", "403 \"Chỉ hiệu phó đang phụ trách phân hiệu này...\"");
        await using var env = await Placement.EnvAsync(Ut.Kien);
        await Fails(env, Req(Ut.C6A1), "Chỉ hiệu phó đang phụ trách phân hiệu này...", 403);
    }
}

[Trait("Module", "SCH")]
[Trait("Function", "EnrollmentService.WaitingCountsAsync")]
public class F12_EnrollmentService_WaitingCountsAsync(ITestOutputHelper output) : UtTest(output)
{
    [UtFact("UTC079", N, "Hiệu phó PH1 → chỉ thấy số chờ của PH1")]
    public async Task UTC079()
    {
        E.Case(Placement.Pre, "year = 2026-2027", "1 row: PH1, grade 6, 12 pupils");
        await using var env = await Placement.EnvAsync();
        var r = Assert.Single(await E.ReturnsAsync(() => env.Get<EnrollmentService>().WaitingCountsAsync(Ut.Year)));
        Assert.Equal(new WaitingCountDto(Ut.PH1, 6, 12), r);
    }

    [UtFact("UTC080", N, "Hiệu trưởng → thấy cả hai phân hiệu")]
    public async Task UTC080()
    {
        E.Case("Caller = trungpccb100002 (Phạm Công Trung, Principal) / 12 pupils waiting at PH1, 6 at PH2", "year = 2026-2027", "PH1: 12, PH2: 6");
        await using var env = await Placement.EnvAsync(Ut.Trung);
        var r = await E.ReturnsAsync(() => env.Get<EnrollmentService>().WaitingCountsAsync(Ut.Year));
        Assert.Equal([(Ut.PH1, 12), (Ut.PH2, 6)], r.OrderBy(x => x.CampusId).Select(x => (x.CampusId, x.Count)));
    }
}

[Trait("Module", "SCH")]
[Trait("Function", "EnrollmentService.BoardAsync")]
public class F13_EnrollmentService_BoardAsync(ITestOutputHelper output) : UtTest(output)
{
    [UtFact("UTC081", N, "Bảng chia lớp khối 6 PH1 → hai lớp và danh sách chờ theo điểm giảm dần")]
    public async Task UTC081()
    {
        E.Case(Placement.Pre, "year = 2026-2027, campus = PH1, grade = 6", "Classes 6A1, 6A2 with 5 pupils each; 12 waiting, Hoàng Bảo Ngọc (28.5) first");
        await using var env = await Placement.EnvAsync();
        var r = await E.ReturnsAsync(() => env.Get<EnrollmentService>().BoardAsync(Ut.Year, Ut.PH1, 6));
        Assert.Equal([("6A1", 5), ("6A2", 5)], r.Classes.Select(c => (c.ClassName, c.Existing)));
        Assert.All(r.Classes, c => Assert.Equal(c.Existing, c.Male + c.Female));
        Assert.Equal("Hoàng Bảo Ngọc", r.Waiting[0].FullName);
        Assert.Equal(r.Waiting.Select(w => w.EntranceScore).OrderByDescending(x => x), r.Waiting.Select(w => w.EntranceScore));
    }

    [UtFact("UTC082", N, "Em ở lại lớp → đánh dấu Retained trên bảng")]
    public async Task UTC082()
    {
        E.Case(Placement.Pre + " / Lê Hoàng Nam's latest year result is Retained", "grade = 6, campus = PH1", "Retained = true for Lê Hoàng Nam only");
        await using var env = await Placement.EnvAsync();
        var nam = await Placement.PupilAsync(env, "Lê Hoàng Nam");
        await env.ArrangeAsync(async db =>
        {
            var cls = await db.Class.FirstAsync(c => c.AcademicYearId == Ut.PastYear);
            db.YearResult.Add(new YearResult
            {
                StudentId = nam, AcademicYearId = Ut.PastYear, ClassId = cls.ClassId, AcademicLevel = Grading.Fail, Conduct = Grading.Good,
                Outcome = Grading.Retained, CreatedAt = UtArrange.Created,
            });
        });
        var r = await E.ReturnsAsync(() => env.Get<EnrollmentService>().BoardAsync(Ut.Year, Ut.PH1, 6));
        Assert.Equal(nam, r.Waiting.Single(w => w.Retained).StudentId);
    }

    [UtFact("UTC083", A, "Năm học không tồn tại → 404")]
    public async Task UTC083()
    {
        E.Case(Placement.Pre, "year = 999", "404 \"Không tìm thấy năm học.\"");
        await using var env = await Placement.EnvAsync();
        await E.ThrowsAsync(404, "Không tìm thấy năm học.", () => env.Get<EnrollmentService>().BoardAsync(999, Ut.PH1, 6));
    }
}

[Trait("Module", "SCH")]
[Trait("Function", "EnrollmentService.ApplyPlacementAsync")]
public class F14_EnrollmentService_ApplyPlacementAsync(ITestOutputHelper output) : UtTest(output)
{
    private static Task<int> Apply(UtEnv env, DateOnly start, params PlacementItem[] items) =>
        env.Get<EnrollmentService>().ApplyPlacementAsync(new PlacementApplyRequest([.. items], start));

    [UtFact("UTC084", N, "Xác nhận chia 2 em vào 2 lớp → ghi danh, ra khỏi danh sách chờ")]
    public async Task UTC084()
    {
        E.Case(Placement.Pre, "Hoàng Bảo Ngọc → 6A1, Lê Hoàng Nam → 6A2, start = 16/11/2026", "Return 2; both enrolled from 16/11/2026 and no longer waiting");
        await using var env = await Placement.EnvAsync();
        var (ngoc, nam) = (await Placement.PupilAsync(env, "Hoàng Bảo Ngọc"), await Placement.PupilAsync(env, "Lê Hoàng Nam"));
        Assert.Equal(2, await E.ReturnsAsync(() => Apply(env, Placement.Today, new(ngoc, Ut.C6A1), new(nam, Ut.C6A2))));
        Assert.Equal((Ut.C6A1, Placement.Today), (await Placement.EnrollmentsAsync(env, ngoc)).Select(e => (e.ClassId, e.StartDate)).Single());
        Assert.Equal(Ut.C6A2, Assert.Single(await Placement.EnrollmentsAsync(env, nam)).ClassId);
        Assert.Null((await Placement.ProfileAsync(env, ngoc)).PendingGradeLevel);
    }

    [UtFact("UTC085", B, "Danh sách rỗng → 400")]
    public async Task UTC085()
    {
        E.Case(Placement.Pre, "items = []", "400 \"Chưa có học sinh nào để xếp lớp.\"");
        await using var env = await Placement.EnvAsync();
        await E.ThrowsAsync(400, "Chưa có học sinh nào để xếp lớp.", () => Apply(env, Placement.Today));
    }

    [UtFact("UTC086", A, "Một em xuất hiện hai lần → 400")]
    public async Task UTC086()
    {
        E.Case(Placement.Pre, "Lê Hoàng Nam → 6A1 and Lê Hoàng Nam → 6A2", "400 \"Một học sinh xuất hiện hai lần trong danh sách chia lớp.\"; nobody enrolled");
        await using var env = await Placement.EnvAsync();
        var nam = await Placement.PupilAsync(env, "Lê Hoàng Nam");
        await E.ThrowsAsync(400, "Một học sinh xuất hiện hai lần trong danh sách chia lớp.", () => Apply(env, Placement.Today, new(nam, Ut.C6A1), new(nam, Ut.C6A2)));
        Assert.Empty(await Placement.EnrollmentsAsync(env, nam));
    }

    [UtFact("UTC087", A, "Em chờ khối 6 xếp vào lớp 7A1 → 400")]
    public async Task UTC087()
    {
        E.Case(Placement.Pre, "Lê Hoàng Nam (waiting for grade 6) → 7A1", "400 \"Lê Hoàng Nam đang chờ xếp lớp khối 6 nên không xếp vào lớp 7A1 được.\"");
        await using var env = await Placement.EnvAsync();
        var nam = await Placement.PupilAsync(env, "Lê Hoàng Nam");
        await E.ThrowsAsync(400, "Lê Hoàng Nam đang chờ xếp lớp khối 6 nên không xếp vào lớp 7A1 được.", () => Apply(env, Placement.Today, new PlacementItem(nam, Ut.C7A1)));
    }

    [UtFact("UTC088", B, "Ngày hiệu lực ngay sau ngày cuối năm học → 400")]
    public async Task UTC088()
    {
        E.Case(Placement.Pre, "Lê Hoàng Nam → 6A1, start = 01/06/2027", "400 \"Ngày hiệu lực phải nằm trong năm học 2026-2027 (05/09/2026 – 31/05/2027).\"");
        await using var env = await Placement.EnvAsync();
        var nam = await Placement.PupilAsync(env, "Lê Hoàng Nam");
        await E.ThrowsAsync(400, "Ngày hiệu lực phải nằm trong năm học 2026-2027 (05/09/2026 – 31/05/2027).",
            () => Apply(env, Ut.YearEnd.AddDays(1), new PlacementItem(nam, Ut.C6A1)));
    }

    [UtSqlFact("UTC089", A, "Lớp thứ hai ngoài quyền → 403 và em của lớp thứ nhất cũng không được ghi")]
    public async Task UTC089()
    {
        E.Case(Placement.Pre + " / SQL Server", "Hoàng Bảo Ngọc → 6A1 (PH1), Lê Hoàng Nam → 6A3 (PH2)", "403; the whole placement is rolled back, Hoàng Bảo Ngọc is not enrolled either");
        await using var env = await UtEnv.CreateSqlServerAsync();
        env.As(Ut.Lan);
        var (ngoc, nam) = (await Placement.PupilAsync(env, "Hoàng Bảo Ngọc"), await Placement.PupilAsync(env, "Lê Hoàng Nam"));
        await E.ThrowsAsync(403, "Chỉ hiệu phó đang phụ trách phân hiệu này...", () => Apply(env, Placement.Today, new(ngoc, Ut.C6A1), new(nam, Ut.C6A3)));
        Assert.Empty(await Placement.EnrollmentsAsync(env, ngoc));
        Assert.Empty(await Placement.EnrollmentsAsync(env, nam));
    }
}

[Trait("Module", "SCH")]
[Trait("Function", "EnrollmentService.CloseAsync")]
public class F15_EnrollmentService_CloseAsync(ITestOutputHelper output) : UtTest(output)
{
    private static async Task<int> IdAsync(UtEnv env, int studentId, int classId) =>
        (await Placement.EnrollmentsAsync(env, studentId)).Single(e => e.ClassId == classId).EnrollmentId;

    private static Task Close(UtEnv env, int id, string reason) => env.Get<EnrollmentService>().CloseAsync(id, new CloseEnrollmentRequest(reason));

    [UtFact("UTC090", N, "Rời lớp giữa năm → đóng ghi danh hôm nay, vào danh sách chờ đúng khối và phân hiệu")]
    public async Task UTC090()
    {
        E.Case("Caller = landtcb100003 (Đinh Thùy Lan) / Đặng Khánh Quỳnh is in 6A1", "reason = ClassTransfer", "End date = 16/11/2026; pending grade 6 at PH1; status Studying");
        await using var env = await Placement.EnvAsync();
        await E.SucceedsAsync(async () => await Close(env, await IdAsync(env, Ut.Quynh, Ut.C6A1), EnrollmentCloseReasons.ClassTransfer));
        Assert.Equal(Placement.Today, Assert.Single(await Placement.EnrollmentsAsync(env, Ut.Quynh)).EndDate);
        var p = await Placement.ProfileAsync(env, Ut.Quynh);
        Assert.Equal(("Studying", (byte?)6, (int?)Ut.PH1), (p.Status, p.PendingGradeLevel, p.PendingCampusId));
    }

    [UtFact("UTC091", N, "Chuyển trường → hồ sơ Transferred, khóa tài khoản và thu hồi phiên")]
    public async Task UTC091()
    {
        E.Case("Caller = landtcb100003 (Đinh Thùy Lan) / Đặng Khánh Quỳnh is in 6A1 and is signed in", "reason = SchoolTransfer",
            "Status Transferred, left 16/11/2026; account Locked; sessions revoked; not in the waiting list");
        await using var env = await Placement.EnvAsync();
        await env.ArrangeAsync(db => db.Session(Ut.Quynh, UtEnv.SeedAt));
        await E.SucceedsAsync(async () => await Close(env, await IdAsync(env, Ut.Quynh, Ut.C6A1), EnrollmentCloseReasons.SchoolTransfer));
        var p = await Placement.ProfileAsync(env, Ut.Quynh);
        Assert.Equal(("Transferred", (DateOnly?)Placement.Today, (byte?)null), (p.Status, p.LeftDate, p.PendingGradeLevel));
        await using var db = env.NewDb();
        Assert.Equal(AccountStatuses.Locked, (await db.Account.SingleAsync(a => a.AccountId == Ut.Quynh)).Status);
        Assert.False(await db.AccountSession.AnyAsync(s => s.AccountId == Ut.Quynh && s.RevokedAt == null));
    }

    [UtFact("UTC092", N, "Hủy lịch chuyển lớp chưa tới ngày → mở lại lớp cũ")]
    public async Task UTC092()
    {
        E.Case("Caller = landtcb100003 (Đinh Thùy Lan) / Đặng Khánh Quỳnh: 6A1 until 30/11/2026, transfer to 6A2 from 01/12/2026",
            "enrollment = 6A2, reason = ClassTransfer", "The 6A2 enrollment is removed; 6A1 is open again");
        await using var env = await Placement.EnvAsync();
        await env.ArrangeAsync(async db =>
        {
            var old = await db.Enrollment.SingleAsync(e => e.StudentId == Ut.Quynh);
            (old.EndDate, old.Reason) = (Placement.Dec1.AddDays(-1), EnrollmentCloseReasons.ClassTransfer);
            db.Enroll(Ut.Quynh, Ut.C6A2, Placement.Dec1);
        });
        await E.SucceedsAsync(async () => await Close(env, await IdAsync(env, Ut.Quynh, Ut.C6A2), EnrollmentCloseReasons.ClassTransfer));
        var left = Assert.Single(await Placement.EnrollmentsAsync(env, Ut.Quynh));
        Assert.Equal((Ut.C6A1, (DateOnly?)null, (string?)null), (left.ClassId, left.EndDate, left.Reason));
    }

    [UtFact("UTC093", B, "Rời lớp khi chưa tới ngày vào lớp → bỏ ghi danh, quay lại danh sách chờ")]
    public async Task UTC093()
    {
        E.Case("Caller = landtcb100003 (Đinh Thùy Lan) / Lê Hoàng Nam is enrolled in 6A1 from 17/11/2026 (tomorrow)", "reason = ClassTransfer",
            "No enrollment left; pending grade 6 at PH1");
        await using var env = await Placement.EnvAsync();
        var nam = await Placement.PupilAsync(env, "Lê Hoàng Nam");
        await env.ArrangeAsync(async db =>
        {
            var s = await db.StudentProfile.SingleAsync(x => x.StudentId == nam);
            (s.PendingGradeLevel, s.PendingCampusId) = (null, null);
            db.Enroll(nam, Ut.C6A1, Placement.Today.AddDays(1));
        });
        await E.SucceedsAsync(async () => await Close(env, await IdAsync(env, nam, Ut.C6A1), EnrollmentCloseReasons.ClassTransfer));
        Assert.Empty(await Placement.EnrollmentsAsync(env, nam));
        var p = await Placement.ProfileAsync(env, nam);
        Assert.Equal(((byte?)6, (int?)Ut.PH1), (p.PendingGradeLevel, p.PendingCampusId));
    }

    [UtFact("UTC094", A, "Cho tốt nghiệp học sinh lớp 6 → 400")]
    public async Task UTC094()
    {
        E.Case("Caller = landtcb100003 (Đinh Thùy Lan) / Đặng Khánh Quỳnh is in 6A1", "reason = Graduated", "400 \"Lớp 6A1 chưa phải khối cuối cấp nên không cho tốt nghiệp được...\"");
        await using var env = await Placement.EnvAsync();
        var id = await IdAsync(env, Ut.Quynh, Ut.C6A1);
        await E.ThrowsAsync(400, "Lớp 6A1 chưa phải khối cuối cấp nên không cho tốt nghiệp được...", () => Close(env, id, EnrollmentCloseReasons.Graduated));
    }

    [UtFact("UTC095", A, "Học sinh đã rời lớp từ trước → 400")]
    public async Task UTC095()
    {
        E.Case("Caller = landtcb100003 (Đinh Thùy Lan) / Đặng Khánh Quỳnh left 6A1 on 10/11/2026", "reason = SchoolTransfer", "400 \"Học sinh này đã rời lớp từ trước.\"");
        await using var env = await Placement.EnvAsync();
        await env.ArrangeAsync(async db => (await db.Enrollment.SingleAsync(e => e.StudentId == Ut.Quynh)).EndDate = new DateOnly(2026, 11, 10));
        var id = await IdAsync(env, Ut.Quynh, Ut.C6A1);
        await E.ThrowsAsync(400, "Học sinh này đã rời lớp từ trước.", () => Close(env, id, EnrollmentCloseReasons.SchoolTransfer));
    }

    [UtFact("UTC096", A, "Lý do lạ → 400")]
    public async Task UTC096()
    {
        E.Case("Caller = landtcb100003 (Đinh Thùy Lan) / Đặng Khánh Quỳnh is in 6A1", "reason = \"Other\"", "400 \"Chọn lý do rời lớp: chuyển lớp, chuyển trường hoặc tốt nghiệp.\"");
        await using var env = await Placement.EnvAsync();
        var id = await IdAsync(env, Ut.Quynh, Ut.C6A1);
        await E.ThrowsAsync(400, "Chọn lý do rời lớp: chuyển lớp, chuyển trường hoặc tốt nghiệp.", () => Close(env, id, "Other"));
    }
}

[Trait("Module", "SCH")]
[Trait("Function", "CalendarService.SetGradeWindowAsync")]
public class F16_CalendarService_SetGradeWindowAsync(ITestOutputHelper output) : UtTest(output)
{
    private const string Pre = "Caller = trungpccb100002 (Phạm Công Trung, Principal) / Semester 1 of 2026-2027: 05/09/2026 – 15/01/2027";

    private async Task Saves(DateOnly? from, DateOnly? until, string expected)
    {
        E.Case(Pre, $"from = {from?.ToString("dd/MM/yyyy") ?? "null"}, until = {until?.ToString("dd/MM/yyyy") ?? "null"}", expected);
        await using var env = await Placement.EnvAsync(Ut.Trung);
        var r = await E.ReturnsAsync(() => env.Get<CalendarService>().SetGradeWindowAsync(Ut.Year, Ut.Semester1, new GradeWindowRequest(from, until)));
        var s = r.Semesters.Single(x => x.SemesterId == Ut.Semester1);
        Assert.Equal((from, until), (s.GradeEntryFrom, s.GradeEntryUntil));
        await using var db = env.NewDb();
        Assert.Equal(until, (await db.Semester.SingleAsync(x => x.SemesterId == Ut.Semester1)).GradeEntryUntil);
    }

    private async Task Fails(DateOnly? from, DateOnly? until, string message, int yearId = Ut.Year, int? semesterId = Ut.Semester1, int status = 400)
    {
        E.Case(Pre, $"year = {yearId}, from = {from?.ToString("dd/MM/yyyy") ?? "null"}, until = {until?.ToString("dd/MM/yyyy") ?? "null"}", $"{status} \"{message}\"");
        await using var env = await Placement.EnvAsync(Ut.Trung);
        await using var db = env.NewDb();
        var id = semesterId ?? (await db.Semester.FirstAsync(s => s.AcademicYearId == yearId)).SemesterId;
        await E.ThrowsAsync(status, message, () => env.Get<CalendarService>().SetGradeWindowAsync(yearId, id, new GradeWindowRequest(from, until)));
    }

    [UtFact("UTC097", N, "Đặt thời hạn 01/12 – 20/01 → lưu")]
    public Task UTC097() => Saves(new(2026, 12, 1), new(2027, 1, 20), "Grade window saved: 01/12/2026 – 20/01/2027");

    [UtFact("UTC098", N, "Để trống cả hai ngày → trở về mặc định theo học kỳ")]
    public Task UTC098() => Saves(null, null, "Grade window cleared (follows the semester dates)");

    [UtFact("UTC099", B, "Từ đúng ngày đầu học kỳ, đến đúng 30 ngày sau ngày cuối → lưu")]
    public Task UTC099() => Saves(new(2026, 9, 5), new(2027, 2, 14), "Grade window saved: 05/09/2026 – 14/02/2027");

    [UtFact("UTC100", B, "Kết thúc 31 ngày sau ngày cuối học kỳ → 400")]
    public Task UTC100() => Fails(new(2026, 12, 1), new(2027, 2, 15), "Thời hạn nhập điểm kết thúc muộn nhất 30 ngày sau ngày cuối ... (14/02/2027).");

    [UtFact("UTC101", B, "Bắt đầu trước ngày đầu học kỳ một ngày → 400")]
    public Task UTC101() => Fails(new(2026, 9, 4), new(2027, 1, 20), "Thời hạn nhập điểm bắt đầu từ ngày đầu ... (05/09/2026) trở đi.");

    [UtFact("UTC102", A, "Ngày kết thúc trước ngày bắt đầu → 400")]
    public Task UTC102() => Fails(new(2026, 12, 10), new(2026, 12, 9), "Ngày kết thúc nhập điểm phải từ ngày bắt đầu trở đi.");

    [UtFact("UTC103", A, "Chỉ nhập một ngày → 400")]
    public Task UTC103() => Fails(new(2026, 12, 1), null, "Nhập đủ ngày bắt đầu và ngày kết thúc, hoặc để trống cả hai.");

    [UtFact("UTC104", A, "Năm học đã duyệt kết quả → 400")]
    public Task UTC104() => Fails(null, null, "Năm học 2025-2026 đã duyệt kết quả nên không đổi thời hạn nhập điểm được.", Ut.PastYear, semesterId: null);

    [UtFact("UTC105", A, "Học kỳ không thuộc năm học → 404")]
    public Task UTC105() => Fails(null, null, "Không tìm thấy học kỳ.", Ut.NextYear, status: 404);
}

[Trait("Module", "SCH")]
[Trait("Function", "CalendarService.UpdateYearAsync")]
public class F17_CalendarService_UpdateYearAsync(ITestOutputHelper output) : UtTest(output)
{
    private const string Pre = "Caller = admin123 (School Admin) / 2026-2027: 05/09/2026 – 31/05/2027; 2027-2028: 05/09/2027 – 31/05/2028";
    private static readonly DateOnly NextStart = new(2027, 9, 5), NextEnd = new(2028, 5, 31);

    private static Task Update(UtEnv env, int id, string name, DateOnly start, DateOnly end) =>
        env.Get<CalendarService>().UpdateYearAsync(id, new AcademicYearRequest(name, start, end));

    private async Task Fails(string input, string message, int id, string name, DateOnly start, DateOnly end, Func<MSMS.Api.Data.MsmsDbContext, Task>? arrange = null,
        string? pre = null, int status = 400)
    {
        E.Case(pre is null ? Pre : $"{Pre} / {pre}", input, $"{status} \"{message}\"");
        await using var env = await Placement.EnvAsync(Ut.Admin);
        if (arrange is not null) await env.ArrangeAsync(arrange);
        await E.ThrowsAsync(status, message, () => Update(env, id, name, start, end));
    }

    /// <summary>Lớp của năm học sau có em Quỳnh được ghi danh từ <paramref name="start"/>; học kỳ 1 năm sau lùi tới 10/09/2027 để dời được khai giảng.</summary>
    private static async Task NextYearClassAsync(MSMS.Api.Data.MsmsDbContext db, DateOnly start, DateOnly? end = null)
    {
        var cls = db.NewClass("7A1", 7, yearId: Ut.NextYear);
        db.Enrollment.Add(new Enrollment { StudentId = Ut.Quynh, Class = cls, StartDate = start, EndDate = end, CreatedAt = UtArrange.Created });
        (await db.Semester.SingleAsync(s => s.AcademicYearId == Ut.NextYear && s.SemesterNo == 1)).StartDate = new DateOnly(2027, 9, 10);
    }

    [UtFact("UTC106", N, "Kéo dài năm học tới 15/06 → chủ nhiệm kết thúc cuối năm đi theo ngày mới")]
    public async Task UTC106()
    {
        E.Case(Pre + " / Homeroom of 6A1 (Trần Đức Kiên) ends on 31/05/2027; homeroom of 6A2 ended early on 10/11/2026", "2026-2027: 05/09/2026 – 15/06/2027",
            "Year saved; homeroom of 6A1 ends on 15/06/2027; homeroom of 6A2 unchanged");
        await using var env = await Placement.EnvAsync(Ut.Admin);
        await env.ArrangeAsync(async db => (await db.HomeroomAssignment.SingleAsync(h => h.ClassId == Ut.C6A2)).EndDate = new DateOnly(2026, 11, 10));
        await E.SucceedsAsync(() => Update(env, Ut.Year, "2026-2027", Ut.YearStart, new DateOnly(2027, 6, 15)));
        await using var db = env.NewDb();
        Assert.Equal(new DateOnly(2027, 6, 15), (await db.AcademicYear.SingleAsync(y => y.AcademicYearId == Ut.Year)).EndDate);
        Assert.Equal(new DateOnly(2027, 6, 15), (await db.HomeroomAssignment.SingleAsync(h => h.ClassId == Ut.C6A1)).EndDate);
        Assert.Equal(new DateOnly(2026, 11, 10), (await db.HomeroomAssignment.SingleAsync(h => h.ClassId == Ut.C6A2)).EndDate);
    }

    [UtFact("UTC107", N, "Dời khai giảng năm chưa bắt đầu → ghi danh từ ngày khai giảng cũ đi theo ngày mới")]
    public async Task UTC107()
    {
        E.Case(Pre + " / Đặng Khánh Quỳnh is enrolled in 7A1 of 2027-2028 from 05/09/2027", "2027-2028: 10/09/2027 – 31/05/2028", "The enrollment starts on 10/09/2027");
        await using var env = await Placement.EnvAsync(Ut.Admin);
        await env.ArrangeAsync(db => NextYearClassAsync(db, NextStart));
        await E.SucceedsAsync(() => Update(env, Ut.NextYear, "2027-2028", new DateOnly(2027, 9, 10), NextEnd));
        Assert.Equal(new DateOnly(2027, 9, 10), (await Placement.EnrollmentsAsync(env, Ut.Quynh)).Last().StartDate);
    }

    [UtFact("UTC108", A, "Có lịch chuyển lớp kết thúc trước ngày khai giảng mới → 400")]
    public Task UTC108() => Fails("2027-2028: 10/09/2027 – 31/05/2028", "Có lịch chuyển lớp kết thúc trước ngày bắt đầu mới...", Ut.NextYear, "2027-2028",
        new(2027, 9, 10), NextEnd, db => NextYearClassAsync(db, NextStart, new DateOnly(2027, 9, 8)), "Đặng Khánh Quỳnh leaves 7A1 of 2027-2028 on 08/09/2027");

    [UtFact("UTC109", A, "Có chủ nhiệm hẹn bắt đầu sau ngày kết thúc mới → 400")]
    public Task UTC109() => Fails("2026-2027: 05/09/2026 – 15/05/2027", "Có chủ nhiệm được hẹn bắt đầu ngày 20/05/2027, sau ngày kết thúc năm học mới...", Ut.Year, "2026-2027",
        Ut.YearStart, new(2027, 5, 15), async db =>
        {
            (await db.Semester.SingleAsync(s => s.SemesterId == Ut.Semester2)).EndDate = new DateOnly(2027, 5, 10);
            (await db.HomeroomAssignment.SingleAsync(h => h.ClassId == Ut.C6A1)).StartDate = new DateOnly(2027, 5, 20);
        }, "Semester 2 ends on 10/05/2027; a homeroom starts on 20/05/2027");

    [UtFact("UTC110", A, "Ngày nghỉ đã khai nằm ngoài khoảng mới → 400 nêu ngày sớm nhất")]
    public Task UTC110() => Fails("2026-2027: 05/09/2026 – 15/04/2027", "Có 2 ngày nghỉ đã khai nằm ngoài khoảng năm học mới (sớm nhất 16/04/2027)...", Ut.Year, "2026-2027",
        Ut.YearStart, new(2027, 4, 15), pre: "Holidays on 16/04/2027 and 30/04/2027");

    [UtFact("UTC111", A, "Học kỳ 2 rơi ra ngoài khoảng mới → 400")]
    public Task UTC111() => Fails("2026-2027: 05/09/2026 – 30/05/2027", "... đang nằm ngoài khoảng năm học mới. Sửa học kỳ trước hoặc chọn khoảng rộng hơn.", Ut.Year, "2026-2027",
        Ut.YearStart, new(2027, 5, 30), pre: "Semester 2 ends on 31/05/2027");

    [UtFact("UTC112", A, "Chồng ngày với năm học kế tiếp → 400")]
    public Task UTC112() => Fails("2026-2027: 05/09/2026 – 05/09/2027", "Khoảng thời gian này chồng với năm học 2027-2028...", Ut.Year, "2026-2027", Ut.YearStart, NextStart);

    [UtFact("UTC113", A, "Đặt trùng tên năm học khác → 400")]
    public Task UTC113() => Fails("2026-2027 renamed to \"2027-2028\"", "Năm học \"2027-2028\" đã có. Chọn tên khác.", Ut.Year, "2027-2028", Ut.YearStart, Ut.YearEnd);

    [UtFact("UTC114", B, "Ngày kết thúc bằng ngày bắt đầu → 400")]
    public Task UTC114() => Fails("2026-2027: 05/09/2026 – 05/09/2026", "Ngày kết thúc phải sau ngày bắt đầu năm học.", Ut.Year, "2026-2027", Ut.YearStart, Ut.YearStart);

    [UtFact("UTC115", B, "Năm học dài quá 13 tháng một ngày → 400")]
    public Task UTC115() => Fails("2027-2028: 05/09/2027 – 06/10/2028", "Năm học dài tối đa 13 tháng...", Ut.NextYear, "2027-2028", NextStart, new(2028, 10, 6));

    [UtFact("UTC116", A, "Năm học không tồn tại → 404")]
    public Task UTC116() => Fails("yearId = 999", "Không tìm thấy năm học.", 999, "2030-2031", new(2030, 9, 5), new(2031, 5, 31), status: 404);
}

[Trait("Module", "SCH")]
[Trait("Function", "CalendarService.SetCurrentYearAsync")]
public class F18_CalendarService_SetCurrentYearAsync(ITestOutputHelper output) : UtTest(output)
{
    private const string Pre = "Caller = admin123 (School Admin) / 2026-2027 is the current year, ends on 31/05/2027 and already has lessons";

    [UtFact("UTC117", A, "Năm hiện hành đang diễn ra, đã có tiết học → 400")]
    public async Task UTC117()
    {
        E.Case(Pre + " / today = 16/11/2026", "year = 2027-2028", "400 \"Năm học 2026-2027 đang diễn ra nên chưa đổi năm học hiện hành được. Đổi sau ngày 31/05/2027.\"");
        await using var env = await Placement.EnvAsync(Ut.Admin);
        await E.ThrowsAsync(400, "Năm học 2026-2027 đang diễn ra nên chưa đổi năm học hiện hành được. Đổi sau ngày 31/05/2027.",
            () => env.Get<CalendarService>().SetCurrentYearAsync(Ut.NextYear));
    }

    [UtFact("UTC118", B, "Ngày đầu tiên sau năm học cũ → đổi được, chỉ một năm hiện hành")]
    public async Task UTC118()
    {
        E.Case(Pre + " / today = 01/06/2027", "year = 2027-2028", "2027-2028 is the only current year");
        await using var env = await Placement.EnvAsync(Ut.Admin);
        env.Clock.Now = new DateTime(2027, 6, 1, 8, 0, 0);
        await E.SucceedsAsync(() => env.Get<CalendarService>().SetCurrentYearAsync(Ut.NextYear));
        await using var db = env.NewDb();
        Assert.Equal(Ut.NextYear, (await db.AcademicYear.SingleAsync(y => y.IsCurrent)).AcademicYearId);
    }
}

[Trait("Module", "SCH")]
[Trait("Function", "CatalogService.UpdateSubjectAsync")]
public class F19_CatalogService_UpdateSubjectAsync(ITestOutputHelper output) : UtTest(output)
{
    private const string Pre = "Caller = admin123 (School Admin)";

    private async Task Fails(string input, string message, SubjectRequest r, string? pre = null, Action<MSMS.Api.Data.MsmsDbContext>? arrange = null, int id = Ut.Toan, int status = 400)
    {
        E.Case(pre is null ? Pre : $"{Pre} / {pre}", input, $"{status} \"{message}\"");
        await using var env = await Placement.EnvAsync(Ut.Admin);
        if (arrange is not null) await env.ArrangeAsync(arrange);
        await E.ThrowsAsync(status, message, () => env.Get<CatalogService>().UpdateSubjectAsync(id, r));
    }

    [UtFact("UTC119", N, "Sửa tên và viết tắt môn → lưu")]
    public async Task UTC119()
    {
        E.Case(Pre, "Tin học → name = \"Tin học ứng dụng\", abbreviation = \"THUD\", columns = 3", "Subject saved with the new values");
        await using var env = await Placement.EnvAsync(Ut.Admin);
        await E.SucceedsAsync(() => env.Get<CatalogService>().UpdateSubjectAsync(Ut.Tin, new SubjectRequest(Ut.DeptToanTin, "Tin học ứng dụng", "THUD", Grading.Score, 3)));
        await using var db = env.NewDb();
        var s = await db.Subject.SingleAsync(x => x.SubjectId == Ut.Tin);
        Assert.Equal(("Tin học ứng dụng", "THUD", (byte)3), (s.Name, s.Abbreviation, s.RegularScoreCount));
    }

    [UtFact("UTC120", A, "Môn đã có điểm đổi sang nhận xét → 400")]
    public Task UTC120() => Fails("Toán → assessment = Comment", "Môn Toán đã có điểm nên không đổi cách đánh giá được.",
        new SubjectRequest(Ut.DeptToanTin, "Toán", "TOAN", Grading.Comment, 4), "Toán already has scores");

    [UtFact("UTC121", A, "Giảm số cột khi cột thứ 4 đã có điểm → 400")]
    public Task UTC121() => Fails("Toán → columns = 3", "Môn Toán đã có điểm ở cột thường xuyên thứ 4 trở đi nên không giảm số cột được.",
        new SubjectRequest(Ut.DeptToanTin, "Toán", "TOAN", Grading.Score, 3), "Đặng Khánh Quỳnh has a score in regular column 4 of Toán",
        db =>
        {
            db.Score.RemoveRange(db.Score.Where(s => s.StudentId == Ut.Quynh && s.SubjectId == Ut.Toan && s.Kind == Grading.Regular && s.Seq == 4));
            db.Score.Add(new Score { StudentId = Ut.Quynh, SubjectId = Ut.Toan, SemesterId = Ut.Semester2, Kind = Grading.Regular, Seq = 4, Value = 8, UpdatedByPersonId = Ut.Kien, UpdatedAt = UtEnv.SeedAt });
        });

    [UtFact("UTC122", A, "Chuyển tổ khi môn đang được dạy trong năm → 400")]
    public Task UTC122() => Fails("Toán → department = Tổ Ngữ văn", "Môn Toán đang được dạy trong năm học chưa kết thúc nên chưa chuyển tổ được...",
        new SubjectRequest(Ut.DeptVan, "Toán", "TOAN", Grading.Score, 4), "Toán has lessons in 2026-2027");

    [UtFact("UTC123", A, "Trùng tên môn khác → 400")]
    public Task UTC123() => Fails("Toán → name = \"Ngữ văn\"", "Môn học \"Ngữ văn\" đã có. Chọn tên khác.", new SubjectRequest(Ut.DeptToanTin, "Ngữ văn", "TOAN", Grading.Score, 4));

    [UtFact("UTC124", B, "Số cột thường xuyên = 1 → 400")]
    public Task UTC124() => Fails("Toán → columns = 1", "Số cột đánh giá thường xuyên mỗi học kỳ từ 2 đến 4.", new SubjectRequest(Ut.DeptToanTin, "Toán", "TOAN", Grading.Score, 1));

    [UtFact("UTC125", A, "Môn không tồn tại → 404")]
    public Task UTC125() => Fails("subjectId = 999", "Không tìm thấy môn học.", new SubjectRequest(Ut.DeptToanTin, "Toán", "TOAN"), id: 999, status: 404);
}

[Trait("Module", "SCH")]
[Trait("Function", "PeriodSlotService.UpdateTimesAsync")]
public class F20_PeriodSlotService_UpdateTimesAsync(ITestOutputHelper output) : UtTest(output)
{
    private static readonly TimeOnly Start = new(13, 35), End = new(14, 18);

    [UtFact("UTC126", N, "Đổi giờ tiết → tiết sắp tới theo giờ mới, tiết hôm qua giữ giờ cũ")]
    public async Task UTC126()
    {
        E.Case("Caller = admin123 (School Admin) / Afternoon period 1 is 13:30–14:15; 6A1 has a lesson in it yesterday and tomorrow", "13:35 – 14:18",
            "Period saved; tomorrow's lesson is 13:35–14:18; yesterday's lesson keeps 13:30–14:15");
        await using var env = await Placement.EnvAsync(Ut.Admin);
        TeachingSession past = null!, next = null!;
        await env.ArrangeAsync(db =>
        {
            past = db.Lesson(Ut.C6A1, Ut.Toan, Ut.Kien, Placement.Today.AddDays(-1), Ut.Afternoon(1));
            next = db.Lesson(Ut.C6A1, Ut.Toan, Ut.Kien, Placement.Today.AddDays(1), Ut.Afternoon(1));
            foreach (var s in new[] { past, next }) (s.StartTime, s.EndTime) = (new TimeOnly(13, 30), new TimeOnly(14, 15));
        });
        await E.SucceedsAsync(() => env.Get<PeriodSlotService>().UpdateTimesAsync(Ut.Afternoon(1), new PeriodSlotTimesRequest(Start, End)));
        await using var db = env.NewDb();
        Assert.Equal(Start, (await db.PeriodSlot.SingleAsync(p => p.PeriodSlotId == Ut.Afternoon(1))).StartTime);
        Assert.Equal(Start, (await db.TeachingSession.SingleAsync(s => s.SessionId == next.SessionId)).StartTime);
        Assert.Equal(new TimeOnly(13, 30), (await db.TeachingSession.SingleAsync(s => s.SessionId == past.SessionId)).StartTime);
    }

    [UtFact("UTC127", A, "Khung giờ không tồn tại → 404")]
    public async Task UTC127()
    {
        E.Case("Caller = admin123 (School Admin)", "slotId = 999, 13:35 – 14:18", "404 \"Không tìm thấy khung giờ.\"");
        await using var env = await Placement.EnvAsync(Ut.Admin);
        await E.ThrowsAsync(404, "Không tìm thấy khung giờ.", () => env.Get<PeriodSlotService>().UpdateTimesAsync(999, new PeriodSlotTimesRequest(Start, End)));
    }
}

[Trait("Module", "SCH")]
[Trait("Function", "ClassService.UpdateAsync")]
public class F21_ClassService_UpdateAsync(ITestOutputHelper output) : UtTest(output)
{
    private async Task Fails(int classId, string name, byte grade, string message, string pre = "Caller = admin123 (School Admin)", Action<MSMS.Api.Data.MsmsDbContext>? arrange = null)
    {
        E.Case(pre, $"class = {classId}, name = \"{name}\", grade = {grade}", $"400 \"{message}\"");
        await using var env = await Placement.EnvAsync(Ut.Admin);
        if (arrange is not null) await env.ArrangeAsync(arrange);
        await E.ThrowsAsync(400, message, () => env.Get<ClassService>().UpdateAsync(classId, new ClassUpdateRequest(name, grade)));
    }

    [UtFact("UTC128", N, "Lớp khai nhầm khối, chưa có dữ liệu → đổi được khối và tên")]
    public async Task UTC128()
    {
        E.Case("Caller = admin123 (School Admin) / New class 6A9 with no lesson, score or assignment", "name = \"7A9\", grade = 7", "Class saved as 7A9, grade 7");
        await using var env = await Placement.EnvAsync(Ut.Admin);
        Class cls = null!;
        await env.ArrangeAsync(db => cls = db.NewClass("6A9", 6));
        await E.SucceedsAsync(() => env.Get<ClassService>().UpdateAsync(cls.ClassId, new ClassUpdateRequest("7A9", 7)));
        await using var db = env.NewDb();
        var saved = await db.Class.SingleAsync(c => c.ClassId == cls.ClassId);
        Assert.Equal(("7A9", (byte)7), (saved.Name, saved.GradeLevel));
    }

    [UtFact("UTC129", A, "Đổi khối lớp đã có tiết học → 400")]
    public Task UTC129() => Fails(Ut.C6A1, "6A1", 7, "Lớp 6A1 đã có tiết học nên không đổi khối được...", "Caller = admin123 (School Admin) / 6A1 has lessons");

    [UtFact("UTC130", A, "Đổi tên trùng lớp cùng phân hiệu → 400")]
    public Task UTC130() => Fails(Ut.C6A1, "6A2", 6, "Lớp \"6A2\" đã có trong cùng phân hiệu và năm học. Chọn tên khác.");
}

[Trait("Module", "SCH")]
[Trait("Function", "CampusService.SetActiveAsync")]
public class F22_CampusService_SetActiveAsync(ITestOutputHelper output) : UtTest(output)
{
    private async Task Fails(string pre, string message, Action<MSMS.Api.Data.MsmsDbContext>? arrange = null, int campus = Ut.PH2)
    {
        E.Case("Caller = admin123 (School Admin) / " + pre, $"campus = PH{campus}, isActive = false", $"400 \"{message}\"");
        await using var env = await Placement.EnvAsync(Ut.Admin);
        if (arrange is not null) await env.ArrangeAsync(arrange);
        await E.ThrowsAsync(400, message, () => env.Get<CampusService>().SetActiveAsync(campus, false));
    }

    [UtFact("UTC131", A, "Phân hiệu còn lớp đang hoạt động → 400 nêu số lớp")]
    public Task UTC131() => Fails("PH2 has active classes", "Phân hiệu còn ... lớp đang hoạt động. Ngừng hoạt động các lớp đó trước.");

    [UtFact("UTC132", A, "Không còn lớp nhưng còn 6 em chờ xếp lớp → 400")]
    public Task UTC132() => Fails("All classes of PH2 are inactive, 6 pupils are waiting at PH2", "Còn 6 học sinh chờ xếp lớp ở phân hiệu này...",
        db => { foreach (var c in db.Class.Where(c => c.CampusId == Ut.PH2)) c.IsActive = false; });

    [UtFact("UTC133", N, "Phân hiệu trống → ngừng hoạt động được")]
    public async Task UTC133()
    {
        E.Case("Caller = admin123 (School Admin) / Campus PH9 has no class and no waiting pupil", "campus = PH9, isActive = false", "PH9 is inactive");
        await using var env = await Placement.EnvAsync(Ut.Admin);
        Campus ph9 = null!;
        await env.ArrangeAsync(db => ph9 = db.NewCampus("PH9", "Phân hiệu 9"));
        await E.SucceedsAsync(() => env.Get<CampusService>().SetActiveAsync(ph9.CampusId, false));
        await using var db = env.NewDb();
        Assert.False((await db.Campus.SingleAsync(c => c.CampusId == ph9.CampusId)).IsActive);
    }
}
