using Microsoft.EntityFrameworkCore;
using MSMS.Api.Common.Audit;
using MSMS.Api.Common.Rules;
using MSMS.Api.Data.Entities;
using MSMS.Api.Modules.Grd.Dtos;
using MSMS.Api.Modules.Grd.Services;
using MSMS.Tests.UnitTest.Infrastructure;
using Xunit.Abstractions;
using static MSMS.Tests.UnitTest.Infrastructure.UtType;

// Report-5.1 Unit Test, sheet GRD (Điểm và kết quả học tập, TT22) — module mới. Hàm thuần: GradingRules; hàm có DB: clock cố định 23/11/2026 09:00.
namespace MSMS.Tests.UnitTest.GRD;

internal static class Grd
{
    public static ScoreCell Tx(byte seq, decimal? v) => new(Grading.Regular, seq, v, null);
    public static ScoreCell Mid(decimal? v) => new(Grading.Midterm, 1, v, null);
    public static ScoreCell Fin(decimal? v) => new(Grading.Final, 1, v, null);
    public static ScoreCell TxOk(byte seq, bool? ok) => new(Grading.Regular, seq, null, ok);
    public static ScoreCell MidOk(bool? ok) => new(Grading.Midterm, 1, null, ok);
    public static ScoreCell FinOk(bool? ok) => new(Grading.Final, 1, null, ok);

    public static SubjectOutcome S(int id, decimal? avg) => new(id, Grading.Score, avg, null);
    public static SubjectOutcome C(int id, bool? passed) => new(id, Grading.Comment, null, passed);

    /// <summary>Danh sách môn điểm với các điểm trung bình cho trước (môn 1, 2, ...), kèm 1 môn nhận xét (id 99) nếu có.</summary>
    public static List<SubjectOutcome> Subjects(bool? comment, params decimal[] avgs)
    {
        var list = avgs.Select((a, i) => S(i + 1, a)).ToList();
        if (comment is not null) list.Add(C(99, comment));
        return list;
    }

    public static string Show(IEnumerable<SubjectOutcome> s) =>
        string.Join(", ", s.Select(x => x.AssessmentType == Grading.Score ? $"{x.Average?.ToString() ?? "—"}" : x.Passed switch { true => "Đạt", false => "Chưa đạt", _ => "—" }));

    public static string Show(IEnumerable<ScoreCell> cells) =>
        string.Join(", ", cells.Select(c => $"{c.Kind}{(c.Kind == Grading.Regular ? c.Seq.ToString() : "")}={(c.Value?.ToString() ?? (c.Passed switch { true => "Đạt", false => "Chưa đạt", _ => "—" }))}"));
}

[Trait("Module", "GRD")]
[Trait("Function", "GradingRules.SemesterAverage")]
public class F01_GradingRules_SemesterAverage(ITestOutputHelper output) : UtTest(output)
{
    private void Check(ScoreCell[] cells, decimal? expected, string note = "")
    {
        E.Case("None (pure function). ĐTBmhk = (ΣTX + 2×GK + 3×CK) / (số TX + 5), rounded to 1 decimal (BR-30)",
            $"cells = {Grd.Show(cells)}{note}", $"Return: {expected?.ToString() ?? "null (not enough scores)"}");
        var r = E.Returns(() => GradingRules.SemesterAverage(cells));
        Assert.Equal(expected, r);
    }

    [UtFact("UTC001", N, "4 cột TX 8, 7, 9, 6; GK 7; CK 8 → 7,6")]
    public void UTC001() => Check([Grd.Tx(1, 8), Grd.Tx(2, 7), Grd.Tx(3, 9), Grd.Tx(4, 6), Grd.Mid(7), Grd.Fin(8)], 7.6m, " ((30 + 14 + 24) / 9 = 7.555…)");

    [UtFact("UTC002", B, "Chỉ 1 cột TX 10; GK 10; CK 10 → 10,0")]
    public void UTC002() => Check([Grd.Tx(1, 10), Grd.Mid(10), Grd.Fin(10)], 10.0m);

    [UtFact("UTC003", B, "Mọi điểm 0 → 0,0")]
    public void UTC003() => Check([Grd.Tx(1, 0), Grd.Tx(2, 0), Grd.Mid(0), Grd.Fin(0)], 0.0m);

    [UtFact("UTC004", A, "Thiếu điểm cuối kỳ → null")]
    public void UTC004() => Check([Grd.Tx(1, 8), Grd.Tx(2, 7), Grd.Mid(7)], null);

    [UtFact("UTC005", A, "Không có cột TX nào → null")]
    public void UTC005() => Check([Grd.Mid(7), Grd.Fin(8)], null);

    [UtFact("UTC006", B, "Kết quả 6,45 → làm tròn lên 6,5 (nửa lên)")]
    public void UTC006() => Check([Grd.Tx(1, 8.7m), Grd.Mid(6m), Grd.Fin(6m)], 6.5m, " ((8.7 + 12 + 18) / 6 = 6.45 exactly)");

    [UtFact("UTC007", N, "Ô TX để trống không tính vào mẫu số → (8 + 2×6 + 3×7) / 6 = 6,8")]
    public void UTC007() => Check([Grd.Tx(1, 8), Grd.Tx(2, null), Grd.Mid(6), Grd.Fin(7)], 6.8m);
}

[Trait("Module", "GRD")]
[Trait("Function", "GradingRules.SemesterPassed")]
public class F02_GradingRules_SemesterPassed(ITestOutputHelper output) : UtTest(output)
{
    private void Check(ScoreCell[] cells, int regularCount, bool? expected)
    {
        E.Case("None (pure function). Comment subject: Đạt only when all required assessments exist and all are Đạt",
            $"cells = {Grd.Show(cells)}, regularCount = {regularCount}", $"Return: {expected switch { true => "true (Đạt)", false => "false (Chưa đạt)", _ => "null (not enough assessments)" }}");
        var r = E.Returns(() => GradingRules.SemesterPassed(cells, regularCount));
        Assert.Equal(expected, r);
    }

    [UtFact("UTC008", N, "Đủ 3 TX, GK, CK đều Đạt → Đạt")]
    public void UTC008() => Check([Grd.TxOk(1, true), Grd.TxOk(2, true), Grd.TxOk(3, true), Grd.MidOk(true), Grd.FinOk(true)], 3, true);

