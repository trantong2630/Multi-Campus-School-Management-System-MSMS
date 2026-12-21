using System.Text;
using DocumentFormat.OpenXml.Packaging;
using Microsoft.EntityFrameworkCore;
using MSMS.Api.Common.Ai;
using MSMS.Api.Common.Rules;
using MSMS.Api.Common.Storage;
using MSMS.Api.Data;
using MSMS.Api.Data.Entities;
using MSMS.Api.Modules.Lrn.Dtos;
using MSMS.Api.Modules.Lrn.Services;
using MSMS.Tests.UnitTest.Infrastructure;
using Xunit.Abstractions;
using static MSMS.Tests.UnitTest.Infrastructure.UtType;

// Report-5.1 Unit Test, sheet LRN (bổ sung): ngân hàng câu hỏi, AI soạn nháp và phân tích, ma trận đề, bản in đề. Clock 16/11/2026 09:00.
namespace MSMS.Tests.UnitTest.LRN;

[Collection("UT-SQL LRN")]
[Trait("Module", "LRN")]
[Trait("Function", "AnalysisService.RunAsync")]
public class F20_AnalysisService_RunAsync(ITestOutputHelper output, UtSqlDb sql) : UtTest(output)
{
    private static readonly DateTime Now = UtEnv.SeedAt;
    private const string Pre = "Quỳnh submitted the 2-question assignment: question 1 = A (correct), question 2 = B (wrong); analysis row = Pending; AI is a stub";

    private async Task<AiFeedback> RunAsync(string input, string expected, string? json, Exception? error = null, Action<UtEnv>? check = null)
    {
        E.Case(Pre, input, expected);
        await using var env = sql.Open();
        var quiz = await Quiz.CreateAsync(env);
        var id = await quiz.SubmissionAsync(env, Ut.Quynh, Now.AddHours(-1), Now.AddMinutes(-1), "A", "B", AnalysisStatuses.Pending, null, Now);
        env.Ai.Json = json ?? "";
        env.Ai.Error = error;
        await E.SucceedsAsync(() => env.Get<AnalysisService>().RunAsync(id, CancellationToken.None));
        check?.Invoke(env);
        await using var db = env.NewDb();
        var f = await db.AiFeedback.SingleAsync(x => x.SubmissionId == id);
        E.Actual($"Status = {f.Status}; ErrorMessage = {UtEvidence.Format(f.ErrorMessage)}");
        return f;
    }

    [UtSqlFact("UTC138", N, "AI trả phân tích hợp lệ → lưu Done, không gửi tên học sinh cho AI (BR-23)")]
    public async Task UTC138()
    {
        var f = await RunAsync("AI returns summary, strengths, mistake of question 2", "Status = Done; the prompt has no pupil name or class name",
            """{"summary":"Bạn nắm được cách rút gọn.","strengths":["Rút gọn"],"mistakes":[{"questionNo":2,"why":"Còn thiếu đáp án."}]}""",
            check: env =>
            {
                var prompt = Assert.Single(env.Ai.Requests).Prompt;
                Assert.Contains("1/2 câu đúng", prompt);
                Assert.DoesNotContain(Ut.Name(Ut.Quynh), prompt);
                Assert.DoesNotContain("6A1", prompt);
            });
        Assert.Equal(AnalysisStatuses.Done, f.Status);
        var dto = AnalysisService.ToDto(f.Status, f.AiContent);
        Assert.Equal(2, Assert.Single(dto.Mistakes).QuestionNo);
    }

    [UtSqlFact("UTC139", B, "AI nêu lỗi ở câu 1 (câu làm đúng) và câu 9 (không có) → bỏ hai mục đó")]
    public async Task UTC139()
    {
        var f = await RunAsync("mistakes = question 1 (was correct), question 9 (does not exist), question 2 twice, one item without why",
            "Status = Done with one mistake: question 2",
            """{"summary":"Tốt","mistakes":[{"questionNo":1,"why":"x"},{"questionNo":9,"why":"x"},{"questionNo":2,"why":"Thiếu C"},{"questionNo":2,"why":"lặp"},{"questionNo":2},5]}""");
        Assert.Equal("Thiếu C", Assert.Single(AnalysisService.ToDto(f.Status, f.AiContent).Mistakes).Why);
    }

    [UtSqlFact("UTC140", B, "AI trả nhận xét 301 ký tự và 5 điểm mạnh → cắt còn 300 ký tự và 4 mục")]
    public async Task UTC140()
    {
        var f = await RunAsync("summary = 301 characters, strengths = 5 items + one number", "summary is cut to 300 characters, strengths keeps 4 items",
            $$"""{"summary":"{{new string('a', 301)}}","strengths":[1,"a","b","c","d","e"]}""");
        var dto = AnalysisService.ToDto(f.Status, f.AiContent);
        Assert.Equal(300, dto.Summary!.Length);
        Assert.Equal(4, dto.Strengths.Count);
    }

    [UtSqlFact("UTC141", A, "AI trả chữ không phải JSON → Failed, không ảnh hưởng điểm")]
    public async Task UTC141()
    {
        var f = await RunAsync("AI returns \"xin chào\"", "Status = Failed, \"AI trả kết quả không phải JSON hợp lệ.\"", "xin chào");
        Assert.Equal((AnalysisStatuses.Failed, "AI trả kết quả không phải JSON hợp lệ."), (f.Status, f.ErrorMessage));
    }

    [UtSqlFact("UTC142", A, "AI trả mảng thay vì đối tượng → Failed")]
    public async Task UTC142()
    {
        var f = await RunAsync("AI returns []", "Status = Failed, \"AI trả kết quả không đúng cấu trúc.\"", "[]");
        Assert.Equal("AI trả kết quả không đúng cấu trúc.", f.ErrorMessage);
    }

    [UtSqlFact("UTC143", B, "AI trả đối tượng rỗng → Failed")]
    public async Task UTC143()
    {
        var f = await RunAsync("AI returns {}", "Status = Failed, \"AI trả kết quả rỗng.\"", "{}");
        Assert.Equal("AI trả kết quả rỗng.", f.ErrorMessage);
    }

