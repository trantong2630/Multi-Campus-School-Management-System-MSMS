using ClosedXML.Excel;
using Microsoft.EntityFrameworkCore;
using MSMS.Api.Common.Audit;
using MSMS.Api.Common.Auth;
using MSMS.Api.Common.Notifications;
using MSMS.Api.Data;
using MSMS.Api.Data.Entities;
using MSMS.Api.Modules.Scd.Dtos;
using MSMS.Api.Modules.Scd.Services;
using MSMS.Tests.UnitTest.Infrastructure;
using Xunit.Abstractions;
using static MSMS.Tests.UnitTest.Infrastructure.UtType;

// Report-5.1 Unit Test, sheet SCD (bổ sung): file mẫu, import, bản Nháp, xem trước và phát hành thời khóa biểu, xem lịch, đơn nghỉ theo tổ.
// Clock 16/11/2026 09:00 (thứ Hai).
namespace MSMS.Tests.UnitTest.SCD;

[CollectionDefinition("UT-SQL SCD")]
public class ScdSqlCollection : ICollectionFixture<UtSqlDb>;

internal static class Tkb
{
    /// <summary>Thêm một bản Nháp của phân hiệu 1 gồm một lớp với các ô cho trước.</summary>
    public static async Task<int> DraftAsync(UtEnv env, int semesterId, int classId, params (int Day, int Slot, int Subject, int Teacher)[] cells)
    {
        TimetableVersion v = null!;
        await env.ArrangeAsync(db => { v = NewDraft(db, semesterId, [classId], cells.Select(c => (classId, c.Day, c.Slot, c.Subject, c.Teacher)).ToArray()); });
        return v.VersionId;
    }

    public static TimetableVersion NewDraft(MsmsDbContext db, int semesterId, int[] classIds, (int Class, int Day, int Slot, int Subject, int Teacher)[] cells)
    {
        var entries = cells.Select(c => new TimetableEntry { ClassId = c.Class, DayOfWeek = (byte)c.Day, PeriodSlotId = c.Slot, SubjectId = c.Subject, TeacherId = c.Teacher }).ToList();
        var v = new TimetableVersion
        {
            CampusId = Ut.PH1, SemesterId = semesterId, Status = "Draft", ImportedByPersonId = Ut.Lan, ImportedAt = UtEnv.SeedAt, TimetableEntry = entries,
            TimetableVersionClass = classIds.Select(id => new TimetableVersionClass { ClassId = id }).ToList(), ImportSnapshot = DraftSnapshot.Serialize(entries),
        };
        db.TimetableVersion.Add(v);
        return v;
    }

    /// <summary>Phiên bản đang chạy của phân hiệu 1, học kỳ 1.</summary>
    public static int Published(UtEnv env)
    {
        using var db = env.NewDb();
        return db.TimetableVersion.Where(v => v.CampusId == Ut.PH1 && v.SemesterId == Ut.Semester1 && v.Status == "Published").Max(v => v.VersionId);
    }
}

[Trait("Module", "SCD")]
[Trait("Function", "TimetableTemplateService.BuildAsync")]
public class F11_TimetableTemplateService_BuildAsync(ITestOutputHelper output) : UtTest(output)
{
    private async Task<IXLWorksheet> Builds(int semesterId, string expected)
    {
        E.Case(Scd.Vice + "; Semester 1 timetable is published, Semester 2 is not", $"campusId = 1, semesterId = {semesterId}", expected);
        await using var env = await Scd.EnvAsync(UtEnv.SeedAt, Ut.Lan);
        var f = await env.Get<TimetableTemplateService>().BuildAsync(Ut.PH1, semesterId);
        var ws = new XLWorkbook(new MemoryStream(f.FileContents)).Worksheet("01_TKB");
        E.Actual($"FileName = {f.FileDownloadName}; D7 = {ws.Cell(7, 4).GetString()}, D8 = \"{ws.Cell(8, 4).GetString()}\"");
        return ws;
    }

    private async Task Fails(int campusId, Func<MsmsDbContext, int> semester, string input, int status, string expected)
    {
        E.Case(Scd.Vice, input, $"{status} \"{expected}\"");
        await using var env = await Scd.EnvAsync(UtEnv.SeedAt, Ut.Lan);
        int id;
        await using (var db = env.NewDb()) id = semester(db);
        await E.ThrowsAsync(status, expected, () => env.Get<TimetableTemplateService>().BuildAsync(campusId, id));
    }

    [UtFact("UTC086", N, "Tải mẫu học kỳ 1 → 5 cột lớp, điền sẵn lịch đang chạy")]
    public async Task UTC086()
    {
        var ws = await Builds(Ut.Semester1, "Class columns 6A1, 6A2, 7A1, 8A1, 9A1; cells filled like TOAN-KIENTD01; 60 rows (6 days × 10 periods)");
        Assert.Equal(["6A1", "6A2", "7A1", "8A1", "9A1"], Enumerable.Range(4, 5).Select(c => ws.Cell(7, c).GetString()));
        Assert.Equal(15, Enumerable.Range(8, 60).Count(r => ws.Cell(r, 4).GetString().Contains('-')));
        Assert.Equal("1", ws.Cell(4, 2).GetString());
    }

    [UtFact("UTC087", N, "Tải mẫu học kỳ 2 chưa có lịch → ô lớp để trống")]
    public async Task UTC087()
    {
        var ws = await Builds(Ut.Semester2, "Class columns exist, all lesson cells are empty");
        Assert.Equal(0, Enumerable.Range(8, 60).Count(r => !ws.Cell(r, 4).IsEmpty()));
    }

    [UtFact("UTC088", A, "Hiệu phó tải mẫu phân hiệu khác → 403")]
    public Task UTC088() => Fails(Ut.PH2, _ => Ut.Semester1, "campusId = 2", 403, Scd.Locked);

    [UtFact("UTC089", A, "Học kỳ không tồn tại → 404")]
    public Task UTC089() => Fails(Ut.PH1, _ => 999, "semesterId = 999", 404, "Không tìm thấy học kỳ.");

    [UtFact("UTC090", B, "Năm học 2027-2028 chưa có lớp → 400")]
    public Task UTC090() => Fails(Ut.PH1, db => db.Semester.First(s => s.AcademicYearId == Ut.NextYear).SemesterId, "a semester of 2027-2028", 400, "... chưa có lớp nào trong năm học 2027-2028...");
}

[Trait("Module", "SCD")]
[Trait("Function", "TimetableImportService.ImportAsync")]
public class F12_TimetableImportService_ImportAsync(ITestOutputHelper output) : UtTest(output)
{
    private const string Pre = Scd.Vice + "; file = template of campus 1, Semester 1, filled with the running timetable";

    private async Task<TimetableImportResult> Imports(string input, string expected, Action<IXLWorksheet> edit, Func<UtEnv, Task>? arrange = null, Func<MsmsDbContext, TimetableImportResult, Task>? check = null)
    {
        E.Case(Pre, input, expected);
        await using var env = await Scd.EnvAsync(UtEnv.SeedAt, Ut.Lan);
        if (arrange is not null) await arrange(env);
        var r = await E.ReturnsAsync(() => RunAsync(env, edit));
        await using var db = env.NewDb();
        if (!r.Accepted) Assert.Equal(0, await db.TimetableVersion.CountAsync(v => v.Status == "Draft"));
        if (check is not null) await check(db, r);
        return r;
    }

