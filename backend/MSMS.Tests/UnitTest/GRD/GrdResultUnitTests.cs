using ClosedXML.Excel;
using Microsoft.EntityFrameworkCore;
using MSMS.Api.Common.Audit;
using MSMS.Api.Common.Auth;
using MSMS.Api.Common.Notifications;
using MSMS.Api.Common.Rules;
using MSMS.Api.Data;
using MSMS.Api.Data.Entities;
using MSMS.Api.Modules.Grd.Dtos;
using MSMS.Api.Modules.Grd.Services;
using MSMS.Tests.UnitTest.Infrastructure;
using Xunit.Abstractions;
using static MSMS.Tests.UnitTest.Infrastructure.UtType;

// Report-5.1 Unit Test, sheet GRD (bổ sung): xét duyệt cuối năm và sau hè, kết quả của em, Excel điểm, rèn luyện, thời hạn nhập, nhắc hạn.
// Năm 2025-2026 của dữ liệu demo: 6B1 (6 em), 9B1 (6 em), đã duyệt kết quả, chưa xét hè. Clock 16/11/2026 09:00.
namespace MSMS.Tests.UnitTest.GRD;

/// <summary>Dữ liệu năm 2025-2026 dùng chung cho các ca xét hè.</summary>
internal static class PastYearData
{
    public const string Pre = "Year 2025-2026 is approved, summer review not approved yet. Retest: Phạm Minh Châu (Toán, 6B1), Trịnh Văn Khải (Ngữ văn, 9B1), "
                              + "Đặng Thị Yến (Toán, 9B1). Summer training: Hoàng Đức Long (6B1), Đặng Thị Yến (9B1)";

    public static int Pupil(UtEnv env, string name)
    {
        using var db = env.NewDb();
        return db.YearResult.Where(r => r.AcademicYearId == Ut.PastYear && r.Student.Student.FullName == name).Select(r => r.StudentId).Single();
    }

    public static Task SummerApprovedAsync(UtEnv env) =>
        env.ArrangeAsync(db => { db.AcademicYear.Single(y => y.AcademicYearId == Ut.PastYear).SummerApprovedAt = new(2026, 8, 20, 9, 0, 0); });

    public static void Retest(MsmsDbContext db, int student, int subject, decimal value) => db.RetestScore.Add(new RetestScore
    {
        StudentId = student, AcademicYearId = Ut.PastYear, SubjectId = subject, Value = value, UpdatedByPersonId = Ut.Trung, UpdatedAt = UtEnv.SeedAt,
    });
}

[Trait("Module", "GRD")]
[Trait("Function", "YearResultService.ReviewAsync")]
public class F10_YearResultService_ReviewAsync(ITestOutputHelper output) : UtTest(output)
{
    private async Task<YearReviewDto> Reviews(int caller, int yearId, string pre, string expected, Action<MsmsDbContext>? arrange = null)
    {
        E.Case($"Caller = {Ut.Who(caller)}; {pre}", $"yearId = {yearId}", expected);
        await using var env = await UtEnv.CreateAsync();
        if (arrange is not null) await env.ArrangeAsync(arrange);
        env.As(caller);
        YearReviewDto r = null!;
        await E.SucceedsAsync(async () => r = await env.Get<YearResultService>().ReviewAsync(yearId));
        E.Actual($"Status = {UtEvidence.Format(r.Status)}; Rows = {r.Rows.Count}");
        return r;
    }

    [UtFact("UTC078", N, "Hiệu trưởng xem năm đã duyệt → 12 em, 3 em kiểm tra lại, 2 em rèn luyện hè, duyệt sau hè được")]
    public async Task UTC078()
    {
        var s = (await Reviews(Ut.Trung, Ut.PastYear, PastYearData.Pre, "Students = 12, NeedsRetest = 3, NeedsSummer = 2, Undecided = 4, Retained = 1; CanApproveSummer = True")).Status;
        Assert.Equal((12, 3, 2, 4, 1), (s.Students, s.NeedsRetest, s.NeedsSummer, s.Undecided, s.Retained));
        Assert.True(s is { CanApproveSummer: true, CanCancel: true, CanApprove: false });
    }

    [UtFact("UTC079", N, "Giáo viên đã dạy Toán 6B1 → chỉ thấy Phạm Minh Châu và được nhập điểm kiểm tra lại")]
    public async Task UTC079()
    {
        var row = Assert.Single((await Reviews(Ut.Dung, Ut.PastYear, PastYearData.Pre + "; caller taught Toán in 6B1", "1 pupil: Phạm Minh Châu, retest Toán, CanEdit = True")).Rows);
        Assert.Equal(Ut.Chau, row.StudentId);
        Assert.True(Assert.Single(row.RetestSubjects) is { SubjectId: Ut.Toan, CanEdit: true });
    }

    [UtFact("UTC080", N, "Chủ nhiệm 9B1 → thấy cả lớp, đánh giá rèn luyện hè được cho Đặng Thị Yến")]
    public async Task UTC080()
    {
        var r = await Reviews(Ut.Khanh, Ut.PastYear, PastYearData.Pre + "; caller was homeroom teacher of 9B1", "6 pupils of 9B1; CanEditSummerConduct = True only for Đặng Thị Yến");
        Assert.Equal(6, r.Rows.Count);
        Assert.Equal("Đặng Thị Yến", Assert.Single(r.Rows, x => x.CanEditSummerConduct).FullName);
    }

    [UtFact("UTC081", N, "Năm chưa duyệt nhưng đủ điểm → kết quả dự kiến giống lúc duyệt, duyệt được")]
    public async Task UTC081()
    {
        var r = await Reviews(Ut.Trung, Ut.PastYear, "Year 2025-2026 set back to not approved (test data)", "Preview: Incomplete = 0, NeedsRetest = 3, CanApprove = True", db =>
        {
            db.YearResult.RemoveRange(db.YearResult.Where(x => x.AcademicYearId == Ut.PastYear));
            db.AcademicYear.Single(y => y.AcademicYearId == Ut.PastYear).ResultsApprovedAt = null;
        });
        Assert.Equal((0, 3, true), (r.Status.Incomplete, r.Status.NeedsRetest, r.Status.CanApprove));
        Assert.Equal(4.3m, Assert.Single(r.Rows.Single(x => x.StudentId == Ut.Chau).RetestSubjects).YearAverage);
    }

    [UtFact("UTC082", B, "Năm hiện hành mới có điểm một phần → mọi em còn thiếu, chưa duyệt được")]
    public async Task UTC082()
    {
        var s = (await Reviews(Ut.Trung, Ut.Year, "Year 2026-2027 is in Semester 1", "Incomplete = number of pupils; CanApprove = False")).Status;
        Assert.Equal(s.Students, s.Incomplete);
        Assert.True(s.Students > 0 && !s.CanApprove && s.IncompleteClasses.Count > 0);
    }

    [UtFact("UTC083", A, "Năm học không tồn tại → 404")]
    public async Task UTC083()
    {
        E.Case($"Caller = {Ut.Who(Ut.Trung)}", "yearId = 999", "404 \"Không tìm thấy năm học.\"");
        await using var env = await UtEnv.CreateAsync();
        env.As(Ut.Trung);
        await E.ThrowsAsync(404, "Không tìm thấy năm học.", () => env.Get<YearResultService>().ReviewAsync(999));
    }
}

[Trait("Module", "GRD")]
[Trait("Function", "YearResultService.CancelAsync")]
public class F11_YearResultService_CancelAsync(ITestOutputHelper output) : UtTest(output)
{
    private async Task Fails(int caller, int yearId, string pre, int status, string expected, Func<UtEnv, Task>? arrange = null)
    {
        E.Case($"Caller = {Ut.Who(caller)}; {pre}", $"yearId = {yearId}", $"{status} \"{expected}\"");
        await using var env = await UtEnv.CreateAsync();
        if (arrange is not null) await arrange(env);
        env.As(caller);
        await E.ThrowsAsync(status, expected, () => env.Get<YearResultService>().CancelAsync(yearId));
    }

