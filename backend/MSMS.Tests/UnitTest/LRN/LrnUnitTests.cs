using Microsoft.EntityFrameworkCore;
using MSMS.Api.Common.Rules;
using MSMS.Api.Data;
using MSMS.Api.Data.Entities;
using MSMS.Api.Modules.Lrn.Dtos;
using MSMS.Api.Modules.Lrn.Services;
using MSMS.Tests.UnitTest.Infrastructure;
using Xunit.Abstractions;
using static MSMS.Tests.UnitTest.Infrastructure.UtType;

// Report-5.1 Unit Test, sheet LRN. Clock cố định 10/11/2026 09:00 (hàm bổ sung 23/11/2026 09:00).
namespace MSMS.Tests.UnitTest.LRN;

internal static class Lrn
{
    public static List<OptionInput> Options(int correct = 1, string? a = null, string?[]? contents = null, string[]? labels = null)
    {
        labels ??= ["A", "B", "C", "D"];
        var list = new List<OptionInput>();
        for (var i = 0; i < labels.Length; i++)
            list.Add(new OptionInput(labels[i], i == 0 && a is not null ? a : contents?[i] ?? $"Đáp án {labels[i]}", i < correct));
        return list;
    }

    public static Question Question(MsmsDbContext db, int creator, string status = "Ready", bool hidden = false)
    {
        var q = new Question
        {
            SubjectId = Ut.Toan, GradeLevel = 7, Topic = "Phân số", Content = "Rút gọn phân số 6/8.", Difficulty = Difficulties.Recognize,
            Status = status, IsHidden = hidden, CreatedByPersonId = creator, CreatedAt = UtArrange.Created,
        };
        foreach (var (label, content, correct) in new[] { ("A", "3/4", true), ("B", "2/3", false), ("C", "1/2", false), ("D", "6/8", false) })
            q.QuestionOption.Add(new QuestionOption { OptionLabel = label, Content = content, IsCorrect = correct });
        db.Question.Add(q);
        return q;
    }
}

[Trait("Module", "LRN")]
[Trait("Function", "QuizRules.CheckOptions")]
public class F01_QuizRules_CheckOptions(ITestOutputHelper output) : UtTest(output)
{
    private void Check(IReadOnlyList<OptionInput>? options, string input, string? expected)
    {
        E.Case("N/A", input, expected is null ? "Return: null (valid)" : $"Return: \"{expected}\"");
        var r = E.Returns(() => QuizRules.CheckOptions(options));
        if (expected is null) Assert.Null(r);
        else UtEvidence.AssertMessage(expected, Assert.IsType<string>(r));
    }

    [UtFact("UTC001", N, "4 lựa chọn đủ nội dung, 1 đáp án đúng → hợp lệ")]
    public void UTC001() => Check(Lrn.Options(1), "options = 4 options A–D, all filled, correct options = 1", null);

    [UtFact("UTC002", B, "3 đáp án đúng → hợp lệ")]
    public void UTC002() => Check(Lrn.Options(3), "options = 4 options A–D, all filled, correct options = 3", null);

    [UtFact("UTC003", A, "options = null → phải có đúng 4 lựa chọn")]
    public void UTC003() => Check(null, "options = null", "Câu hỏi phải có đúng 4 lựa chọn A, B, C, D.");

    [UtFact("UTC004", A, "Chỉ 3 lựa chọn → phải có đúng 4 lựa chọn")]
    public void UTC004() => Check(Lrn.Options(1, labels: ["A", "B", "C"]), "options = 3 options, correct options = 1", "Câu hỏi phải có đúng 4 lựa chọn A, B, C, D.");

    [UtFact("UTC005", A, "Thứ tự B, A, C, D → sai thứ tự")]
    public void UTC005() => Check(Lrn.Options(1, labels: ["B", "A", "C", "D"]), "options = order B, A, C, D, correct options = 1", "Các lựa chọn phải theo thứ tự A, B, C, D.");

    [UtFact("UTC006", A, "Lựa chọn C trống → báo C chưa có nội dung")]
    public void UTC006() => Check(Lrn.Options(1, contents: ["Đáp án A", "Đáp án B", "", "Đáp án D"]), "options = option C empty, correct options = 1",
        "Lựa chọn C chưa có nội dung...");