    private static async Task<TimetableImportResult> RunAsync(UtEnv env, Action<IXLWorksheet> edit)
    {
        var f = await env.Get<TimetableTemplateService>().BuildAsync(Ut.PH1, Ut.Semester1);
        using var wb = new XLWorkbook(new MemoryStream(f.FileContents));
        edit(wb.Worksheet("01_TKB"));
        using var ms = new MemoryStream();
        wb.SaveAs(ms);
        ms.Position = 0;
        return await env.Get<TimetableImportService>().ImportAsync(ms, "tkb.xlsx");
    }

    private static void Rejects(TimetableImportResult r, params string[] reasons)
    {
        Assert.False(r.Accepted);
        foreach (var reason in reasons) Assert.Contains(r.Errors, e => e.Reason.Contains(reason));
    }

    [UtFact("UTC091", N, "Import lại file mẫu không sửa → tạo bản Nháp 75 ô, 5 lớp")]
    public Task UTC091() => Imports("unchanged file", "Accepted = True, EntryCount = 75; one Draft version with 5 classes", _ => { }, check: async (db, r) =>
    {
        Assert.Equal((true, 75), (r.Accepted, r.EntryCount));
        Assert.Equal(5, await db.TimetableVersionClass.CountAsync(c => c.VersionId == r.VersionId));
    });

    [UtFact("UTC092", B, "File chỉ giữ cột lớp 6A1 → bản Nháp chỉ có 6A1, 15 ô")]
    public Task UTC092() => Imports("class columns E–H removed", "Accepted = True, EntryCount = 15, 1 class", ws => ws.Range(7, 5, 67, 8).Clear(), check: async (db, r) =>
    {
        Assert.Equal(15, r.EntryCount);
        Assert.Equal(Ut.C6A1, (await db.TimetableVersionClass.SingleAsync(c => c.VersionId == r.VersionId)).ClassId);
    });

    [UtFact("UTC093", A, "File không phải Excel → 400")]
    public async Task UTC093()
    {
        E.Case(Scd.Vice, "file content = \"abc\"", "400 \"Không đọc được file. Dùng file .xlsx tải từ nút \"Tải file mẫu\".\"");
        await using var env = await Scd.EnvAsync(UtEnv.SeedAt, Ut.Lan);
        await E.ThrowsAsync(400, "Không đọc được file...", () => env.Get<TimetableImportService>().ImportAsync(new MemoryStream("abc"u8.ToArray()), "a.xlsx"));
    }

    [UtFact("UTC094", A, "Sai tên phân hiệu và năm học → từ chối, báo ô B2 và B3")]
    public async Task UTC094()
    {
        var r = await Imports("B2 = \"Phân hiệu lạ\", B3 = \"2030-2031\"", "Accepted = False; errors at B2 and B3", ws => { ws.Cell(2, 2).Value = "Phân hiệu lạ"; ws.Cell(3, 2).SetValue("2030-2031"); });
        Rejects(r, "Phân hiệu chưa khai trong hệ thống", "Năm học chưa khai trong hệ thống");
        Assert.Equal(["B2", "B3"], r.Errors.Select(e => e.Location));
    }

    [UtFact("UTC095", B, "Học kỳ 3 → từ chối")]
    public async Task UTC095() => Rejects(await Imports("B4 = 3", "\"Học kỳ chỉ nhận 1 hoặc 2.\"", ws => ws.Cell(4, 2).Value = 3), "Học kỳ chỉ nhận 1 hoặc 2.");

    [UtFact("UTC096", A, "Sửa tiêu đề cột Tiết → từ chối")]
    public async Task UTC096() => Rejects(await Imports("C7 = \"Period\"", "\"Hàng tiêu đề bị sửa...\" at C7", ws => ws.Cell(7, 3).Value = "Period"), "Hàng tiêu đề bị sửa. Ô này phải là \"Tiết\".");

    [UtFact("UTC097", A, "Một cột lớp lạ, một cột lớp trùng → từ chối")]
    public async Task UTC097() => Rejects(await Imports("E7 = \"6Z9\", F7 = \"6A1\" (same as D7)", "errors for the unknown class and the duplicate class", ws => { ws.Cell(7, 5).Value = "6Z9"; ws.Cell(7, 6).Value = "6A1"; }),
        "Lớp \"6Z9\" không thuộc", "Hai cột cùng một tên lớp (trùng với ô D7)");

    [UtFact("UTC098", A, "Ô sai định dạng, sai viết tắt môn, sai viết tắt giáo viên → báo từng ô")]
    public async Task UTC098()
    {
        var r = await Imports("D8 = \"TOAN\", D9 = \"XYZ-KIENTD01\", D10 = \"TOAN-XXX\"", "3 errors at D8, D9, D10", ws => { ws.Cell(8, 4).Value = "TOAN"; ws.Cell(9, 4).Value = "XYZ-KIENTD01"; ws.Cell(10, 4).Value = "TOAN-XXX"; });
        Rejects(r, "Ô phải ghi dạng MÔN-GV", "Viết tắt môn \"XYZ\" không khớp", "Viết tắt giáo viên \"XXX\" không khớp");
        Assert.Superset(new HashSet<string> { "D8", "D9", "D10" }, r.Errors.Select(e => e.Location).ToHashSet());
    }

    [UtFact("UTC099", A, "Một giáo viên dạy hai lớp cùng tiết → từ chối")]
    public async Task UTC099() => Rejects(await Imports("D8 = E8 = \"TOAN-DUNGPK01\"", "\"Giáo viên DUNGPK01 đã được xếp ở ô D8...\"", ws =>
    {
        ws.Range(8, 4, 8, 8).Clear(XLClearOptions.Contents);
        ws.Cell(8, 4).Value = ws.Cell(8, 5).Value = "TOAN-DUNGPK01";
    }), "Giáo viên DUNGPK01 đã được xếp ở ô D8 cùng Thứ 2, Sáng tiết 1.");

    [UtFact("UTC100", A, "Giáo viên đang bị khóa tài khoản → từ chối")]
    public async Task UTC100() => Rejects(await Imports("unchanged file; account of Mai Gia Khoa is locked", "\"Giáo viên KHOAMG01 không đủ điều kiện dạy: tài khoản đang bị khóa...\"", _ => { }, env => Scd.LockAccountAsync(env, Ut.Khoa)),
        "Giáo viên KHOAMG01 không đủ điều kiện dạy: tài khoản đang bị khóa.");

    [UtFact("UTC101", A, "Thứ 9, buổi Tối, tiết chữ → từ chối")]
    public async Task UTC101() => Rejects(await Imports("A8 = 9, B8 = \"Tối\", C8 = \"một\"", "errors for day, session and period", ws => { ws.Cell(8, 1).Value = 9; ws.Cell(8, 2).Value = "Tối"; ws.Cell(8, 3).Value = "một"; }),
        "Thứ không hợp lệ.", "Buổi chỉ nhận Sáng hoặc Chiều.", "Tiết phải là số từ 1 trở lên.");

    [UtFact("UTC102", B, "Tiết 9 chưa khai khung giờ và hai hàng cùng tiết 2 → từ chối")]
    public async Task UTC102() => Rejects(await Imports("C8 = 9, C10 = 2 (same as C9)", "\"Khung giờ Sáng tiết 9 chưa khai...\" and \"Trùng hàng: Thứ 2, Sáng tiết 2 đã có ở dòng 9.\"", ws => { ws.Cell(8, 3).Value = 9; ws.Cell(10, 3).Value = 2; }),
        "Khung giờ Sáng tiết 9 chưa khai", "Trùng hàng: Thứ 2, Sáng tiết 2 đã có ở dòng 9.");