    [UtSqlFact("UTC084", N, "Hủy duyệt khi chưa xét hè → xóa kết quả đã chụp và điểm kiểm tra lại, ghi Audit")]
    public async Task UTC084()
    {
        E.Case($"Caller = {Ut.Who(Ut.Trung)}; {PastYearData.Pre}; Châu already has a retest score 6 (test data)", "yearId = 2025-2026",
            "ResultsApprovedAt = null; YearResult and RetestScore of the year are deleted; 1 Audit Log row");
        await using var env = await UtEnv.CreateSqlServerAsync();
        await env.ArrangeAsync(db => PastYearData.Retest(db, Ut.Chau, Ut.Toan, 6m));
        env.As(Ut.Trung);
        await E.SucceedsAsync(() => env.Get<YearResultService>().CancelAsync(Ut.PastYear));
        await using var db = env.NewDb();
        var (results, retests) = (await db.YearResult.CountAsync(), await db.RetestScore.CountAsync());
        E.Actual($"YearResult rows = {results}; RetestScore rows = {retests}");
        Assert.Equal((0, 0), (results, retests));
        Assert.Null((await db.AcademicYear.SingleAsync(y => y.AcademicYearId == Ut.PastYear)).ResultsApprovedAt);
        Assert.Equal(1, await db.AuditLog.CountAsync(l => l.Action == AuditActions.CancelYearResults));
    }

    [UtFact("UTC085", A, "Năm chưa duyệt kết quả → 400")]
    public Task UTC085() => Fails(Ut.Trung, Ut.Year, "Year 2026-2027 not approved", 400, "Năm học chưa duyệt kết quả.");

    [UtFact("UTC086", A, "Đã duyệt sau hè → 400")]
    public Task UTC086() => Fails(Ut.Trung, Ut.PastYear, "Summer review of 2025-2026 approved (test data)", 400, "Đã duyệt kết quả sau hè nên không hủy duyệt được.", PastYearData.SummerApprovedAsync);

    [UtFact("UTC087", A, "Đã kết chuyển một em sang năm mới → 400")]
    public Task UTC087() => Fails(Ut.Trung, Ut.PastYear, "Nguyễn Hải Đăng already placed in 7A1 of 2026-2027 (test data)", 400, "Đã kết chuyển học sinh sang năm học mới nên không hủy duyệt được.",
        env => env.ArrangeAsync(db => { db.Enrollment.Add(new Enrollment { StudentId = Ut.Dang, ClassId = Ut.C7A1, StartDate = Ut.YearStart, CreatedAt = UtEnv.SeedAt }); }));

    [UtFact("UTC088", A, "Hiệu phó hủy duyệt → 403")]
    public Task UTC088() => Fails(Ut.Lan, Ut.PastYear, "Year 2025-2026 approved", 403, "Chỉ Hiệu trưởng duyệt kết quả.");

    [UtFact("UTC089", A, "Năm học không tồn tại → 404")]
    public Task UTC089() => Fails(Ut.Trung, 999, "No such year", 404, "Không tìm thấy năm học.");
}

[Trait("Module", "GRD")]
[Trait("Function", "YearResultService.SaveRetestAsync")]
public class F12_YearResultService_SaveRetestAsync(ITestOutputHelper output) : UtTest(output)
{
    private async Task<YearResultRowDto> Saves(int caller, RetestInput item, string expected, Action<MsmsDbContext>? arrange = null)
    {
        E.Case($"Caller = {Ut.Who(caller)}; {PastYearData.Pre}", $"pupil = chaupmhs100162, Toán = {item.Value?.ToString() ?? "empty"}", expected);
        await using var env = await UtEnv.CreateAsync();
        if (arrange is not null) await env.ArrangeAsync(arrange);
        env.As(caller);
        return await E.ReturnsAsync(() => env.Get<YearResultService>().SaveRetestAsync(Ut.PastYear, new(Ut.Chau, [item])));
    }

    private async Task Fails(int caller, int status, string expected, string input, RetestInput item, string? pupil = null, int yearId = Ut.PastYear, Func<UtEnv, Task>? arrange = null)
    {
        E.Case($"Caller = {Ut.Who(caller)}; {PastYearData.Pre}", input, $"{status} \"{expected}\"; nothing saved");
        await using var env = await UtEnv.CreateAsync();
        if (arrange is not null) await arrange(env);
        env.As(caller);
        var id = pupil is null ? Ut.Chau : PastYearData.Pupil(env, pupil);
        await E.ThrowsAsync(status, expected, () => env.Get<YearResultService>().SaveRetestAsync(yearId, new(id, [item])));
        await using var db = env.NewDb();
        Assert.Equal(0, await db.RetestScore.CountAsync());
    }

    [UtFact("UTC090", N, "Giáo viên đã dạy Toán 6B1 nhập 6,5 cho Phạm Minh Châu → lưu")]
    public async Task UTC090() => Assert.Equal(6.5m, Assert.Single((await Saves(Ut.Dung, new(Ut.Toan, 6.5m, null), "Saved: Toán retest = 6.5")).RetestSubjects).Value);

    [UtFact("UTC091", N, "Hiệu trưởng nhập thay, sửa điểm 6 thành 7 → lưu 7")]
    public async Task UTC091() => Assert.Equal(7m, Assert.Single((await Saves(Ut.Trung, new(Ut.Toan, 7m, null), "Retest score changes from 6 to 7",
        db => PastYearData.Retest(db, Ut.Chau, Ut.Toan, 6m))).RetestSubjects).Value);

    [UtFact("UTC092", N, "Để trống ô đã có điểm → xóa điểm kiểm tra lại")]
    public async Task UTC092() => Assert.Null(Assert.Single((await Saves(Ut.Trung, new(Ut.Toan, null, null), "Retest score 6 is removed",
        db => PastYearData.Retest(db, Ut.Chau, Ut.Toan, 6m))).RetestSubjects).Value);

    [UtFact("UTC093", B, "Điểm 10,1 → 400")]
    public Task UTC093() => Fails(Ut.Dung, 400, "Toán: điểm phải từ 0 đến 10, lấy tới một chữ số thập phân.", "Châu, Toán = 10.1", new(Ut.Toan, 10.1m, null));

    [UtFact("UTC094", A, "Môn em không phải kiểm tra lại (Ngữ văn) → 400")]
    public Task UTC094() => Fails(Ut.Trung, 400, "Môn này không nằm trong danh sách phải kiểm tra lại của học sinh.", "Châu, Ngữ văn = 6", new(Ut.Van, 6m, null));

    [UtFact("UTC095", A, "Giáo viên Toán 9B1 nhập cho học sinh 6B1 → 403")]
    public Task UTC095() => Fails(Ut.Kien, 403, "Chỉ giáo viên đã dạy Toán của lớp hoặc Hiệu trưởng nhập điểm kiểm tra lại môn này.", "Châu (6B1), Toán = 6", new(Ut.Toan, 6m, null));

    [UtFact("UTC096", A, "Học sinh đã lên lớp → 400")]
    public Task UTC096() => Fails(Ut.Trung, 400, "Học sinh này không phải kiểm tra lại.", "pupil = Nguyễn Hải Đăng, Toán = 9", new(Ut.Toan, 9m, null), "Nguyễn Hải Đăng");

    [UtFact("UTC097", A, "Nhân viên văn phòng nhập → 403")]
    public Task UTC097() => Fails(Ut.Hoa, 403, "Chỉ giáo viên dạy môn hoặc Hiệu trưởng nhập điểm kiểm tra lại.", "Châu, Toán = 6", new(Ut.Toan, 6m, null));

    [UtFact("UTC098", A, "Năm học chưa duyệt kết quả → 400")]
    public Task UTC098() => Fails(Ut.Trung, 400, "Năm học chưa duyệt kết quả.", "yearId = 2026-2027", new(Ut.Toan, 6m, null), yearId: Ut.Year);

