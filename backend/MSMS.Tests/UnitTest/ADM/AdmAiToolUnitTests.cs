using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using MSMS.Api.Common.Audit;
using MSMS.Api.Common.Auth;
using MSMS.Api.Common.Rules;
using MSMS.Api.Data;
using MSMS.Api.Data.Entities;
using MSMS.Api.Modules.Adm.Ai;
using MSMS.Api.Modules.Adm.Dtos;
using MSMS.Api.Modules.Adm.Services;
using MSMS.Api.Modules.Grd.Services;
using MSMS.Api.Modules.Scd.Services;
using MSMS.Tests.UnitTest.Infrastructure;
using Xunit.Abstractions;
using static MSMS.Tests.UnitTest.Infrastructure.UtType;

// Report-5.1 Unit Test, sheet ADM (bổ sung): các tool số liệu của MSMS AI, bảng học tập khi đã qua hạn nhập điểm, nội dung nhật ký.
// Clock 16/11/2026 09:00. Số mong đợi được đếm lại trực tiếp từ DB trong từng ca, không chép từ kết quả của tool.
namespace MSMS.Tests.UnitTest.ADM;

public abstract class AiToolTest(ITestOutputHelper output) : UtTest(output)
{
    protected const string Demo = "Demo data: 9 classes of 2026-2027 in 2 campuses, 15 lessons/week/class, attendance taken until 13/11/2026, semester I marks without finals (6A1, 6A3 have none); today = 16/11/2026";

    /// <summary>Gọi một tool như MSMS AI gọi, với người hỏi <paramref name="caller"/>; trả kết quả và env để đối chiếu với DB.</summary>
    protected async Task<JsonObject> Run(string tool, string args, string expected, int caller = Ut.Trung, string pre = Demo, DateTime? now = null,
        Action<MsmsDbContext>? arrange = null, Func<MsmsDbContext, JsonObject, Task>? verify = null)
    {
        E.Case(pre, $"caller = {Ut.Who(caller)}, tool = {tool}, args = {args}", expected);
        await using var env = await EnvAsync(caller, now, arrange);
        var tools = await ToolsAsync(env);
        var r = await E.ReturnsAsync(() => tools.RunAsync(tool, Json(args)));
        if (verify is not null)
        {
            await using var db = env.NewDb();
            await verify(db, r);
        }
        return r;
    }

    protected async Task Fails(string tool, string args, int status, string expected, int caller = Ut.Trung, DateTime? now = null)
    {
        E.Case(Demo, $"caller = {Ut.Who(caller)}, tool = {tool}, args = {args}", $"{status} \"{expected}\"");
        await using var env = await EnvAsync(caller, now, null);
        var tools = await ToolsAsync(env);
        await E.ThrowsAsync(status, expected, () => tools.RunAsync(tool, Json(args)));
    }

    private static async Task<UtEnv> EnvAsync(int caller, DateTime? now, Action<MsmsDbContext>? arrange)
    {
        var env = await Adm.EnvAsync(UtEnv.SeedAt, caller);
        if (arrange is not null) await env.ArrangeAsync(arrange);
        if (now is { } n) env.Clock.Now = n;   // dữ liệu demo vẫn theo 16/11/2026, chỉ đổi "hôm nay" của câu hỏi
        return env;
    }

    private static async Task<AiTools> ToolsAsync(UtEnv env) => new(env.Db, await AiScope.LoadAsync(env.Db, env.Get<CurrentUser>(), env.Get<ScopeResolver>(), env.Clock),
        env.Get<SubjectResponsibilityService>(), env.Clock, env.Get<LeadershipGradeBoard>(), env.Get<ClassSummaryService>(), env.Get<GradeData>());

    private static JsonElement Json(string args) => JsonDocument.Parse(args).RootElement.Clone();

    protected static List<JsonObject> Rows(JsonObject r) => r["rows"]!.AsArray().Select(x => x!.AsObject()).ToList();
    protected static List<string> Labels(JsonObject r) => Rows(r).Select(x => (string)x["label"]!).ToList();
    protected static double? Num(JsonObject row, string key) => row[key] is null ? null : double.Parse(row[key]!.ToJsonString(), System.Globalization.CultureInfo.InvariantCulture);
    protected static double Sum(JsonObject r, string key) => Rows(r).Sum(x => Num(x, key) ?? 0);
}

[Trait("Module", "ADM")]
[Trait("Function", "AiTools.RunAsync (attendance summary)")]
public class F07_AiTools_AttendanceSummary(ITestOutputHelper output) : AiToolTest(output)
{
    [UtFact("UTC041", N, "Chuyên cần toàn trường học kỳ này → đúng số lượt và tỷ lệ đếm từ điểm danh")]
    public Task UTC041() => Run("attendance", """{"period":"this_semester"}""", "1 row; total, marked, late equal to the attendance records; rate = (present + late) / total", verify: async (db, r) =>
    {
        var marks = await db.AttendanceRecord.Where(a => a.Session.Status == "Scheduled" && a.Session.SessionDate >= Ut.YearStart).Select(a => a.Status).ToListAsync();
        var row = Assert.Single(Rows(r));
        Assert.Equal(marks.Count, Num(row, "total"));
        Assert.Equal(marks.Count, Num(row, "marked"));
        Assert.Equal(marks.Count(m => m == "Late"), Num(row, "late"));
        Assert.Equal(Math.Round(marks.Count(m => m != "Absent") * 100.0 / marks.Count, 1), Num(row, "rate"));
    });

    [UtFact("UTC042", N, "Nhóm theo lớp → đủ 9 lớp, chuyên cần thấp lên trước")]
    public async Task UTC042()
    {
        var r = await Run("attendance", """{"period":"this_semester","group_by":"class"}""", "9 rows, rate ascending");
        Assert.Equal(9, Rows(r).Count);
        var rates = Rows(r).Select(x => Num(x, "rate")).ToList();
        Assert.Equal(rates.Order(), rates);
    }

    [UtFact("UTC043", N, "Nhóm theo thứ → từ thứ Hai đến thứ Sáu")]
    public async Task UTC043() => Assert.Equal(["Thứ Hai", "Thứ Ba", "Thứ Tư", "Thứ Năm", "Thứ Sáu"],
        Labels(await Run("attendance", """{"group_by":"weekday"}""", "5 rows in weekday order: Thứ Hai … Thứ Sáu")));

    [UtFact("UTC044", N, "Nhóm theo tiết → đúng ba tiết sáng có lịch")]
    public async Task UTC044() => Assert.Equal(["Sáng tiết 1", "Sáng tiết 2", "Sáng tiết 3"],
        Labels(await Run("attendance", """{"group_by":"period_slot"}""", "Sáng tiết 1, Sáng tiết 2, Sáng tiết 3")));

    [UtFact("UTC045", N, "Nhóm theo phân hiệu, so kỳ trước → chênh lệch = tỷ lệ kỳ này trừ kỳ trước")]
    public async Task UTC045()
    {
        var r = await Run("attendance", """{"group_by":"campus","compare_previous":true}""", "2 rows; change = rate − previous_rate; previous period = the 28 days before");
        Assert.Equal(2, Rows(r).Count);
        Assert.All(Rows(r), x => Assert.Equal(Math.Round(Num(x, "rate")!.Value - Num(x, "previous_rate")!.Value, 1), Num(x, "change")));
        Assert.Equal(("2026-09-22", "2026-10-19"), ((string)r["previous_period"]!["from"]!, (string)r["previous_period"]!["to"]!));
    }