    [UtFact("UTC103", B, "File không còn cột lớp nào → từ chối")]
    public async Task UTC103() => Rejects(await Imports("all class columns removed", "\"File chưa có cột lớp nào...\"", ws => ws.Range(7, 4, 67, 8).Clear()), "File chưa có cột lớp nào.");

    [UtFact("UTC104", A, "Ghi tên phân hiệu mình không phụ trách → 403")]
    public async Task UTC104()
    {
        E.Case(Pre, "B2 = name of campus 2", $"403 \"{Scd.Locked}\"");
        await using var env = await Scd.EnvAsync(UtEnv.SeedAt, Ut.Lan);
        await using var db = env.NewDb();
        var name = (await db.Campus.SingleAsync(c => c.CampusId == Ut.PH2)).Name;
        await E.ThrowsAsync(403, Scd.Locked, () => RunAsync(env, ws => ws.Cell(2, 2).Value = name));
    }

    [UtFact("UTC105", A, "Phân hiệu đã ngừng hoạt động → từ chối")]
    public async Task UTC105() => Rejects(await Imports("B2 = \"Phân hiệu cũ\" (inactive, test data)", "\"Phân hiệu đã ngừng hoạt động.\"", ws => ws.Cell(2, 2).Value = "Phân hiệu cũ",
        env => env.ArrangeAsync(db => { db.NewCampus("PHC", "Phân hiệu cũ", active: false); })), "Phân hiệu đã ngừng hoạt động.");
}

[Trait("Module", "SCD")]
[Trait("Function", "TimetableDraftService.CreateAsync")]
public class F13_TimetableDraftService_CreateAsync(ITestOutputHelper output) : UtTest(output)
{
    private async Task<TimetableImportResult> Creates(string input, string expected, CreateDraftRequest r)
    {
        E.Case(Scd.Vice, input, expected);
        await using var env = await Scd.EnvAsync(UtEnv.SeedAt, Ut.Lan);
        return await E.ReturnsAsync(() => env.Get<TimetableDraftService>().CreateAsync(r));
    }

    private async Task Fails(string input, int status, string expected, CreateDraftRequest r, Action<MsmsDbContext>? arrange = null)
    {
        E.Case(Scd.Vice, input, $"{status} \"{expected}\"");
        await using var env = await Scd.EnvAsync(UtEnv.SeedAt, Ut.Lan);
        if (arrange is not null) await env.ArrangeAsync(arrange);
        await E.ThrowsAsync(status, expected, () => env.Get<TimetableDraftService>().CreateAsync(r));
    }

    [UtFact("UTC106", N, "Tạo bản Nháp 6A1, 7A1 chép lịch đang chạy → 30 ô")]
    public async Task UTC106() => Assert.Equal(30, (await Creates("classes 6A1 and 7A1, CopyPublished = True, Semester 1", "EntryCount = 30", new(Ut.PH1, Ut.Semester1, [Ut.C6A1, Ut.C7A1], true))).EntryCount);

    [UtFact("UTC107", N, "Tạo bản Nháp trống cho học kỳ 2, chọn lặp một lớp → 0 ô")]
    public async Task UTC107() => Assert.Equal(0, (await Creates("classes [6A1, 6A1], CopyPublished = False, Semester 2", "EntryCount = 0, one class", new(Ut.PH1, Ut.Semester2, [Ut.C6A1, Ut.C6A1], false))).EntryCount);

    [UtFact("UTC108", B, "Không chọn lớp → 400")]
    public Task UTC108() => Fails("classes = []", 400, "Chọn ít nhất một lớp.", new(Ut.PH1, Ut.Semester1, [], true));

    [UtFact("UTC109", A, "Chọn lớp của phân hiệu khác → 400")]
    public Task UTC109() => Fails("class 6A3 (campus 2)", 400, "Có lớp không thuộc ..., năm học 2026-2027...", new(Ut.PH1, Ut.Semester1, [Ut.C6A3], true));

    [UtFact("UTC110", A, "Lớp đã ngừng hoạt động → 400")]
    public Task UTC110() => Fails("class 6A1, set inactive (test data)", 400, "Lớp 6A1 đã ngừng hoạt động.", new(Ut.PH1, Ut.Semester1, [Ut.C6A1], true), db => db.Class.Single(c => c.ClassId == Ut.C6A1).IsActive = false);

    [UtFact("UTC111", A, "Học kỳ không tồn tại → 404")]
    public Task UTC111() => Fails("semesterId = 999", 404, "Không tìm thấy học kỳ.", new(Ut.PH1, 999, [Ut.C6A1], true));

    [UtFact("UTC112", A, "Hiệu phó tạo bản Nháp cho phân hiệu khác → 403")]
    public Task UTC112() => Fails("campusId = 2", 403, Scd.Locked, new(Ut.PH2, Ut.Semester1, [Ut.C6A3], true));
}

[Collection("UT-SQL SCD")]
[Trait("Module", "SCD")]
[Trait("Function", "TimetableDraftService.ResetAsync")]
public class F14_TimetableDraftService_ResetAsync(ITestOutputHelper output, UtSqlDb sql) : UtTest(output)
{
    private async Task Fails(string pre, int status, string expected, Func<UtEnv, Task<int>> version)
    {
        E.Case(Scd.Vice + "; " + pre, "ResetAsync(versionId)", $"{status} \"{expected}\"");
        await using var env = sql.Open();
        env.As(Ut.Lan);
        var id = await version(env);
        await E.ThrowsAsync(status, expected, () => env.Get<TimetableDraftService>().ResetAsync(id));
    }

    [UtSqlFact("UTC113", N, "Đã xóa một ô rồi bấm Khôi phục → bản Nháp về đúng nội dung file")]
    public async Task UTC113()
    {
        E.Case(Scd.Vice + "; draft of 9A1, Semester 2, with 2 cells; one cell was removed after import", "ResetAsync(versionId)", "2 cells again, none marked as edited");
        await using var env = sql.Open();
        env.As(Ut.Lan);
        var id = await Tkb.DraftAsync(env, Ut.Semester2, Ut.C9A1, (2, Ut.Afternoon(1), Ut.Toan, Ut.Dung), (3, Ut.Afternoon(1), Ut.Van, Ut.Khanh));
        var svc = env.Get<TimetableDraftService>();
        await svc.RemoveAsync(id, Ut.C9A1, 2, Ut.Afternoon(1));
        var g = await E.ReturnsAsync(async () => (await svc.ResetAsync(id)).Rows.SelectMany(r => r.Cells).OfType<GridCellDto>().ToList());
        Assert.Equal(2, g.Count);
        Assert.DoesNotContain(g, c => c.Edited);
    }

    [UtSqlFact("UTC114", A, "Phiên bản cũ không lưu nội dung file → 400")]
    public Task UTC114() => Fails("draft without ImportSnapshot", 400, "Phiên bản này không lưu nội dung file import nên không khôi phục được...", async env =>
    {
        var id = await Tkb.DraftAsync(env, Ut.Semester2, Ut.C9A1);
        await env.ArrangeAsync(db => { db.TimetableVersion.Single(v => v.VersionId == id).ImportSnapshot = null; });
        return id;
    });

    [UtSqlFact("UTC115", A, "Phiên bản đã phát hành → 400")]
    public Task UTC115() => Fails("version already published", 400, "Phiên bản này đã phát hành nên không sửa được...", env => Task.FromResult(Tkb.Published(env)));