    [UtFact("UTC099", A, "Đã duyệt sau hè → 400")]
    public Task UTC099() => Fails(Ut.Trung, 400, "Đã duyệt kết quả sau hè nên không sửa được.", "Châu, Toán = 6; summer review already approved", new(Ut.Toan, 6m, null), arrange: PastYearData.SummerApprovedAsync);
}

[Trait("Module", "GRD")]
[Trait("Function", "YearResultService.SaveSummerConductAsync")]
public class F13_YearResultService_SaveSummerConductAsync(ITestOutputHelper output) : UtTest(output)
{
    private async Task Run(int caller, string pupil, int? status, string expected)
    {
        E.Case($"Caller = {Ut.Who(caller)}; {PastYearData.Pre}", $"pupil = {pupil}, Passed = True", status is null ? expected : $"{status} \"{expected}\"");
        await using var env = await UtEnv.CreateAsync();
        env.As(caller);
        var id = PastYearData.Pupil(env, pupil);
        Task<YearResultRowDto> Act() => env.Get<YearResultService>().SaveSummerConductAsync(Ut.PastYear, new(id, true));
        if (status is null) Assert.True((await E.ReturnsAsync(Act)).SummerPassed);
        else await E.ThrowsAsync(status.Value, expected, Act);
    }

    [UtFact("UTC100", N, "Chủ nhiệm 9B1 đánh giá Đặng Thị Yến rèn luyện hè Đạt → lưu")]
    public Task UTC100() => Run(Ut.Khanh, "Đặng Thị Yến", null, "SummerPassed = True");

    [UtFact("UTC101", A, "Giáo viên không chủ nhiệm 6B1 → 403")]
    public Task UTC101() => Run(Ut.Dung, "Hoàng Đức Long", 403, "Chỉ giáo viên chủ nhiệm của lớp hoặc Hiệu trưởng đánh giá rèn luyện hè.");

    [UtFact("UTC102", A, "Học sinh không phải rèn luyện hè → 400")]
    public Task UTC102() => Run(Ut.Trung, "Nguyễn Hải Đăng", 400, "Học sinh này không phải rèn luyện trong hè.");
}

[Trait("Module", "GRD")]
[Trait("Function", "YearResultService.ApproveSummerAsync")]
public class F14_YearResultService_ApproveSummerAsync(ITestOutputHelper output) : UtTest(output)
{
    private static Task CompleteAsync(UtEnv env, decimal yenToan = 4m) => env.ArrangeAsync(db =>
    {
        PastYearData.Retest(db, Ut.Chau, Ut.Toan, 6m);
        PastYearData.Retest(db, PastYearData.Pupil(env, "Trịnh Văn Khải"), Ut.Van, 5.5m);
        PastYearData.Retest(db, PastYearData.Pupil(env, "Đặng Thị Yến"), Ut.Toan, yenToan);
        foreach (var r in db.YearResult.Where(r => r.AcademicYearId == Ut.PastYear && r.NeedsSummerTraining)) r.SummerPassed = true;
    });

    private async Task Fails(int caller, int yearId, string pre, int status, string expected, Func<UtEnv, Task>? arrange = null)
    {
        E.Case($"Caller = {Ut.Who(caller)}; {pre}", $"yearId = {yearId}", $"{status} \"{expected}\"");
        await using var env = await UtEnv.CreateAsync();
        if (arrange is not null) await arrange(env);
        env.As(caller);
        await E.ThrowsAsync(status, expected, () => env.Get<YearResultService>().ApproveSummerAsync(yearId));
    }

    [UtFact("UTC103", N, "Đủ điểm kiểm tra lại và rèn luyện hè → Châu lên lớp, Khải hoàn thành chương trình, Yến (Toán 4) ở lại")]
    public async Task UTC103()
    {
        E.Case($"Caller = {Ut.Who(Ut.Trung)}; {PastYearData.Pre}; retest: Châu 6, Khải 5.5, Yến 4; summer training: passed (test data)", "yearId = 2025-2026",
            "Châu = Promoted, Khải = Graduated, Yến = Retained, Long = Promoted; pupils are notified");
        await using var env = await UtEnv.CreateAsync();
        await CompleteAsync(env);
        env.As(Ut.Trung);
        var r = (await E.ReturnsAsync(async () => (await env.Get<YearResultService>().ApproveSummerAsync(Ut.PastYear)).Rows.Select(x => new { x.FullName, x.Outcome }).ToList()))
            .ToDictionary(x => x.FullName, x => x.Outcome);
        Assert.Equal((Grading.Promoted, Grading.Graduated, Grading.Retained, Grading.Promoted),
            (r["Phạm Minh Châu"], r["Trịnh Văn Khải"], r["Đặng Thị Yến"], r["Hoàng Đức Long"]));
        await using var db = env.NewDb();
        Assert.True(await db.Notification.AnyAsync(n => n.RecipientPersonId == Ut.Chau && n.NotificationType == NotificationTypes.SummerResultsReady));
    }

    [UtFact("UTC104", B, "Yến kiểm tra lại đúng 5,0 → đủ mức Đạt, hoàn thành chương trình")]
    public async Task UTC104()
    {
        E.Case($"Caller = {Ut.Who(Ut.Trung)}; {PastYearData.Pre}; Yến retest Toán = 5.0, others complete (test data)", "yearId = 2025-2026", "Yến: RetestAcademicLevel = Pass, Outcome = Graduated");
        await using var env = await UtEnv.CreateAsync();
        await CompleteAsync(env, 5m);
        env.As(Ut.Trung);
        var row = await E.ReturnsAsync(async () => (await env.Get<YearResultService>().ApproveSummerAsync(Ut.PastYear)).Rows.Single(x => x.FullName == "Đặng Thị Yến"));
        Assert.Equal((Grading.Pass, Grading.Graduated), (row.RetestAcademicLevel, row.Outcome));
    }

    [UtFact("UTC105", A, "Chưa nhập điểm kiểm tra lại và rèn luyện hè → 400, nêu đủ phần thiếu")]
    public Task UTC105() => Fails(Ut.Trung, Ut.PastYear, PastYearData.Pre + "; nothing entered", 400, "Còn thiếu ...điểm kiểm tra lại Toán 6B1 (1 em)... Nhập đủ rồi duyệt lại.");

    [UtFact("UTC106", A, "Năm học chưa duyệt kết quả → 400")]
    public Task UTC106() => Fails(Ut.Trung, Ut.Year, "Year 2026-2027 not approved", 400, "Duyệt kết quả năm học trước rồi mới duyệt sau hè.");

    [UtFact("UTC107", A, "Đã duyệt sau hè → 400")]
    public Task UTC107() => Fails(Ut.Trung, Ut.PastYear, "Summer review already approved (test data)", 400, "Đã duyệt kết quả sau hè.", PastYearData.SummerApprovedAsync);

    [UtFact("UTC108", A, "Giáo viên duyệt sau hè → 403")]
    public Task UTC108() => Fails(Ut.Kien, Ut.PastYear, PastYearData.Pre, 403, "Chỉ Hiệu trưởng duyệt kết quả.");
}

[Trait("Module", "GRD")]
[Trait("Function", "PupilReportService.GetAsync")]
public class F15_PupilReportService_GetAsync(ITestOutputHelper output) : UtTest(output)
{
    private async Task<PupilReportDto> Gets(int caller, int? studentId, int? yearId, string pre, string expected, Action<MsmsDbContext>? arrange = null)
    {
        E.Case($"Caller = {Ut.Who(caller)}; {pre}", $"studentId = {studentId?.ToString() ?? "null"}, yearId = {yearId?.ToString() ?? "null"}", expected);
        await using var env = await UtEnv.CreateAsync();
        if (arrange is not null) await env.ArrangeAsync(arrange);
        env.As(caller);
        return await E.ReturnsAsync(() => env.Get<PupilReportService>().GetAsync(studentId, yearId));
    }

    private async Task Fails(int caller, int? studentId, int? yearId, int status, string expected)
    {
        E.Case($"Caller = {Ut.Who(caller)}", $"studentId = {studentId?.ToString() ?? "null"}, yearId = {yearId?.ToString() ?? "null"}", $"{status} \"{expected}\"");
        await using var env = await UtEnv.CreateAsync();
        env.As(caller);
        await E.ThrowsAsync(status, expected, () => env.Get<PupilReportService>().GetAsync(studentId, yearId));
    }