    [UtFact("UTC046", N, "Năm học cũ nhóm theo tuần → có số liệu, tuần tăng dần")]
    public async Task UTC046()
    {
        var r = await Run("attendance", """{"school_year":"2025-2026","period":"semester_1","group_by":"week"}""", "One row per week of semester I 2025-2026, oldest first; scope starts with \"Năm học 2025-2026\"");
        Assert.StartsWith("Năm học 2025-2026", (string)r["scope"]!);
        Assert.StartsWith("Tuần ", Labels(r)[0]);
        Assert.True(Rows(r).Count > 10);
    }

    [UtFact("UTC047", A, "Hiệu phó PH1 hỏi phân hiệu 2 → 403")]
    public Task UTC047() => Fails("attendance", """{"campus_ids":[2]}""", 403, "Không có quyền xem dữ liệu của phân hiệu này.", Ut.Lan);

    [UtFact("UTC048", A, "Nhóm theo giáo viên → 400")]
    public Task UTC048() => Fails("attendance", """{"group_by":"teacher"}""", 400, "Không nhóm chuyên cần theo \"teacher\" được.");

    [UtFact("UTC049", A, "Chế độ không có → 400")]
    public Task UTC049() => Fails("attendance", """{"mode":"detail"}""", 400, "attendance không có mode \"detail\".");

    [UtFact("UTC050", A, "Tool không có → 400")]
    public Task UTC050() => Fails("finance", "{}", 400, "Không có tool \"finance\".");
}

[Trait("Module", "ADM")]
[Trait("Function", "AiTools.RunAsync (attendance, students)")]
public class F08_AiTools_AbsentStudents(ITestOutputHelper output) : AiToolTest(output)
{
    /// <summary>Em Quân (7A1) vắng mọi tiết của <paramref name="days"/> ngày học gần nhất, ngày liền trước đó có mặt.</summary>
    private static void AbsentLastDays(MsmsDbContext db, int days)
    {
        var all = db.AttendanceRecord.Include(a => a.Session).Where(a => a.StudentId == Ut.Quan).ToList().GroupBy(a => a.Session.SessionDate).OrderByDescending(g => g.Key).ToList();
        foreach (var a in all.Take(days).SelectMany(g => g)) a.Status = "Absent";
        foreach (var a in all[days]) a.Status = "Present";
    }

    [UtFact("UTC051", N, "Em vắng liền 5 ngày học → hiện đúng số ngày")]
    public async Task UTC051()
    {
        var r = await Run("attendance", """{"mode":"students","kind":"streak"}""", "total_students = 1; HS#54 with streak_days = 5",
            pre: Demo + " / quanmxhs100054 (7A1) absent in every lesson of the last 5 school days", arrange: db => AbsentLastDays(db, 5));
        var row = Assert.Single(Rows(r));
        Assert.Equal(("HS#54", 5.0), ((string)row["code"]!, Num(row, "streak_days")));
    }

    [UtFact("UTC052", B, "Vắng liền 2 ngày → chưa tính là vắng liền")]
    public async Task UTC052() => Assert.Empty(Rows(await Run("attendance", """{"mode":"students","kind":"streak"}""", "No row (a streak starts from 3 school days)",
        pre: Demo + " / quanmxhs100054 (7A1) absent in every lesson of the last 2 school days", arrange: db => AbsentLastDays(db, 2))));

    [UtFact("UTC053", N, "Em vắng không phép nhiều nhất → sắp giảm dần, không có tên học sinh")]
    public async Task UTC053()
    {
        var r = await Run("attendance", """{"mode":"students","kind":"unexcused","period":"this_semester","limit":3}""", "3 rows, absent_unexcused descending; codes HS#… only, no name",
            pre: Demo + " / quanmxhs100054 (7A1) absent without leave in every lesson of the last 5 school days", arrange: db => AbsentLastDays(db, 5));
        Assert.Equal("HS#54", (string)Rows(r)[0]["code"]!);
        var n = Rows(r).Select(x => Num(x, "absent_unexcused")).ToList();
        Assert.Equal(n.OrderDescending(), n);
        Assert.DoesNotContain("Mai Xuân Quân", r.ToJsonString(new JsonSerializerOptions { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }));
    }

    [UtFact("UTC054", A, "Hỏi vắng liền của năm học cũ → 400")]
    public Task UTC054() => Fails("attendance", """{"mode":"students","kind":"streak","school_year":"2025-2026"}""", 400, "Vắng liền chỉ xem cho hiện tại (tính tới hôm qua), không theo năm học cũ.");

    [UtFact("UTC055", A, "Loại danh sách không có → 400")]
    public Task UTC055() => Fails("attendance", """{"mode":"students","kind":"late"}""", 400, "Không có loại \"late\".");
}

[Trait("Module", "ADM")]
[Trait("Function", "AiScope.PeriodFor")]
public class F09_AiScope_PeriodFor(ITestOutputHelper output) : AiToolTest(output)
{
    private async Task Period(string args, string from, string to, string name)
    {
        var r = await Run("attendance", args, $"period {from} → {to}, \"{name}\"");
        var p = r["period"]!;
        Assert.Equal((from, to), ((string)p["from"]!, (string)p["to"]!));
        Assert.StartsWith(name, (string)p["display"]!);
    }

    [UtFact("UTC056", N, "Tuần này → từ thứ Hai tới hôm nay")]
    public Task UTC056() => Period("""{"period":"this_week"}""", "2026-11-16", "2026-11-16", "Tuần này");

    [UtFact("UTC057", N, "Tuần trước → trọn 7 ngày")]
    public Task UTC057() => Period("""{"period":"last_week"}""", "2026-11-09", "2026-11-15", "Tuần trước");

    [UtFact("UTC058", N, "Hôm nay")]
    public Task UTC058() => Period("""{"period":"today"}""", "2026-11-16", "2026-11-16", "Hôm nay");

    [UtFact("UTC059", N, "Tháng này → tới hôm nay")]
    public Task UTC059() => Period("""{"period":"this_month"}""", "2026-11-01", "2026-11-16", "Tháng này");

    [UtFact("UTC060", N, "Tháng trước → trọn tháng 10")]
    public Task UTC060() => Period("""{"period":"last_month"}""", "2026-10-01", "2026-10-31", "Tháng trước");

    [UtFact("UTC061", B, "Cả năm học → cắt ở hôm nay")]
    public Task UTC061() => Period("""{"period":"this_school_year"}""", "2026-09-05", "2026-11-16", "Năm học 2026-2027");

    [UtFact("UTC062", N, "Tháng 9 của năm hiện tại → thuộc năm 2026")]
    public Task UTC062() => Period("""{"period":"month","month":9}""", "2026-09-01", "2026-09-30", "Tháng 9/2026");

    [UtFact("UTC063", B, "Tháng 3 của năm học cũ → thuộc năm sau khai giảng (2026)")]
    public Task UTC063() => Period("""{"school_year":"2025-2026","period":"month","month":3}""", "2026-03-01", "2026-03-31", "Tháng 3/2026");

    [UtFact("UTC064", N, "Kỳ tự chọn")]
    public Task UTC064() => Period("""{"period":"custom","from":"2026-10-05","to":"2026-10-09"}""", "2026-10-05", "2026-10-09", "05/10/2026");

    [UtFact("UTC065", A, "Kỳ tự chọn ngược ngày → 400")]
    public Task UTC065() => Fails("attendance", """{"period":"custom","from":"2026-10-09","to":"2026-10-05"}""", 400, "Ngày bắt đầu sau ngày kết thúc.");