    [UtSqlFact("UTC116", A, "Phiên bản không tồn tại → 404")]
    public Task UTC116() => Fails("no such version", 404, "Không tìm thấy phiên bản thời khóa biểu.", _ => Task.FromResult(999999));
}

[Trait("Module", "SCD")]
[Trait("Function", "TimetablePublishService.PreviewAsync")]
public class F15_TimetablePublishService_PreviewAsync(ITestOutputHelper output) : UtTest(output)
{
    private static readonly DateOnly Tomorrow = new(2026, 11, 17);

    private async Task<PublishPreviewDto> Previews(string pre, DateOnly? from, string expected, Func<UtEnv, Task<int>> version)
    {
        E.Case(Scd.Vice + "; today = Monday 16/11/2026; " + pre, $"effectiveDate = {from?.ToString("dd/MM/yyyy") ?? "null"}", expected);
        await using var env = await Scd.EnvAsync(UtEnv.SeedAt, Ut.Lan);
        var id = await version(env);
        return await E.ReturnsAsync(() => env.Get<TimetablePublishService>().PreviewAsync(id, from));
    }

    private async Task Fails(string pre, DateOnly? from, int status, string expected, Func<UtEnv, Task<int>> version)
    {
        E.Case(Scd.Vice + "; today = 16/11/2026; " + pre, $"effectiveDate = {from?.ToString("dd/MM/yyyy") ?? "null"}", $"{status} \"{expected}\"");
        await using var env = await Scd.EnvAsync(UtEnv.SeedAt, Ut.Lan);
        var id = await version(env);
        await E.ThrowsAsync(status, expected, () => env.Get<TimetablePublishService>().PreviewAsync(id, from));
    }

    private static Task<int> Sem2(UtEnv env) => Tkb.DraftAsync(env, Ut.Semester2, Ut.C6A1, (2, Ut.Morning(1), Ut.Toan, Ut.Kien));
    private static Task<int> Sem1(UtEnv env) => Tkb.DraftAsync(env, Ut.Semester1, Ut.C6A1, (2, Ut.Afternoon(1), Ut.Toan, Ut.Kien));

    [UtFact("UTC117", N, "Nháp học kỳ 2 có một tiết sáng thứ Hai → sinh 19 tiết (bỏ ngày nghỉ 08/02), chưa xóa gì")]
    public async Task UTC117()
    {
        var p = await Previews("draft of 6A1, Semester 2: Toán on Monday morning 1", null, "From 18/01/2027; CreateCount = 19 (20 Mondays, 08/02 is a holiday); DeleteCount = 0; CanPublish = True; 4 classes still have no lesson", Sem2);
        Assert.Equal((19, 0, true, new DateOnly(2027, 1, 18)), (p.CreateCount, p.DeleteCount, p.CanPublish, p.FromDate));
        Assert.Equal(["6A2", "7A1", "8A1", "9A1"], p.ClassesWithoutLessons);
    }

    [UtFact("UTC118", N, "Ngày nghỉ chỉ buổi chiều → tiết buổi sáng hôm đó vẫn sinh")]
    public async Task UTC118() => Assert.Equal(19, (await Previews("same draft; Monday 25/01/2027 is a holiday in the afternoon only (test data)", null, "CreateCount = 19 (morning lesson of 25/01 is kept)", async env =>
    {
        await env.ArrangeAsync(db => { db.Holiday.Add(new Holiday { AcademicYearId = Ut.Year, HolidayDate = new(2027, 1, 25), SessionOfDay = "Afternoon", Reason = "Họp", CreatedAt = UtEnv.SeedAt }); });
        return await Sem2(env);
    })).CreateCount);

    [UtFact("UTC119", B, "Phát hành lại từ hôm nay khi lớp đã có tiết hôm nay → bị chặn")]
    public async Task UTC119()
    {
        var p = await Previews("draft of 6A1, Semester 1", null, "CanPublish = False; \"Hôm nay đã có 3 tiết... Chọn ngày bắt đầu từ ngày mai (17/11/2026)...\"", Sem1);
        Assert.False(p.CanPublish);
        Assert.StartsWith("Hôm nay đã có 3 tiết", Assert.Single(p.BlockingIssues));
    }

    [UtFact("UTC120", B, "Bắt đầu từ ngày mai → phát hành được, báo số tiết cũ sẽ xóa")]
    public async Task UTC120()
    {
        var p = await Previews("draft of 6A1, Semester 1", Tomorrow, "CanPublish = True; DeleteCount > 0 for 6A1 only", Sem1);
        Assert.True(p.CanPublish);
        Assert.Equal("6A1", Assert.Single(p.ByClass).ClassName);
        Assert.True(p.DeleteCount > 0);
    }

    [UtFact("UTC121", A, "Giáo viên đang dạy lớp ngoài bản Nháp cùng tiết → báo xung đột")]
    public async Task UTC121()
    {
        var p = await Previews("draft of 6A1 puts Trần Đức Kiên in a period where Kiên teaches 7A1", Tomorrow, "1 conflict: occupied class = 7A1; CanPublish = False", async env =>
        {
            await using var db = env.NewDb();
            var e = await db.TimetableEntry.Where(x => x.VersionId == Tkb.Published(env) && x.ClassId == Ut.C7A1 && x.TeacherId == Ut.Kien).FirstAsync();
            return await Tkb.DraftAsync(env, Ut.Semester1, Ut.C6A1, (e.DayOfWeek, e.PeriodSlotId, Ut.Toan, Ut.Kien));
        });
        Assert.Equal("7A1", Assert.Single(p.Conflicts).OccupiedClassName);
        Assert.False(p.CanPublish);
    }

    [UtFact("UTC122", A, "Trong bản Nháp một giáo viên dạy hai lớp cùng tiết → báo xung đột")]
    public async Task UTC122()
    {
        var p = await Previews("draft of 6A1 and 7A1, Semester 2: Kiên in both classes on Monday morning 1", null, "1 conflict: new class 7A1, occupied class 6A1", async env =>
        {
            TimetableVersion v = null!;
            await env.ArrangeAsync(db => { v = Tkb.NewDraft(db, Ut.Semester2, [Ut.C6A1, Ut.C7A1], [(Ut.C6A1, 2, Ut.Morning(1), Ut.Toan, Ut.Kien), (Ut.C7A1, 2, Ut.Morning(1), Ut.Toan, Ut.Kien)]); });
            return v.VersionId;
        });
        var c = Assert.Single(p.Conflicts);
        Assert.Equal(("7A1", "6A1"), (c.NewClassName, c.OccupiedClassName));
    }

    [UtFact("UTC123", A, "Lớp, môn ngừng hoạt động và giáo viên bị khóa sau khi import → liệt kê 3 lý do chặn")]
    public async Task UTC123()
    {
        var p = await Previews("draft of 6A1, Semester 2; class 6A1, subject Toán set inactive, account of Kiên locked (test data)", null, "3 blocking issues; CanPublish = False", async env =>
        {
            var id = await Sem2(env);
            await env.ArrangeAsync(db =>
            {
                db.Class.Single(c => c.ClassId == Ut.C6A1).IsActive = false;
                db.Subject.Single(s => s.SubjectId == Ut.Toan).IsActive = false;
                db.Account.Single(a => a.AccountId == Ut.Kien).Status = AccountStatuses.Locked;
            });
            return id;
        });
        Assert.Equal(3, p.BlockingIssues.Count);
        Assert.False(p.CanPublish);
    }