    [UtFact("UTC007", B, "Lựa chọn A 500 ký tự → hợp lệ")]
    public void UTC007() => Check(Lrn.Options(1, a: new string('a', 500)), "options = option A = 500 chars, correct options = 1", null);

    [UtFact("UTC008", B, "Lựa chọn A 501 ký tự → tối đa 500 ký tự")]
    public void UTC008() => Check(Lrn.Options(1, a: new string('a', 501)), "options = option A = 501 chars, correct options = 1", "Lựa chọn A tối đa 500 ký tự...");

    [UtFact("UTC009", A, "0 đáp án đúng → chọn ít nhất 1")]
    public void UTC009() => Check(Lrn.Options(0), "options = 4 options A–D, all filled, correct options = 0", "Chọn ít nhất 1 đáp án đúng.");

    [UtFact("UTC010", B, "4 đáp án đúng → tối đa 3")]
    public void UTC010() => Check(Lrn.Options(4), "options = 4 options A–D, all filled, correct options = 4", "Một câu có tối đa 3 đáp án đúng.");
}

[Trait("Module", "LRN")]
[Trait("Function", "QuizRules.IsAnswerCorrect")]
public class F02_QuizRules_IsAnswerCorrect(ITestOutputHelper output) : UtTest(output)
{
    private void Check(int[] correct, int[] selected, string label, bool expected)
    {
        E.Case("N/A", $"correct options = {{{string.Join(", ", correct)}}}, selected = {{{string.Join(", ", selected)}}} ({label})", $"Return: {expected}");
        var r = E.Returns(() => QuizRules.IsAnswerCorrect(selected, correct));
        Assert.Equal(expected, r);
    }

    [UtFact("UTC011", N, "Chọn đúng 1 đáp án đúng → true")]
    public void UTC011() => Check([1], [1], "same set", true);

    [UtFact("UTC012", N, "Chọn đúng cả 2 đáp án đúng → true")]
    public void UTC012() => Check([1, 3], [1, 3], "same set", true);

    [UtFact("UTC013", A, "Chọn thiếu (tập con) → false")]
    public void UTC013() => Check([1, 3], [1], "subset", false);

    [UtFact("UTC014", A, "Chọn thừa (tập cha) → false")]
    public void UTC014() => Check([1], [1, 2], "superset", false);

    [UtFact("UTC015", B, "Không chọn gì → false")]
    public void UTC015() => Check([1], [], "empty", false);

    [UtFact("UTC016", B, "Chọn trùng {1, 1} → true")]
    public void UTC016() => Check([1], [1, 1], "duplicate", true);

    [UtFact("UTC017", A, "Chọn khác ({2}) → false")]
    public void UTC017() => Check([1], [2], "different", false);
}

[Trait("Module", "LRN")]
[Trait("Function", "QuizRules.ScoreOutOfTen")]
public class F03_QuizRules_ScoreOutOfTen(ITestOutputHelper output) : UtTest(output)
{
    private void Check(int correct, int total, decimal expected)
    {
        E.Case("N/A", $"correctCount / questionCount = {correct} / {total}", $"Return: {expected:0.00}");
        var r = E.Returns(() => QuizRules.ScoreOutOfTen(correct, total));
        Assert.Equal(expected, r);
    }

    [UtFact("UTC018", N, "7/10 → 7.00")]
    public void UTC018() => Check(7, 10, 7.00m);

    [UtFact("UTC019", N, "1/3 → 3.33")]
    public void UTC019() => Check(1, 3, 3.33m);

    [UtFact("UTC020", B, "2/3 → 6.67")]
    public void UTC020() => Check(2, 3, 6.67m);

    [UtFact("UTC021", B, "0/5 → 0.00")]
    public void UTC021() => Check(0, 5, 0.00m);

    [UtFact("UTC022", B, "5/5 → 10.00")]
    public void UTC022() => Check(5, 5, 10.00m);

    [UtFact("UTC023", N, "1/8 → 1.25")]
    public void UTC023() => Check(1, 8, 1.25m);

    [UtFact("UTC024", A, "0/0 → 400 bài phải có ít nhất một câu")]
    public void UTC024()
    {
        E.Case("N/A", "correctCount / questionCount = 0 / 0", "400 \"Bài phải có ít nhất một câu hỏi.\"");
        E.Throws(400, "Bài phải có ít nhất một câu hỏi.", () => QuizRules.ScoreOutOfTen(0, 0));
    }
}