    [UtFact("UTC109", N, "Nguyễn Hải Đăng xem năm 2025-2026 đã duyệt → Xuất sắc, lên lớp, hiện mức hai học kỳ")]
    public async Task UTC109()
    {
        var r = await Gets(Ut.Dang, null, Ut.PastYear, "year 2025-2026 approved", "Approved = True, Title = Outstanding, Outcome = Promoted; both terms closed with Good/Good");
        Assert.Equal((true, Grading.Outstanding, Grading.Promoted, "6B1"), (r.Year.Approved, r.Year.Title, r.Year.Outcome, r.ClassName));
        Assert.All(r.Terms, t => Assert.Equal((true, Grading.Good, Grading.Good), (t.Closed, t.AcademicLevel, t.Conduct)));
    }

    [UtFact("UTC110", N, "Phạm Minh Châu đã có điểm kiểm tra lại Toán 6 → hiện môn phải kiểm tra lại và điểm")]
    public async Task UTC110()
    {
        var r = await Gets(Ut.Chau, null, null, "retest score Toán = 6 (test data)", "Toán: year average 4.3, NeedsRetest = True, RetestValue = 6", db => PastYearData.Retest(db, Ut.Chau, Ut.Toan, 6m));
        var toan = Assert.Single(r.Year.Subjects, s => s.NeedsRetest);
        Assert.Equal((Ut.Toan, 4.3m, 6m), (toan.SubjectId, toan.Average, toan.RetestValue));
    }

    [UtFact("UTC111", N, "Phụ huynh xem con lớp 6A2 giữa học kỳ I → thấy điểm thành phần, chưa thấy mức xếp loại")]
    public async Task UTC111()
    {
        var r = await Gets(Ut.HieuDd, Ut.BaoDq, null, "Đỗ Quang Bảo (6A2) has regular and midterm scores, no final score", "Scores visible; term not closed, AcademicLevel = null; Year.Approved = False");
        var term = r.Terms[0];
        Assert.True(term is { Closed: false, AcademicLevel: null, Conduct: null } && !r.Year.Approved);
        Assert.NotNull(term.Subjects.Single(s => s.SubjectId == Ut.Toan).Midterm);
    }

    [UtFact("UTC112", B, "Học sinh mới chưa xếp lớp → báo cáo trống, không lỗi")]
    public async Task UTC112()
    {
        E.Case("Caller = new pupil Nguyễn Minh Anh, waiting for a class", "studentId = null, yearId = null", "Years = [], Terms = [], ClassName = null");
        await using var env = await UtEnv.CreateAsync();
        await using var db = env.NewDb();
        var a = await db.Account.SingleAsync(x => x.Person.FullName == "Nguyễn Minh Anh");
        env.As(a.PersonId, AccountTypes.Student, a.AccountId);
        var r = await E.ReturnsAsync(() => env.Get<PupilReportService>().GetAsync(null, null));
        Assert.Empty(r.Years);
        Assert.Empty(r.Terms);
        Assert.Null(r.ClassName);
    }

    [UtFact("UTC113", A, "Phụ huynh không chọn con → 400")]
    public Task UTC113() => Fails(Ut.Hau, null, null, 400, "Chọn học sinh cần xem.");

    [UtFact("UTC114", A, "Phụ huynh xem học sinh không phải con mình → 403")]
    public Task UTC114() => Fails(Ut.Hau, Ut.Thang, null, 403, "Học sinh này không được liên kết với tài khoản của bạn.");

    [UtFact("UTC115", A, "Học sinh chọn năm học không theo học → 404")]
    public Task UTC115() => Fails(Ut.Quynh, null, Ut.PastYear, 404, "Học sinh không học năm học này.");
}

[Trait("Module", "GRD")]
[Trait("Function", "YearResultService.StudentResultsAsync")]
public class F16_YearResultService_StudentResultsAsync(ITestOutputHelper output) : UtTest(output)
{
    [UtFact("UTC116", N, "Hiệu trưởng xem kết quả các năm của Nguyễn Hải Đăng → 1 năm, Xuất sắc")]
    public async Task UTC116()
    {
        E.Case($"Caller = {Ut.Who(Ut.Trung)}; Đăng has one approved year", "studentId = 156", "1 row: 2025-2026, 6B1, Title = Outstanding");
        await using var env = await UtEnv.CreateAsync();
        env.As(Ut.Trung);
        var r = Assert.Single(await E.ReturnsAsync(() => env.Get<YearResultService>().StudentResultsAsync(Ut.Dang)));
        Assert.Equal(("2025-2026", "6B1", Grading.Outstanding), (r.YearName, r.ClassName, r.Title));
    }

    [UtFact("UTC117", A, "Giáo viên ngoài phạm vi → 404")]
    public async Task UTC117()
    {
        E.Case($"Caller = {Ut.Who(Ut.Hanh)}, not related to Nguyễn Hải Đăng", "studentId = 156", "404 \"Không tìm thấy hồ sơ học sinh.\"");
        await using var env = await UtEnv.CreateAsync();
        env.As(Ut.Hanh);
        await E.ThrowsAsync(404, "Không tìm thấy hồ sơ học sinh.", () => env.Get<YearResultService>().StudentResultsAsync(Ut.Dang));
    }
}

[Trait("Module", "GRD")]
[Trait("Function", "GradeExcelService.ReadGradebookFileAsync")]
public class F17_GradeExcelService_ReadGradebookFileAsync(ITestOutputHelper output) : UtTest(output)
{
    private const string Pre = "Caller = kientdcb100005 (Trần Đức Kiên), teaches Toán in 6A1, gradebook open and empty; file = template of this gradebook";
    private const int Head = 3, First = 4;

    private static async Task<UtEnv> EnvAsync(int caller = Ut.Kien)
    {
        var env = await UtEnv.CreateAsync();
        env.As(caller);
        return env;
    }

    /// <summary>Tải file mẫu của sổ, sửa sheet điểm rồi đọc lại.</summary>
    private static async Task<GradebookImportDto> ReadAsync(UtEnv env, Action<IXLWorksheet, XLWorkbook> edit, int subject = Ut.Toan, int readSubject = 0)
    {
        var file = await env.Get<GradeExcelService>().GradebookFileAsync(Ut.C6A1, subject, Ut.Semester1);
        using var wb = new XLWorkbook(new MemoryStream(file.FileContents));
        edit(wb.Worksheet("So_diem"), wb);
        using var ms = new MemoryStream();
        wb.SaveAs(ms);
        ms.Position = 0;
        return await env.Get<GradeExcelService>().ReadGradebookFileAsync(Ut.C6A1, readSubject == 0 ? subject : readSubject, Ut.Semester1, ms);
    }

    private static int Row(IXLWorksheet ws, string name) => ws.Column(3).CellsUsed().First(c => c.GetString() == name).Address.RowNumber;

    private async Task<GradebookImportDto> Reads(string input, string expected, Action<IXLWorksheet, XLWorkbook> edit, int subject = Ut.Toan, int caller = Ut.Kien)
    {
        E.Case(caller == Ut.Kien ? Pre : $"Caller = {Ut.Who(caller)}, teaches this subject in 6A1; file = template of the gradebook", input, expected);
        await using var env = await EnvAsync(caller);
        return await E.ReturnsAsync(() => ReadAsync(env, edit, subject));
    }

    private async Task Fails(string input, int status, string expected, Func<UtEnv, Task> act, int caller = Ut.Kien)
    {
        E.Case(caller == Ut.Kien ? Pre : $"Caller = {Ut.Who(caller)}", input, $"{status} \"{expected}\"");
        await using var env = await EnvAsync(caller);
        await E.ThrowsAsync(status, expected, () => act(env));
    }