    [UtFact("UTC009", A, "Một lần Chưa đạt → Chưa đạt")]
    public void UTC009() => Check([Grd.TxOk(1, true), Grd.TxOk(2, false), Grd.TxOk(3, true), Grd.MidOk(true), Grd.FinOk(true)], 3, false);

    [UtFact("UTC010", B, "Thiếu 1 cột TX (2/3) → null")]
    public void UTC010() => Check([Grd.TxOk(1, true), Grd.TxOk(2, true), Grd.MidOk(true), Grd.FinOk(true)], 3, null);

    [UtFact("UTC011", A, "Thiếu cuối kỳ → null")]
    public void UTC011() => Check([Grd.TxOk(1, true), Grd.TxOk(2, true), Grd.TxOk(3, true), Grd.MidOk(true)], 3, null);

    [UtFact("UTC012", B, "Chưa đủ cột nhưng đã có một lần Chưa đạt → Chưa đạt ngay")]
    public void UTC012() => Check([Grd.TxOk(1, false)], 3, false);

    [UtFact("UTC013", B, "Số cột TX cấu hình 2, đủ 2 TX Đạt + GK + CK → Đạt")]
    public void UTC013() => Check([Grd.TxOk(1, true), Grd.TxOk(2, true), Grd.MidOk(true), Grd.FinOk(true)], 2, true);
}

[Trait("Module", "GRD")]
[Trait("Function", "GradingRules.AcademicLevel")]
public class F03_GradingRules_AcademicLevel(ITestOutputHelper output) : UtTest(output)
{
    private void Check(List<SubjectOutcome> s, string? expected, string why)
    {
        E.Case("None (pure function). Academic level by TT22 (BR-32); threshold \"at least 6 subjects\" = number of score subjects when fewer than 6",
            $"subject results = [{Grd.Show(s)}] ({why})", $"Return: {expected ?? "null (a subject has no result yet)"}");
        var r = E.Returns(() => GradingRules.AcademicLevel(s));
        Assert.Equal(expected, r);
    }

    [UtFact("UTC014", N, "6 môn ≥ 8,0, mọi môn ≥ 6,5, nhận xét Đạt → Tốt")]
    public void UTC014() => Check(Grd.Subjects(true, 8.0m, 8.5m, 9.0m, 8.2m, 8.0m, 8.1m, 6.5m), Grading.Good, "6 subjects ≥ 8.0, lowest 6.5");

    [UtFact("UTC015", B, "Một môn 6,4 (dưới 6,5) → Khá")]
    public void UTC015() => Check(Grd.Subjects(true, 8.0m, 8.5m, 9.0m, 8.2m, 8.0m, 8.1m, 6.4m), Grading.Fair, "one subject 6.4 < 6.5");

    [UtFact("UTC016", A, "Đủ điểm Tốt nhưng môn nhận xét Chưa đạt → Đạt")]
    public void UTC016() => Check(Grd.Subjects(false, 8.0m, 8.5m, 9.0m, 8.2m, 8.0m, 8.1m, 7.0m), Grading.Pass, "comment subject Chưa đạt");

    [UtFact("UTC017", N, "6 môn ≥ 6,5, mọi môn ≥ 5,0 → Khá")]
    public void UTC017() => Check(Grd.Subjects(true, 6.5m, 7.0m, 6.8m, 7.5m, 6.6m, 6.5m, 5.0m), Grading.Fair, "6 subjects ≥ 6.5, lowest 5.0");

    [UtFact("UTC018", B, "Một môn 3,4 (dưới 3,5) → Chưa đạt")]
    public void UTC018() => Check(Grd.Subjects(true, 6.0m, 6.0m, 6.0m, 6.0m, 6.0m, 6.0m, 3.4m), Grading.Fail, "one subject 3.4 < 3.5");

    [UtFact("UTC019", B, "Môn thấp nhất đúng 3,5, 6 môn ≥ 5,0 → Đạt")]
    public void UTC019() => Check(Grd.Subjects(true, 5.0m, 5.0m, 5.0m, 5.0m, 5.0m, 5.0m, 3.5m), Grading.Pass, "lowest exactly 3.5");

    [UtFact("UTC020", A, "Một môn chưa có trung bình → null")]
    public void UTC020() => Check([Grd.S(1, 8.0m), Grd.S(2, null), Grd.C(99, true)], null, "subject 2 has no average");

    [UtFact("UTC021", B, "Trường chỉ có 4 môn điểm, cả 4 ≥ 8,0 → Tốt (ngưỡng hạ còn 4 môn)")]
    public void UTC021() => Check(Grd.Subjects(true, 8.0m, 9.0m, 8.5m, 8.0m), Grading.Good, "only 4 score subjects, all ≥ 8.0");

    [UtFact("UTC022", A, "Danh sách môn rỗng → null")]
    public void UTC022() => Check([], null, "no subject");
}

[Trait("Module", "GRD")]
[Trait("Function", "GradingRules.Title")]
public class F04_GradingRules_Title(ITestOutputHelper output) : UtTest(output)
{
    private void Check(string academic, string conduct, List<SubjectOutcome> s, string? expected)
    {
        E.Case("None (pure function). Year title (BR-33): Outstanding = Good + Good + at least 6 subjects ≥ 9.0; Excellent = Good + Good",
            $"academic = {academic}, conduct = {conduct}, year averages = [{Grd.Show(s)}]", $"Return: {expected ?? "null (no title)"}");
        var r = E.Returns(() => GradingRules.Title(academic, conduct, s));
        Assert.Equal(expected, r);
    }

    [UtFact("UTC023", N, "Tốt/Tốt, 6 môn ≥ 9,0 → Xuất sắc")]
    public void UTC023() => Check(Grading.Good, Grading.Good, Grd.Subjects(true, 9.0m, 9.5m, 9.2m, 9.0m, 9.1m, 9.3m, 8.0m), Grading.Outstanding);

    [UtFact("UTC024", B, "Tốt/Tốt, chỉ 5 môn ≥ 9,0 → Giỏi")]
    public void UTC024() => Check(Grading.Good, Grading.Good, Grd.Subjects(true, 9.0m, 9.5m, 9.2m, 9.0m, 8.9m, 9.3m, 8.0m), Grading.Excellent);