    [UtFact("UTC124", B, "Ngày bắt đầu là hôm qua → 400")]
    public Task UTC124() => Fails("draft of 6A1, Semester 1", new(2026, 11, 15), 400, "Ngày bắt đầu không được là ngày đã qua. Chọn từ hôm nay trở đi.", Sem1);

    [UtFact("UTC125", B, "Ngày bắt đầu sau ngày cuối học kỳ 1 ngày → 400")]
    public Task UTC125() => Fails("draft of 6A1, Semester 1 (ends 15/01/2027)", new(2027, 1, 16), 400, "Ngày bắt đầu phải nằm trong Học kỳ 1, tối đa tới 15/01/2027.", Sem1);

    [UtFact("UTC126", A, "Học kỳ đã kết thúc → 400")]
    public Task UTC126() => Fails("draft of Semester 1, now = 16/01/2027", null, 400, "Học kỳ 1 đã kết thúc, không còn ngày nào để sinh tiết.", env => { env.Clock.Now = new(2027, 1, 16, 9, 0, 0); return Sem1(env); });

    [UtFact("UTC127", A, "Phiên bản đã phát hành → 400")]
    public Task UTC127() => Fails("version already published", null, 400, "Phiên bản này đã phát hành...", env => Task.FromResult(Tkb.Published(env)));

    [UtFact("UTC128", A, "Phiên bản không tồn tại → 404")]
    public Task UTC128() => Fails("no such version", null, 404, "Không tìm thấy phiên bản thời khóa biểu.", _ => Task.FromResult(999999));
}

[Collection("UT-SQL SCD")]
[Trait("Module", "SCD")]
[Trait("Function", "TimetablePublishService.PublishAsync")]
public class F16_TimetablePublishService_PublishAsync(ITestOutputHelper output, UtSqlDb sql) : UtTest(output)
{
    private static readonly DateOnly Tomorrow = new(2026, 11, 17);

    [UtSqlFact("UTC129", N, "Phát hành bản Nháp học kỳ 2 của 6A1 → sinh tiết, báo giáo viên và học sinh, ghi Audit")]
    public async Task UTC129()
    {
        E.Case(Scd.Vice + "; draft of 6A1, Semester 2: Toán on Monday afternoon 1", "ConfirmWarnings = False", "19 lessons created, 0 deleted; version = Published; Kiên and pupils of 6A1 are notified; 1 Audit Log row");
        await using var env = sql.Open();
        env.As(Ut.Lan);
        var id = await Tkb.DraftAsync(env, Ut.Semester2, Ut.C6A1, (2, Ut.Afternoon(1), Ut.Toan, Ut.Kien));
        var r = await E.ReturnsAsync(() => env.Get<TimetablePublishService>().PublishAsync(id, new(false)));
        Assert.Equal((0, 19), (r.DeletedCount, r.CreatedCount));
        await using var db = env.NewDb();
        Assert.Equal("Published", (await db.TimetableVersion.SingleAsync(v => v.VersionId == id)).Status);
        Assert.Equal(19, await db.TeachingSession.CountAsync(s => s.VersionId == id));
        Assert.Equal(2, await db.Notification.CountAsync(n => n.NotificationType == NotificationTypes.TimetablePublished && n.RefEntityId == id && (n.RecipientPersonId == Ut.Kien || n.RecipientPersonId == Ut.Quynh)));
    }

    [UtSqlFact("UTC130", A, "Lớp có tiết bù mà chưa xác nhận → 400, sau đó xác nhận thì phát hành")]
    public async Task UTC130()
    {
        E.Case(Scd.Vice + "; 6A2 has a make-up lesson on 18/11/2026 afternoon 2 (test data); draft of 6A2, Semester 1, from 17/11", "ConfirmWarnings = False, then True",
            "first 400 \"Phát hành sẽ xóa tiết Chỉnh tay, tiết bù hoặc tiết Chờ xử lý...\"; then published and the make-up lesson is deleted");
        await using var env = sql.Open();
        env.As(Ut.Lan);
        TeachingSession makeUp = null!;
        await env.ArrangeAsync(db => { makeUp = db.Lesson(Ut.C6A2, Ut.Toan, Ut.PhuongLm, new(2026, 11, 18), Ut.Afternoon(2), source: "Manual"); });
        var id = await Tkb.DraftAsync(env, Ut.Semester1, Ut.C6A2, (4, Ut.Afternoon(3), Ut.Toan, Ut.PhuongLm));
        var svc = env.Get<TimetablePublishService>();
        await E.ThrowsAsync(400, "Phát hành sẽ xóa tiết Chỉnh tay, tiết bù hoặc tiết Chờ xử lý...", () => svc.PublishAsync(id, new(false, Tomorrow)));
        var r = await E.ReturnsAsync(() => env.Fresh<TimetablePublishService>().PublishAsync(id, new(true, Tomorrow)));
        Assert.True(r.DeletedCount > 0);
        await using var db = env.NewDb();
        Assert.False(await db.TeachingSession.AnyAsync(s => s.SessionId == makeUp.SessionId));
    }

    private async Task Fails(string pre, string expected, Func<UtEnv, Task<int>> version, DateOnly? from = null)
    {
        E.Case(Scd.Vice + "; " + pre, "PublishAsync(versionId)", $"400 \"{expected}\"; lessons and version unchanged");
        await using var env = sql.Open();
        env.As(Ut.Lan);
        var id = await version(env);
        await E.ThrowsAsync(400, expected, () => env.Get<TimetablePublishService>().PublishAsync(id, new(true, from)));
        await using var db = env.NewDb();
        Assert.Equal("Draft", (await db.TimetableVersion.SingleAsync(v => v.VersionId == id)).Status);
    }

    [UtSqlFact("UTC131", A, "Còn xung đột giáo viên → 400")]
    public Task UTC131() => Fails("draft of 8A1 and 9A1, Semester 2: one teacher in both classes in the same period", "Còn 1 xung đột giáo viên. Xung đột chặn Phát hành...", async env =>
    {
        TimetableVersion v = null!;
        await env.ArrangeAsync(db => { v = Tkb.NewDraft(db, Ut.Semester2, [Ut.C8A1, Ut.C9A1], [(Ut.C8A1, 5, Ut.Afternoon(4), Ut.Toan, Ut.Dung), (Ut.C9A1, 5, Ut.Afternoon(4), Ut.Toan, Ut.Dung)]); });
        return v.VersionId;
    });

    [UtSqlFact("UTC132", A, "Phát hành từ hôm nay khi lớp đã có tiết hôm nay → 400")]
    public Task UTC132() => Fails("draft of 8A1, Semester 1, from today", "Hôm nay đã có ... tiết của các lớp trong phiên bản này...", env => Tkb.DraftAsync(env, Ut.Semester1, Ut.C8A1, (2, Ut.Afternoon(5), Ut.Toan, Ut.PhuongLm)));
}

[Trait("Module", "SCD")]
[Trait("Function", "ScheduleQueryService.GetDayAsync")]
public class F17_ScheduleQueryService_GetDayAsync(ITestOutputHelper output) : UtTest(output)
{
    private static readonly DateOnly Mon = new(2026, 11, 16);

    private async Task<DayScheduleDto> Days(DateOnly date, string pre, string expected, Action<MsmsDbContext>? arrange = null)
    {
        E.Case(Scd.Vice + "; " + pre, $"campusId = 1, date = {date:dd/MM/yyyy}", expected);
        await using var env = await Scd.EnvAsync(UtEnv.SeedAt, Ut.Lan);
        if (arrange is not null) await env.ArrangeAsync(arrange);
        var d = await env.Get<ScheduleQueryService>().GetDayAsync(Ut.PH1, date);
        E.Actual($"HolidayReason = {d.HolidayReason}, HolidaySessionOfDay = {d.HolidaySessionOfDay}; lessons = {d.Rows.Sum(r => r.Cells.Count(c => c is not null))}");
        return d;
    }