    [UtFact("UTC118", N, "Điền TX1 = 8,5 cho Trần Văn Thắng → nhận, trả đúng 1 ô thay đổi, chưa ghi DB")]
    public async Task UTC118()
    {
        var r = await Reads("Regular 1 of Trần Văn Thắng = 8.5", "Accepted = True, 1 changed cell", (ws, _) => ws.Cell(Row(ws, "Trần Văn Thắng"), First).Value = 8.5);
        Assert.True(r.Accepted);
        Assert.Equal(new GradebookCellInput(Ut.Thang, Grading.Regular, 1, 8.5m, null), Assert.Single(r.Cells));
    }

    [UtFact("UTC119", B, "Điểm ghi chữ \"10\" và \"7,5\" → nhận cả hai")]
    public async Task UTC119()
    {
        var r = await Reads("Regular 1 = text \"10\" (Thắng), text \"7,5\" (Hiếu)", "Accepted = True; values 10 and 7.5", (ws, _) =>
        {
            ws.Cell(Row(ws, "Trần Văn Thắng"), First).Value = "10";
            ws.Cell(Row(ws, "Ngô Quang Hiếu"), First).Value = "7,5";
        });
        Assert.Equal([7.5m, 10m], r.Cells.Select(c => c.Value!.Value).Order());
    }

    [UtFact("UTC120", B, "Điểm 10,5 và 7,25 → không nhận gì, báo lỗi 2 dòng")]
    public async Task UTC120()
    {
        var r = await Reads("Regular 1 = 10.5 (Thắng), 7.25 (Hiếu); Final of Quỳnh = 8", "Accepted = False, 2 errors, Cells = []", (ws, _) =>
        {
            ws.Cell(Row(ws, "Trần Văn Thắng"), First).Value = 10.5;
            ws.Cell(Row(ws, "Ngô Quang Hiếu"), First).Value = 7.25;
            ws.Cell(Row(ws, "Đặng Khánh Quỳnh"), First + 5).Value = 8;
        });
        Assert.Equal((false, 2, 0), (r.Accepted, r.TotalErrors, r.Cells.Count));
        Assert.Contains("TX1: điểm phải từ 0 đến 10, lấy tới một chữ số thập phân.", r.Errors[0].Message);
    }

    [UtFact("UTC121", A, "Mã học sinh lạ và một em ghi hai dòng → báo lỗi từng dòng")]
    public async Task UTC121()
    {
        var r = await Reads("one code = HS999999, one code repeated", "Accepted = False; errors \"Mã HS không thuộc lớp 6A1...\" and \"Học sinh xuất hiện hai lần trong file.\"", (ws, _) =>
        {
            ws.Cell(Head + 2, 2).Value = ws.Cell(Head + 1, 2).GetString();
            ws.Cell(Head + 3, 2).Value = "HS999999";
        });
        Assert.False(r.Accepted);
        Assert.Contains(r.Errors, e => e.Message == "Học sinh xuất hiện hai lần trong file.");
        Assert.Contains(r.Errors, e => e.Message.StartsWith("Mã HS không thuộc lớp 6A1."));
    }

    [UtFact("UTC122", N, "Môn nhận xét GDTC: ghi Đ và CĐ → nhận Đạt và Chưa đạt")]
    public async Task UTC122()
    {
        var r = await Reads("GDTC, Regular 1 = Đ (Thắng), CĐ (Hiếu)", "Accepted = True; Passed = True and False", (ws, _) =>
        {
            ws.Cell(Row(ws, "Trần Văn Thắng"), First).Value = "Đ";
            ws.Cell(Row(ws, "Ngô Quang Hiếu"), First).Value = "CĐ";
        }, Ut.Gdtc, Ut.Thanh);
        Assert.True(r.Cells.Single(c => c.StudentId == Ut.Thang).Passed);
        Assert.False(r.Cells.Single(c => c.StudentId == Ut.Hieu).Passed);
    }

    [UtFact("UTC123", A, "Môn nhận xét nhưng ghi 8 → báo lỗi chỉ ghi Đ hoặc CĐ")]
    public async Task UTC123()
    {
        var r = await Reads("GDTC, Regular 1 = 8", "Accepted = False; \"TX1: chỉ ghi Đ hoặc CĐ.\"", (ws, _) => ws.Cell(Head + 1, First).Value = 8, Ut.Gdtc, Ut.Thanh);
        Assert.Equal("TX1: chỉ ghi Đ hoặc CĐ.", Assert.Single(r.Errors).Message);
    }

    [UtFact("UTC124", A, "File không phải Excel → 400")]
    public Task UTC124() => Fails("file content = \"abc\"", 400, "Không đọc được file. Dùng file .xlsx tải từ nút Tải file mẫu của sổ này.",
        env => env.Get<GradeExcelService>().ReadGradebookFileAsync(Ut.C6A1, Ut.Toan, Ut.Semester1, new MemoryStream("abc"u8.ToArray())));

    [UtFact("UTC125", A, "File Excel tự tạo, không phải file mẫu → 400")]
    public Task UTC125() => Fails("template without the hidden sheet", 400, "File không phải file mẫu của MSMS...", env => ReadAsync(env, (_, wb) => wb.Worksheet("_msms").Delete()));

    [UtFact("UTC126", A, "Dùng file của sổ lớp khác → 400")]
    public Task UTC126() => Fails("template belongs to class 7A1", 400, "File này không phải sổ 6A1 · Toán · ... Mở đúng sổ rồi nhập lại.",
        env => ReadAsync(env, (_, wb) => wb.Worksheet("_msms").Cell(1, 1).Value = Ut.C7A1));

    [UtFact("UTC127", A, "Xóa tiêu đề cột Cuối kỳ → 400")]
    public Task UTC127() => Fails("header \"Cuối kỳ\" changed to \"Thi\"", 400, "File thiếu cột Cuối kỳ...",
        env => ReadAsync(env, (ws, _) => ws.Row(Head).CellsUsed().First(c => c.GetString() == "Cuối kỳ").Value = "Thi"));

    [UtFact("UTC128", A, "Đổi tên cột Mã HS → 400")]
    public Task UTC128() => Fails("header \"Mã HS\" changed to \"Mã\"", 400, "Không thấy cột \"Mã HS\" ở hàng 3...", env => ReadAsync(env, (ws, _) => ws.Cell(Head, 2).Value = "Mã"));

    [UtFact("UTC129", B, "File không còn dòng học sinh nào → 400")]
    public Task UTC129() => Fails("all pupil rows deleted", 400, "File không có học sinh nào...", env => ReadAsync(env, (ws, _) => ws.Rows(Head + 1, Head + 60).Delete()));

    [UtFact("UTC130", A, "Hiệu trưởng (chỉ xem) đọc file điểm → 403")]
    public Task UTC130() => Fails("valid template", 403, "Chỉ giáo viên dạy sổ này nhập điểm từ file.", env => ReadAsync(env, (_, _) => { }), Ut.Trung);

    [UtFact("UTC131", A, "Sổ đã hết hạn nhập → 400")]
    public Task UTC131() => Fails("now = 20/01/2027, entry window ended 15/01/2027", 400, "Đã hết hạn nhập ... (15/01/2027).", env =>
    {
        env.Clock.Now = new(2027, 1, 20, 9, 0, 0);
        return ReadAsync(env, (_, _) => { });
    });
}

[Trait("Module", "GRD")]
[Trait("Function", "GradeExcelService.ExportAsync")]
public class F18_GradeExcelService_ExportAsync(ITestOutputHelper output) : UtTest(output)
{
    private async Task<(string FileName, Dictionary<string, List<string>> Sheets)> Exports(int caller, int yearId, byte term, int? campusId, string expected)
    {
        E.Case($"Caller = {Ut.Who(caller)}", $"yearId = {yearId}, term = {term}, campusId = {campusId?.ToString() ?? "null"}", expected);
        await using var env = await UtEnv.CreateAsync();
        env.As(caller);
        var f = await env.Get<GradeExcelService>().ExportAsync(yearId, term, campusId);
        using var wb = new XLWorkbook(new MemoryStream(f.FileContents));
        var sheets = wb.Worksheets.ToDictionary(w => w.Name, w => w.RowsUsed().Select(r => string.Join("|", r.CellsUsed().Select(c => c.GetString()))).ToList());
        E.Actual($"FileName = {f.FileDownloadName}; sheets = {string.Join(", ", sheets.Keys)}");
        return (f.FileDownloadName, sheets);
    }