    [UtFact("UTC025", A, "Học tập Tốt, rèn luyện Khá → không danh hiệu")]
    public void UTC025() => Check(Grading.Good, Grading.Fair, Grd.Subjects(true, 9.0m, 9.5m, 9.2m, 9.0m, 9.1m, 9.3m), null);

    [UtFact("UTC026", A, "Học tập Khá, rèn luyện Tốt → không danh hiệu")]
    public void UTC026() => Check(Grading.Fair, Grading.Good, Grd.Subjects(true, 9.0m, 9.5m), null);

    [UtFact("UTC027", B, "Trường chỉ có 4 môn điểm, cả 4 ≥ 9,0 → Xuất sắc")]
    public void UTC027() => Check(Grading.Good, Grading.Good, Grd.Subjects(true, 9.0m, 9.5m, 9.0m, 10m), Grading.Outstanding);
}

[Trait("Module", "GRD")]
[Trait("Function", "GradingRules.YearDecision")]
public class F05_GradingRules_YearDecision(ITestOutputHelper output) : UtTest(output)
{
    private void Check(string academic, string conduct, decimal absent, bool finalGrade, (bool, bool, string?) expected)
    {
        E.Case("None (pure function). Year-end decision (BR-33); more than 45 absent days = retained",
            $"academic = {academic}, conduct = {conduct}, absentDays = {absent}, finalGrade = {finalGrade}",
            $"Return: Retest = {expected.Item1}, Summer = {expected.Item2}, Outcome = {expected.Item3 ?? "null (wait for summer)"}");
        var r = E.Returns(() => GradingRules.YearDecision(academic, conduct, absent, finalGrade));
        Assert.Equal(expected, r);
    }

    [UtFact("UTC028", N, "Đạt/Đạt, nghỉ 3 ngày, khối 6 → Lên lớp")]
    public void UTC028() => Check(Grading.Pass, Grading.Pass, 3m, false, (false, false, Grading.Promoted));

    [UtFact("UTC029", N, "Đạt/Đạt, khối 9 → Hoàn thành chương trình")]
    public void UTC029() => Check(Grading.Pass, Grading.Pass, 0m, true, (false, false, Grading.Graduated));

    [UtFact("UTC030", N, "Học tập Chưa đạt → kiểm tra lại, chờ xét hè")]
    public void UTC030() => Check(Grading.Fail, Grading.Good, 0m, false, (true, false, null));

    [UtFact("UTC031", N, "Rèn luyện Chưa đạt → rèn luyện hè, chờ xét hè")]
    public void UTC031() => Check(Grading.Good, Grading.Fail, 0m, false, (false, true, null));

    [UtFact("UTC032", B, "Nghỉ đúng 45 ngày → vẫn xét bình thường (Lên lớp)")]
    public void UTC032() => Check(Grading.Pass, Grading.Pass, 45m, false, (false, false, Grading.Promoted));

    [UtFact("UTC033", B, "Nghỉ 45,5 ngày → Ở lại lớp, không kiểm tra lại")]
    public void UTC033() => Check(Grading.Fail, Grading.Fail, 45.5m, false, (false, false, Grading.Retained));
}

[Trait("Module", "GRD")]
[Trait("Function", "GradingRules.SummerDecision")]
public class F06_GradingRules_SummerDecision(ITestOutputHelper output) : UtTest(output)
{
    // Cả năm: 6 môn điểm, môn 1 = 4,0 nên chỉ còn 5 môn ≥ 5,0 (cần 6): học tập Chưa đạt.
    private static readonly List<SubjectOutcome> Year = Grd.Subjects(true, 4.0m, 6.0m, 6.0m, 6.0m, 6.0m, 6.0m);

    private void Check(Dictionary<int, (decimal?, bool?)> retest, bool needsRetest, bool needsSummer, bool? summerPassed, bool finalGrade,
        (string?, string) expected, string input)
    {
        E.Case("None (pure function). Year results: subject 1 = 4.0 (below 5), subjects 2–6 = 6.0, comment subject Đạt → academic Chưa đạt",
            input, $"Return: AcademicLevel = {expected.Item1 ?? "null"}, Outcome = {expected.Item2}");
        var r = E.Returns(() => GradingRules.SummerDecision(Year, retest, needsRetest, needsSummer, summerPassed, finalGrade));
        Assert.Equal(expected, r);
    }

    [UtFact("UTC034", N, "Kiểm tra lại môn 1 được 6,0 → học tập Đạt, Lên lớp")]
    public void UTC034() => Check(new() { [1] = (6.0m, null) }, true, false, null, false, (Grading.Pass, Grading.Promoted),
        "retest: subject 1 = 6.0; needsRetest = true, needsSummer = false, finalGrade = false");

    [UtFact("UTC035", A, "Kiểm tra lại môn 1 được 4,5 → vẫn Chưa đạt, Ở lại lớp")]
    public void UTC035() => Check(new() { [1] = (4.5m, null) }, true, false, null, false, (Grading.Fail, Grading.Retained),
        "retest: subject 1 = 4.5; needsRetest = true");

    [UtFact("UTC036", A, "Không dự kiểm tra lại → giữ kết quả cũ, Ở lại lớp")]
    public void UTC036() => Check(new(), true, false, null, false, (Grading.Fail, Grading.Retained), "retest: none; needsRetest = true");

    [UtFact("UTC037", N, "Chỉ rèn luyện hè, được đánh giá Đạt, khối 9 → Hoàn thành chương trình")]
    public void UTC037() => Check(new(), false, true, true, true, (null, Grading.Graduated), "needsRetest = false, needsSummer = true, summerPassed = true, finalGrade = true");

    [UtFact("UTC038", A, "Rèn luyện hè chưa được đánh giá → Ở lại lớp")]
    public void UTC038() => Check(new(), false, true, null, false, (null, Grading.Retained), "needsRetest = false, needsSummer = true, summerPassed = null");

    [UtFact("UTC039", B, "Kiểm tra lại đạt nhưng rèn luyện hè Chưa đạt → Ở lại lớp")]
    public void UTC039() => Check(new() { [1] = (5.0m, null) }, true, true, false, false, (Grading.Pass, Grading.Retained),
        "retest: subject 1 = 5.0 (boundary); needsRetest = true, needsSummer = true, summerPassed = false");
}