    private async Task<T> Reads<T>(int caller, string input, string expected, Func<ScheduleQueryService, Task<T>> act)
    {
        E.Case($"Caller = {Ut.Who(caller)}", input, expected);
        await using var env = await Scd.EnvAsync(UtEnv.SeedAt, caller);
        return await E.ReturnsAsync(() => act(env.Get<ScheduleQueryService>()));
    }

    private async Task Fails(int caller, string input, int status, string expected, Func<ScheduleQueryService, Task> act)
    {
        E.Case($"Caller = {Ut.Who(caller)}", input, $"{status} \"{expected}\"");
        await using var env = await Scd.EnvAsync(UtEnv.SeedAt, caller);
        await E.ThrowsAsync(status, expected, () => act(env.Get<ScheduleQueryService>()));
    }

    [UtFact("UTC133", N, "Lịch thứ Hai 16/11 của phân hiệu 1 → 5 lớp × 3 tiết")]
    public async Task UTC133()
    {
        var d = await Days(Mon, "published timetable, 3 morning periods each day", "5 classes, 10 periods, 15 lessons, not a holiday");
        Assert.Equal((5, 10, false), (d.Classes.Count, d.Rows.Count, d.IsHoliday));
        Assert.Equal(15, d.Rows.Sum(r => r.Cells.Count(c => c is not null)));
    }

    [UtFact("UTC134", N, "Ngày nghỉ cả ngày 03/12 → có lý do nghỉ, không có tiết")]
    public async Task UTC134()
    {
        var d = await Days(new(2026, 12, 3), "03/12/2026 is a holiday", "IsHoliday = True, HolidaySessionOfDay = null, no lesson");
        Assert.True(d is { IsHoliday: true, HolidaySessionOfDay: null });
        Assert.All(d.Rows, r => Assert.All(r.Cells, Assert.Null));
    }

    [UtFact("UTC135", B, "Ngày chỉ nghỉ buổi chiều → trả đúng buổi nghỉ")]
    public async Task UTC135() => Assert.Equal("Afternoon", (await Days(Mon, "16/11 is a holiday in the afternoon only (test data)", "HolidaySessionOfDay = Afternoon",
        db => db.Holiday.Add(new Holiday { AcademicYearId = Ut.Year, HolidayDate = Mon, SessionOfDay = "Afternoon", Reason = "Họp phụ huynh", CreatedAt = UtEnv.SeedAt }))).HolidaySessionOfDay);

    [UtFact("UTC136", A, "Hiệu phó xem lịch phân hiệu khác → 403")]
    public Task UTC136() => Fails(Ut.Lan, "campusId = 2", 403, "Không có quyền xem dữ liệu của phân hiệu này.", s => s.GetDayAsync(Ut.PH2, Mon));

    [UtFact("UTC137", N, "Giáo viên xem lịch tuần của mình → chỉ tiết của mình")]
    public async Task UTC137()
    {
        var r = await Reads(Ut.Kien, "GetMineAsync(16/11 – 21/11)", "8 lessons: Toán of 6A1 (4) and 7A1 (4)", s => s.GetMineAsync(Mon, Mon.AddDays(5)));
        Assert.Equal(8, r.Count);
        Assert.All(r, x => Assert.Contains(x.ClassName, new[] { "6A1", "7A1" }));
    }

    [UtFact("UTC138", B, "Xem 63 ngày → 400")]
    public Task UTC138() => Fails(Ut.Kien, "GetMineAsync, to = from + 63 days", 400, "Chỉ xem tối đa 62 ngày mỗi lần...", s => s.GetMineAsync(Mon, Mon.AddDays(63)));

    [UtFact("UTC139", A, "Ngày kết thúc trước ngày bắt đầu → 400")]
    public Task UTC139() => Fails(Ut.Quynh, "GetStudentSessionsAsync, to = from - 1 day", 400, "Ngày kết thúc phải sau ngày bắt đầu.", s => s.GetStudentSessionsAsync(Mon, Mon.AddDays(-1)));

    [UtFact("UTC140", N, "Phụ huynh xem lịch học của con lớp 6A1 → 15 tiết một tuần")]
    public async Task UTC140() => Assert.Equal(15, (await Reads(Ut.Hau, "GetChildSessionsAsync(32, 16/11 – 21/11)", "15 lessons of 6A1", s => s.GetChildSessionsAsync(Ut.Quynh, Mon, Mon.AddDays(5)))).Count);

    [UtFact("UTC141", A, "Phụ huynh xem lịch học sinh khác → 403")]
    public Task UTC141() => Fails(Ut.Hau, "GetChildClassAsync(34)", 403, "Học sinh này không được liên kết với tài khoản của bạn.", s => s.GetChildClassAsync(Ut.Thang, Mon));

    [UtFact("UTC142", N, "Học sinh xem lớp của mình → 6A1")]
    public async Task UTC142() => Assert.Equal("6A1", (await Reads(Ut.Quynh, "GetMyClassAsync(16/11/2026)", "6A1", s => s.GetMyClassAsync(Mon)))!.ClassName);

    [UtFact("UTC143", B, "Học sinh đã học năm cũ, chưa xếp lớp năm nay → lấy lớp gần nhất 6B1")]
    public async Task UTC143() => Assert.Equal("6B1", (await Reads(Ut.Dang, "GetMyClassAsync(16/11/2026)", "6B1 (latest enrollment)", s => s.GetMyClassAsync(Mon)))!.ClassName);

    [UtFact("UTC144", N, "Tổ trưởng Toán – Tin xem lịch giáo viên trong tổ → thấy tiết")]
    public async Task UTC144() => Assert.NotEmpty(await Reads(Ut.Khoa, "GetDepartmentTeacherSessionsAsync(5, 16/11 – 21/11)", "lessons of Trần Đức Kiên", s => s.GetDepartmentTeacherSessionsAsync(Ut.Kien, Mon, Mon.AddDays(5))));

    [UtFact("UTC145", A, "Tổ trưởng xem giáo viên tổ khác → 403")]
    public Task UTC145() => Fails(Ut.Khoa, "GetDepartmentTeacherSessionsAsync(23)", 403, "Giáo viên này không thuộc tổ bạn đang làm tổ trưởng.", s => s.GetDepartmentTeacherSessionsAsync(Ut.Hanh, Mon, Mon));

    [UtFact("UTC146", A, "Giáo viên không phải tổ trưởng → 403")]
    public Task UTC146() => Fails(Ut.Duy, "GetDepartmentTeacherSessionsAsync(5)", 403, "Chỉ tổ trưởng đang giữ trách nhiệm mới xem được lịch dạy của giáo viên trong tổ.", s => s.GetDepartmentTeacherSessionsAsync(Ut.Kien, Mon, Mon));

    [UtFact("UTC147", N, "Hiệu phó xem danh sách phiên bản và phân hiệu mình → 1 phân hiệu, 1 phiên bản Đã phát hành")]
    public async Task UTC147()
    {
        var r = await Reads(Ut.Lan, "MyCampusesAsync(), ListVersionsAsync(1, 1)", "1 campus; 1 version, Status = Published, EntryCount = 75",
            async s => new { Campuses = await s.MyCampusesAsync(), Versions = await s.ListVersionsAsync(Ut.PH1, Ut.Semester1) });
        Assert.Equal(Ut.PH1, Assert.Single(r.Campuses).CampusId);
        Assert.Equal(("Published", 75), (Assert.Single(r.Versions).Status, r.Versions[0].EntryCount));
    }