    private async Task Fails(int caller, int yearId, byte term, int status, string expected)
    {
        E.Case($"Caller = {Ut.Who(caller)}", $"yearId = {yearId}, term = {term}", $"{status} \"{expected}\"");
        await using var env = await UtEnv.CreateAsync();
        env.As(caller);
        await E.ThrowsAsync(status, expected, () => env.Get<GradeExcelService>().ExportAsync(yearId, term, null));
    }

    [UtFact("UTC132", N, "Hiệu trưởng xuất cả năm 2025-2026 → 2 sheet, có danh hiệu và kết quả từng em")]
    public async Task UTC132()
    {
        var (_, s) = await Exports(Ut.Trung, Ut.PastYear, 3, null, "Sheets 6B1 and 9B1; Đăng: Học sinh Xuất sắc, Lên lớp; Châu: Kiểm tra lại; Nhung: Ở lại lớp; Yến: Kiểm tra lại, rèn luyện hè");
        Assert.Equal(["6B1", "9B1"], s.Keys);
        string Line(string cls, string name) => s[cls].Single(r => r.Contains(name));
        Assert.Contains("Học sinh Xuất sắc|Lên lớp", Line("6B1", "Nguyễn Hải Đăng"));
        Assert.EndsWith("Kiểm tra lại", Line("6B1", "Phạm Minh Châu"));
        Assert.EndsWith("Ở lại lớp", Line("6B1", "Vũ Hồng Nhung"));
        Assert.EndsWith("Rèn luyện hè", Line("6B1", "Hoàng Đức Long"));
        Assert.EndsWith("Kiểm tra lại, rèn luyện hè", Line("9B1", "Đặng Thị Yến"));
        Assert.EndsWith("Hoàn thành chương trình THCS", Line("9B1", "Đỗ Minh Quân"));
    }

    [UtFact("UTC133", N, "Hiệu phó phân hiệu 2 xuất học kỳ I → chỉ lớp phân hiệu 2")]
    public async Task UTC133()
    {
        var (name, s) = await Exports(Ut.Quang, Ut.Year, 1, null, "Sheets 6A3, 7A2, 8A2, 9A2 only; file name ends with HK1");
        Assert.Equal(["6A3", "7A2", "8A2", "9A2"], s.Keys);
        Assert.EndsWith("HK1.xlsx", name);
    }

    [UtFact("UTC134", N, "Chủ nhiệm 6A1 xuất → chỉ lớp 6A1")]
    public async Task UTC134() => Assert.Equal("6A1", Assert.Single((await Exports(Ut.Kien, Ut.Year, 1, Ut.PH1, "Sheet 6A1 only")).Sheets.Keys));

    [UtFact("UTC135", B, "Học kỳ 4 → 400")]
    public Task UTC135() => Fails(Ut.Trung, Ut.Year, 4, 400, "Chọn học kỳ I, học kỳ II hoặc cả năm.");

    [UtFact("UTC136", A, "Năm học không tồn tại → 404")]
    public Task UTC136() => Fails(Ut.Trung, 999, 1, 404, "Không tìm thấy năm học.");

    [UtFact("UTC137", A, "Giáo viên không chủ nhiệm lớp nào → 400")]
    public Task UTC137() => Fails(Ut.Duy, Ut.Year, 1, 400, "Không có lớp nào có học sinh trong phạm vi để xuất.");
}

[Trait("Module", "GRD")]
[Trait("Function", "ClassSummaryService.SaveConductAsync")]
public class F19_ClassSummaryService_SaveConductAsync(ITestOutputHelper output) : UtTest(output)
{
    private async Task<ConductSheetDto> Saves(string input, string expected, params ConductInput[] items)
    {
        E.Case($"Caller = {Ut.Who(Ut.Kien)}, homeroom teacher of 6A1; Semester 1 entry window is open", input, expected);
        await using var env = await UtEnv.CreateAsync();
        env.As(Ut.Kien);
        var svc = env.Get<ClassSummaryService>();
        await svc.SaveConductAsync(Ut.C6A1, new(1, [new(Ut.Quynh, Grading.Fair, "Cần chủ động hơn")]));
        return await E.ReturnsAsync(() => svc.SaveConductAsync(Ut.C6A1, new(1, [.. items])));
    }

    private async Task Fails(int caller, int classId, byte term, int status, string expected, string input, params ConductInput[] items)
    {
        E.Case($"Caller = {Ut.Who(caller)}; class id {classId}", $"term = {term}; {input}", $"{status} \"{expected}\"; nothing saved");
        await using var env = await UtEnv.CreateAsync();
        env.As(caller);
        await E.ThrowsAsync(status, expected, () => env.Get<ClassSummaryService>().SaveConductAsync(classId, new(term, [.. items])));
        await using var db = env.NewDb();
        Assert.Equal(0, await db.ConductResult.CountAsync(c => c.AcademicYearId == Ut.Year));
    }

    [UtFact("UTC138", N, "Chủ nhiệm 6A1 xếp Tốt kèm nhận xét cho Trần Văn Thắng → lưu, em khác giữ nguyên")]
    public async Task UTC138()
    {
        var r = await Saves("Thắng = Good, comment \"  Ngoan  \"; Quỳnh was already rated Fair", "Thắng: Good, \"Ngoan\"; Quỳnh still Fair; CanEdit = True", new ConductInput(Ut.Thang, Grading.Good, "  Ngoan  "));
        Assert.True(r.CanEdit);
        Assert.Equal((Grading.Good, "Ngoan"), (r.Rows.Single(x => x.StudentId == Ut.Thang).Level, r.Rows.Single(x => x.StudentId == Ut.Thang).Comment));
        Assert.Equal(Grading.Fair, r.Rows.Single(x => x.StudentId == Ut.Quynh).Level);
    }

    [UtFact("UTC139", N, "Bỏ mức đã xếp → về chưa xếp loại")]
    public async Task UTC139() => Assert.Null((await Saves("Quỳnh = null (was Fair)", "Quỳnh: Level = null, Comment = null", new ConductInput(Ut.Quynh, null, " "))).Rows.Single(x => x.StudentId == Ut.Quynh).Level);

    [UtFact("UTC140", B, "Nhận xét 256 ký tự → 400")]
    public Task UTC140() => Fails(Ut.Kien, Ut.C6A1, 1, 400, "Nhận xét tối đa 255 ký tự...", "comment = 256 characters", new ConductInput(Ut.Thang, Grading.Good, new string('a', 256)));

    [UtFact("UTC141", A, "Mức không hợp lệ → 400")]
    public Task UTC141() => Fails(Ut.Kien, Ut.C6A1, 1, 400, "Mức rèn luyện chỉ gồm Tốt, Khá, Đạt, Chưa đạt.", "level = \"Excellent\"", new ConductInput(Ut.Thang, "Excellent", null));

    [UtFact("UTC142", A, "Một em ghi hai lần → 400")]
    public Task UTC142() => Fails(Ut.Kien, Ut.C6A1, 1, 400, "Mỗi học sinh chỉ xếp loại một lần...", "Thắng twice", new(Ut.Thang, Grading.Good, null), new(Ut.Thang, Grading.Fair, null));

    [UtFact("UTC143", A, "Học sinh lớp khác → 400")]
    public Task UTC143() => Fails(Ut.Kien, Ut.C6A1, 1, 400, "Có học sinh không thuộc lớp...", "pupil of 8A1", new ConductInput(Ut.Nghia, Grading.Good, null));

    [UtFact("UTC144", A, "Không có em nào → 400")]
    public Task UTC144() => Fails(Ut.Kien, Ut.C6A1, 1, 400, "Chưa có học sinh nào thay đổi.", "items = []");