    [UtFact("UTC066", A, "Kỳ tự chọn sai dạng ngày → 400")]
    public Task UTC066() => Fails("attendance", """{"period":"custom","from":"05/10/2026","to":"2026-10-09"}""", 400, "Kỳ tự chọn cần from và to dạng yyyy-MM-dd.");

    [UtFact("UTC067", A, "Tháng 13 → 400")]
    public Task UTC067() => Fails("attendance", """{"period":"month","month":13}""", 400, "Kỳ month cần tham số month từ 1 đến 12.");

    [UtFact("UTC068", A, "Học kỳ II chưa tới → 400")]
    public Task UTC068() => Fails("attendance", """{"period":"semester_2"}""", 400, "Kỳ 18/01/2027–31/05/2027 chưa tới (hôm nay là 16/11/2026) nên chưa có số liệu.");

    [UtFact("UTC069", A, "Năm học cũ mà hỏi tuần này → 400")]
    public Task UTC069() => Fails("attendance", """{"school_year":"2025-2026","period":"this_week"}""", 400, "Kỳ \"this_week\" tính theo hôm nay nên chỉ dùng cho năm học hiện tại...");

    [UtFact("UTC070", A, "Kỳ không có → 400")]
    public Task UTC070() => Fails("attendance", """{"period":"next_year"}""", 400, "Kỳ \"next_year\" không hợp lệ.");

    [UtFact("UTC071", A, "Năm học không có dữ liệu → 400")]
    public Task UTC071() => Fails("attendance", """{"school_year":"2019-2020"}""", 400, "Không có năm học \"2019-2020\". Các năm học có dữ liệu: ...");

    [UtFact("UTC072", A, "Lọc lớp hiện tại trong năm học cũ → 400")]
    public Task UTC072() => Fails("attendance", """{"school_year":"2025-2026","class_ids":[1]}""", 400, "Danh mục lớp là của năm học hiện tại. Với năm học cũ hãy lọc theo khối...");
}

[Trait("Module", "ADM")]
[Trait("Function", "AiTools.RunAsync (homework)")]
public class F10_AiTools_Homework(ITestOutputHelper output) : AiToolTest(output)
{
    private static readonly DateTime From = new(2026, 10, 20);

    private static IQueryable<SubmissionAnswer> Answers(MsmsDbContext db) => db.SubmissionAnswer.Where(a => a.Submission.SubmittedAt != null && a.IsCorrect != null
        && a.Submission.Assignment.DueAt >= From && a.Submission.Assignment.DueAt <= UtEnv.SeedAt);

    [UtFact("UTC073", N, "Nhóm theo mức độ → tỷ lệ đúng khớp với câu trả lời đã chấm")]
    public Task UTC073() => Run("homework", """{"group_by":"difficulty"}""", "Rows in order Nhận biết, Thông hiểu, Vận dụng, Vận dụng cao; answers and correct_rate equal to the graded answers of the last 28 days",
        verify: async (db, r) =>
        {
            var all = await Answers(db).Select(a => new { a.AssignmentQuestion.Question.Difficulty, Ok = a.IsCorrect == true }).ToListAsync();
            Assert.NotEmpty(all);
            string[] order = [Difficulties.Recognize, Difficulties.Understand, Difficulties.Apply, Difficulties.HighApply];
            Assert.Equal(order.Where(d => all.Any(a => a.Difficulty == d)).Select(Difficulties.Label), Labels(r));
            foreach (var row in Rows(r))
            {
                var g = all.Where(a => Difficulties.Label(a.Difficulty) == (string)row["label"]!).ToList();
                Assert.Equal(g.Count, Num(row, "answers"));
                Assert.Equal(Math.Round(g.Count(a => a.Ok) * 100.0 / g.Count, 1), Num(row, "correct_rate"));
            }
        });

    [UtFact("UTC074", N, "Nhóm theo chủ đề → chủ đề làm sai nhiều lên trước, kèm tên môn")]
    public Task UTC074() => Run("homework", """{"group_by":"topic"}""", "Label \"Môn · Chủ đề\"; correct_rate ascending; only topics with at least 5 answers", verify: async (db, r) =>
    {
        var topics = (await Answers(db).Select(a => new { a.AssignmentQuestion.Question.SubjectId, a.AssignmentQuestion.Question.Topic }).ToListAsync())
            .GroupBy(x => x).Count(g => g.Count() >= 5);
        Assert.Equal(Math.Min(15, topics), Rows(r).Count);
        Assert.All(Labels(r), l => Assert.Contains(" · ", l));
        var rates = Rows(r).Select(x => Num(x, "correct_rate")).ToList();
        Assert.Equal(rates.Order(), rates);
    });

    [UtFact("UTC075", N, "Nhóm theo lớp, so kỳ trước → tỷ lệ nộp khớp số bài nộp")]
    public Task UTC075() => Run("homework", """{"group_by":"class","compare_previous":true,"sort":"name"}""", "submission_rate = submitted / recipients of assignments closed in the last 28 days; previous figures included",
        verify: async (db, r) =>
        {
            var closed = await db.Assignment.Where(a => a.DueAt >= From && a.DueAt <= UtEnv.SeedAt)
                .Select(a => new { a.Class.Name, Given = a.AssignmentRecipient.Count, Done = a.Submission.Count(s => s.SubmittedAt != null) }).ToListAsync();
            Assert.Contains(Rows(r), x => Num(x, "assignments") > 0);
            foreach (var row in Rows(r))
            {
                var g = closed.Where(c => c.Name == (string)row["label"]!).ToList();
                Assert.Equal(g.Count, Num(row, "assignments"));
                Assert.Equal(g.Count == 0 ? null : Math.Round(g.Sum(x => x.Done) * 100.0 / g.Sum(x => x.Given), 1), Num(row, "submission_rate"));
                Assert.True(row.ContainsKey("previous_submission_rate") && row.ContainsKey("avg_score_change"));
            }
        });

    [UtFact("UTC076", N, "Xếp theo số bài giao, nhiều trước, nhóm theo giáo viên → mã GV#, giảm dần")]
    public async Task UTC076()
    {
        var r = await Run("homework", """{"group_by":"teacher","metric":"given","sort":"best_first"}""", "Label GV#id; given descending");
        Assert.All(Labels(r), l => Assert.StartsWith("GV#", l));
        var given = Rows(r).Select(x => Num(x, "given")).ToList();
        Assert.Equal(given.OrderDescending(), given);
    }

    [UtFact("UTC077", B, "Kỳ không có bài nào → ghi chú chưa có số liệu, không phải 0%")]
    public async Task UTC077()
    {
        var r = await Run("homework", """{"period":"custom","from":"2026-09-07","to":"2026-09-08"}""", "No row; note \"... chưa có số liệu, không phải 0%.\"");
        Assert.Empty(Rows(r));
        Assert.Contains("chưa có số liệu, không phải 0%", (string)r["note"]!);
    }

    [UtFact("UTC078", A, "Nhóm theo học sinh → 400")]
    public Task UTC078() => Fails("homework", """{"group_by":"student"}""", 400, "Không nhóm bài tập theo \"student\" được.");

    [UtFact("UTC079", A, "Môn không tồn tại → 400")]
    public Task UTC079() => Fails("homework", """{"subject_ids":[99]}""", 400, "Không tìm thấy môn được hỏi.");

    [UtFact("UTC080", A, "Tổ không tồn tại → 400")]
    public Task UTC080() => Fails("homework", """{"department_ids":[99]}""", 400, "Không tìm thấy tổ được hỏi.");
}