    [UtFact("UTC148", N, "Hiệu phó xem lịch một lớp và một giáo viên → chỉ tiết ở phân hiệu mình")]
    public async Task UTC148()
    {
        var r = await Reads(Ut.Lan, "GetClassSessionsAsync(6A1), GetTeacherSessionsAsync(5), one week", "15 lessons of 6A1; 8 lessons of Kiên",
            async s => new { Class = (await s.GetClassSessionsAsync(Ut.C6A1, Mon, Mon.AddDays(5))).Count, Teacher = (await s.GetTeacherSessionsAsync(Ut.Kien, Mon, Mon.AddDays(5))).Count });
        Assert.Equal((15, 8), (r.Class, r.Teacher));
    }
}

[Trait("Module", "SCD")]
[Trait("Function", "ScheduleAdjustmentService.WeekAsync")]
public class F18_ScheduleAdjustmentService_WeekAsync(ITestOutputHelper output) : UtTest(output)
{
    private async Task<AdjustWeekDto> Weeks(int caller, DateOnly start, string expected)
    {
        E.Case($"Caller = {Ut.Who(caller)}; now = 16/11/2026 09:00", $"class 6A1, weekStart = {start:dd/MM/yyyy}", expected);
        await using var env = await Scd.EnvAsync(UtEnv.SeedAt, caller);
        return await E.ReturnsAsync(() => env.Get<ScheduleAdjustmentService>().WeekAsync(Ut.C6A1, start));
    }

    [UtFact("UTC149", N, "Hiệu phó xem tuần hiện tại, chọn ngày thứ Năm → tuần từ thứ Hai, tiết đã qua bị khóa")]
    public async Task UTC149()
    {
        var w = await Weeks(Ut.Lan, new(2026, 11, 19), "From = 16/11, To = 21/11; CanManage = True; only lessons that ended today before 09:00 are locked");
        Assert.Equal((new DateOnly(2026, 11, 16), new DateOnly(2026, 11, 21), true), (w.From, w.To, w.CanManage));
        Assert.Contains(w.Sessions, s => s.Locked);
        Assert.All(w.Sessions.Where(s => s.Locked), s => Assert.Equal(new DateOnly(2026, 11, 16), s.Date));
    }

    [UtFact("UTC150", B, "Chọn Chủ nhật 06/12 → tuần 30/11 – 05/12, có ngày nghỉ 03/12")]
    public async Task UTC150()
    {
        var w = await Weeks(Ut.Trung, new(2026, 12, 6), "From = 30/11; Holidays = [03/12]; CanManage = False (principal only views)");
        Assert.Equal(new DateOnly(2026, 11, 30), w.From);
        Assert.Equal(new DateOnly(2026, 12, 3), Assert.Single(w.Holidays).Date);
        Assert.False(w.CanManage);
    }

    [UtFact("UTC151", A, "Lớp không tồn tại → 404")]
    public async Task UTC151()
    {
        E.Case(Scd.Vice, "classId = 999", "404 \"Không tìm thấy lớp.\"");
        await using var env = await Scd.EnvAsync(UtEnv.SeedAt, Ut.Lan);
        await E.ThrowsAsync(404, "Không tìm thấy lớp.", () => env.Get<ScheduleAdjustmentService>().WeekAsync(999, new(2026, 11, 16)));
    }
}

[Trait("Module", "SCD")]
[Trait("Function", "TeacherAbsenceService.ListForDepartmentAsync")]
public class F19_TeacherAbsenceService_ListForDepartmentAsync(ITestOutputHelper output) : UtTest(output)
{
    private const string Pre = "Demo data: approved leave of Hoàng Anh Huy (KHTN) with at least 2 Pending lessons; approved past leave of Hồ Bích Hạnh; one leave request waiting for the Principal";

    private async Task<T> Reads<T>(int caller, string input, string expected, Func<UtEnv, TeacherAbsenceService, Task<T>> act)
    {
        E.Case($"Caller = {Ut.Who(caller)}; {Pre}", input, expected);
        await using var env = await Scd.EnvAsync(UtEnv.SeedAt, caller);
        return await E.ReturnsAsync(() => act(env, env.Get<TeacherAbsenceService>()));
    }

    private async Task Fails(int caller, string input, int status, string expected, Func<UtEnv, TeacherAbsenceService, Task> act)
    {
        E.Case($"Caller = {Ut.Who(caller)}; {Pre}", input, $"{status} \"{expected}\"");
        await using var env = await Scd.EnvAsync(UtEnv.SeedAt, caller);
        await E.ThrowsAsync(status, expected, () => act(env, env.Get<TeacherAbsenceService>()));
    }

    private static TeacherAbsence Leave(UtEnv env, Func<TeacherAbsence, bool> which)
    {
        using var db = env.NewDb();
        return db.TeacherAbsence.AsNoTracking().AsEnumerable().First(which);
    }

    private static int HuyLeave(UtEnv env) => Leave(env, a => a.TeacherId == Ut.Huy && a.Status == "Approved").AbsenceId;

    private static long HuyPending(UtEnv env)
    {
        using var db = env.NewDb();
        return db.TeachingSession.Where(s => s.Status == "Pending" && s.TeacherAbsence!.TeacherId == Ut.Huy).Min(s => s.SessionId);
    }

    [UtFact("UTC152", N, "Tổ trưởng KHTN xem đơn đã duyệt của tổ và các tiết cần xử lý → đơn của Hoàng Anh Huy")]
    public async Task UTC152()
    {
        var r = await Reads(Ut.Tuan, "ListForDepartmentAsync(), SessionsForDepartmentAsync(id), ListPendingForDepartmentAsync()", "1 leave of Huy; number of lessons = PendingCount = number of pending rows",
            async (env, s) => new { Leaves = await s.ListForDepartmentAsync(), Lessons = await s.SessionsForDepartmentAsync(HuyLeave(env)), Pending = await s.ListPendingForDepartmentAsync() });
        var leave = Assert.Single(r.Leaves);
        Assert.Equal(Ut.Huy, leave.TeacherId);
        Assert.True(leave.PendingCount >= 2);
        Assert.Equal((leave.PendingCount, leave.PendingCount), (r.Lessons.Count, r.Pending.Count));
    }

    [UtFact("UTC153", A, "Tổ trưởng Toán – Tin xem tiết của đơn tổ khác → 403")]
    public Task UTC153() => Fails(Ut.Khoa, "SessionsForDepartmentAsync(leave of Huy)", 403, "Đơn này không thuộc tổ bạn làm tổ trưởng.", (env, s) => s.SessionsForDepartmentAsync(HuyLeave(env)));

    [UtFact("UTC154", A, "Giáo viên không phải tổ trưởng → 403")]
    public Task UTC154() => Fails(Ut.Duy, "ListForDepartmentAsync()", 403, Scd.HeadOnly, (_, s) => s.ListForDepartmentAsync());