    [UtFact("UTC145", A, "Giáo viên dạy Văn 6A1 nhưng không chủ nhiệm → 403")]
    public Task UTC145() => Fails(Ut.Hanh, Ut.C6A1, 1, 403, "Chỉ giáo viên chủ nhiệm của lớp xếp loại rèn luyện.", "Thắng = Good", new ConductInput(Ut.Thang, Grading.Good, null));

    [UtFact("UTC146", A, "Học kỳ II chưa tới hạn nhập → 400")]
    public Task UTC146() => Fails(Ut.Kien, Ut.C6A1, 2, 400, "Chưa tới thời hạn nhập ... (từ 18/01/2027).", "Thắng = Good", new ConductInput(Ut.Thang, Grading.Good, null));

    [UtFact("UTC147", B, "Học kỳ 0 → 400")]
    public Task UTC147() => Fails(Ut.Kien, Ut.C6A1, 0, 400, "Chọn học kỳ I, học kỳ II hoặc cả năm.", "Thắng = Good", new ConductInput(Ut.Thang, Grading.Good, null));

    [UtFact("UTC148", N, "Xem rèn luyện cả năm của 9B1 đã duyệt → khóa, có mức hai học kỳ để đối chiếu")]
    public async Task UTC148()
    {
        E.Case($"Caller = {Ut.Who(Ut.Khanh)}, homeroom teacher of 9B1 in 2025-2026 (approved)", "ConductAsync(9B1, term = 3)", "LockState = YearApproved, CanEdit = False; Bùi Thanh Hà: Term 1 = Fair, Term 2 = Good");
        await using var env = await UtEnv.CreateAsync();
        await using var db = env.NewDb();
        var id = await db.Class.Where(c => c.Name == "9B1").Select(c => c.ClassId).SingleAsync();
        env.As(Ut.Khanh);
        var r = await E.ReturnsAsync(() => env.Get<ClassSummaryService>().ConductAsync(id, 3));
        Assert.Equal(("YearApproved", false), (r.LockState, r.CanEdit));
        var ha = r.Rows.Single(x => x.FullName == "Bùi Thanh Hà");
        Assert.Equal((Grading.Fair, Grading.Good), (ha.Term1Level, ha.Term2Level));
    }

    [UtFact("UTC149", A, "Xem kết quả lớp không chủ nhiệm → 403")]
    public async Task UTC149()
    {
        E.Case($"Caller = {Ut.Who(Ut.Hanh)}, not homeroom teacher of 6A1", "GetAsync(6A1, term = 1)", "403 \"Không có quyền xem kết quả của lớp này.\"");
        await using var env = await UtEnv.CreateAsync();
        env.As(Ut.Hanh);
        await E.ThrowsAsync(403, "Không có quyền xem kết quả của lớp này.", () => env.Get<ClassSummaryService>().GetAsync(Ut.C6A1, 1));
    }
}

[Trait("Module", "GRD")]
[Trait("Function", "GradeWindowService.SaveUnlockAsync")]
public class F20_GradeWindowService_SaveUnlockAsync(ITestOutputHelper output) : UtTest(output)
{
    private static readonly DateOnly Today = new(2026, 11, 16);
    private static UnlockGradebookRequest Req(int days = 5, string? reason = "Sửa điểm nhập nhầm", int cls = Ut.C6A1, int subject = Ut.Toan, int semester = Ut.Semester1) =>
        new(cls, subject, semester, Today.AddDays(days), reason);

    private async Task Fails(string input, int status, string expected, UnlockGradebookRequest r, int caller = Ut.Trung, Func<UtEnv, UnlockGradebookRequest>? make = null)
    {
        E.Case($"Caller = {Ut.Who(caller)}; today = 16/11/2026", input, $"{status} \"{expected}\"");
        await using var env = await UtEnv.CreateAsync();
        env.As(caller);
        await E.ThrowsAsync(status, expected, () => env.Get<GradeWindowService>().SaveUnlockAsync(make?.Invoke(env) ?? r));
        await using var db = env.NewDb();
        Assert.Equal(0, await db.GradeUnlock.CountAsync());
    }

    [UtFact("UTC150", N, "Mở lại sổ Toán 6A1 rồi đổi ngày → một bản ghi với ngày mới, ghi Audit hai lần")]
    public async Task UTC150()
    {
        E.Case($"Caller = {Ut.Who(Ut.Trung)}; today = 16/11/2026", "unlock until 21/11, then until 26/11", "Board shows one unlock until 26/11/2026; 2 Audit Log rows");
        await using var env = await UtEnv.CreateAsync();
        env.As(Ut.Trung);
        var svc = env.Get<GradeWindowService>();
        await svc.UnlockAsync(Req());
        var r = await E.ReturnsAsync(() => svc.UnlockAsync(Req(10)));
        Assert.Equal(Today.AddDays(10), Assert.Single(r.Unlocks).Until);
        await using var db = env.NewDb();
        Assert.Equal(2, await db.AuditLog.CountAsync(l => l.Action == AuditActions.UnlockGradebook));
    }

    [UtFact("UTC151", B, "Mở tới đúng 30 ngày sau → lưu được")]
    public async Task UTC151()
    {
        E.Case($"Caller = {Ut.Who(Ut.Trung)}; today = 16/11/2026", "Until = 16/12/2026 (today + 30)", "Saved");
        await using var env = await UtEnv.CreateAsync();
        env.As(Ut.Trung);
        Assert.Equal(Ut.Year, await E.ReturnsAsync(() => env.Get<GradeWindowService>().SaveUnlockAsync(Req(30))));
    }

    [UtFact("UTC152", B, "Mở tới 31 ngày sau → 400")]
    public Task UTC152() => Fails("Until = today + 31", 400, "Chỉ mở lại sổ tối đa 30 ngày.", Req(31));

    [UtFact("UTC153", B, "Ngày hết hạn là hôm qua → 400")]
    public Task UTC153() => Fails("Until = yesterday", 400, "Ngày hết hạn mở sổ phải từ hôm nay trở đi.", Req(-1));

    [UtFact("UTC154", A, "Không ghi lý do → 400")]
    public Task UTC154() => Fails("Reason = blank", 400, "Lý do mở lại sổ không được để trống...", Req(reason: " "));

    [UtFact("UTC155", A, "Lớp không tồn tại → 404")]
    public Task UTC155() => Fails("classId = 999", 404, "Không tìm thấy lớp.", Req(cls: 999));

    [UtFact("UTC156", A, "Môn không tồn tại → 404")]
    public Task UTC156() => Fails("subjectId = 999", 404, "Không tìm thấy môn.", Req(subject: 999));

    [UtFact("UTC157", A, "Học kỳ thuộc năm khác → 400")]
    public Task UTC157() => Fails("class 6A1 with a semester of 2025-2026", 400, "Học kỳ không thuộc năm học của lớp.", Req(), make: env => Req(semester: PastSemester(env)));

    [UtFact("UTC158", A, "Năm học đã duyệt kết quả → 400")]
    public Task UTC158() => Fails("class 6B1 of 2025-2026 (approved)", 400, "Năm học 2025-2026 đã duyệt kết quả nên sổ điểm đã khóa hẳn.", Req(), make: env =>
    {
        using var db = env.NewDb();
        return Req(cls: db.Class.Single(c => c.Name == "6B1").ClassId, semester: PastSemester(env));
    });

    [UtFact("UTC159", A, "Hiệu phó mở sổ → 403")]
    public Task UTC159() => Fails("valid request", 403, "Chỉ Hiệu trưởng thay đổi thời hạn nhập điểm.", Req(), Ut.Lan);

    private static int PastSemester(UtEnv env)
    {
        using var db = env.NewDb();
        return db.Semester.First(s => s.AcademicYearId == Ut.PastYear).SemesterId;
    }
}