    [UtSqlFact("UTC144", A, "AI hết hạn mức → Failed kèm thông báo của AI")]
    public async Task UTC144()
    {
        var f = await RunAsync("AI throws AiException", "Status = Failed, ErrorMessage = \"AI đã hết hạn mức.\"", null, new AiException("AI đã hết hạn mức."));
        Assert.Equal((AnalysisStatuses.Failed, "AI đã hết hạn mức."), (f.Status, f.ErrorMessage));
    }

    [UtSqlFact("UTC145", A, "Lỗi ngoài dự kiến khi gọi AI → Failed, không lộ chi tiết lỗi")]
    public async Task UTC145()
    {
        var f = await RunAsync("AI client throws InvalidOperationException(\"secret\")", "Status = Failed, \"Phân tích gặp lỗi ngoài dự kiến.\"", null, new InvalidOperationException("secret"));
        Assert.Equal("Phân tích gặp lỗi ngoài dự kiến.", f.ErrorMessage);
    }

    [UtSqlFact("UTC146", B, "Phân tích kẹt quá 5 phút, học sinh mở kết quả → chuyển hẳn sang Failed")]
    public async Task UTC146()
    {
        E.Case("Quỳnh submitted; analysis Pending since 08:50", "ResultService.ResultAsync(assignmentId, null) at 09:00", "Analysis status = Failed and saved as Failed with \"Phân tích bị gián đoạn.\"");
        await using var env = sql.Open();
        var quiz = await Quiz.CreateAsync(env);
        var id = await quiz.SubmissionAsync(env, Ut.Quynh, Now.AddHours(-1), Now.AddMinutes(-10), "A", "B", AnalysisStatuses.Pending, null, Now.AddMinutes(-10));
        env.As(Ut.Quynh);
        var r = await E.ReturnsAsync(() => env.Get<ResultService>().ResultAsync(quiz.Id, null));
        Assert.Equal(AnalysisStatuses.Failed, r.Analysis!.Status);
        await using var db = env.NewDb();
        Assert.Equal("Phân tích bị gián đoạn.", (await db.AiFeedback.SingleAsync(x => x.SubmissionId == id)).ErrorMessage);
    }
}

[Trait("Module", "LRN")]
[Trait("Function", "ExamMatrixService.PickAsync")]
public class F21_ExamMatrixService_PickAsync(ITestOutputHelper output) : UtTest(output)
{
    private const string Pre = "Question bank of Toán grade 6 (seed data): topic Tập hợp has 1 Nhận biết, 1 Thông hiểu; caller = kientdcb100005 (Trần Đức Kiên)";
    private const string R = Difficulties.Recognize, U = Difficulties.Understand;

    private async Task<PickQuestionsResultDto> Picks(string input, string expected, params MatrixCellDto[] cells)
    {
        E.Case(Pre, input, expected);
        await using var env = await UtEnv.CreateAsync();
        env.As(Ut.Kien);
        return await E.ReturnsAsync(() => env.Get<ExamMatrixService>().PickAsync(new(Ut.Toan, 6, [.. cells])));
    }

    private async Task Fails(string input, string expected, byte grade, params MatrixCellDto[]? cells)
    {
        E.Case(Pre, input, $"400 \"{expected}\"");
        await using var env = await UtEnv.CreateAsync();
        env.As(Ut.Kien);
        await E.ThrowsAsync(400, expected, () => env.Get<ExamMatrixService>().PickAsync(new(Ut.Toan, grade, cells?.ToList())));
    }

    [UtFact("UTC147", N, "Mỗi mức 1 câu của bài Tập hợp → đủ 2 câu, dễ trước khó sau")]
    public async Task UTC147()
    {
        var r = await Picks("Tập hợp: Nhận biết 1, Thông hiểu 1", "2 questions ordered Nhận biết, Thông hiểu; no shortage", new("Tập hợp", U, 1), new("Tập hợp", R, 1));
        Assert.Equal([R, U], r.Questions.Select(q => q.Difficulty));
        Assert.Empty(r.Shortages);
    }

    [UtFact("UTC148", B, "Cần 3 câu nhưng ngân hàng có 1 → trả 1 câu và báo thiếu")]
    public async Task UTC148()
    {
        var r = await Picks("Tập hợp: Nhận biết 3", "1 question; shortage: wanted 3, available 1", new MatrixCellDto("Tập hợp", R, 3));
        Assert.Single(r.Questions);
        Assert.Equal(new PickShortageDto("Tập hợp", R, 3, 1), Assert.Single(r.Shortages));
    }

    [UtFact("UTC149", A, "Ma trận để trống → 400")]
    public Task UTC149() => Fails("all cells have count 0", "Điền số câu vào ít nhất một ô của ma trận.", 6, new MatrixCellDto("Tập hợp", R, 0));

    [UtFact("UTC150", B, "Tổng 51 câu → 400")]
    public Task UTC150() => Fails("cells = 50 + 1 questions", "Một bài tối đa 50 câu hỏi. Giảm số câu trong ma trận.", 6, new("Tập hợp", R, 50), new("Tập hợp", U, 1));

    [UtFact("UTC151", A, "Mức độ khó lạ → 400")]
    public Task UTC151() => Fails("difficulty = \"Hard\"", "Ma trận có ô không hợp lệ...", 6, new MatrixCellDto("Tập hợp", "Hard", 1));

    [UtFact("UTC152", A, "Một ô ghi hai lần (khác hoa thường) → 400")]
    public Task UTC152() => Fails("cells = (Tập hợp, Nhận biết), (TẬP HỢP, Nhận biết)", "Ma trận có ô bị lặp...", 6, new("Tập hợp", R, 1), new("TẬP HỢP", R, 1));

    [UtFact("UTC153", B, "Khối 10 → 400")]
    public Task UTC153() => Fails("gradeLevel = 10", "Khối phải từ 6 đến 9...", 10, new MatrixCellDto("Tập hợp", R, 1));