[Trait("Module", "ADM")]
[Trait("Function", "AiTools.RunAsync (teaching, absence)")]
public class F11_AiTools_TeacherAbsence(ITestOutputHelper output) : AiToolTest(output)
{
    private const string Leave = Demo + " / hanhhbcb100023 was on approved leave one day within the last 28 days; huyhacb100017 has approved leave later this week with lessons still pending";

    [UtFact("UTC081", N, "Toàn trường → đúng số tiết ảnh hưởng và số tiết sắp tới chưa có người dạy")]
    public Task UTC081() => Run("teaching", "{}", "absent_days = 1; affected = lessons of hanhhbcb100023 that day; pending_now = pending lessons from today", pre: Leave, verify: async (db, r) =>
    {
        var affected = await db.TeachingSession.CountAsync(s => s.TeacherAbsence != null && s.TeacherAbsence.TeacherId == Ut.Hanh);
        var pending = await db.TeachingSession.CountAsync(s => s.Status == "Pending" && s.SessionDate >= new DateOnly(2026, 11, 16));
        var row = Assert.Single(Rows(r));
        Assert.Equal((1.0, (double)affected), (Num(row, "absent_days"), Num(row, "affected_sessions")));
        Assert.Equal(Num(row, "affected_sessions"), Num(row, "substituted") + Num(row, "cancelled"));
        Assert.True(pending >= 2);
        Assert.Equal(pending, (int)r["pending_now"]!);
    });

    [UtFact("UTC082", N, "Nhóm theo giáo viên → chỉ giáo viên có vắng, kèm tổ")]
    public async Task UTC082()
    {
        var row = Assert.Single(Rows(await Run("teaching", """{"group_by":"teacher"}""", "1 row: GV#23, \"Tổ Ngữ văn\", absent_days = 1", pre: Leave)));
        Assert.Equal(("GV#23", "Tổ Ngữ văn", 1.0), ((string)row["code"]!, (string)row["department"]!, Num(row, "absent_days")));
    }

    [UtFact("UTC083", N, "Nhóm theo tổ, so kỳ trước → Tổ Ngữ văn lên đầu, kỳ trước bằng 0")]
    public async Task UTC083()
    {
        var first = Rows(await Run("teaching", """{"group_by":"department","compare_previous":true}""", "First row \"Tổ Ngữ văn\"; previous_absent_days = 0", pre: Leave))[0];
        Assert.Equal(("Tổ Ngữ văn", 0.0), ((string)first["label"]!, Num(first, "previous_absent_days")));
    }

    [UtFact("UTC084", N, "Nhóm theo tuần → đủ các tuần trong kỳ, kể cả tuần không có ai vắng")]
    public async Task UTC084()
    {
        var r = await Run("teaching", """{"group_by":"week"}""", "5 weeks (19/10 … 16/11) in order; total affected_sessions equal to the leave day", pre: Leave);
        Assert.Equal(["Tuần 19/10", "Tuần 26/10", "Tuần 02/11", "Tuần 09/11", "Tuần 16/11"], Labels(r));
        Assert.Equal(1, Rows(r).Count(x => Num(x, "affected_sessions") > 0));
    }

    [UtFact("UTC085", N, "Lọc một giáo viên có tiết đang chờ → pending_now chỉ tính tiết của người đó")]
    public Task UTC085() => Run("teaching", """{"teacher":"GV#17"}""", "absent_days = 0 (leave is still ahead); pending_now = pending lessons of huyhacb100017", pre: Leave, verify: async (db, r) =>
    {
        Assert.Equal(0, Num(Rows(r)[0], "absent_days"));
        Assert.Equal(await db.TeachingSession.CountAsync(s => s.Status == "Pending" && s.TeacherAbsence!.TeacherId == Ut.Huy), (int)r["pending_now"]!);
    });

    [UtFact("UTC086", A, "Hiệu phó PH1 hỏi giáo viên PH2 → 403")]
    public Task UTC086() => Fails("teaching", """{"teacher":"GV#12"}""", 403, "Giáo viên này không thuộc phạm vi được xem.", Ut.Lan);

    [UtFact("UTC087", A, "Nhóm theo lớp → 400")]
    public Task UTC087() => Fails("teaching", """{"group_by":"class"}""", 400, "Không nhóm giáo viên vắng theo \"class\" được.");

    [UtFact("UTC088", A, "Mã giáo viên sai dạng → 400")]
    public Task UTC088() => Fails("teaching", """{"teacher":"17"}""", 400, "Mã \"17\" không đúng dạng GV#số.");
}

[Trait("Module", "ADM")]
[Trait("Function", "AiTools.RunAsync (teaching, load)")]
public class F12_AiTools_TeachingLoad(ITestOutputHelper output) : AiToolTest(output)
{
    [UtFact("UTC089", N, "Tải dạy toàn trường → tổng số tiết bằng số ô thời khóa biểu đã phát hành")]
    public Task UTC089() => Run("teaching", """{"mode":"load"}""", "total_periods = 135 (9 classes × 15 lessons/week); at most 10 rows, periods descending", verify: async (db, r) =>
    {
        Assert.Equal(await db.TimetableEntry.CountAsync(t => t.Version.SemesterId == Ut.Semester1), (int)r["summary"]!["total_periods"]!);
        Assert.Equal(135, (int)r["summary"]!["total_periods"]!);
        var n = Rows(r).Select(x => Num(x, "periods_per_week")).ToList();
        Assert.Equal(10, n.Count);
        Assert.Equal(n.OrderDescending(), n);
        Assert.Equal((int)r["summary"]!["max_periods"]!, n[0]);
    });

    [UtFact("UTC090", N, "Người dạy ít nhất → tăng dần")]
    public async Task UTC090()
    {
        var r = await Run("teaching", """{"mode":"load","order":"bottom","limit":3}""", "3 rows, periods ascending, first = min_periods");
        var n = Rows(r).Select(x => Num(x, "periods_per_week")).ToList();
        Assert.Equal(3, n.Count);
        Assert.Equal(n.Order(), n);
        Assert.Equal((int)r["summary"]!["min_periods"]!, n[0]);
    }

    [UtFact("UTC091", N, "Nhóm theo tổ → 4 tổ, tổng tiết không đổi")]
    public async Task UTC091()
    {
        var r = await Run("teaching", """{"mode":"load","group_by":"department"}""", "4 departments; total of total_periods = 135");
        Assert.Equal(4, Rows(r).Count);
        Assert.Equal(135, Sum(r, "total_periods"));
    }

    [UtFact("UTC092", B, "Chỉ lấy người dạy trên trung bình tổ từ 2 tiết → mọi dòng đều chênh từ 2 trở lên")]
    public async Task UTC092() => Assert.All(Rows(await Run("teaching", """{"mode":"load","min_above_average":2}""", "Only teachers with difference_from_department_average ≥ 2")),
        x => Assert.True(Num(x, "difference_from_department_average") >= 2));

    [UtFact("UTC093", A, "Tải dạy của năm học cũ → 400")]
    public Task UTC093() => Fails("teaching", """{"mode":"load","school_year":"2025-2026"}""", 400, "Tải dạy chỉ có theo thời khóa biểu học kỳ hiện tại, không xem được cho năm học 2025-2026.");

    [UtFact("UTC094", A, "Nhóm tải dạy theo tuần → 400")]
    public Task UTC094() => Fails("teaching", """{"mode":"load","group_by":"week"}""", 400, "Không nhóm tải dạy theo \"week\" được.");
}