[Trait("Module", "LRN")]
[Trait("Function", "AssignmentRules.EffectiveDeadline")]
public class F04_AssignmentRules_EffectiveDeadline(ITestOutputHelper output) : UtTest(output)
{
    private static readonly DateTime Due = new(2026, 11, 10, 20, 0, 0);

    private void Check(short? duration, int? startH, int startM, DateTime expected, string label)
    {
        DateTime? started = startH is null ? null : new DateTime(2026, 11, 10, startH.Value, startM, 0);
        E.Case("Due time = 10/11/2026 20:00", $"durationMinutes = {duration?.ToString() ?? "null"}, startedAt = {started?.ToString("HH:mm") ?? "null"}",
            $"Return: {label} ({expected:HH:mm})");
        var r = E.Returns(() => AssignmentRules.EffectiveDeadline(Due, duration, started));
        Assert.Equal(expected, r);
    }

    [UtFact("UTC025", N, "Không giới hạn thời gian → hạn nộp")]
    public void UTC025() => Check(null, 18, 0, Due, "Due time");

    [UtFact("UTC026", N, "Chưa bắt đầu → hạn nộp")]
    public void UTC026() => Check(45, null, 0, Due, "Due time");

    [UtFact("UTC027", N, "45 phút, bắt đầu 18:00 → 18:45")]
    public void UTC027() => Check(45, 18, 0, Due.AddHours(-2).AddMinutes(45), "Start + 45 min");

    [UtFact("UTC028", A, "45 phút, bắt đầu 19:30 → hạn nộp 20:00")]
    public void UTC028() => Check(45, 19, 30, Due, "Due time");

    [UtFact("UTC029", B, "45 phút, bắt đầu 19:15 (vừa đúng hạn) → 20:00")]
    public void UTC029() => Check(45, 19, 15, Due, "Due time");
}

[Trait("Module", "LRN")]
[Trait("Function", "QuestionService.CreateAsync")]
public class F05_QuestionService_CreateAsync(ITestOutputHelper output) : UtTest(output)
{
    private const string Pre = "Caller = kientdcb100005 (Trần Đức Kiên), Tổ Toán – Tin (subject Toán)";

    private static SaveQuestionDto Dto(int subject = Ut.Toan, byte grade = 7, string? topic = "Phân số", string? content = "Rút gọn phân số 6/8.", int correct = 1) =>
        new(subject, grade, topic, content, null,
            [new("A", "3/4", correct >= 1), new("B", "2/3", false), new("C", "1/2", false), new("D", "6/8", false)], Difficulties.Recognize);

    private static string Input(SaveQuestionDto d, int correct = 1) =>
        $"subjectId = {d.SubjectId}, gradeLevel = {d.GradeLevel}, topic = {UtEvidence.Format(d.Topic?.Length > 20 ? $"{d.Topic.Length} characters" : d.Topic)}, " +
        $"content = {UtEvidence.Format(d.Content)}, options = 4 options, {correct} correct";

    private async Task Creates(SaveQuestionDto d)
    {
        E.Case(Pre, Input(d), "Question saved: Status = Ready, 4 options, created by caller");
        await using var env = await UtEnv.CreateAsync(UtEnv.Nov10);
        env.As(Ut.Kien);
        var r = await E.ReturnsAsync(() => env.Get<QuestionService>().CreateAsync(d));
        Assert.Equal(QuestionStatuses.Ready, r.Status);
        Assert.Equal(4, r.Options.Count);
        Assert.Equal(Ut.Kien, r.CreatedByPersonId);
    }

    private async Task Fails(SaveQuestionDto d, int status, string expected, int correct = 1)
    {
        E.Case(Pre, Input(d, correct), $"{status} \"{expected}\"");
        await using var env = await UtEnv.CreateAsync(UtEnv.Nov10);
        env.As(Ut.Kien);
        await E.ThrowsAsync(status, expected, () => env.Get<QuestionService>().CreateAsync(d));
    }

    [UtFact("UTC030", N, "Môn Toán khối 7 → lưu câu Sẵn dùng")]
    public Task UTC030() => Creates(Dto());