[Trait("Module", "GRD")]
[Trait("Function", "GradingRules.AbsentDays")]
public class F07_GradingRules_AbsentDays(ITestOutputHelper output) : UtTest(output)
{
    private static readonly DateOnly D1 = new(2026, 11, 2), D2 = new(2026, 11, 3);

    private void Check((DateOnly, string, bool)[] periods, decimal expected, string input)
    {
        E.Case("None (pure function). TT22: 1 absent day = all marked lessons of the day absent; a whole half-day absent on a two-session day = 0.5; single lessons do not count",
            input, $"Return: {expected}");
        var r = E.Returns(() => GradingRules.AbsentDays(periods));
        Assert.Equal(expected, r);
    }

    [UtFact("UTC040", N, "Vắng cả 3 tiết sáng của ngày chỉ học sáng → 1 ngày")]
    public void UTC040() => Check([(D1, "Morning", true), (D1, "Morning", true), (D1, "Morning", true)], 1m, "02/11: 3 morning lessons, all absent");

    [UtFact("UTC041", N, "Ngày học hai buổi, vắng trọn buổi chiều → 0,5 ngày")]
    public void UTC041() => Check([(D1, "Morning", false), (D1, "Morning", false), (D1, "Afternoon", true), (D1, "Afternoon", true)], 0.5m,
        "02/11: morning present, both afternoon lessons absent");

    [UtFact("UTC042", B, "Vắng lẻ 1 tiết trong buổi → 0")]
    public void UTC042() => Check([(D1, "Morning", true), (D1, "Morning", false), (D1, "Morning", false)], 0m, "02/11: 1 of 3 morning lessons absent");

    [UtFact("UTC043", N, "Hai ngày vắng trọn → 2")]
    public void UTC043() => Check([(D1, "Morning", true), (D2, "Morning", true), (D2, "Afternoon", true)], 2m, "02/11 and 03/11 all lessons absent");

    [UtFact("UTC044", B, "Không có tiết nào → 0")]
    public void UTC044() => Check([], 0m, "no lesson");

    [UtFact("UTC045", N, "Ngày 1 vắng trọn, ngày 2 vắng trọn buổi sáng (học hai buổi) → 1,5")]
    public void UTC045() => Check([(D1, "Morning", true), (D1, "Afternoon", true), (D2, "Morning", true), (D2, "Afternoon", false)], 1.5m,
        "02/11 all absent; 03/11 morning absent, afternoon present");
}

[Trait("Module", "GRD")]
[Trait("Function", "GradebookService.SaveAsync")]
public class F08_GradebookService_SaveAsync(ITestOutputHelper output) : UtTest(output)
{
    private const string Pre = "Caller = kientdcb100005 (Trần Đức Kiên), teaches Toán in 6A1 (published timetable, Semester 1); "
                               + "6A1 has no score yet; entry window of Semester 1 = 05/09/2026 – 15/01/2027 (open); now = 23/11/2026";

    private static GradebookCellInput Cell(int student, string kind, byte seq, decimal? v, bool? ok = null) => new(student, kind, seq, v, ok);

    private static async Task<UtEnv> EnvAsync(int caller = Ut.Kien, Action<MSMS.Api.Data.MsmsDbContext>? arrange = null)
    {
        var env = await UtEnv.CreateAsync(UtEnv.Nov23);
        if (arrange is not null) await env.ArrangeAsync(arrange);
        env.As(caller);
        return env;
    }

    private async Task<GradebookDto> Saves(UtEnv env, GradebookSaveRequest r)
    {
        var d = await E.ReturnsAsync(async () =>
        {
            var x = await env.Get<GradebookService>().SaveAsync(r);
            return new { x.ClassName, x.SubjectName, x.LockState, Rows = x.Rows.Where(row => row.Cells.Count > 0).Select(row => new { row.FullName, Cells = row.Cells.Select(c => $"{c.Kind}{c.Seq}={c.Value?.ToString() ?? c.Passed?.ToString()}"), row.Average, row.Passed }), Dto = x };
        });
        return d.Dto;
    }

    private async Task Fails(UtEnv env, GradebookSaveRequest r, int status, string expected) =>
        await E.ThrowsAsync(status, expected, () => env.Get<GradebookService>().SaveAsync(r));

    private static GradebookSaveRequest Toan(params GradebookCellInput[] cells) => new(Ut.C6A1, Ut.Toan, Ut.Semester1, cells.ToList());

    [UtFact("UTC046", N, "Nhập TX1 = 8,5 cho Trần Văn Thắng → lưu, sổ trả lại ô mới")]
    public async Task UTC046()
    {
        E.Case(Pre, "class 6A1, Toán, Semester 1, cells = [thangtvhs100034 TX1 = 8.5]", "Saved; returned gradebook shows Regular 1 = 8.5 for Trần Văn Thắng; Average = null (not enough)");
        await using var env = await EnvAsync();
        var d = await Saves(env, Toan(Cell(Ut.Thang, Grading.Regular, 1, 8.5m)));
        var row = d.Rows.Single(r => r.StudentId == Ut.Thang);
        Assert.Equal(8.5m, Assert.Single(row.Cells).Value);
        Assert.Null(row.Average);
    }

    [UtFact("UTC047", N, "Nhập đủ 4 TX, GK, CK → tính trung bình học kỳ 7,6")]
    public async Task UTC047()
    {
        E.Case(Pre, "cells for thangtvhs100034: TX1–4 = 8, 7, 9, 6; Midterm = 7; Final = 8", "Saved; Average = 7.6");
        await using var env = await EnvAsync();
        var d = await Saves(env, Toan(Cell(Ut.Thang, Grading.Regular, 1, 8), Cell(Ut.Thang, Grading.Regular, 2, 7), Cell(Ut.Thang, Grading.Regular, 3, 9),
            Cell(Ut.Thang, Grading.Regular, 4, 6), Cell(Ut.Thang, Grading.Midterm, 1, 7), Cell(Ut.Thang, Grading.Final, 1, 8)));
        Assert.Equal(7.6m, d.Rows.Single(r => r.StudentId == Ut.Thang).Average);
    }