[Trait("Module", "ADM")]
[Trait("Function", "AiTools.RunAsync (grades, progress)")]
public class F13_AiTools_GradeProgress(ITestOutputHelper output) : AiToolTest(output)
{
    [UtFact("UTC095", N, "Tiến độ nhập điểm học kỳ I → 45 sổ, chưa sổ nào đủ, còn 60 ngày")]
    public async Task UTC095()
    {
        var r = await Run("grades", """{"view":"progress"}""", "books = 45 (9 classes × 5 subjects), complete_books = 0 (no final marks yet), status open, days_left = 60 (until 15/01/2027)");
        var row = Assert.Single(Rows(r));
        Assert.Equal((45.0, 0.0), (Num(row, "books"), Num(row, "complete_books")));
        Assert.Equal(("open", 60), ((string)r["status"]!, (int)r["days_left"]!));
    }

    [UtFact("UTC096", N, "Nhóm theo lớp → hai lớp chưa nhập điểm lên đầu với 0%")]
    public async Task UTC096()
    {
        var r = await Run("grades", """{"view":"progress","group_by":"class"}""", "9 rows; 6A1 and 6A3 first with filled_rate = 0");
        Assert.Equal(["6A1", "6A3"], Labels(r).Take(2).Order());
        Assert.Equal(0, Num(Rows(r)[1], "filled_rate"));
        Assert.True(Num(Rows(r)[2], "filled_rate") > 0);
    }

    private async Task Groups(string groupBy, string[] labels) =>
        Assert.Equal(labels.Order(), Labels(await Run("grades", $$"""{"view":"progress","group_by":"{{groupBy}}"}""", string.Join(", ", labels))).Order());

    [UtFact("UTC097", N, "Nhóm theo môn → 5 môn")]
    public Task UTC097() => Groups("subject", ["Toán", "Tin học", "Khoa học tự nhiên", "Ngữ văn", "Giáo dục thể chất"]);

    [UtFact("UTC098", N, "Nhóm theo tổ → 4 tổ")]
    public Task UTC098() => Groups("department", ["Tổ Toán – Tin", "Tổ Khoa học tự nhiên", "Tổ Ngữ văn", "Tổ Thể dục – Nghệ thuật"]);

    [UtFact("UTC099", N, "Nhóm theo khối → 4 khối")]
    public Task UTC099() => Groups("grade", ["Khối 6", "Khối 7", "Khối 8", "Khối 9"]);

    [UtFact("UTC100", N, "Lọc một giáo viên → chỉ sổ người đó dạy")]
    public async Task UTC100()
    {
        var row = Assert.Single(Rows(await Run("grades", """{"view":"progress","group_by":"teacher","teacher":"GV#5"}""", "1 row: GV#5 with 2 books (Toán 6A1, 7A1)")));
        Assert.Equal(("GV#5", 2.0), ((string)row["label"]!, Num(row, "books")));
    }

    [UtFact("UTC101", N, "Năm học cũ → học kỳ II đã hết hạn, mọi sổ đã đủ")]
    public async Task UTC101()
    {
        var r = await Run("grades", """{"view":"progress","school_year":"2025-2026"}""", "status closed; 10 books, all complete");
        Assert.Equal("closed", (string)r["status"]!);
        Assert.Equal((10.0, 10.0), (Num(Rows(r)[0], "books"), Num(Rows(r)[0], "complete_books")));
    }

    [UtFact("UTC102", A, "Tiến độ cả năm → 400")]
    public Task UTC102() => Fails("grades", """{"view":"progress","semester":"year"}""", 400, "Tiến độ nhập điểm xem theo từng học kỳ: chọn semester 1 hoặc 2.");

    [UtFact("UTC103", A, "Học kỳ II chưa bắt đầu → 400")]
    public Task UTC103() => Fails("grades", """{"view":"progress","semester":"2"}""", 400, "... năm học 2026-2027 chưa bắt đầu (từ 18/01/2027) nên chưa có điểm.");

    [UtFact("UTC104", A, "Học kỳ 3 → 400")]
    public Task UTC104() => Fails("grades", """{"view":"progress","semester":"3"}""", 400, "semester \"3\" không hợp lệ; dùng current, 1, 2 hoặc year.");

    [UtFact("UTC105", A, "Nhóm theo học sinh → 400")]
    public Task UTC105() => Fails("grades", """{"view":"progress","group_by":"student"}""", 400, "Không nhóm tiến độ nhập điểm theo \"student\" được.");

    [UtFact("UTC106", A, "Thiếu view → 400")]
    public Task UTC106() => Fails("grades", "{}", 400, "grades cần view: progress (tiến độ nhập điểm) hoặc results (kết quả học tập).");

    [UtFact("UTC107", A, "View không có → 400")]
    public Task UTC107() => Fails("grades", """{"view":"history"}""", 400, "grades không có view \"history\"; dùng progress hoặc results.");
}

[Trait("Module", "ADM")]
[Trait("Function", "AiTools.RunAsync (grades, results)")]
public class F14_AiTools_GradeResults(ITestOutputHelper output) : AiToolTest(output)
{
    [UtFact("UTC108", N, "Kết quả cả năm 2025-2026 đã duyệt → khớp bản chốt theo lớp")]
    public Task UTC108() => Run("grades", """{"view":"results","school_year":"2025-2026","group_by":"class"}""",
        "status approved; 6B1 and 9B1; pupils, retained, awaiting_summer, needs_retest equal to the approved year results", verify: async (db, r) =>
        {
            Assert.Equal("approved", (string)r["status"]!);
            Assert.Equal(["6B1", "9B1"], Labels(r));
            var results = await db.YearResult.Where(y => y.AcademicYearId == Ut.PastYear).Select(y => new { y.Class.Name, y.Outcome, y.NeedsRetest, y.AcademicLevel }).ToListAsync();
            foreach (var row in Rows(r))
            {
                var g = results.Where(x => x.Name == (string)row["label"]!).ToList();
                Assert.Equal(g.Count, Num(row, "pupils"));
                Assert.Equal(g.Count(x => x.Outcome == Grading.Retained), Num(row, "retained"));
                Assert.Equal(g.Count(x => x.Outcome is null), Num(row, "awaiting_summer"));
                Assert.Equal(g.Count(x => x.NeedsRetest), Num(row, "needs_retest"));
                Assert.Equal(g.Count(x => x.AcademicLevel == Grading.Good), Num(row, "academic_good"));
            }
        });

    [UtFact("UTC109", N, "Học kỳ I năm học cũ → kết quả chốt, mọi em đã xếp mức")]
    public async Task UTC109()
    {
        var r = await Run("grades", """{"view":"results","school_year":"2025-2026","semester":"1","group_by":"grade"}""", "status final; Khối 6, Khối 9; academic_not_rated = 0; no promotion figures");
        Assert.Equal("final", (string)r["status"]!);
        Assert.Equal(["Khối 6", "Khối 9"], Labels(r));
        Assert.Equal(0, Sum(r, "academic_not_rated"));
        Assert.False(Rows(r)[0].ContainsKey("promoted"));
    }

    [UtFact("UTC110", B, "Vừa qua hạn nhập điểm học kỳ I mà thiếu điểm cuối kỳ → chưa xếp được mức nào")]
    public async Task UTC110()
    {
        var r = await Run("grades", """{"view":"results","semester":"1"}""", "status final; academic_not_rated = number of pupils", pre: Demo + " / asked on 16/01/2027, one day after the entry deadline",
            now: new DateTime(2027, 1, 16, 9, 0, 0));
        var row = Assert.Single(Rows(r));
        Assert.Equal(Num(row, "pupils"), Num(row, "academic_not_rated"));
    }