    [UtFact("UTC154", N, "Xem ma trận ngân hàng → bài có trong sách xếp trước, đếm đúng theo mức")]
    public async Task UTC154()
    {
        E.Case(Pre + "; textbook has lesson \"Số nguyên tố\"; one hidden question of topic Tập hợp (test data)", "MatrixAsync(subjectId = 1, gradeLevel = 6)",
            "Số nguyên tố is the first row; Tập hợp = 1, 1, 0, 0 (hidden question not counted)");
        await using var env = await UtEnv.CreateAsync();
        await env.ArrangeAsync(db =>
        {
            Quiz.NewLesson(db, title: "Số nguyên tố");
            Quiz.NewQuestion(db, "A", R, topic: "Tập hợp", hidden: true);
        });
        env.As(Ut.Kien);
        var r = await E.ReturnsAsync(() => env.Get<ExamMatrixService>().MatrixAsync(Ut.Toan, 6));
        Assert.Equal("Số nguyên tố", r[0].Topic);
        Assert.Equal(new MatrixRowDto("Tập hợp", 1, 1, 0, 0), r.Single(x => x.Topic == "Tập hợp"));
    }
}

[Trait("Module", "LRN")]
[Trait("Function", "ExamPaperService.ExportAsync")]
public class F22_ExamPaperService_ExportAsync(ITestOutputHelper output) : UtTest(output)
{
    private const string Pre = "Caller = kientdcb100005 (Trần Đức Kiên), teaches Toán; questions R (Nhận biết, answer A) and U (Thông hiểu, answers A and C) are Ready";
    private static List<SectionPointsDto> Sections => [new(Difficulties.Recognize, 4m), new(Difficulties.Understand, 6m)];

    private static async Task<(UtEnv, List<int>)> EnvAsync(Action<MsmsDbContext, List<Question>>? more = null)
    {
        var env = await UtEnv.CreateAsync();
        var qs = new List<Question>();
        await env.ArrangeAsync(db =>
        {
            qs.Add(Quiz.NewQuestion(db, "A", Difficulties.Recognize));
            qs.Add(Quiz.NewQuestion(db, "AC", Difficulties.Understand));
            more?.Invoke(db, qs);
        });
        env.As(Ut.Kien);
        return (env, qs.Select(q => q.QuestionId).ToList());
    }

    private static string WordText(byte[] content)
    {
        using var doc = WordprocessingDocument.Open(new MemoryStream(content), false);
        return doc.MainDocumentPart!.Document!.Body!.InnerText;
    }

    private async Task Fails(string input, int status, string expected, Func<ExportPaperDto, ExportPaperDto> change, Action<MsmsDbContext, List<Question>>? more = null,
        int caller = Ut.Kien)
    {
        E.Case(Pre, input, $"{status} \"{expected}\"");
        var (env, ids) = await EnvAsync(more);
        await using var _ = env;
        env.As(caller);
        var dto = change(new(Ut.Toan, "Đề 15 phút", null, 15, ids.Select(i => new AssignmentLineDto(i)).ToList(), Sections, "pdf", false));
        await E.ThrowsAsync(status, expected, () => env.Get<ExamPaperService>().ExportAsync(dto));
    }

    [UtFact("UTC155", N, "Xuất PDF không kèm đáp án → file PDF, tên file không dấu")]
    public async Task UTC155()
    {
        E.Case(Pre, "title = \"Đề 15 phút\", format = pdf, withAnswers = False", "PDF content, file name \"De 15 phut.pdf\"");
        var (env, ids) = await EnvAsync();
        await using var _ = env;
        var f = await env.Get<ExamPaperService>().ExportAsync(new(Ut.Toan, "Đề 15 phút", "Không dùng máy tính", 15, ids.Select(i => new AssignmentLineDto(i)).ToList(), Sections, "pdf", false));
        E.Actual($"FileName = {f.FileName}, ContentType = {f.ContentType}, {f.Content.Length} bytes");
        Assert.Equal("De 15 phut.pdf", f.FileName);
        Assert.StartsWith("%PDF", Encoding.ASCII.GetString(f.Content, 0, 4));
    }

    [UtFact("UTC156", N, "Xuất Word kèm đáp án → có câu hỏi, điểm, trang đáp án")]
    public async Task UTC156()
    {
        E.Case(Pre, "format = docx, withAnswers = True, instruction = \"Không dùng máy tính\"", "Word file contains \"Câu 1 (4 điểm)\", \"Câu 2 (6 điểm)\", the instruction, and \"Câu 2: A, C\" on the answer page");
        var (env, ids) = await EnvAsync();
        await using var _ = env;
        var f = await env.Get<ExamPaperService>().ExportAsync(new(Ut.Toan, "Đề 15 phút", "Không dùng máy tính", 15, ids.Select(i => new AssignmentLineDto(i)).ToList(), Sections, "docx", true));
        var text = WordText(f.Content);
        E.Actual($"FileName = {f.FileName}; text = {text[..Math.Min(300, text.Length)]}");
        Assert.Contains("Câu 1 (4 điểm)", text);
        Assert.Contains("Câu 2 (6 điểm). (Chọn tất cả đáp án đúng)", text);
        Assert.Contains("Lời dặn: Không dùng máy tính", text);
        Assert.Contains("Câu 2: A, C", text);
    }

    [UtFact("UTC157", N, "Bản Word của bài đã giao, không kèm đáp án → có tên lớp, không lộ đáp án")]
    public async Task UTC157()
    {
        E.Case(Quiz.Pre, "BuildAsync(assignmentId, includeAnswers = False, format = docx)", "Text has \"Lớp 6A1\" and no \"ĐÁP ÁN\"");
        await using var env = await UtEnv.CreateAsync();
        var quiz = await Quiz.CreateAsync(env);
        env.As(Ut.Kien);
        var f = await env.Get<ExamPaperService>().BuildAsync(quiz.Id, false, "docx");
        var text = WordText(f.Content);
        E.Actual($"FileName = {f.FileName}; text = {text[..Math.Min(200, text.Length)]}");
        Assert.Contains("Lớp 6A1", text);
        Assert.DoesNotContain("ĐÁP ÁN", text);
    }

    [UtFact("UTC158", N, "Bản PDF của bài đã giao kèm đáp án → file PDF")]
    public async Task UTC158()
    {
        E.Case(Quiz.Pre, "BuildAsync(assignmentId, includeAnswers = True, format = null)", "PDF (default format)");
        await using var env = await UtEnv.CreateAsync();
        var quiz = await Quiz.CreateAsync(env);
        env.As(Ut.Kien);
        var f = await env.Get<ExamPaperService>().BuildAsync(quiz.Id, true, null);
        E.Actual($"FileName = {f.FileName}, {f.Content.Length} bytes");
        Assert.Equal("application/pdf", f.ContentType);
    }