    [UtFact("UTC048", B, "Điểm 0 và 10 → lưu được")]
    public async Task UTC048()
    {
        E.Case(Pre, "cells = [thangtvhs100034 TX1 = 0, hieunqhs100038 TX1 = 10]", "Saved: 0 and 10 accepted");
        await using var env = await EnvAsync();
        var d = await Saves(env, Toan(Cell(Ut.Thang, Grading.Regular, 1, 0), Cell(Ut.Hieu, Grading.Regular, 1, 10)));
        Assert.Equal(0m, d.Rows.Single(r => r.StudentId == Ut.Thang).Cells.Single().Value);
        Assert.Equal(10m, d.Rows.Single(r => r.StudentId == Ut.Hieu).Cells.Single().Value);
    }

    [UtFact("UTC049", B, "Điểm 10,1 → 400")]
    public async Task UTC049()
    {
        E.Case(Pre, "cells = [thangtvhs100034 TX1 = 10.1]", "400 \"Trần Văn Thắng: điểm phải từ 0 đến 10, lấy tới một chữ số thập phân.\"");
        await using var env = await EnvAsync();
        await Fails(env, Toan(Cell(Ut.Thang, Grading.Regular, 1, 10.1m)), 400, "Trần Văn Thắng: điểm phải từ 0 đến 10, lấy tới một chữ số thập phân.");
    }

    [UtFact("UTC050", B, "Điểm -0,5 → 400")]
    public async Task UTC050()
    {
        E.Case(Pre, "cells = [thangtvhs100034 TX1 = -0.5]", "400 \"Trần Văn Thắng: điểm phải từ 0 đến 10, lấy tới một chữ số thập phân.\"");
        await using var env = await EnvAsync();
        await Fails(env, Toan(Cell(Ut.Thang, Grading.Regular, 1, -0.5m)), 400, "Trần Văn Thắng: điểm phải từ 0 đến 10, lấy tới một chữ số thập phân.");
    }

    [UtFact("UTC051", A, "Điểm 7,25 (hai chữ số thập phân) → 400")]
    public async Task UTC051()
    {
        E.Case(Pre, "cells = [thangtvhs100034 TX1 = 7.25]", "400 \"Trần Văn Thắng: điểm phải từ 0 đến 10, lấy tới một chữ số thập phân.\"");
        await using var env = await EnvAsync();
        await Fails(env, Toan(Cell(Ut.Thang, Grading.Regular, 1, 7.25m)), 400, "Trần Văn Thắng: điểm phải từ 0 đến 10, lấy tới một chữ số thập phân.");
    }

    [UtFact("UTC052", N, "Để trống ô đã có điểm → xóa điểm")]
    public async Task UTC052()
    {
        E.Case(Pre + " / thangtvhs100034 already has TX1 = 6 (test data)", "cells = [thangtvhs100034 TX1 = (empty)]", "Saved; the score row is deleted");
        await using var env = await EnvAsync(arrange: db => db.Score.Add(new Score { StudentId = Ut.Thang, SubjectId = Ut.Toan, SemesterId = Ut.Semester1,
            Kind = Grading.Regular, Seq = 1, Value = 6, UpdatedByPersonId = Ut.Kien, UpdatedAt = UtArrange.Created }));
        await Saves(env, Toan(Cell(Ut.Thang, Grading.Regular, 1, null)));
        await using var db = env.NewDb();
        var left = await db.Score.CountAsync(s => s.StudentId == Ut.Thang && s.SubjectId == Ut.Toan && s.SemesterId == Ut.Semester1);
        E.Actual("Score rows left", left);
        Assert.Equal(0, left);
    }

    [UtFact("UTC053", A, "Không có ô nào → 400")]
    public async Task UTC053()
    {
        E.Case(Pre, "cells = [] (empty)", "400 \"Chưa có ô điểm nào thay đổi.\"");
        await using var env = await EnvAsync();
        await Fails(env, Toan(), 400, "Chưa có ô điểm nào thay đổi.");
    }

    [UtFact("UTC054", A, "Học sinh lớp khác (8A1) → 400")]
    public async Task UTC054()
    {
        E.Case(Pre, "cells = [datmxhs100067 (8A1) TX1 = 8]", "400 \"Có học sinh không thuộc lớp này. Tải lại sổ điểm rồi nhập lại.\"");
        await using var env = await EnvAsync();
        await Fails(env, Toan(Cell(Ut.Dat, Grading.Regular, 1, 8)), 400, "Có học sinh không thuộc lớp này. Tải lại sổ điểm rồi nhập lại.");
    }

    [UtFact("UTC055", A, "Môn điểm nhưng ghi Đạt → 400")]
    public async Task UTC055()
    {
        E.Case(Pre, "cells = [thangtvhs100034 TX1 Passed = true]", "400 \"Môn chấm điểm chỉ nhập điểm số.\"");
        await using var env = await EnvAsync();
        await Fails(env, Toan(Cell(Ut.Thang, Grading.Regular, 1, null, true)), 400, "Môn chấm điểm chỉ nhập điểm số.");
    }

    [UtFact("UTC056", N, "Môn nhận xét GDTC, giáo viên dạy ghi Đạt → lưu")]
    public async Task UTC056()
    {
        E.Case("Caller = thanhlvcb100030 (Lò Văn Thành), teaches GDTC (comment subject, 3 regular columns) in 6A1; window open",
            "class 6A1, GDTC, Semester 1, cells = [thangtvhs100034 TX1 = Đạt]", "Saved; Regular 1 = Đạt");
        await using var env = await EnvAsync(Ut.Thanh);
        var d = await Saves(env, new(Ut.C6A1, Ut.Gdtc, Ut.Semester1, [Cell(Ut.Thang, Grading.Regular, 1, null, true)]));
        Assert.True(d.Rows.Single(r => r.StudentId == Ut.Thang).Cells.Single().Passed);
    }