    [UtFact("UTC031", B, "Khối 9 → lưu câu Sẵn dùng")]
    public Task UTC031() => Creates(Dto(grade: 9));

    [UtFact("UTC032", A, "Môn Ngữ văn (tổ khác) → 403")]
    public Task UTC032() => Fails(Dto(subject: Ut.Van), 403, "Chỉ soạn được câu hỏi cho môn thuộc tổ chuyên môn của mình...");

    [UtFact("UTC033", A, "Môn 999 không tồn tại → 400")]
    public Task UTC033() => Fails(Dto(subject: 999), 400, "Môn học không tồn tại hoặc đã ngừng hoạt động...");

    [UtFact("UTC034", B, "Khối 5 → 400")]
    public Task UTC034() => Fails(Dto(grade: 5), 400, "Khối phải từ 6 đến 9...");

    [UtFact("UTC035", A, "Nội dung trống → 400")]
    public Task UTC035() => Fails(Dto(content: ""), 400, "Nội dung câu hỏi không được để trống...");

    [UtFact("UTC036", B, "Chủ đề 151 ký tự → 400")]
    public Task UTC036() => Fails(Dto(topic: new string('c', 151)), 400, "Chủ đề tối đa 150 ký tự...");

    [UtFact("UTC037", A, "0 đáp án đúng → 400")]
    public Task UTC037() => Fails(Dto(correct: 0), 400, "Chọn ít nhất 1 đáp án đúng.", correct: 0);
}

[Trait("Module", "LRN")]
[Trait("Function", "AssignmentRules.IsPastDeadline")]
public class F06_AssignmentRules_IsPastDeadline(ITestOutputHelper output) : UtTest(output)
{
    private static readonly DateTime Deadline = new(2026, 11, 23, 21, 0, 0);

    private void Check(DateTime now, string label, bool expected)
    {
        E.Case("Deadline = 23/11/2026 21:00:00", $"now = {label}", $"Return: {expected}");
        var r = E.Returns(() => AssignmentRules.IsPastDeadline(Deadline, now));
        Assert.Equal(expected, r);
    }

    [UtFact("UTC038", N, "20:59:00 → chưa quá hạn")]
    public void UTC038() => Check(Deadline.AddMinutes(-1), "20:59:00", false);

    [UtFact("UTC039", B, "21:00:00 (= hạn) → chưa quá hạn")]
    public void UTC039() => Check(Deadline, "21:00:00 (= deadline)", false);

    [UtFact("UTC040", B, "21:00:10 (= hạn + 10 giây ân hạn) → chưa quá hạn")]
    public void UTC040() => Check(Deadline.AddSeconds(10), "21:00:10 (= deadline + grace)", false);

    [UtFact("UTC041", B, "21:00:10.001 → quá hạn")]
    public void UTC041() => Check(Deadline.AddSeconds(10).AddMilliseconds(1), "21:00:10.001", true);

    [UtFact("UTC042", N, "22:00:00 → quá hạn")]
    public void UTC042() => Check(Deadline.AddHours(1), "22:00:00", true);
}

[Trait("Module", "LRN")]
[Trait("Function", "QuizRules.SplitPoints")]
public class F07_QuizRules_SplitPoints(ITestOutputHelper output) : UtTest(output)
{
    private void Check(decimal points, int count, decimal[] expected)
    {
        E.Case("None (pure function)", $"sectionPoints = {points}, questionCount = {count}",
            $"Return: [{string.Join("; ", expected.Select(x => x.ToString("0.00")))}], sum = {points}");
        var r = E.Returns(() => QuizRules.SplitPoints(points, count));
        Assert.Equal(expected, r);
        Assert.Equal(points, r.Sum());
    }

    [UtFact("UTC043", N, "10 điểm / 4 câu → 2.50 mỗi câu")]
    public void UTC043() => Check(10m, 4, [2.50m, 2.50m, 2.50m, 2.50m]);

    [UtFact("UTC044", N, "1 điểm / 3 câu → 0.34; 0.33; 0.33")]
    public void UTC044() => Check(1m, 3, [0.34m, 0.33m, 0.33m]);

    [UtFact("UTC045", N, "3.33 điểm / 4 câu → 0.84; 0.83; 0.83; 0.83")]
    public void UTC045() => Check(3.33m, 4, [0.84m, 0.83m, 0.83m, 0.83m]);