    [UtFact("UTC111", B, "Đúng ngày hạn nhập điểm → vẫn chưa xếp mức, 400")]
    public Task UTC111() => Fails("grades", """{"view":"results","semester":"1"}""", 400, "... năm học 2026-2027 chưa hết hạn nhập điểm (hạn 15/01/2027) nên chưa xếp mức học lực, rèn luyện...",
        now: new DateTime(2027, 1, 15, 9, 0, 0));

    [UtFact("UTC112", A, "Hỏi kết quả cả năm khi học kỳ II chưa xong → 400")]
    public Task UTC112() => Fails("grades", """{"view":"results","semester":"year"}""", 400, "Kết quả cả năm 2026-2027 chỉ có sau khi học kỳ II hết hạn nhập điểm...");

    [UtFact("UTC113", A, "Mức học lực nhóm theo môn → 400")]
    public Task UTC113() => Fails("grades", """{"view":"results","school_year":"2025-2026","group_by":"subject"}""", 400, "Mức học lực, rèn luyện nhóm theo none, campus, grade hoặc class; không theo \"subject\".");

    [UtFact("UTC114", A, "Chỉ số không có → 400")]
    public Task UTC114() => Fails("grades", """{"view":"results","metric":"gpa"}""", 400, "results không có metric \"gpa\"; dùng levels hoặc subject_avg.");

    // ---- Điểm trung bình môn ----

    [UtFact("UTC115", N, "Điểm Toán giữa kỳ theo lớp → tạm tính; lớp chưa nhập điểm để trống, không phải 0")]
    public async Task UTC115()
    {
        var r = await Run("grades", """{"view":"results","metric":"subject_avg","subject_ids":[1],"group_by":"class"}""", "status provisional; 9 rows; 6A1 and 6A3: average null, pupils_with_result = 0, listed last");
        Assert.Equal("provisional", (string)r["status"]!);
        Assert.Equal(9, Rows(r).Count);
        Assert.Equal(["6A1", "6A3"], Labels(r).TakeLast(2).Order());
        Assert.All(Rows(r).TakeLast(2), x => Assert.Null(x["average"]));
        Assert.All(Rows(r).Take(7), x => Assert.InRange(Num(x, "average")!.Value, 3.5, 9.8));
    }

    [UtFact("UTC116", N, "Môn nhận xét (GDTC) lớp 8A1 → đếm em Chưa đạt")]
    public async Task UTC116()
    {
        var row = Assert.Single(Rows(await Run("grades", """{"view":"results","metric":"subject_avg","subject_ids":[5],"class_ids":[4]}""", "assessment comment; failed = 1 (Dương Quang Khoa)")));
        Assert.Equal(("comment", 1.0), ((string)row["assessment"]!, Num(row, "failed")));
    }

    [UtFact("UTC117", N, "Điểm cả năm 2025-2026 theo môn → chốt, đủ 5 môn")]
    public async Task UTC117()
    {
        var r = await Run("grades", """{"view":"results","metric":"subject_avg","school_year":"2025-2026","group_by":"subject","sort":"name"}""", "status final, term \"Cả năm\", 5 subjects, every pupil has a result");
        Assert.Equal(("final", "Cả năm"), ((string)r["status"]!, (string)r["term"]!));
        Assert.Equal(5, Rows(r).Count);
        Assert.All(Rows(r), x => Assert.Equal(Num(x, "pupils"), Num(x, "pupils_with_result")));
    }

    [UtFact("UTC118", A, "Không chọn môn → 400")]
    public Task UTC118() => Fails("grades", """{"view":"results","metric":"subject_avg"}""", 400, "Điểm trung bình môn cần đúng một môn (subject_ids) hoặc nhóm theo môn (group_by subject)...");

    [UtFact("UTC119", A, "Điểm môn cả năm khi năm học chưa xong → 400")]
    public Task UTC119() => Fails("grades", """{"view":"results","metric":"subject_avg","subject_ids":[1],"semester":"year"}""", 400, "Điểm cả năm 2026-2027 chỉ có sau khi học kỳ II hết hạn nhập điểm...");
}

[Trait("Module", "ADM")]
[Trait("Function", "AiTools.RunAsync (students)")]
public class F15_AiTools_Students(ITestOutputHelper output) : AiToolTest(output)
{
    [UtFact("UTC120", N, "Em điểm Toán thấp nhất → Mai Xuân Đạt (HS#67), trung bình 4,0")]
    public async Task UTC120()
    {
        var r = await Run("students", """{"mode":"ranking","metric":"subject_avg","subject_ids":[1],"order":"bottom","limit":3}""", "First row: HS#67, rank 1, subject_avg = 4; status provisional; values ascending");
        var first = Rows(r)[0];
        Assert.Equal(("HS#67", 1.0, 4.0), ((string)first["code"]!, Num(first, "rank"), Num(first, "subject_avg")));
        Assert.Equal("provisional", (string)r["status"]!);
        var n = Rows(r).Select(x => Num(x, "subject_avg")).ToList();
        Assert.Equal(n.Order(), n);
    }

    [UtFact("UTC121", N, "Xếp theo tỷ lệ nộp, kèm điều kiện chuyên cần từ 95% → mọi dòng thỏa điều kiện")]
    public async Task UTC121() => Assert.All(Rows(await Run("students", """{"mode":"ranking","metric":"submission_rate","min_attendance_rate":95}""", "submission_rate descending; attendance_rate ≥ 95 in every row")),
        x => Assert.True(Num(x, "attendance_rate") >= 95));

    [UtFact("UTC122", B, "Nhiều em cùng 100% chuyên cần → cùng hạng 1 và báo số em chưa hiện")]
    public async Task UTC122()
    {
        var r = await Run("students", """{"mode":"ranking","metric":"attendance_rate","period":"custom","from":"2026-11-09","to":"2026-11-13","limit":1}""",
            "1 row, rank 1; same_as_last_not_shown > 0 (many pupils at 100%)");
        Assert.Equal(1, Num(Assert.Single(Rows(r)), "rank"));
        Assert.True((int)r["same_as_last_not_shown"]! > 0);
    }

    [UtFact("UTC123", A, "Xếp hạng không nêu tiêu chí → 400")]
    public Task UTC123() => Fails("students", """{"mode":"ranking"}""", 400, "Xếp hạng cần metric: ...");

    [UtFact("UTC124", A, "Xếp hạng theo tiêu chí không có → 400")]
    public Task UTC124() => Fails("students", """{"mode":"ranking","metric":"overall"}""", 400, "Không xếp hạng theo \"overall\" được.");

    [UtFact("UTC125", A, "Xếp theo điểm môn mà không chọn môn → 400")]
    public Task UTC125() => Fails("students", """{"mode":"ranking","metric":"subject_avg"}""", 400, "Xếp theo điểm trung bình môn cần đúng một môn (subject_ids)...");

    [UtFact("UTC126", A, "Xếp hạng học sinh của năm học cũ → 400")]
    public Task UTC126() => Fails("students", """{"mode":"ranking","metric":"attendance_rate","school_year":"2025-2026"}""", 400, "Tool students chỉ xem học sinh của năm học hiện tại; năm học 2025-2026 ...");

    [UtFact("UTC127", A, "Chế độ không có → 400")]
    public Task UTC127() => Fails("students", "{}", 400, "students cần mode: ranking, at_risk hoặc profile.");