    [UtFact("UTC159", A, "Môn không tồn tại → 400")]
    public Task UTC159() => Fails("subjectId = 999", 400, "Môn học không tồn tại hoặc đã ngừng hoạt động...", d => d with { SubjectId = 999 });

    [UtFact("UTC160", A, "Giáo viên Ngữ văn xuất đề Toán → 403")]
    public Task UTC160() => Fails("caller = hanhhbcb100023 (Hồ Bích Hạnh), teaches Ngữ văn", 403, "Chỉ giáo viên đang phụ trách chuyên môn Toán mới tạo bản in đề của môn này...", d => d, caller: Ut.Hanh);

    [UtFact("UTC161", A, "Tên đề trống → 400")]
    public Task UTC161() => Fails("title = null", 400, "Tên đề không được để trống...", d => d with { Title = null });

    [UtFact("UTC162", B, "Thời lượng 601 phút → 400")]
    public Task UTC162() => Fails("durationMinutes = 601", 400, "Thời lượng làm bài từ 1 đến 600 phút...", d => d with { DurationMinutes = 601 });

    [UtFact("UTC163", A, "Đề không có câu hỏi → 400")]
    public Task UTC163() => Fails("items = []", 400, "Chọn ít nhất một câu hỏi cho đề.", d => d with { Items = [] });

    [UtFact("UTC164", B, "51 câu hỏi → 400")]
    public Task UTC164() => Fails("items = 51 questions", 400, "Một đề tối đa 50 câu hỏi.", d => d with { Items = Enumerable.Range(1, 51).Select(i => new AssignmentLineDto(i)).ToList() });

    [UtFact("UTC165", A, "Một câu chọn hai lần → 400")]
    public Task UTC165() => Fails("items = [R, R]", 400, "Mỗi câu hỏi chỉ xuất hiện một lần trong đề.", d => d with { Items = [d.Items![0], d.Items[0]] });

    [UtFact("UTC166", A, "Câu hỏi đã bị xóa → 400")]
    public Task UTC166() => Fails("items = [999999]", 400, "Có câu hỏi không còn tồn tại...", d => d with { Items = [new(999999)] });

    [UtFact("UTC167", A, "Có câu của môn khác → 400")]
    public Task UTC167() => Fails("items = [R, U, question of Ngữ văn]", 400, "Đề môn Toán chỉ gồm câu hỏi cùng môn...", d => d,
        (db, qs) => qs.Add(Quiz.NewQuestion(db, "A", Difficulties.Recognize, subject: Ut.Van)));

    [UtFact("UTC168", A, "Trộn câu khối 6 và khối 7 → 400")]
    public Task UTC168() => Fails("items = [R, U, question of grade 7]", 400, "Đề chỉ gồm câu hỏi cùng một khối...", d => d,
        (db, qs) => qs.Add(Quiz.NewQuestion(db, "A", Difficulties.Recognize, grade: 7)));

    [UtFact("UTC169", A, "Có câu còn là nháp → 400")]
    public Task UTC169() => Fails("items = [R, U, draft question]", 400, "Có câu hỏi chưa Sẵn dùng hoặc đã bị ẩn khỏi ngân hàng...", d => d,
        (db, qs) => qs.Add(Quiz.NewQuestion(db, "A", Difficulties.Recognize, status: QuestionStatuses.Draft)));

    [UtFact("UTC170", A, "Có câu chưa phân loại độ khó → 400")]
    public Task UTC170() => Fails("items = [R, U, question without difficulty]", 400, "Có câu hỏi chưa phân loại độ khó...", d => d,
        (db, qs) => qs.Add(Quiz.NewQuestion(db, "A", "")));
}

[Trait("Module", "LRN")]
[Trait("Function", "QuestionDraftService.GenerateAsync")]
public class F23_QuestionDraftService_GenerateAsync(ITestOutputHelper output) : UtTest(output)
{
    private const string Pre = "Caller = kientdcb100005 (Trần Đức Kiên), subject Toán; textbook lesson \"Phân số\" grade 6, pages 5–6 with page images; AI is a stub";
    private static string Item(string difficulty, string correct = "A", string content = "Rút gọn 6/8?") =>
        $$"""{"content":"{{content}}","difficulty":"{{difficulty}}","explanation":"Vì...","options":[{{string.Join(",", "ABCD".Select(l => $$"""{"label":"{{l}}","content":"Đáp án {{l}}","isCorrect":{{(correct.Contains(l) ? "true" : "false")}}}"""))}}]}""";

    private static async Task<(UtEnv, int)> EnvAsync(short start = 5, short end = 6, bool images = true)
    {
        var env = await UtEnv.CreateAsync();
        TextbookLesson lesson = null!;
        await env.ArrangeAsync(db => { lesson = Quiz.NewLesson(db, start, end); });
        await using var db = env.NewDb();
        var code = (await db.TextbookBook.SingleAsync(b => b.BookId == lesson.BookId)).Code;
        if (images)
            for (var p = start; p <= end; p++) env.Images.Files[$"{ImageFolders.Textbooks}/{TextbookService.PageFileName(code, p + 2)}"] = UtArrange.Jpg(100);
        env.As(Ut.Kien);
        return (env, lesson.LessonId);
    }

    private async Task<(GenerateQuestionsResultDto Result, int Images)> Generates(string input, string expected, string json, params DifficultyCountDto[] levels)
    {
        E.Case(Pre, input, expected);
        var (env, lessonId) = await EnvAsync();
        await using var _ = env;
        env.Ai.Json = json;
        var r = await E.ReturnsAsync(() => env.Get<QuestionDraftService>().GenerateAsync(new(Ut.Toan, 6, lessonId, "Chỉ phần rút gọn", [.. levels]), CancellationToken.None));
        return (r, env.Ai.Requests.Single().Images);
    }