    [UtFact("UTC046", B, "0.05 điểm / 5 câu → 0.01 mỗi câu")]
    public void UTC046() => Check(0.05m, 5, [0.01m, 0.01m, 0.01m, 0.01m, 0.01m]);

    [UtFact("UTC047", B, "2.5 điểm / 1 câu → 2.50")]
    public void UTC047() => Check(2.5m, 1, [2.50m]);
}

[Trait("Module", "LRN")]
[Trait("Function", "QuizRules.CheckSectionPoints")]
public class F08_QuizRules_CheckSectionPoints(ITestOutputHelper output) : UtTest(output)
{
    private const string Pre = "Questions: Recognize 4, Understand 2";
    private static readonly Dictionary<string, int> Counts = new() { [Difficulties.Recognize] = 4, [Difficulties.Understand] = 2 };

    private static string Input((string D, decimal P)[] s) => "sections = " + string.Join(", ", s.Select(x => $"{x.D} {x.P}"));

    private void Ok((string, decimal)[] sections)
    {
        E.Case(Pre, Input(sections), "Points per difficulty returned, total = 10");
        var r = E.Returns(() => QuizRules.CheckSectionPoints(Counts, sections));
        Assert.Equal(10m, r.Values.Sum());
        Assert.Equal(2, r.Count);
    }

    private void Fails((string, decimal)[] sections, string expected)
    {
        E.Case(Pre, Input(sections), $"400 \"{expected}\"");
        E.Throws(400, expected, () => QuizRules.CheckSectionPoints(Counts, sections));
    }

    [UtFact("UTC048", N, "Nhận biết 6, Thông hiểu 4 → hợp lệ, tổng 10")]
    public void UTC048() => Ok([(Difficulties.Recognize, 6m), (Difficulties.Understand, 4m)]);

    [UtFact("UTC049", B, "Nhận biết 9.98, Thông hiểu 0.02 (tối thiểu) → hợp lệ")]
    public void UTC049() => Ok([(Difficulties.Recognize, 9.98m), (Difficulties.Understand, 0.02m)]);

    [UtFact("UTC050", A, "Độ khó \"Hard\" → 400")]
    public void UTC050() => Fails([("Hard", 6m), (Difficulties.Understand, 4m)], "Phần điểm có độ khó không hợp lệ...");

    [UtFact("UTC051", A, "Nhận biết ghi hai lần → 400")]
    public void UTC051() => Fails([(Difficulties.Recognize, 6m), (Difficulties.Recognize, 4m)], "Phần Nhận biết bị ghi điểm hai lần.");

    [UtFact("UTC052", A, "Thiếu phần Thông hiểu → 400")]
    public void UTC052() => Fails([(Difficulties.Recognize, 10m)], "Nhập điểm cho phần Thông hiểu (2 câu).");

    [UtFact("UTC053", B, "Thông hiểu 0 điểm → 400")]
    public void UTC053() => Fails([(Difficulties.Recognize, 10m), (Difficulties.Understand, 0m)], "Điểm phần ... phải lớn hơn 0 và tối đa 2 chữ số thập phân.");

    [UtFact("UTC054", A, "3 chữ số thập phân (6.555 / 3.445) → 400")]
    public void UTC054() => Fails([(Difficulties.Recognize, 6.555m), (Difficulties.Understand, 3.445m)], "Điểm phần ... phải lớn hơn 0 và tối đa 2 chữ số thập phân.");

    [UtFact("UTC055", B, "Thông hiểu 0.01 cho 2 câu (< 0.02) → 400")]
    public void UTC055() => Fails([(Difficulties.Recognize, 9.99m), (Difficulties.Understand, 0.01m)], "Phần Thông hiểu có 2 câu nên cần ít nhất 0.02 điểm...");

    [UtFact("UTC056", A, "Có phần Vận dụng không có câu nào → 400")]
    public void UTC056() => Fails([(Difficulties.Recognize, 5m), (Difficulties.Understand, 3m), (Difficulties.Apply, 2m)],
        "Có phần điểm không có câu hỏi nào. Bỏ điểm của phần đó.");

    [UtFact("UTC057", A, "Tổng 9 điểm → 400")]
    public void UTC057() => Fails([(Difficulties.Recognize, 6m), (Difficulties.Understand, 3m)], "Tổng điểm các phần phải bằng 10, hiện là 9...");
}