    [UtFact("UTC128", N, "Em cần chú ý của lớp 8A1 → có Đạt (hai môn dưới 5) và Khoa (môn nhận xét Chưa đạt)")]
    public async Task UTC128()
    {
        var r = await Run("students", """{"mode":"at_risk","class_ids":[4]}""", "HS#67 with reasons below5 Toán (4) and Khoa học tự nhiên (4.6); students_comment_fail = 1");
        var dat = Rows(r).Single(x => (string)x["code"]! == "HS#67");
        var below5 = dat["reasons"]!.AsArray().Where(x => (string)x!["kind"]! == "below5").ToDictionary(x => (string)x!["subject"]!, x => (double)x!["average"]!);
        Assert.Equal(new Dictionary<string, double> { ["Toán"] = 4.0, ["Khoa học tự nhiên"] = 4.6 }, below5);
        Assert.Equal(1, (int)r["students_comment_fail"]!);
    }

    [UtFact("UTC129", N, "Em nghỉ nhiều → có lý do chuyên cần và vắng liền")]
    public async Task UTC129()
    {
        var r = await Run("students", """{"mode":"at_risk","class_ids":[3]}""", "HS#54 with reasons attendance and streak (5 days)",
            pre: Demo + " / quanmxhs100054 (7A1) absent in every lesson of the last 5 school days", arrange: db =>
            {
                var days = db.AttendanceRecord.Include(a => a.Session).Where(a => a.StudentId == Ut.Quan).ToList().GroupBy(a => a.Session.SessionDate).OrderByDescending(g => g.Key).ToList();
                foreach (var a in days.Take(5).SelectMany(g => g)) a.Status = "Absent";
                foreach (var a in days[5]) a.Status = "Present";
            });
        var reasons = Rows(r).Single(x => (string)x["code"]! == "HS#54")["reasons"]!.AsArray();
        Assert.Contains(reasons, x => (string)x!["kind"]! == "attendance");
        Assert.Contains(reasons, x => (string)x!["kind"]! == "streak" && (int)x["days"]! == 5);
    }

    [UtFact("UTC130", N, "Hồ sơ một em giữa học kỳ I → điểm tạm tính 5 môn, không có tên")]
    public async Task UTC130()
    {
        var r = await Run("students", """{"mode":"profile","student":"HS#67"}""", "class 8A1; 5 subjects, status provisional; Toán average = 4, last in the class");
        Assert.Equal("8A1", (string)r["student"]!["class"]!);
        var g = r["grades"]!;
        Assert.Equal("provisional", (string)g["status"]!);
        Assert.Equal(5, g["subjects"]!.AsArray().Count);
        var math = g["subjects"]!.AsArray().Single(x => (string)x!["subject"]! == "Toán")!;
        Assert.Equal(4.0, (double)math["average"]!);
        Assert.Equal((int)math["ranked_pupils"]!, (int)math["class_rank"]!);
        Assert.DoesNotContain("Mai Xuân Đạt", r.ToJsonString(new JsonSerializerOptions { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }));
    }

    [UtFact("UTC131", B, "Hồ sơ sau hạn nhập điểm học kỳ I → điểm chốt; thiếu cuối kỳ nên chưa xếp học lực")]
    public async Task UTC131()
    {
        var g = (await Run("students", """{"mode":"profile","student":"HS#67"}""", "status final; academic_level = null (final marks missing)",
            pre: Demo + " / asked on 16/01/2027", now: new DateTime(2027, 1, 16, 9, 0, 0)))["grades"]!.AsObject();
        Assert.Equal("final", (string)g["status"]!);
        Assert.True(g.ContainsKey("academic_level"));
        Assert.Null(g["academic_level"]);
    }

    [UtFact("UTC132", A, "Hiệu phó PH1 xem hồ sơ học sinh PH2 → 403")]
    public Task UTC132() => Fails("students", """{"mode":"profile","student":"HS#81"}""", 403, "Học sinh này không thuộc phạm vi được xem.", Ut.Lan);

    [UtFact("UTC133", A, "Xem hồ sơ mà thiếu mã học sinh → 400")]
    public Task UTC133() => Fails("students", """{"mode":"profile"}""", 400, "Cần mã học sinh dạng HS#số.");
}

[Trait("Module", "ADM")]
[Trait("Function", "AiScope.LoadAsync")]
public class F16_AiScope_LoadAsync(ITestOutputHelper output) : UtTest(output)
{
    private async Task Fails(int caller, string pre, string expected, Action<MsmsDbContext>? arrange = null)
    {
        E.Case(pre, $"caller = {Ut.Who(caller)}", $"403 \"{expected}\"");
        await using var env = await Adm.EnvAsync(UtEnv.SeedAt, caller);
        if (arrange is not null) await env.ArrangeAsync(arrange);
        await E.ThrowsAsync(403, expected, () => AiScope.LoadAsync(env.Db, env.Get<CurrentUser>(), env.Get<ScopeResolver>(), env.Clock));
    }

    [UtFact("UTC134", A, "Giáo viên dùng MSMS AI → 403")]
    public Task UTC134() => Fails(Ut.Kien, "kientdcb100005 is a teacher", "Chỉ Hiệu trưởng và Hiệu phó dùng được MSMS AI.");

    [UtFact("UTC135", A, "Hiệu phó chưa phụ trách phân hiệu nào → 403")]
    public Task UTC135() => Fails(Ut.Lan, "landtcb100003 no longer leads any campus (test data)", "Thầy cô chưa được gán phụ trách phân hiệu nào nên chưa dùng được MSMS AI.",
        db => db.CampusLeadership.RemoveRange(db.CampusLeadership.Where(l => l.StaffId == Ut.Lan)));
}

[Trait("Module", "ADM")]
[Trait("Function", "LeadershipGradeBoard.GradesAsync")]
public class F17_LeadershipGradeBoard_Closed(ITestOutputHelper output) : UtTest(output)
{
    private const string Pre = "Asked on 16/01/2027, after the entry deadline 15/01/2027; 8A1 has 5 pupils with regular and midterm marks; final mark of Toán = 8 for all of them, no other final mark";

    private static async Task<UtEnv> EnvAsync(int caller)
    {
        var env = await Adm.EnvAsync(UtEnv.SeedAt, caller);
        await env.ArrangeAsync(db =>
        {
            foreach (var id in db.Enrollment.Where(e => e.ClassId == Ut.C8A1 && e.EndDate == null).Select(e => e.StudentId).ToList())
                db.Score.Add(new Score { StudentId = id, SubjectId = Ut.Toan, SemesterId = Ut.Semester1, Kind = Grading.Final, Seq = 1, Value = 8m, UpdatedByPersonId = Ut.PhuongLm, UpdatedAt = UtEnv.SeedAt });
        });
        env.Clock.Now = new DateTime(2027, 1, 16, 9, 0, 0);
        return env;
    }

    [UtFact("UTC136", N, "Ban giám hiệu xem bảng học tập sau hạn → có phân bố mức theo khối")]
    public async Task UTC136()
    {
        E.Case(Pre, "classes = 7A1, 8A1", "Closed = True; Academic and Conduct have rows for grades 7 and 8; pupils without all finals are Pending");
        await using var env = await EnvAsync(Ut.Trung);
        var r = (await E.ReturnsAsync(() => env.Get<LeadershipGradeBoard>().GradesAsync(Ut.Year, [(Ut.C7A1, "7A1", 7), (Ut.C8A1, "8A1", 8)])))!;
        Assert.True(r.Closed);
        Assert.Equal([7, 8], r.Academic.Select(x => x.GradeLevel));
        Assert.Equal([7, 8], r.Conduct.Select(x => x.GradeLevel));
        Assert.All(r.Academic, x => Assert.Equal((0, 5), (x.Good + x.Fair + x.Pass + x.Fail, x.Pending)));
    }