[Trait("Module", "GRD")]
[Trait("Function", "GradeWindowService.BoardAsync")]
public class F21_GradeWindowService_BoardAsync(ITestOutputHelper output) : UtTest(output)
{
    private static GradeUnlock Unlock(int cls, int days) => new()
    {
        ClassId = cls, SubjectId = Ut.Toan, SemesterId = Ut.Semester1, Until = new DateOnly(2026, 11, 16).AddDays(days), Reason = "Sửa điểm", UnlockedByPersonId = Ut.Trung, UnlockedAt = UtEnv.SeedAt,
    };

    private async Task<GradeWindowBoardDto> Boards(int caller, int yearId, string expected)
    {
        E.Case($"Caller = {Ut.Who(caller)}; unlocked gradebooks: Toán 6A1 until 20/11, Toán 6A3 (campus 2) until 20/11, Toán 7A1 until 15/11 (ended) — test data", $"yearId = {yearId}", expected);
        await using var env = await UtEnv.CreateAsync();
        await env.ArrangeAsync(db => db.GradeUnlock.AddRange(Unlock(Ut.C6A1, 4), Unlock(Ut.C6A3, 4), Unlock(Ut.C7A1, -1)));
        env.As(caller);
        return await E.ReturnsAsync(() => env.Get<GradeWindowService>().BoardAsync(yearId));
    }

    [UtFact("UTC160", N, "Hiệu trưởng xem năm hiện hành → HK I đang mở, HK II chưa tới, 2 sổ đang mở lại")]
    public async Task UTC160()
    {
        var r = await Boards(Ut.Trung, Ut.Year, "Semester 1 = Open, Semester 2 = NotYet; unlocks: 6A1, 6A3; CanEdit = True");
        Assert.Equal(["Open", "NotYet"], r.Semesters.Select(s => s.State));
        Assert.Equal(["6A1", "6A3"], r.Unlocks.Select(u => u.ClassName).Order());
        Assert.True(r.CanEdit);
    }

    [UtFact("UTC161", N, "Hiệu phó phân hiệu 1 → chỉ thấy sổ 6A1, không sửa được")]
    public async Task UTC161()
    {
        var r = await Boards(Ut.Lan, Ut.Year, "unlocks: 6A1 only; CanEdit = False");
        Assert.Equal("6A1", Assert.Single(r.Unlocks).ClassName);
        Assert.False(r.CanEdit);
    }

    [UtFact("UTC162", N, "Năm đã duyệt → mọi học kỳ khóa hẳn")]
    public async Task UTC162()
    {
        var r = await Boards(Ut.Trung, Ut.PastYear, "All semesters Locked; CanEdit = False");
        Assert.All(r.Semesters, s => Assert.Equal("Locked", s.State));
        Assert.False(r.CanEdit);
    }

    [UtFact("UTC163", N, "Đóng sớm sổ 6A1 đang mở lại → bảng không còn sổ đó")]
    public async Task UTC163()
    {
        E.Case($"Caller = {Ut.Who(Ut.Trung)}; Toán 6A1 is unlocked until 20/11 (test data)", "CloseUnlockAsync(unlockId)", "Unlocks = []");
        await using var env = await UtEnv.CreateAsync();
        var u = Unlock(Ut.C6A1, 4);
        await env.ArrangeAsync(db => { db.GradeUnlock.Add(u); });
        env.As(Ut.Trung);
        Assert.Empty((await E.ReturnsAsync(() => env.Get<GradeWindowService>().CloseUnlockAsync(u.GradeUnlockId))).Unlocks);
    }

    [UtFact("UTC164", A, "Đóng sổ đã bị đóng trước đó → 404")]
    public async Task UTC164()
    {
        E.Case($"Caller = {Ut.Who(Ut.Trung)}", "CloseUnlockAsync(999)", "404 \"Sổ này không còn được mở lại. Tải lại trang.\"");
        await using var env = await UtEnv.CreateAsync();
        env.As(Ut.Trung);
        await E.ThrowsAsync(404, "Sổ này không còn được mở lại. Tải lại trang.", () => env.Get<GradeWindowService>().CloseUnlockAsync(999));
    }

    [UtFact("UTC165", N, "Danh sách sổ để mở lại → đủ 9 lớp, 6A1 có 5 môn")]
    public async Task UTC165()
    {
        E.Case($"Caller = {Ut.Who(Ut.Trung)}; Semester 1 timetable is published for both campuses", "GradebooksAsync(semesterId = 1)", "9 classes; 6A1 has 5 subjects");
        await using var env = await UtEnv.CreateAsync();
        env.As(Ut.Trung);
        var r = await E.ReturnsAsync(() => env.Get<GradeWindowService>().GradebooksAsync(Ut.Semester1));
        Assert.Equal(9, r.Count);
        Assert.Equal(5, r.Single(c => c.ClassId == Ut.C6A1).Subjects.Count);
    }
}

[Trait("Module", "GRD")]
[Trait("Function", "GradeNotifier.SweepAsync")]
public class F22_GradeNotifier_SweepAsync(ITestOutputHelper output) : UtTest(output)
{
    private async Task Sweeps(DateTime now, string input, string expected, Func<MsmsDbContext, int, Task> check, int times = 1)
    {
        E.Case("Semester 1 grade entry ends 15/01/2027; final scores and conduct are not entered yet", input, expected);
        await using var env = await UtEnv.CreateAsync();
        env.Clock.Now = now;
        var sent = 0;
        for (var i = 0; i < times; i++) sent = await E.ReturnsAsync(() => env.Fresh<GradeNotifier>().SweepAsync());
        await using var db = env.NewDb();
        await check(db, sent);
    }

    [UtFact("UTC166", B, "Còn đúng 3 ngày tới hạn → nhắc giáo viên sổ thiếu điểm và chủ nhiệm chưa xếp rèn luyện")]
    public Task UTC166() => Sweeps(new(2027, 1, 12, 9, 0, 0), "now = 12/01/2027", "Trần Đức Kiên gets 2 reminders: gradebook (Toán 6A1, Toán 7A1) and conduct (6A1)", async (db, _) =>
    {
        var mine = await db.Notification.Where(n => n.RecipientPersonId == Ut.Kien && n.NotificationType == NotificationTypes.GradeDeadlineSoon).ToListAsync();
        Assert.Equal(["Conduct", "Gradebook"], mine.Select(n => n.RefEntityType).Order());
        Assert.Contains("Toán 6A1", mine.Single(n => n.RefEntityType == "Gradebook").Body);
    });

    [UtFact("UTC167", B, "Còn 4 ngày tới hạn → chưa nhắc ai")]
    public Task UTC167() => Sweeps(new(2027, 1, 11, 9, 0, 0), "now = 11/01/2027", "Return 0", (_, sent) => { Assert.Equal(0, sent); return Task.CompletedTask; });

    [UtFact("UTC168", N, "Quét lần hai → không gửi trùng")]
    public Task UTC168() => Sweeps(new(2027, 1, 13, 9, 0, 0), "now = 13/01/2027, sweep twice", "Second sweep returns 0", (_, sent) => { Assert.Equal(0, sent); return Task.CompletedTask; }, 2);

    [UtFact("UTC169", N, "Một ngày sau hạn → báo học sinh và phụ huynh đã có kết quả học kỳ, mỗi người một lần")]
    public Task UTC169() => Sweeps(new(2027, 1, 16, 9, 0, 0), "now = 16/01/2027", "Quỳnh and parent Đặng Anh Hậu (two children) each get one \"Đã có kết quả...\"", async (db, _) =>
    {
        Assert.Equal(1, await db.Notification.CountAsync(n => n.RecipientPersonId == Ut.Quynh && n.NotificationType == NotificationTypes.TermResultsReady));
        Assert.Equal(1, await db.Notification.CountAsync(n => n.RecipientPersonId == Ut.Hau && n.NotificationType == NotificationTypes.TermResultsReady));
    });

    [UtFact("UTC170", B, "Quá hạn 15 ngày → không báo nữa")]
    public Task UTC170() => Sweeps(new(2027, 1, 30, 9, 0, 0), "now = 30/01/2027", "No TermResultsReady notification", async (db, _) =>
        Assert.Equal(0, await db.Notification.CountAsync(n => n.NotificationType == NotificationTypes.TermResultsReady)));
}