    private async Task Fails(string input, int status, string expected, Func<int, GenerateQuestionsDto> dto, string json = "{}", Exception? error = null, short end = 6, bool images = true)
    {
        E.Case(Pre, input, $"{status} \"{expected}\"; no draft is saved");
        var (env, lessonId) = await EnvAsync(end: end, images: images);
        await using var _ = env;
        env.Ai.Json = json;
        env.Ai.Error = error;
        await E.ThrowsAsync(status, expected, () => env.Get<QuestionDraftService>().GenerateAsync(dto(lessonId), CancellationToken.None));
        await using var db = env.NewDb();
        Assert.Equal(0, await db.Question.CountAsync(q => q.IsAiGenerated));
    }

    private static GenerateQuestionsDto Valid(int lesson, params DifficultyCountDto[] levels) =>
        new(Ut.Toan, 6, lesson, null, levels.Length > 0 ? [.. levels] : [new(Difficulties.Recognize, 2)]);

    [UtFact("UTC171", N, "AI trả 2 câu hợp lệ → lưu 2 nháp gắn cờ AI, gửi đủ 2 ảnh trang")]
    public async Task UTC171()
    {
        var (r, images) = await Generates("levels = Nhận biết 1, Thông hiểu 1", "2 drafts: Status = Draft, IsAiGenerated = True, topic = lesson title; 2 page images sent",
            $$"""{"questions":[{{Item("Recognize")}},{{Item("Understand", "AC")}}]}""", new(Difficulties.Recognize, 1), new(Difficulties.Understand, 1));
        Assert.Equal(2, r.Drafts.Count);
        Assert.All(r.Drafts, d => Assert.True(d is { Status: QuestionStatuses.Draft, IsAiGenerated: true, Topic: "Phân số" }));
        Assert.Equal((0, 2), (r.Discarded, images));
    }

    [UtFact("UTC172", B, "AI trả 1 câu tốt, 1 câu 4 đáp án đúng, 1 câu thiếu nội dung → giữ 1, loại 2")]
    public async Task UTC172()
    {
        var (r, _) = await Generates("levels = Nhận biết 3; AI returns an array: valid, 4 correct options, empty content", "1 draft, Discarded = 2",
            $"[{Item("Recognize")},{Item("Recognize", "ABCD")},{Item("Recognize", content: "")}]", new DifficultyCountDto(Difficulties.Recognize, 3));
        Assert.Single(r.Drafts);
        Assert.Equal(2, r.Discarded);
    }

    [UtFact("UTC173", B, "AI trả thừa 1 câu → chỉ lưu đúng số đã yêu cầu")]
    public async Task UTC173()
    {
        var (r, _) = await Generates("levels = Vận dụng 1; AI returns 2 questions, the first with an unknown difficulty", "1 draft with difficulty Vận dụng, Discarded = 1",
            $$"""{"questions":[{{Item("Hard")}},{{Item("Apply")}}]}""", new DifficultyCountDto(Difficulties.Apply, 1));
        Assert.Equal(Difficulties.Apply, Assert.Single(r.Drafts).Difficulty);
        Assert.Equal(1, r.Discarded);
    }

    [UtFact("UTC174", A, "AI trả kết quả không dùng được → 400")]
    public Task UTC174() => Fails("AI returns text that is not JSON", 400, "AI không trả về câu hỏi hợp lệ...", l => Valid(l), "xin lỗi");

    [UtFact("UTC175", A, "AI lỗi → 400, gợi ý soạn thủ công")]
    public Task UTC175() => Fails("AI throws AiException", 400, "AI phản hồi quá lâu. Soạn câu hỏi thủ công trong lúc chờ.", l => Valid(l), error: new AiException("AI phản hồi quá lâu."));

    [UtFact("UTC176", B, "Yêu cầu 11 câu → 400")]
    public Task UTC176() => Fails("levels = Nhận biết 11", 400, "Số câu mỗi lần sinh từ 1 đến 10...", l => Valid(l, new DifficultyCountDto(Difficulties.Recognize, 11)));

    [UtFact("UTC177", A, "Số câu âm → 400")]
    public Task UTC177() => Fails("levels = Nhận biết -1", 400, "Số câu theo mức độ không hợp lệ...", l => Valid(l, new DifficultyCountDto(Difficulties.Recognize, -1)));

    [UtFact("UTC178", A, "Một mức ghi hai lần → 400")]
    public Task UTC178() => Fails("levels = Nhận biết 1, Nhận biết 2", 400, "Mỗi mức độ chỉ ghi số câu một lần.",
        l => Valid(l, new DifficultyCountDto(Difficulties.Recognize, 1), new DifficultyCountDto(Difficulties.Recognize, 2)));

    [UtFact("UTC179", A, "Môn của tổ khác → 403")]
    public Task UTC179() => Fails("subjectId = 4 (Ngữ văn)", 403, "Chỉ soạn được câu hỏi cho môn thuộc tổ chuyên môn của mình...", l => Valid(l) with { SubjectId = Ut.Van });

    [UtFact("UTC180", B, "Khối 5 → 400")]
    public Task UTC180() => Fails("gradeLevel = 5", 400, "Khối phải từ 6 đến 9...", l => Valid(l) with { GradeLevel = 5 });

    [UtFact("UTC181", A, "Bài học của khối khác → 400")]
    public Task UTC181() => Fails("gradeLevel = 7 with a lesson of grade 6", 400, "Bài học không thuộc môn và khối đã chọn...", l => Valid(l) with { GradeLevel = 7 });

    [UtFact("UTC182", B, "Bài dài 11 trang → 400")]
    public Task UTC182() => Fails("lesson pages 5–15 (11 pages)", 400, "Bài này dài 11 trang, vượt giới hạn 10 trang mỗi lần...", l => Valid(l), end: 15);

    [UtFact("UTC183", A, "Chưa có ảnh trang sách → 400")]
    public Task UTC183() => Fails("page images are missing in storage", 400, "Chưa có ảnh trang sách cho bài này...", l => Valid(l), images: false);
}