[Trait("Module", "LRN")]
[Trait("Function", "QuestionService.HideAsync")]
public class F09_QuestionService_HideAsync(ITestOutputHelper output) : UtTest(output)
{
    private const string Creator = "Caller = kientdcb100005 (Trần Đức Kiên) (creator)";

    private static async Task<(UtEnv, Question)> ArrangeAsync(int caller, string status = "Ready", bool hidden = false)
    {
        var env = await UtEnv.CreateAsync(UtEnv.Nov23);
        env.As(caller);
        Question q = null!;
        await env.ArrangeAsync(db => q = Lrn.Question(db, Ut.Kien, status, hidden));
        return (env, q);
    }

    private static async Task<Question> ReloadAsync(UtEnv env, int id)
    {
        await using var db = env.NewDb();
        return await db.Question.AsNoTracking().FirstAsync(x => x.QuestionId == id);
    }

    [UtFact("UTC058", N, "Người tạo ẩn câu Sẵn dùng → IsHidden = true, có UpdatedAt")]
    public async Task UTC058()
    {
        E.Case(Creator + " / Question Ready, visible", "questionId = own Ready question", "IsHidden = true, UpdatedAt set");
        var (env, q) = await ArrangeAsync(Ut.Kien);
        await using var _ = env;
        await E.SucceedsAsync(() => env.Get<QuestionService>().HideAsync(q.QuestionId));
        var row = await ReloadAsync(env, q.QuestionId);
        E.Actual($"IsHidden = {row.IsHidden}; UpdatedAt = {row.UpdatedAt}");
        Assert.True(row.IsHidden);
        Assert.Equal(UtEnv.Nov23, row.UpdatedAt);
    }

    [UtFact("UTC059", B, "Câu đã ẩn → không đổi, không lỗi")]
    public async Task UTC059()
    {
        E.Case(Creator + " / Question Ready, already hidden", "questionId = own hidden question", "No change, no error (idempotent)");
        var (env, q) = await ArrangeAsync(Ut.Kien, hidden: true);
        await using var _ = env;
        await E.SucceedsAsync(() => env.Get<QuestionService>().HideAsync(q.QuestionId));
        var row = await ReloadAsync(env, q.QuestionId);
        E.Actual($"IsHidden = {row.IsHidden}; UpdatedAt = {row.UpdatedAt?.ToString() ?? "null"}");
        Assert.True(row.IsHidden);
        Assert.Null(row.UpdatedAt);
    }

    [UtFact("UTC060", A, "Câu nháp → 400")]
    public async Task UTC060()
    {
        E.Case(Creator + " / Question status Draft", "questionId = own Draft question", "400 \"Câu nháp không cần ẩn. Xóa nháp nếu không dùng.\"");
        var (env, q) = await ArrangeAsync(Ut.Kien, status: "Draft");
        await using var _ = env;
        await E.ThrowsAsync(400, "Câu nháp không cần ẩn. Xóa nháp nếu không dùng.", () => env.Get<QuestionService>().HideAsync(q.QuestionId));
    }

    [UtFact("UTC061", A, "Không phải người tạo → 403")]
    public async Task UTC061()
    {
        E.Case("Question Ready, visible / Caller = hanhhbcb100023 (Hồ Bích Hạnh) (not the creator)", "questionId = question created by kientdcb100005",
            "403 \"Chỉ người tạo câu hỏi mới ẩn được...\"");
        var (env, q) = await ArrangeAsync(Ut.Hanh);
        await using var _ = env;
        await E.ThrowsAsync(403, "Chỉ người tạo câu hỏi mới ẩn được...", () => env.Get<QuestionService>().HideAsync(q.QuestionId));
    }

    [UtFact("UTC062", A, "Câu hỏi không tồn tại → 404")]
    public async Task UTC062()
    {
        E.Case(Creator, "questionId = 999999 (not existing)", "404 \"Không tìm thấy câu hỏi.\"");
        await using var env = await UtEnv.CreateAsync(UtEnv.Nov23);
        env.As(Ut.Kien);
        await E.ThrowsAsync(404, "Không tìm thấy câu hỏi.", () => env.Get<QuestionService>().HideAsync(999999));
    }
}