    [UtFact("UTC137", N, "Chủ nhiệm xem bảng học tập lớp sau hạn → có phân bố học lực, rèn luyện và em cần chú ý")]
    public async Task UTC137()
    {
        E.Case(Pre, "class = 8A1", "Closed = True; Results = Học lực, Rèn luyện (each covering 5 pupils); ConductMissing = 5; Mai Xuân Đạt still at risk in Khoa học tự nhiên");
        await using var env = await EnvAsync(Ut.Hanh);
        var r = (await E.ReturnsAsync(() => env.Get<LeadershipGradeBoard>().HomeroomAsync(Ut.Year, Ut.C8A1, "8A1", 8)))!;
        Assert.Equal(["Học lực", "Rèn luyện"], r.Results.Select(x => x.Name));
        Assert.All(r.Results, x => Assert.Equal(5, x.Good + x.Fair + x.Pass + x.Fail + x.Pending));
        Assert.Equal(5, r.ConductMissing);
        Assert.Contains(r.AtRisk.Single(p => p.StudentId == Ut.Dat).Marks, m => m.SubjectName == "Khoa học tự nhiên");
    }

    [UtFact("UTC138", N, "Tổ trưởng xem bảng học tập của tổ sau hạn → phân bố điểm trung bình môn Toán đúng số em đã đủ điểm")]
    public async Task UTC138()
    {
        E.Case(Pre, "subjects = Toán", "1 band group \"Toán\": the 5 pupils of 8A1 are placed (Đạt, final 8 with 4.0 before → Pass), all others Pending");
        await using var env = await EnvAsync(Ut.Khoa);
        var r = (await E.ReturnsAsync(() => env.Get<LeadershipGradeBoard>().DepartmentAsync(Ut.Year, [Ut.Toan])))!;
        var band = Assert.Single(r.Bands);
        Assert.Equal("Toán", band.Name);
        Assert.Equal(5, band.Good + band.Fair + band.Pass + band.Fail);
        Assert.True(band.Pending > 0);
        Assert.True(band.Pass >= 1);   // Đạt: (4 cột 4,0 + 2 × 4,0 + 3 × 8) / 9 = 5,3
    }
}

[Trait("Module", "ADM")]
[Trait("Function", "AuditLogService.GetAsync (grades and names)")]
public class F18_AuditLogService_GetAsync_Names(ITestOutputHelper output) : UtTest(output)
{
    private async Task<AuditLogDetailDto> Gets(AuditLog log, string pre, string expected)
    {
        E.Case(pre, "auditId = id of that entry", expected);
        await using var env = await Adm.EnvAsync(UtEnv.Nov10, Ut.Admin);
        await env.ArrangeAsync(db => { db.AuditLog.Add(log); });
        return await E.ReturnsAsync(() => env.Get<AuditLogService>().GetAsync(log.AuditId));
    }

    private static string Value(AuditLogDetailDto d, string key) => d.Fields.Single(f => f.Key == key).Value;

    [UtFact("UTC139", N, "Nhật ký mở lại sổ điểm → đối tượng là lớp, ID trong nội dung đổi thành tên")]
    public async Task UTC139()
    {
        var r = await Gets(Adm.Audit(AuditCategories.Grades, AuditActions.UnlockGradebook, Ut.Trung, UtEnv.Nov10, "[1,999999]",
                """{"Lớp":1,"Môn":1,"Học kỳ":1,"Phân hiệu":1,"Giáo viên":5,"Lý do":"Nhập sót điểm","Ghi chú":null}"""),
            "Entry \"Mở lại sổ điểm\" with targets [1, 999999] and ids in the detail",
            "TargetKind Class; targets \"6A1 (2026-2027)\" and no name for 999999; Lớp = 6A1, Môn = Toán, Học kỳ = \"... (2026-2027)\", Giáo viên = Trần Đức Kiên; empty field not shown");
        Assert.Equal("Class", r.TargetKind);
        Assert.Equal(["6A1 (2026-2027)", null], r.Targets.Select(t => t.Label));
        Assert.Equal(("6A1", "Toán", "Trần Đức Kiên", "Nhập sót điểm"), (Value(r, "Lớp"), Value(r, "Môn"), Value(r, "Giáo viên"), Value(r, "Lý do")));
        Assert.EndsWith("(2026-2027)", Value(r, "Học kỳ"));
        Assert.DoesNotContain(r.Fields, f => f.Key == "Ghi chú");
    }

    [UtFact("UTC140", N, "Nhật ký duyệt đơn nghỉ giáo viên → đối tượng là khai báo vắng, danh sách tiết hiện theo tên tiết")]
    public async Task UTC140()
    {
        var r = await Gets(Adm.Audit(AuditCategories.ScheduleAdjust, AuditActions.ApproveTeacherLeave, Ut.Trung, UtEnv.Nov10, "[7]", """{"Giáo viên":17,"Các tiết":[1,2]}"""),
            "Entry \"Hiệu trưởng duyệt đơn nghỉ giáo viên\" with periods [1, 2]", "TargetKind TeacherAbsence; Các tiết = \"Tiết 1 (…), Tiết 2 (…)\"");
        Assert.Equal("TeacherAbsence", r.TargetKind);
        Assert.StartsWith("Tiết 1 (", Value(r, "Các tiết"));
        Assert.Contains(", Tiết 2 (", Value(r, "Các tiết"));
    }

    [UtFact("UTC141", B, "ID trong nội dung không còn tồn tại → hiện #ID")]
    public async Task UTC141()
    {
        var r = await Gets(Adm.Audit(AuditCategories.ScheduleAdjust, AuditActions.CancelSession, Ut.Lan, UtEnv.Nov10, "[99]", """{"Lớp":999999}"""),
            "Entry \"Hủy tiết\" whose class was deleted", "TargetKind TeachingSession; Lớp = \"#999999\"");
        Assert.Equal(("TeachingSession", "#999999"), (r.TargetKind, Value(r, "Lớp")));
    }
}

[Trait("Module", "ADM")]
[Trait("Function", "AuditLogService.ActorsAsync")]
public class F19_AuditLogService_ActorsAsync(ITestOutputHelper output) : UtTest(output)
{
    [UtFact("UTC142", N, "Danh sách người thực hiện cho bộ lọc → mỗi người một lần")]
    public async Task UTC142()
    {
        E.Case("Audit log: 2 entries by admin123, 1 by landtcb100003", "N/A", "2 actors: Quản trị demo, Đinh Thùy Lan (each once)");
        await using var env = await Adm.EnvAsync(UtEnv.Nov10, Ut.Admin);
        await env.ArrangeAsync(db =>
        {
            db.AuditLog.RemoveRange(db.AuditLog);
            db.AuditLog.AddRange(Adm.Audit("UTTest", "1", Ut.Admin, UtEnv.Nov10), Adm.Audit("UTTest", "2", Ut.Admin, UtEnv.Nov10), Adm.Audit("UTTest", "3", Ut.Lan, UtEnv.Nov10));
        });
        var r = await E.ReturnsAsync(() => env.Get<AuditLogService>().ActorsAsync());
        Assert.Equal(new[] { Ut.Admin, Ut.Lan }, r.Select(a => a.PersonId).Order());
    }
}