[Trait("Module", "LRN")]
[Trait("Function", "QuestionService.ListAsync")]
public class F24_QuestionService_ListAsync(ITestOutputHelper output) : UtTest(output)
{
    private async Task Lists(string input, string expected, Func<QuestionService, Task<MSMS.Api.Common.Errors.PagedResult<QuestionItemDto>>> act, Action<MSMS.Api.Common.Errors.PagedResult<QuestionItemDto>> check)
    {
        E.Case("Caller = kientdcb100005 (Trần Đức Kiên); seed bank + own hidden question, own draft without difficulty, and a draft of Hoàng Văn Duy (topic \"Chuyên đề UT\", Toán grade 6)", input, expected);
        await using var env = await UtEnv.CreateAsync();
        await env.ArrangeAsync(db =>
        {
            Quiz.NewQuestion(db, "A", Difficulties.Recognize, topic: "Chuyên đề UT", hidden: true, content: "Câu đã ẩn");
            Quiz.NewQuestion(db, "A", "", topic: "Chuyên đề UT", status: QuestionStatuses.Draft, content: "Nháp của Kiên");
            Quiz.NewQuestion(db, "A", Difficulties.Apply, topic: "Chuyên đề UT", status: QuestionStatuses.Draft, creator: Ut.Duy, content: "Nháp của Duy");
        });
        env.As(Ut.Kien);
        var r = await E.ReturnsAsync(() => act(env.Get<QuestionService>()));
        check(r);
    }

    [UtFact("UTC184", N, "Lọc theo chủ đề của mình → thấy nháp của mình, không thấy câu ẩn và nháp của người khác")]
    public Task UTC184() => Lists("topic = \"chuyen de ut\" (no accents)", "1 question: \"Nháp của Kiên\"",
        s => s.ListAsync(null, null, "chuyen de ut", null, null, false, false, null, 1, 20), r => Assert.Equal("Nháp của Kiên", Assert.Single(r.Items).Content));

    [UtFact("UTC185", N, "Chọn xem câu đã ẩn → chỉ câu ẩn của mình")]
    public Task UTC185() => Lists("includeHidden = True", "1 question: \"Câu đã ẩn\"",
        s => s.ListAsync(null, null, null, null, null, false, true, null, 1, 20), r => Assert.Equal("Câu đã ẩn", Assert.Single(r.Items).Content));

    [UtFact("UTC186", N, "Lọc Toán khối 6, mức Nhận biết, Sẵn dùng, của tôi, tìm \"tập hợp\" → 1 câu")]
    public Task UTC186() => Lists("subjectId = 1, gradeLevel = 6, status = Ready, mine = True, difficulty = Recognize, creator = \"kien\", search = \"tap hop\"", "1 question of topic Tập hợp",
        s => s.ListAsync(Ut.Toan, 6, null, "kien", "Ready", true, false, "tap hop", 1, 20, Difficulties.Recognize), r => Assert.Equal("Tập hợp", Assert.Single(r.Items).Topic));

    [UtFact("UTC187", B, "Lọc câu chưa phân loại → chỉ nháp chưa có độ khó")]
    public Task UTC187() => Lists("difficulty = \"None\"", "1 question without difficulty",
        s => s.ListAsync(null, null, null, null, null, false, false, null, 1, 20, QuestionService.UnclassifiedFilter), r => Assert.Null(Assert.Single(r.Items).Difficulty));
}

[Collection("UT-SQL LRN")]
[Trait("Module", "LRN")]
[Trait("Function", "QuestionService.UpdateAsync")]
public class F25_QuestionService_UpdateAsync(ITestOutputHelper output, UtSqlDb sql) : UtTest(output)
{
    private static SaveQuestionDto Dto(byte grade = 6) => new(Ut.Toan, grade, "Phân số", "Tính 1/2 + 1/4.", "Quy đồng mẫu số.",
        [new("A", "1/6", false), new("B", "3/4", true), new("C", "2/6", false), new("D", "1/4", false)], Difficulties.Apply);

    private async Task Fails(string pre, int status, string expected, Func<UtEnv, Task<int>> arrange, int caller = Ut.Kien, SaveQuestionDto? dto = null)
    {
        E.Case(pre, $"UpdateAsync(questionId, new content), caller = {Ut.Who(caller)}", $"{status} \"{expected}\"");
        await using var env = sql.Open();
        var id = await arrange(env);
        env.As(caller);
        await E.ThrowsAsync(status, expected, () => env.Get<QuestionService>().UpdateAsync(id, dto ?? Dto()));
    }

    private static async Task<int> NewAsync(UtEnv env, bool lesson = false)
    {
        Question q = null!;
        await env.ArrangeAsync(db => { q = Quiz.NewQuestion(db, "A", Difficulties.Recognize, lesson: lesson ? Quiz.NewLesson(db) : null); });
        return q.QuestionId;
    }

    [UtSqlFact("UTC188", N, "Sửa câu của mình chưa nằm trong bài → lưu nội dung, đáp án, độ khó mới")]
    public async Task UTC188()
    {
        E.Case("Question of Trần Đức Kiên, not used in any assignment", "content = \"Tính 1/2 + 1/4.\", correct = B, difficulty = Apply", "Saved with the new content, answer B, difficulty Apply");
        await using var env = sql.Open();
        var id = await NewAsync(env);
        env.As(Ut.Kien);
        var r = await E.ReturnsAsync(() => env.Get<QuestionService>().UpdateAsync(id, Dto()));
        Assert.Equal(("Tính 1/2 + 1/4.", Difficulties.Apply), (r.Content, r.Difficulty));
        Assert.Equal("B", Assert.Single(r.Options, o => o.IsCorrect).Label);
    }

    [UtSqlFact("UTC189", A, "Câu đã nằm trong bài tập → 400")]
    public Task UTC189() => Fails("Question already used in an assignment", 400, "Câu hỏi đã nằm trong một bài tập nên không sửa được...", async env => (await Quiz.CreateAsync(env)).Q1);

    [UtSqlFact("UTC190", A, "Sửa câu của người khác → 403")]
    public Task UTC190() => Fails("Question of Trần Đức Kiên", 403, "Chỉ người tạo câu hỏi mới sửa được...", env => NewAsync(env), Ut.Duy);

    [UtSqlFact("UTC191", A, "Câu không tồn tại → 404")]
    public Task UTC191() => Fails("No question with this id", 404, "Không tìm thấy câu hỏi.", _ => Task.FromResult(999999));