    [UtFact("UTC057", A, "Môn nhận xét nhưng nhập điểm số → 400")]
    public async Task UTC057()
    {
        E.Case("Caller = thanhlvcb100030 (Lò Văn Thành), teaches GDTC in 6A1", "class 6A1, GDTC, cells = [thangtvhs100034 TX1 = 8]",
            "400 \"Môn đánh giá bằng nhận xét chỉ ghi Đạt hoặc Chưa đạt.\"");
        await using var env = await EnvAsync(Ut.Thanh);
        await Fails(env, new(Ut.C6A1, Ut.Gdtc, Ut.Semester1, [Cell(Ut.Thang, Grading.Regular, 1, 8)]), 400, "Môn đánh giá bằng nhận xét chỉ ghi Đạt hoặc Chưa đạt.");
    }

    [UtFact("UTC058", A, "Chủ nhiệm 6A1 không dạy Ngữ văn → chỉ được xem, 403")]
    public async Task UTC058()
    {
        E.Case("Caller = kientdcb100005, homeroom teacher of 6A1, does not teach Ngữ văn", "class 6A1, Ngữ văn, cells = [thangtvhs100034 TX1 = 8]",
            "403 \"Bạn chỉ được xem sổ điểm này.\"");
        await using var env = await EnvAsync();
        await Fails(env, new(Ut.C6A1, Ut.Van, Ut.Semester1, [Cell(Ut.Thang, Grading.Regular, 1, 8)]), 403, "Bạn chỉ được xem sổ điểm này.");
    }

    [UtFact("UTC059", A, "Giáo viên không dạy, không chủ nhiệm 6A1 → 403")]
    public async Task UTC059()
    {
        E.Case("Caller = phuonghtcb100025 (Hồ Thanh Phương), neither teaches Toán in 6A1 nor homeroom of 6A1", "class 6A1, Toán, cells = [thangtvhs100034 TX1 = 8]",
            "403 \"Không có quyền xem sổ điểm này.\"");
        await using var env = await EnvAsync(Ut.PhuongHt);
        await Fails(env, Toan(Cell(Ut.Thang, Grading.Regular, 1, 8)), 403, "Không có quyền xem sổ điểm này.");
    }

    [UtFact("UTC060", B, "Hạn nhập kết thúc hôm qua (22/11) → 400 sổ đã khóa")]
    public async Task UTC060()
    {
        E.Case(Pre.Replace("(open)", "") + " / Test data: entry window of Semester 1 ends 22/11/2026", "cells = [thangtvhs100034 TX1 = 8]",
            "400 \"Đã hết hạn nhập Học kỳ 1 (22/11/2026).\"");
        await using var env = await EnvAsync(arrange: db => db.Semester.Single(s => s.SemesterId == Ut.Semester1).GradeEntryUntil = new DateOnly(2026, 11, 22));
        await Fails(env, Toan(Cell(Ut.Thang, Grading.Regular, 1, 8)), 400, "Đã hết hạn nhập Học kỳ 1 (22/11/2026).");
    }

    [UtFact("UTC061", N, "Hết hạn nhưng Hiệu trưởng đã mở lại sổ tới 25/11 → lưu được")]
    public async Task UTC061()
    {
        E.Case(Pre.Replace("(open)", "") + " / Test data: window ended 22/11/2026; the Principal unlocked 6A1 Toán Semester 1 until 25/11/2026",
            "cells = [thangtvhs100034 TX1 = 8]", "Saved; LockState = Unlocked");
        await using var env = await EnvAsync(arrange: db =>
        {
            db.Semester.Single(s => s.SemesterId == Ut.Semester1).GradeEntryUntil = new DateOnly(2026, 11, 22);
            db.GradeUnlock.Add(new GradeUnlock { ClassId = Ut.C6A1, SubjectId = Ut.Toan, SemesterId = Ut.Semester1, Until = new DateOnly(2026, 11, 25),
                Reason = "Bổ sung điểm", UnlockedByPersonId = Ut.Trung, UnlockedAt = UtArrange.Created });
        });
        var d = await Saves(env, Toan(Cell(Ut.Thang, Grading.Regular, 1, 8)));
        Assert.Equal("Unlocked", d.LockState);
    }

    [UtFact("UTC062", A, "Học kỳ 2 chưa có thời khóa biểu phát hành → 400")]
    public async Task UTC062()
    {
        E.Case("Caller = kientdcb100005, homeroom teacher of 6A1; Semester 2 has no published timetable yet", "class 6A1, Toán, Semester 2, cells = [thangtvhs100034 TX1 = 8]",
            "400 \"Lớp 6A1 không học môn Toán trong Học kỳ 2 theo thời khóa biểu đã phát hành.\"");
        await using var env = await EnvAsync();
        await Fails(env, new(Ut.C6A1, Ut.Toan, Ut.Semester2, [Cell(Ut.Thang, Grading.Regular, 1, 8)]), 400,
            "Lớp 6A1 không học môn Toán trong Học kỳ 2 theo thời khóa biểu đã phát hành.");
    }

    [UtFact("UTC063", A, "Lớp không tồn tại → 404")]
    public async Task UTC063()
    {
        E.Case(Pre, "classId = 999 (not existing), Toán, Semester 1", "404 \"Không tìm thấy lớp.\"");
        await using var env = await EnvAsync();
        await Fails(env, new(999, Ut.Toan, Ut.Semester1, [Cell(Ut.Thang, Grading.Regular, 1, 8)]), 404, "Không tìm thấy lớp.");
    }

    [UtFact("UTC064", N, "Giáo viên Toán 6A3 (kientdcb100010) nhập điểm cho Đỗ Gia Dũng → lưu (kịch bản demo 4.4)")]
    public async Task UTC064()
    {
        E.Case("Caller = kientdcb100010 (Trần Đức Kiên, KIENTD02), teaches Toán in 6A3 (PH2); 6A3 has no Toán score yet; window open; now = 23/11/2026",
            "class 6A3, Toán, Semester 1, cells = [dungdghs100081 (Đỗ Gia Dũng) TX1 = 7.5, Midterm = 6]", "Saved; Regular 1 = 7.5, Midterm = 6 for Đỗ Gia Dũng");
        await using var env = await EnvAsync(Ut.Kien02);
        var d = await Saves(env, new(Ut.C6A3, Ut.Toan, Ut.Semester1, [Cell(Ut.GiaDung, Grading.Regular, 1, 7.5m), Cell(Ut.GiaDung, Grading.Midterm, 1, 6)]));
        Assert.Equal(2, d.Rows.Single(r => r.StudentId == Ut.GiaDung).Cells.Count);
    }