    [UtFact("UTC155", N, "Tổ trưởng chọn người đầu tiên trong gợi ý dạy thay → tiết Đã xếp lịch")]
    public async Task UTC155()
    {
        var r = await Reads(Ut.Tuan, "DepartmentSuggestionsAsync(lesson), then ResolveForDepartmentAsync(Substitute, first suggestion)", "Suggestions are free teachers; lesson becomes Scheduled with that teacher", async (env, s) =>
        {
            var lesson = HuyPending(env);
            var pick = (await s.DepartmentSuggestionsAsync(lesson))[0];
            await env.Fresh<TeacherAbsenceService>().ResolveForDepartmentAsync(lesson, new("Substitute", pick.TeacherId));
            var after = await Scd.SessionAsync(env, lesson);
            await env.Email.WaitAsync(1);
            return new { pick.TeacherId, pick.Busy, After = after.TeacherId, after.Status };
        });
        Assert.Equal((false, r.TeacherId, "Scheduled"), (r.Busy, r.After, r.Status));
    }

    [UtFact("UTC156", A, "Tổ trưởng chọn giáo viên tổ khác dạy thay → 400")]
    public Task UTC156() => Fails(Ut.Tuan, "ResolveForDepartmentAsync(Substitute, teacherId = 25 of Tổ Ngữ văn)", 400, "Hồ Thanh Phương không thuộc tổ của bạn...", (env, s) => s.ResolveForDepartmentAsync(HuyPending(env), new("Substitute", Ut.PhuongHt)));

    [UtFact("UTC157", A, "Tổ trưởng tổ khác xử lý tiết → 403")]
    public Task UTC157() => Fails(Ut.Khoa, "ResolveForDepartmentAsync(Cancel)", 403, "Chỉ xử lý tiết của giáo viên thuộc tổ mình làm tổ trưởng.", (env, s) => s.ResolveForDepartmentAsync(HuyPending(env), new("Cancel", null)));

    [UtFact("UTC158", N, "Hiệu phó xem tiết Chờ xử lý của phân hiệu, lọc lớp và ngày → tiết do tổ trưởng lo được đánh dấu")]
    public async Task UTC158()
    {
        var r = await Reads(Ut.Lan, "ListPendingAsync(campus 1, 16/11 – 31/12)", "All rows belong to the leave of Huy and AwaitingHead = True", (_, s) => s.ListPendingAsync(Ut.PH1, new(2026, 11, 16), new(2026, 12, 31), null));
        Assert.NotEmpty(r);
        Assert.All(r, p => Assert.True(p.AwaitingHead));
    }

    [UtFact("UTC159", B, "Lọc theo lớp không có tiết Chờ xử lý (9A1) → rỗng")]
    public async Task UTC159() => Assert.Empty(await Reads(Ut.Lan, "ListPendingAsync(campus 1, classId = 9A1)", "[]", (_, s) => s.ListPendingAsync(Ut.PH1, null, null, Ut.C9A1)));

    [UtFact("UTC160", N, "Hiệu trưởng xem mọi đơn → đơn chờ duyệt lên đầu và duyệt được")]
    public async Task UTC160()
    {
        var r = await Reads(Ut.Trung, "ListRequestsAsync()", "3 rows; the first is Requested with CanDecide = True", (_, s) => s.ListRequestsAsync());
        Assert.Equal(3, r.Count);
        Assert.True(r[0] is { Status: "Requested", CanDecide: true });
        Assert.DoesNotContain(r.Skip(1), a => a.CanDecide);
    }

    [UtFact("UTC161", N, "Giáo viên xem đơn của mình và các tiết liên quan → đơn cũ của Hồ Bích Hạnh đã xử lý xong")]
    public async Task UTC161()
    {
        var r = await Reads(Ut.Hanh, "ListMineAsync(), SessionsOfRequestAsync(id)", "1 past leave: PendingCount = 0, HandledCount = number of lessons", async (_, s) =>
        {
            var mine = await s.ListMineAsync();
            return new { Mine = mine, Lessons = (await s.SessionsOfRequestAsync(mine[0].AbsenceId)).Count };
        });
        var a = Assert.Single(r.Mine);
        Assert.True(a is { IsPast: true, PendingCount: 0 });
        Assert.Equal(a.HandledCount, r.Lessons);
    }

    [UtFact("UTC162", A, "Giáo viên xem tiết của đơn người khác → 403")]
    public Task UTC162() => Fails(Ut.Kien, "SessionsOfRequestAsync(leave of Huy)", 403, "Không xem được đơn nghỉ của giáo viên khác.", (env, s) => s.SessionsOfRequestAsync(HuyLeave(env)));

    [UtFact("UTC163", N, "Hiệu trưởng xem đơn đã duyệt của phân hiệu 1 và các tiết → có đơn của Hoàng Anh Huy")]
    public async Task UTC163()
    {
        var r = await Reads(Ut.Trung, "ListAsync(1), SessionsAsync(leave of Huy, 1)", "List contains the leave of Huy; its lessons are Pending without teacher", async (env, s) => new { List = await s.ListAsync(Ut.PH1), Lessons = await s.SessionsAsync(HuyLeave(env), Ut.PH1) });
        Assert.Contains(r.List, a => a.TeacherId == Ut.Huy);
        Assert.All(r.Lessons, l => Assert.Equal(("Pending", null), (l.Status, l.TeacherName)));
    }
}

[Trait("Module", "SCD")]
[Trait("Function", "TeacherAbsenceService.WithdrawAsync")]
public class F20_TeacherAbsenceService_WithdrawAsync(ITestOutputHelper output) : UtTest(output)
{
    private static async Task<(UtEnv, int)> EnvAsync(string status, int caller = Ut.Duy)
    {
        var env = await Scd.EnvAsync(UtEnv.SeedAt, caller);
        var a = new TeacherAbsence { TeacherId = Ut.Duy, FromDate = new(2026, 12, 8), ToDate = new(2026, 12, 8), Reason = "Việc riêng", Status = status, DeclaredByPersonId = Ut.Duy, CreatedAt = UtEnv.SeedAt };
        await env.ArrangeAsync(db => { db.TeacherAbsence.Add(a); });
        return (env, a.AbsenceId);
    }

    [UtFact("UTC164", N, "Rút đơn đang chờ duyệt → Withdrawn")]
    public async Task UTC164()
    {
        E.Case($"Caller = {Ut.Who(Ut.Duy)} with a Requested leave on 08/12/2026", "WithdrawAsync(id)", "Status = Withdrawn");
        var (env, id) = await EnvAsync("Requested");
        await using var _ = env;
        Assert.Equal("Withdrawn", (await E.ReturnsAsync(() => env.Get<TeacherAbsenceService>().WithdrawAsync(id))).Status);
    }

    [UtFact("UTC165", A, "Rút đơn đã duyệt → 400")]
    public async Task UTC165()
    {
        E.Case($"Caller = {Ut.Who(Ut.Duy)} with an Approved leave", "WithdrawAsync(id)", "400 \"Chỉ rút được đơn đang chờ duyệt.\"");
        var (env, id) = await EnvAsync("Approved");
        await using var _ = env;
        await E.ThrowsAsync(400, "Chỉ rút được đơn đang chờ duyệt.", () => env.Get<TeacherAbsenceService>().WithdrawAsync(id));
    }

    [UtFact("UTC166", A, "Rút đơn của người khác → 404")]
    public async Task UTC166()
    {
        E.Case($"Caller = {Ut.Who(Ut.Kien)}; the leave belongs to Hoàng Văn Duy", "WithdrawAsync(id)", "404 \"Không tìm thấy đơn nghỉ.\"");
        var (env, id) = await EnvAsync("Requested", Ut.Kien);
        await using var _ = env;
        await E.ThrowsAsync(404, "Không tìm thấy đơn nghỉ.", () => env.Get<TeacherAbsenceService>().WithdrawAsync(id));
    }
}