    [UtSqlFact("UTC192", B, "Câu AI soạn từ sách khối 6 đổi sang khối 7 → 400")]
    public Task UTC192() => Fails("Question drafted from a textbook lesson of grade 6; new gradeLevel = 7", 400, "Môn và khối của câu AI soạn từ sách không đổi được...", env => NewAsync(env, true), dto: Dto(7));
}

[Collection("UT-SQL LRN")]
[Trait("Module", "LRN")]
[Trait("Function", "QuestionService.ConfirmAsync")]
public class F26_QuestionService_ConfirmAsync(ITestOutputHelper output, UtSqlDb sql) : UtTest(output)
{
    private static async Task<int> DraftAsync(UtEnv env, string correct = "A", string difficulty = Difficulties.Recognize, string status = QuestionStatuses.Draft, int creator = Ut.Kien)
    {
        Question q = null!;
        await env.ArrangeAsync(db => { q = Quiz.NewQuestion(db, correct, difficulty, status: status, creator: creator); });
        return q.QuestionId;
    }

    private async Task Run(string pre, string input, int? status, string expected, Func<UtEnv, Task<int>> arrange, Func<QuestionService, int, Task> act, Func<MsmsDbContext, int, Task>? check = null)
    {
        E.Case(pre + "; caller = kientdcb100005 (Trần Đức Kiên)", input, status is null ? expected : $"{status} \"{expected}\"");
        await using var env = sql.Open();
        var id = await arrange(env);
        env.As(Ut.Kien);
        if (status is null) await E.SucceedsAsync(() => act(env.Get<QuestionService>(), id));
        else await E.ThrowsAsync(status.Value, expected, () => act(env.Get<QuestionService>(), id));
        await using var db = env.NewDb();
        if (check is not null) await check(db, id);
    }

    [UtSqlFact("UTC193", N, "Duyệt nháp hợp lệ → Sẵn dùng")]
    public Task UTC193() => Run("Own draft, 4 options, difficulty Nhận biết", "ConfirmAsync(id)", null, "Status = Ready", env => DraftAsync(env), (s, id) => s.ConfirmAsync(id),
        async (db, id) => Assert.Equal(QuestionStatuses.Ready, (await db.Question.SingleAsync(q => q.QuestionId == id)).Status));

    [UtSqlFact("UTC194", A, "Câu đã Sẵn dùng → 400")]
    public Task UTC194() => Run("Own question, already Ready", "ConfirmAsync(id)", 400, "Câu hỏi đã ở trạng thái Sẵn dùng.", env => DraftAsync(env, status: QuestionStatuses.Ready), (s, id) => s.ConfirmAsync(id));

    [UtSqlFact("UTC195", A, "Nháp chưa có độ khó → 400")]
    public Task UTC195() => Run("Own draft without difficulty", "ConfirmAsync(id)", 400, "Câu nháp chưa có độ khó. Chọn độ khó rồi xác nhận lại.", env => DraftAsync(env, difficulty: ""), (s, id) => s.ConfirmAsync(id));

    [UtSqlFact("UTC196", B, "Nháp có 4 đáp án đúng → 400")]
    public Task UTC196() => Run("Own draft with 4 correct options", "ConfirmAsync(id)", 400, "Một câu có tối đa 3 đáp án đúng. Sửa nháp rồi xác nhận lại.", env => DraftAsync(env, "ABCD"), (s, id) => s.ConfirmAsync(id));

    [UtSqlFact("UTC197", N, "Duyệt 2 nháp, 1 nháp chưa có độ khó → duyệt 1, báo lý do câu còn lại")]
    public async Task UTC197()
    {
        E.Case("Two own drafts: one valid, one without difficulty", "ConfirmManyAsync([valid, invalid])", "Confirmed = 1, Failed = 1 with \"Câu nháp chưa có độ khó...\"");
        await using var env = sql.Open();
        var (ok, bad) = (await DraftAsync(env), await DraftAsync(env, difficulty: ""));
        env.As(Ut.Kien);
        var r = await E.ReturnsAsync(() => env.Get<QuestionService>().ConfirmManyAsync([ok, bad]));
        Assert.Equal(1, r.Confirmed);
        Assert.Equal(bad, Assert.Single(r.Failed).QuestionId);
    }

    [UtSqlFact("UTC198", B, "Duyệt 201 câu một lượt → 400")]
    public Task UTC198() => Run("None", "ConfirmManyAsync(201 ids)", 400, "Mỗi lần duyệt tối đa 200 câu...", _ => Task.FromResult(0), (s, _) => s.ConfirmManyAsync(Enumerable.Range(1, 201).ToList()));

    [UtSqlFact("UTC199", N, "Phân loại câu cũ chưa có độ khó → lưu Vận dụng")]
    public Task UTC199() => Run("Own Ready question without difficulty", "SetDifficultyAsync(id, Apply)", null, "Difficulty = Apply", env => DraftAsync(env, difficulty: "", status: QuestionStatuses.Ready),
        (s, id) => s.SetDifficultyAsync(id, new(Difficulties.Apply)), async (db, id) => Assert.Equal(Difficulties.Apply, (await db.Question.SingleAsync(q => q.QuestionId == id)).Difficulty));

    [UtSqlFact("UTC200", A, "Phân loại câu đã có độ khó → 400")]
    public Task UTC200() => Run("Own question with difficulty Nhận biết", "SetDifficultyAsync(id, Apply)", 400, "Câu hỏi đã có độ khó...", env => DraftAsync(env), (s, id) => s.SetDifficultyAsync(id, new(Difficulties.Apply)));

    [UtSqlFact("UTC201", A, "Độ khó không hợp lệ → 400")]
    public Task UTC201() => Run("Own question without difficulty", "SetDifficultyAsync(id, \"Hard\")", 400, "Chọn độ khó: Nhận biết, Thông hiểu, Vận dụng hoặc Vận dụng cao.", env => DraftAsync(env, difficulty: ""), (s, id) => s.SetDifficultyAsync(id, new("Hard")));

    [UtSqlFact("UTC202", N, "Xóa nháp của mình → xóa cả lựa chọn")]
    public Task UTC202() => Run("Own draft", "DeleteDraftAsync(id)", null, "Question and its options are deleted", env => DraftAsync(env), (s, id) => s.DeleteDraftAsync(id),
        async (db, id) => Assert.False(await db.Question.AnyAsync(q => q.QuestionId == id) || await db.QuestionOption.AnyAsync(o => o.QuestionId == id)));