    [UtFact("UTC065", A, "Giáo viên Toán 6A1 nhập sổ 6A3 (phân hiệu 2, không dạy) → 403")]
    public async Task UTC065()
    {
        E.Case("Caller = kientdcb100005 (Trần Đức Kiên, KIENTD01), does not teach 6A3", "class 6A3, Toán, Semester 1, cells = [dungdghs100081 TX1 = 8]",
            "403 \"Không có quyền xem sổ điểm này.\"");
        await using var env = await EnvAsync();
        await Fails(env, new(Ut.C6A3, Ut.Toan, Ut.Semester1, [Cell(Ut.GiaDung, Grading.Regular, 1, 8)]), 403, "Không có quyền xem sổ điểm này.");
    }

    [UtFact("UTC066", A, "School Admin nhập điểm → 403 (BR-02, BR-31.2)")]
    public async Task UTC066()
    {
        E.Case("Caller = admin123 (Quản trị demo, School Admin); BR-31.2: School Admin has no access to grades", "class 6A1, Toán, Semester 1, cells = [thangtvhs100034 TX1 = 8]",
            "403 \"Không có quyền xem sổ điểm này.\"");
        await using var env = await EnvAsync(Ut.Admin);
        await Fails(env, Toan(Cell(Ut.Thang, Grading.Regular, 1, 8)), 403, "Không có quyền xem sổ điểm này.");
    }

    [UtFact("UTC067", A, "Nhân viên văn phòng nhập điểm → 403 (BR-31.2)")]
    public async Task UTC067()
    {
        E.Case("Caller = hoantcb100029 (Nguyễn Thị Hòa, Office Staff); BR-31.2: Office Staff has no access to grades", "class 6A1, Toán, Semester 1, cells = [thangtvhs100034 TX1 = 8]",
            "403 \"Không có quyền xem sổ điểm này.\"");
        await using var env = await EnvAsync(Ut.Hoa);
        await Fails(env, Toan(Cell(Ut.Thang, Grading.Regular, 1, 8)), 403, "Không có quyền xem sổ điểm này.");
    }

    [UtFact("UTC068", A, "Hiệu trưởng (chỉ xem) nhập điểm → 403 (BR-30.2)")]
    public async Task UTC068()
    {
        E.Case("Caller = trungpccb100002 (Phạm Công Trung, Principal); BR-30.2: Principal only views gradebooks", "class 6A1, Toán, Semester 1, cells = [thangtvhs100034 TX1 = 8]",
            "403 \"Bạn chỉ được xem sổ điểm này.\"");
        await using var env = await EnvAsync(Ut.Trung);
        await Fails(env, Toan(Cell(Ut.Thang, Grading.Regular, 1, 8)), 403, "Bạn chỉ được xem sổ điểm này.");
    }

    [UtFact("UTC069", B, "Năm học đã duyệt kết quả, dù sổ đang được mở lại → 400 khóa hẳn (BR-31.2)")]
    public async Task UTC069()
    {
        E.Case(Pre + " / Test data: year 2026-2027 results approved; the Principal had reopened 6A1 Toán Semester 1 until 25/11/2026",
            "cells = [thangtvhs100034 TX1 = 8]", "400 \"Năm học 2026-2027 đã duyệt kết quả nên sổ điểm đã khóa hẳn.\"");
        await using var env = await EnvAsync(arrange: db =>
        {
            db.AcademicYear.Single(y => y.AcademicYearId == Ut.Year).ResultsApprovedAt = UtArrange.Created;
            db.GradeUnlock.Add(new GradeUnlock { ClassId = Ut.C6A1, SubjectId = Ut.Toan, SemesterId = Ut.Semester1, Until = new DateOnly(2026, 11, 25),
                Reason = "Bổ sung điểm", UnlockedByPersonId = Ut.Trung, UnlockedAt = UtArrange.Created });
        });
        await Fails(env, Toan(Cell(Ut.Thang, Grading.Regular, 1, 8)), 400, "Năm học 2026-2027 đã duyệt kết quả nên sổ điểm đã khóa hẳn.");
    }
}

[Trait("Module", "GRD")]
[Trait("Function", "YearResultService.ApproveAsync")]
public class F09_YearResultService_ApproveAsync(ITestOutputHelper output) : UtTest(output)
{
    private const string Principal = "Caller = trungpccb100002 (Phạm Công Trung, Principal)";
    private const string Past = "Year 2025-2026 (classes 6B1, 9B1) has full year scores and conduct for every pupil";

    /// <summary>Đưa năm 2025-2026 về trạng thái chưa duyệt (xóa kết quả đã chụp) để duyệt lại. Trả về số kết quả demo đã có.</summary>
    private static async Task<int> UnapprovePastYearAsync(UtEnv env)
    {
        var count = 0;
        await env.ArrangeAsync(db =>
        {
            var results = db.YearResult.Where(r => r.AcademicYearId == Ut.PastYear).ToList();
            count = results.Count;
            db.YearResult.RemoveRange(results);
            db.RetestScore.RemoveRange(db.RetestScore.Where(r => r.AcademicYearId == Ut.PastYear));
            var y = db.AcademicYear.Single(x => x.AcademicYearId == Ut.PastYear);
            y.ResultsApprovedAt = null;
            y.ResultsApprovedByPersonId = null;
            y.SummerApprovedAt = null;
        });
        return count;
    }

    private static async Task<UtEnv> EnvAsync(int caller = Ut.Trung)
    {
        var env = await UtEnv.CreateAsync(UtEnv.Nov23);
        env.As(caller);
        return env;
    }

    private async Task Fails(UtEnv env, int yearId, int status, string expected) =>
        await E.ThrowsAsync(status, expected, () => env.Get<YearResultService>().ApproveAsync(yearId));