    [UtSqlFact("UTC203", A, "Xóa câu Sẵn dùng → 400")]
    public Task UTC203() => Run("Own Ready question", "DeleteDraftAsync(id)", 400, "Chỉ xóa được câu Nháp...", env => DraftAsync(env, status: QuestionStatuses.Ready), (s, id) => s.DeleteDraftAsync(id));

    [UtSqlFact("UTC204", A, "Xóa nháp của người khác → 403")]
    public Task UTC204() => Run("Draft of Hoàng Văn Duy", "DeleteDraftAsync(id)", 403, "Chỉ người tạo câu hỏi mới xóa được...", env => DraftAsync(env, creator: Ut.Duy), (s, id) => s.DeleteDraftAsync(id));

    [UtSqlFact("UTC205", N, "Bỏ ẩn câu của mình → trở lại ngân hàng")]
    public Task UTC205() => Run("Own question, hidden", "UnhideAsync(id)", null, "IsHidden = False", async env =>
    {
        Question q = null!;
        await env.ArrangeAsync(db => { q = Quiz.NewQuestion(db, "A", Difficulties.Recognize, hidden: true); });
        return q.QuestionId;
    }, (s, id) => s.UnhideAsync(id), async (db, id) => Assert.False((await db.Question.SingleAsync(q => q.QuestionId == id)).IsHidden));
}

[Trait("Module", "LRN")]
[Trait("Function", "TextbookService.GetPageImageAsync")]
public class F27_TextbookService_GetPageImageAsync(ITestOutputHelper output) : UtTest(output)
{
    private const string Pre = "Lesson \"Phân số\" of Toán grade 6, printed pages 5–6, page offset 2; the image of page 6 exists in storage";

    private static async Task<(UtEnv, Quiz)> EnvAsync()
    {
        var env = await UtEnv.CreateAsync();
        var quiz = await Quiz.CreateAsync(env, withLesson: true);
        await using var db = env.NewDb();
        var code = await db.TextbookLesson.Where(l => l.LessonId == quiz.LessonId).Select(l => l.Book.Code).SingleAsync();
        env.Images.Files[$"{ImageFolders.Textbooks}/{code}-p-008.jpg"] = UtArrange.Jpg(50);
        return (env, quiz);
    }

    [UtFact("UTC206", N, "Trang in 6, lệch 2 → đọc ảnh trang PDF 8")]
    public async Task UTC206()
    {
        E.Case(Pre, "GetPageImageAsync(lessonId, 6)", "Return: 50 bytes of file ...-p-008.jpg");
        var (env, quiz) = await EnvAsync();
        await using var _ = env;
        var r = await env.Get<TextbookService>().GetPageImageAsync(quiz.LessonId, 6);
        E.Actual($"Return: {r.Length} bytes");
        Assert.Equal(50, r.Length);
    }

    [UtFact("UTC207", B, "Trang 7 ngay sau trang cuối của bài → 404")]
    public async Task UTC207()
    {
        E.Case(Pre, "GetPageImageAsync(lessonId, 7)", "404 \"Trang không thuộc bài học này.\"");
        var (env, quiz) = await EnvAsync();
        await using var _ = env;
        await E.ThrowsAsync(404, "Trang không thuộc bài học này.", () => env.Get<TextbookService>().GetPageImageAsync(quiz.LessonId, 7));
    }

    [UtFact("UTC208", A, "Bài học không tồn tại → 404")]
    public async Task UTC208()
    {
        E.Case(Pre, "GetPageImageAsync(999, 6)", "404 \"Không tìm thấy bài học.\"");
        var (env, _) = await EnvAsync();
        await using var __ = env;
        await E.ThrowsAsync(404, "Không tìm thấy bài học.", () => env.Get<TextbookService>().GetPageImageAsync(999, 6));
    }

    [UtFact("UTC209", N, "Mục lục sách Toán 6 cho giáo viên Toán → 1 bài, trang 5–6")]
    public async Task UTC209()
    {
        E.Case(Pre, "LessonsAsync(subjectId = 1, gradeLevel = 6), caller = " + Ut.Who(Ut.Kien), "1 lesson: Phân số, pages 5–6");
        var (env, _) = await EnvAsync();
        await using var __ = env;
        env.As(Ut.Kien);
        var r = await E.ReturnsAsync(() => env.Get<TextbookService>().LessonsAsync(Ut.Toan, 6));
        Assert.Equal((5, 6), (Assert.Single(r).StartPage, r[0].EndPage));
    }

    [UtFact("UTC210", N, "Học sinh đã nộp xem trang sách nguồn → thấy ảnh")]
    public async Task UTC210()
    {
        E.Case(Pre + "; Quỳnh submitted an assignment whose questions come from this lesson", "ResultService.SourcePageAsync(assignmentId, lessonId, 6, null)", "Return: 50 bytes");
        var (env, quiz) = await EnvAsync();
        await using var _ = env;
        await quiz.SubmissionAsync(env, Ut.Quynh, UtEnv.SeedAt.AddHours(-2), UtEnv.SeedAt.AddHours(-1), "B", "B");
        env.As(Ut.Quynh);
        var r = await env.Get<ResultService>().SourcePageAsync(quiz.Id, quiz.LessonId, 6, null);
        E.Actual($"Return: {r.Length} bytes");
        Assert.Equal(50, r.Length);
    }

    [UtFact("UTC211", A, "Học sinh chưa nộp bài xem trang sách → 404")]
    public async Task UTC211()
    {
        E.Case(Pre + "; Quỳnh has not submitted", "ResultService.SourcePageAsync(assignmentId, lessonId, 6, null)", "404 \"Không tìm thấy trang sách.\"");
        var (env, quiz) = await EnvAsync();
        await using var _ = env;
        env.As(Ut.Quynh);
        await E.ThrowsAsync(404, "Không tìm thấy trang sách.", () => env.Get<ResultService>().SourcePageAsync(quiz.Id, quiz.LessonId, 6, null));
    }
}