    [UtFact("UTC070", N, "Duyệt năm 2025-2026 đủ điểm → chụp kết quả mọi học sinh, ghi thời điểm duyệt và Audit")]
    public async Task UTC070()
    {
        E.Case(Principal + " / " + Past + "; test data: the year is set back to not approved", "yearId = 2025-2026",
            "Year approved: ResultsApprovedAt = now; one YearResult per pupil (same count as the demo snapshot); Audit Log \"Duyệt kết quả năm học\"");
        await using var env = await EnvAsync();
        var expected = await UnapprovePastYearAsync(env);
        var r = await E.ReturnsAsync(async () => (await env.Get<YearResultService>().ApproveAsync(Ut.PastYear)).Rows.Count);
        await using var db = env.NewDb();
        var y = await db.AcademicYear.SingleAsync(x => x.AcademicYearId == Ut.PastYear);
        var results = await db.YearResult.CountAsync(x => x.AcademicYearId == Ut.PastYear);
        var audit = await db.AuditLog.CountAsync(l => l.Action == AuditActions.ApproveYearResults);
        E.Actual($"ResultsApprovedAt = {y.ResultsApprovedAt}; YearResult rows = {results} (expected {expected}); audit = {audit}");
        Assert.Equal(UtEnv.Nov23, y.ResultsApprovedAt);
        Assert.Equal(Ut.Trung, y.ResultsApprovedByPersonId);
        Assert.Equal(expected, results);
        Assert.Equal(1, audit);
    }

    [UtFact("UTC071", N, "Sau khi duyệt → học sinh được báo kết quả năm")]
    public async Task UTC071()
    {
        E.Case(Principal + " / " + Past + "; test data: the year is set back to not approved", "yearId = 2025-2026",
            "Notifications created for pupils of the year (result of the year)");
        await using var env = await EnvAsync();
        await UnapprovePastYearAsync(env);
        await E.ReturnsAsync(async () => (await env.Get<YearResultService>().ApproveAsync(Ut.PastYear)).Status.ToString());
        await using var db = env.NewDb();
        var pupils = await db.YearResult.Where(x => x.AcademicYearId == Ut.PastYear).Select(x => x.StudentId).ToListAsync();
        var notified = await db.Notification.Where(n => pupils.Contains(n.RecipientPersonId)).Select(n => n.RecipientPersonId).Distinct().CountAsync();
        E.Actual($"pupils = {pupils.Count}; pupils notified = {notified}");
        Assert.True(notified > 0);
    }

    [UtFact("UTC072", N, "Sau khi duyệt → Nguyễn Hải Đăng Xuất sắc, lên lớp; Phạm Minh Châu học tập Chưa đạt, phải kiểm tra lại (kịch bản demo 4.5)")]
    public async Task UTC072()
    {
        E.Case(Principal + " / " + Past + "; test data: the year is set back to not approved", "yearId = 2025-2026",
            "dangnhhs100156 (Nguyễn Hải Đăng): Title = Outstanding, Outcome = Promoted; chaupmhs100162 (Phạm Minh Châu): AcademicLevel = Fail, NeedsRetest = true, Outcome = null (waits for summer)");
        await using var env = await EnvAsync();
        await UnapprovePastYearAsync(env);
        await E.ReturnsAsync(async () => (await env.Get<YearResultService>().ApproveAsync(Ut.PastYear)).Rows.Count);
        await using var db = env.NewDb();
        var dang = await db.YearResult.SingleAsync(x => x.AcademicYearId == Ut.PastYear && x.StudentId == Ut.Dang);
        var chau = await db.YearResult.SingleAsync(x => x.AcademicYearId == Ut.PastYear && x.StudentId == Ut.Chau);
        E.Actual($"Đăng: Title = {dang.Title}, Outcome = {dang.Outcome}; Châu: AcademicLevel = {chau.AcademicLevel}, NeedsRetest = {chau.NeedsRetest}, Outcome = {chau.Outcome ?? "null"}");
        Assert.Equal(Grading.Outstanding, dang.Title);
        Assert.Equal(Grading.Promoted, dang.Outcome);
        Assert.Equal(Grading.Fail, chau.AcademicLevel);
        Assert.True(chau.NeedsRetest);
        Assert.Null(chau.Outcome);
    }

    [UtFact("UTC073", A, "Năm đã duyệt → 400")]
    public async Task UTC073()
    {
        E.Case(Principal + " / Year 2025-2026 already approved (demo data)", "yearId = 2025-2026", "400 \"Năm học 2025-2026 đã duyệt kết quả.\"");
        await using var env = await EnvAsync();
        await Fails(env, Ut.PastYear, 400, "Năm học 2025-2026 đã duyệt kết quả.");
    }

    [UtFact("UTC074", A, "Năm hiện hành còn thiếu điểm → 400, không chụp kết quả")]
    public async Task UTC074()
    {
        E.Case(Principal + " / Year 2026-2027 is in Semester 1, scores incomplete", "yearId = 2026-2027",
            "400 \"Còn học sinh chưa đủ điểm hoặc rèn luyện cả năm: ...\"; no YearResult written");
        await using var env = await EnvAsync();
        await Fails(env, Ut.Year, 400, "Còn học sinh chưa đủ điểm hoặc rèn luyện cả năm: ...");
        await using var db = env.NewDb();
        Assert.Equal(0, await db.YearResult.CountAsync(x => x.AcademicYearId == Ut.Year));
    }

    [UtFact("UTC075", B, "Năm 2027-2028 chưa có lớp → 400")]
    public async Task UTC075()
    {
        E.Case(Principal + " / Year 2027-2028 has no class", "yearId = 2027-2028", "400 \"Năm học 2027-2028 chưa có lớp nào có học sinh.\"");
        await using var env = await EnvAsync();
        await Fails(env, Ut.NextYear, 400, "Năm học 2027-2028 chưa có lớp nào có học sinh.");
    }

    [UtFact("UTC076", A, "Năm học không tồn tại → 404")]
    public async Task UTC076()
    {
        E.Case(Principal, "yearId = 999 (not existing)", "404 \"Không tìm thấy năm học.\"");
        await using var env = await EnvAsync();
        await Fails(env, 999, 404, "Không tìm thấy năm học.");
    }

    [UtFact("UTC077", A, "Hiệu phó duyệt → 403")]
    public async Task UTC077()
    {
        E.Case("Caller = landtcb100003 (Đinh Thùy Lan, Vice Principal) / " + Past, "yearId = 2025-2026", "403 \"Chỉ Hiệu trưởng duyệt kết quả.\"");
        await using var env = await EnvAsync(Ut.Lan);
        await Fails(env, Ut.PastYear, 403, "Chỉ Hiệu trưởng duyệt kết quả.");
    }
}
