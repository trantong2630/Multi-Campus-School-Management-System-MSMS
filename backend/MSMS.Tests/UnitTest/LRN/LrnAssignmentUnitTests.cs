using Microsoft.EntityFrameworkCore;
using MSMS.Api.Common.Rules;
using MSMS.Api.Data;
using MSMS.Api.Data.Entities;
using MSMS.Api.Modules.Lrn.Dtos;
using MSMS.Api.Modules.Lrn.Services;
using MSMS.Tests.UnitTest.Infrastructure;
using Xunit.Abstractions;
using static MSMS.Tests.UnitTest.Infrastructure.UtType;

// Report-5.1 Unit Test, sheet LRN (bổ sung): giao bài, làm bài, tự nộp, kết quả. Clock 16/11/2026 09:00.
namespace MSMS.Tests.UnitTest.LRN;

[CollectionDefinition("UT-SQL LRN")]
public class LrnSqlCollection : ICollectionFixture<UtSqlDb>;

/// <summary>Bài tập test 2 câu, mỗi câu 5 điểm: câu 1 một đáp án đúng (A), câu 2 hai đáp án đúng (A, C).</summary>
internal sealed record Quiz(int Id, int Q1, int Q2, int Line1, int Line2, int[] O1, int[] O2, int LessonId)
{
    public const string Pre = "Assignment of class 6A1 (subject Toán, teacher Trần Đức Kiên): question 1 (5 points, answer A), question 2 (5 points, answers A and C)";
    public static readonly DateTime Now = UtEnv.SeedAt;

    /// <summary>Câu trả lời: chuỗi nhãn đã chọn của từng câu, null là bỏ trống.</summary>
    public SaveAnswersDto Answers(string? q1, string? q2)
    {
        var list = new List<AnswerInputDto>();
        if (q1 is not null) list.Add(new AnswerInputDto(Line1, Pick(O1, q1)));
        if (q2 is not null) list.Add(new AnswerInputDto(Line2, Pick(O2, q2)));
        return new SaveAnswersDto(list);
    }

    public static List<int> Pick(int[] options, string labels) => labels.Select(c => options[c - 'A']).ToList();

    public static Question NewQuestion(MsmsDbContext db, string correct, string difficulty, byte? grade = 6, int subject = Ut.Toan, int creator = Ut.Kien,
        string topic = "Phân số", string status = QuestionStatuses.Ready, bool hidden = false, TextbookLesson? lesson = null, string content = "Rút gọn phân số 6/8.")
    {
        var q = new Question
        {
            SubjectId = subject, GradeLevel = grade, Topic = topic, Content = content, Explanation = "Chia cả tử và mẫu cho 2.",
            Difficulty = difficulty == "" ? null : difficulty, Status = status, IsHidden = hidden, CreatedByPersonId = creator, CreatedAt = UtArrange.Created, Lesson = lesson,
        };
        foreach (var l in "ABCD") q.QuestionOption.Add(new QuestionOption { OptionLabel = l.ToString(), Content = $"Đáp án {l}", IsCorrect = correct.Contains(l) });
        db.Question.Add(q);
        return q;
    }

    public static TextbookLesson NewLesson(MsmsDbContext db, short start = 5, short end = 6, int subject = Ut.Toan, byte grade = 6, string title = "Phân số",
        byte volume = 1, short sort = 1)
    {
        var book = new TextbookBook
        {
            Code = $"ut-{Guid.NewGuid():N}"[..30], SubjectId = subject, GradeLevel = grade, Volume = volume, Title = $"Toán {grade} tập {volume}", PageOffset = 2, PdfPageCount = 120,
        };
        var lesson = new TextbookLesson { Book = book, Chapter = "Chương I", SortOrder = sort, Title = title, StartPage = start, EndPage = end };
        db.TextbookLesson.Add(lesson);
        return lesson;
    }

    public static async Task<Quiz> CreateAsync(UtEnv env, DateTime? open = null, DateTime? due = null, short? duration = null, int[]? pupils = null, bool withLesson = false)
    {
        await using var db = env.NewDb();
        var lesson = withLesson ? NewLesson(db) : null;
        var q1 = NewQuestion(db, "A", Difficulties.Recognize, lesson: lesson);
        var q2 = NewQuestion(db, "AC", Difficulties.Understand, lesson: lesson, content: "Những phân số nào bằng 1/2?");
        var a = new Assignment
        {
            SubjectId = Ut.Toan, ClassId = Ut.C6A1, Title = "Luyện tập phân số", Instruction = "Làm cẩn thận.", OpenAt = open ?? Now.AddDays(-1), DueAt = due ?? Now.AddDays(1),
            DurationMinutes = duration, AssignedByPersonId = Ut.Kien, CreatedAt = Now.AddDays(-1),
        };
        var l1 = new AssignmentQuestion { Question = q1, OrderNo = 1, Points = 5m };
        var l2 = new AssignmentQuestion { Question = q2, OrderNo = 2, Points = 5m };
        a.AssignmentQuestion.Add(l1);
        a.AssignmentQuestion.Add(l2);
        foreach (var id in pupils ?? [Ut.Quynh, Ut.Thang, Ut.Hieu]) a.AssignmentRecipient.Add(new AssignmentRecipient { StudentId = id });
        db.Assignment.Add(a);
        await db.SaveChangesAsync();
        static int[] Ids(Question q) => q.QuestionOption.OrderBy(o => o.OptionLabel).Select(o => o.OptionId).ToArray();
        return new Quiz(a.AssignmentId, q1.QuestionId, q2.QuestionId, l1.AssignmentQuestionId, l2.AssignmentQuestionId, Ids(q1), Ids(q2), lesson?.LessonId ?? 0);
    }

    /// <summary>Bài làm có sẵn; <paramref name="submitted"/> khác null là đã nộp và chấm. Câu null là bỏ trống.</summary>
    public async Task<long> SubmissionAsync(UtEnv env, int pupil, DateTime started, DateTime? submitted, string? q1, string? q2, string? analysis = null,
        string? content = null, DateTime? queued = null)
    {
        await using var db = env.NewDb();
        var s = new Submission { AssignmentId = Id, StudentId = pupil, StartedAt = started, LastSavedAt = submitted ?? started, SubmittedAt = submitted };
        void Add(int line, int[] options, string? picks, string correct)
        {
            if (picks is null && submitted is null) return;
            var ans = new SubmissionAnswer { AssignmentQuestionId = line, IsCorrect = submitted is null ? null : picks == correct };
            foreach (var o in Pick(options, picks ?? "")) ans.SubmissionAnswerOption.Add(new SubmissionAnswerOption { OptionId = o });
            s.SubmissionAnswer.Add(ans);
        }
        Add(Line1, O1, q1, "A");
        Add(Line2, O2, q2, "AC");
        if (submitted is not null)
        {
            s.CorrectCount = (short)((q1 == "A" ? 1 : 0) + (q2 == "AC" ? 1 : 0));
            s.Score = s.CorrectCount * 5m;
        }
        if (analysis is not null) s.AiFeedback = new AiFeedback { Status = analysis, AiContent = content, QueuedAt = queued };
        db.Submission.Add(s);
        await db.SaveChangesAsync();
        return s.SubmissionId;
    }
}

[Collection("UT-SQL LRN")]
[Trait("Module", "LRN")]
[Trait("Function", "AssignmentService.CreateAsync")]
public class F10_AssignmentService_CreateAsync(ITestOutputHelper output, UtSqlDb sql) : UtTest(output)
{
    private const string Pre = "Caller = kientdcb100005 (Trần Đức Kiên), teaches Toán in 6A1 (5 pupils); questions R (Nhận biết) and U (Thông hiểu) of Toán grade 6 are Ready";
    private static readonly DateTime Due = new(2026, 11, 20, 21, 0, 0);
    private static List<SectionPointsDto> Sections(decimal r = 4m, decimal u = 6m) => [new(Difficulties.Recognize, r), new(Difficulties.Understand, u)];

    private sealed record Args(int ClassId = Ut.C6A1, int SubjectId = Ut.Toan, string? Title = "Ôn tập phân số", DateTime? Open = null, DateTime? DueAt = null,
        bool NoDue = false, short? Duration = null, List<SectionPointsDto>? Points = null);

    private async Task<(UtEnv Env, List<int> Ids)> EnvAsync(Action<MsmsDbContext, List<Question>>? more = null)
    {
        var env = sql.Open();
        env.As(Ut.Kien);
        var qs = new List<Question>();
        await env.ArrangeAsync(db =>
        {
            qs.Add(Quiz.NewQuestion(db, "A", Difficulties.Recognize));
            qs.Add(Quiz.NewQuestion(db, "AC", Difficulties.Understand));
            more?.Invoke(db, qs);
        });
        return (env, qs.Select(q => q.QuestionId).ToList());
    }

    private static CreateAssignmentDto Dto(Args a, IEnumerable<int>? ids) => new(a.SubjectId, a.ClassId, a.Title, "Làm ở nhà", a.Open, a.NoDue ? null : a.DueAt ?? Due, a.Duration,
        ids?.Select(i => new AssignmentLineDto(i)).ToList(), a.Points ?? Sections());

    private async Task Creates(Args a, string input)
    {
        E.Case(Pre, input, "Assignment saved with 2 questions, total 10 points, 5 recipients; each pupil gets one AssignmentAssigned notification");
        var (env, ids) = await EnvAsync();
        await using var _ = env;
        var r = await E.ReturnsAsync(() => env.Get<AssignmentService>().CreateAsync(Dto(a, ids)));
        Assert.Equal(2, r.Questions.Count);
        Assert.Equal(10m, r.TotalPoints);
        Assert.Equal([4m, 6m], r.Sections.Select(s => s.Points));
        Assert.Equal(5, r.Assignment.RecipientCount);
        Assert.Equal(a.Duration, r.Assignment.DurationMinutes);
        Assert.Equal(a.Open ?? UtEnv.SeedAt, r.Assignment.OpenAt);
        Assert.True(r.Assignment.IsMine);
        await using var db = env.NewDb();
        Assert.Equal(5, await db.Notification.CountAsync(n => n.NotificationType == "AssignmentAssigned" && n.RefEntityId == r.Assignment.AssignmentId));
    }

    private async Task Fails(Args a, string input, int status, string expected, Func<List<int>, IEnumerable<int>?>? pick = null,
        Action<MsmsDbContext, List<Question>>? more = null, int caller = Ut.Kien)
    {
        E.Case(Pre, input, $"{status} \"{expected}\"; nothing is saved");
        var (env, ids) = await EnvAsync(more);
        await using var _ = env;
        env.As(caller);
        await using var db = env.NewDb();
        var before = await db.Assignment.CountAsync();
        await E.ThrowsAsync(status, expected, () => env.Get<AssignmentService>().CreateAsync(Dto(a, pick is null ? ids : pick(ids))));
        Assert.Equal(before, await db.Assignment.CountAsync());
    }

    [UtSqlFact("UTC063", N, "Giao 2 câu cho 6A1, mở ngay → lưu bài, 5 học sinh, 5 thông báo")]
    public Task UTC063() => Creates(new(), "classId = 1 (6A1), subjectId = 1, 2 questions, sections = Nhận biết 4, Thông hiểu 6, dueAt = 20/11/2026 21:00");

    [UtSqlFact("UTC064", N, "Hẹn giờ mở 17/11, làm trong 45 phút → lưu đúng giờ mở và thời lượng")]
    public Task UTC064() => Creates(new(Open: new(2026, 11, 17, 18, 0, 0), Duration: 45), "openAt = 17/11/2026 18:00, dueAt = 20/11/2026 21:00, durationMinutes = 45");

    [UtSqlFact("UTC065", B, "Hạn nộp = hiện tại + 1 giây, thời lượng 600 phút → giao được")]
    public Task UTC065() => Creates(new(DueAt: UtEnv.SeedAt.AddSeconds(1), Duration: 600), "dueAt = now + 1 second, durationMinutes = 600 (maximum)");

    [UtSqlFact("UTC066", B, "Hạn nộp đúng bằng hiện tại → 400")]
    public Task UTC066() => Fails(new(DueAt: UtEnv.SeedAt), "dueAt = now (16/11/2026 09:00:00)", 400, "Hạn nộp phải lớn hơn thời điểm hiện tại...");

    [UtSqlFact("UTC067", A, "Không chọn hạn nộp → 400")]
    public Task UTC067() => Fails(new(NoDue: true), "dueAt = null", 400, "Chọn hạn nộp bài.");

    [UtSqlFact("UTC068", A, "Hạn nộp trước giờ mở → 400")]
    public Task UTC068() => Fails(new(Open: Due.AddHours(1)), "openAt = 20/11/2026 22:00, dueAt = 20/11/2026 21:00", 400, "Hạn nộp phải sau thời điểm mở bài...");

    [UtSqlFact("UTC069", B, "Thời lượng 0 phút → 400")]
    public Task UTC069() => Fails(new(Duration: 0), "durationMinutes = 0", 400, "Thời lượng làm bài từ 1 đến 600 phút...");

    [UtSqlFact("UTC070", B, "Thời lượng 601 phút → 400")]
    public Task UTC070() => Fails(new(Duration: 601), "durationMinutes = 601", 400, "Thời lượng làm bài từ 1 đến 600 phút...");

    [UtSqlFact("UTC071", A, "Tên bài trống → 400")]
    public Task UTC071() => Fails(new(Title: "  "), "title = \"  \"", 400, "Tên bài tập không được để trống...");

    [UtSqlFact("UTC072", A, "Không chọn câu hỏi → 400")]
    public Task UTC072() => Fails(new(), "items = []", 400, "Chọn ít nhất một câu hỏi cho bài tập.", _ => []);

    [UtSqlFact("UTC073", B, "51 câu hỏi → 400")]
    public Task UTC073() => Fails(new(), "items = 51 questions", 400, "Một bài tối đa 50 câu hỏi.", _ => Enumerable.Range(1, 51));

    [UtSqlFact("UTC074", A, "Một câu xuất hiện hai lần → 400")]
    public Task UTC074() => Fails(new(), "items = [R, R]", 400, "Mỗi câu hỏi chỉ xuất hiện một lần trong bài.", ids => [ids[0], ids[0]]);

    [UtSqlFact("UTC075", A, "Lớp không tồn tại → 400")]
    public Task UTC075() => Fails(new(ClassId: 999), "classId = 999", 400, "Lớp không tồn tại hoặc đã ngừng hoạt động...");

    [UtSqlFact("UTC076", A, "Môn không tồn tại → 400")]
    public Task UTC076() => Fails(new(SubjectId: 999), "subjectId = 999", 400, "Môn học không tồn tại hoặc đã ngừng hoạt động...");

    [UtSqlFact("UTC077", A, "Giáo viên không dạy Toán 6A1 → 403")]
    public Task UTC077() => Fails(new(), "caller = duyhvcb100009 (Hoàng Văn Duy), does not teach Toán in 6A1", 403,
        "Chỉ giáo viên đang phụ trách chuyên môn Toán ở lớp 6A1 mới giao bài được...", caller: Ut.Duy);

    [UtSqlFact("UTC078", A, "Câu hỏi không tồn tại → 400")]
    public Task UTC078() => Fails(new(), "items = [R, 999999]", 400, "Có câu hỏi không còn tồn tại...", ids => [ids[0], 999999]);

    [UtSqlFact("UTC079", A, "Có câu môn Ngữ văn trong bài Toán → 400")]
    public Task UTC079() => Fails(new(), "items = [R, U, question of Ngữ văn]", 400, "Bài tập môn Toán chỉ gồm câu hỏi cùng môn...",
        more: (db, qs) => qs.Add(Quiz.NewQuestion(db, "A", Difficulties.Recognize, subject: Ut.Van)));

    [UtSqlFact("UTC080", A, "Có câu khối 7 trong bài của lớp 6A1 → 400")]
    public Task UTC080() => Fails(new(), "items = [R, U, question of grade 7]", 400, "Lớp 6A1 học khối 6 nên chỉ giao được câu hỏi khối 6...",
        more: (db, qs) => qs.Add(Quiz.NewQuestion(db, "A", Difficulties.Recognize, grade: 7)));

    [UtSqlFact("UTC081", A, "Có câu đã bị ẩn khỏi ngân hàng → 400")]
    public Task UTC081() => Fails(new(), "items = [R, U, hidden question]", 400, "Có câu hỏi chưa Sẵn dùng hoặc đã bị ẩn khỏi ngân hàng...",
        more: (db, qs) => qs.Add(Quiz.NewQuestion(db, "A", Difficulties.Recognize, hidden: true)));

    [UtSqlFact("UTC082", A, "Có câu chưa phân loại độ khó → 400")]
    public Task UTC082() => Fails(new(), "items = [R, U, question without difficulty]", 400, "Có câu hỏi chưa phân loại độ khó...",
        more: (db, qs) => qs.Add(Quiz.NewQuestion(db, "A", "")));

    [UtSqlFact("UTC083", B, "Tổng điểm các phần = 9,99 → 400")]
    public Task UTC083() => Fails(new(Points: Sections(4m, 5.99m)), "sections = Nhận biết 4, Thông hiểu 5.99", 400, "Tổng điểm các phần phải bằng 10, hiện là ...");

    [UtFact("UTC084", A, "Lớp chưa có học sinh nào → 400")]
    public async Task UTC084()
    {
        E.Case(Pre + "; all enrollments of 6A1 closed on 10/11/2026 (test data)", "classId = 1 (6A1)", "400 \"Lớp chưa có học sinh đang học...\"");
        await using var env = await UtEnv.CreateAsync();
        env.As(Ut.Kien);
        await env.ArrangeAsync(async db =>
        {
            foreach (var e in await db.Enrollment.Where(x => x.ClassId == Ut.C6A1).ToListAsync()) e.EndDate = new DateOnly(2026, 11, 10);
        });
        await E.ThrowsAsync(400, "Lớp chưa có học sinh đang học...", () => env.Get<AssignmentService>().CreateAsync(Dto(new(), [1])));
    }
}

[Trait("Module", "LRN")]
[Trait("Function", "AssignmentService.ListAsync")]
public class F11_AssignmentService_ListAsync(ITestOutputHelper output) : UtTest(output)
{
    [UtFact("UTC085", N, "Giáo viên Kiên xem bài đã giao → chỉ thấy bài Toán của 6A1, 7A1, hạn muộn trước")]
    public async Task UTC085()
    {
        E.Case("Caller = kientdcb100005 (Trần Đức Kiên), teaches Toán in 6A1, 7A1; seeded homework of 7A1 + one open assignment of 6A1", "none",
            "Only Toán of 6A1, 7A1; newest due date first; the open one has IsClosed = False");
        await using var env = await UtEnv.CreateAsync();
        env.As(Ut.Kien);
        var quiz = await Quiz.CreateAsync(env);
        var r = await E.ReturnsAsync(() => env.Get<AssignmentService>().ListAsync());
        Assert.Equal(3, r.Count);
        Assert.Equal(quiz.Id, r[0].AssignmentId);
        Assert.False(r[0].IsClosed);
        Assert.All(r.Skip(1), x => Assert.True(x.IsClosed));
        Assert.All(r, x => Assert.True(x.SubjectId == Ut.Toan && x.ClassId is Ut.C6A1 or Ut.C7A1));
    }

    [UtFact("UTC086", A, "Tài khoản không phụ trách lớp nào → danh sách rỗng")]
    public async Task UTC086()
    {
        E.Case("Caller = trungpccb100002 (Phạm Công Trung, Principal), teaches no class", "none", "Return: []");
        await using var env = await UtEnv.CreateAsync();
        env.As(Ut.Trung);
        Assert.Empty(await E.ReturnsAsync(() => env.Get<AssignmentService>().ListAsync()));
    }

    [UtFact("UTC087", N, "Lớp và môn để giao bài: lọc môn Toán → 6A1, 7A1")]
    public async Task UTC087()
    {
        E.Case("Caller = kientdcb100005 (Trần Đức Kiên)", "MyClassSubjectsAsync(subjectId = 1)", "Return: 6A1 – Toán, 7A1 – Toán");
        await using var env = await UtEnv.CreateAsync();
        env.As(Ut.Kien);
        var r = await E.ReturnsAsync(() => env.Get<AssignmentService>().MyClassSubjectsAsync(Ut.Toan));
        Assert.Equal(["6A1", "7A1"], r.Select(x => x.ClassName));
    }

    [UtFact("UTC088", A, "Xem chi tiết bài của lớp không phụ trách → 404")]
    public async Task UTC088()
    {
        E.Case("Caller = duyhvcb100009 (Hoàng Văn Duy), does not teach Toán in 6A1", "GetAsync(assignment of 6A1)", "404 \"Không tìm thấy bài tập.\"");
        await using var env = await UtEnv.CreateAsync();
        var quiz = await Quiz.CreateAsync(env);
        env.As(Ut.Duy);
        await E.ThrowsAsync(404, "Không tìm thấy bài tập.", () => env.Get<AssignmentService>().GetAsync(quiz.Id));
    }
}

[Trait("Module", "LRN")]
[Trait("Function", "AttemptService.OpenAsync")]
public class F12_AttemptService_OpenAsync(ITestOutputHelper output) : UtTest(output)
{
    private static readonly DateTime Now = UtEnv.SeedAt;

    private static async Task<(UtEnv, Quiz)> EnvAsync(DateTime? open = null, DateTime? due = null, short? duration = null, int pupil = Ut.Quynh)
    {
        var env = await UtEnv.CreateAsync();
        var quiz = await Quiz.CreateAsync(env, open, due, duration);
        env.As(pupil);
        return (env, quiz);
    }

    private async Task Fails(string pre, int status, string expected, DateTime? open = null, DateTime? due = null, short? duration = null, int pupil = Ut.Quynh,
        Func<UtEnv, Quiz, Task>? arrange = null)
    {
        E.Case($"{Quiz.Pre}; {pre}", $"OpenAsync(assignmentId), caller = {Ut.Who(pupil)}", $"{status} \"{expected}\"");
        var (env, quiz) = await EnvAsync(open, due, duration, pupil);
        await using var _ = env;
        if (arrange is not null) await arrange(env, quiz);
        await E.ThrowsAsync(status, expected, () => env.Get<AttemptService>().OpenAsync(quiz.Id));
    }

    [UtFact("UTC089", N, "Bài không giới hạn giờ → thấy ngay 2 câu, không lộ đáp án")]
    public async Task UTC089()
    {
        E.Case(Quiz.Pre + "; no duration", "OpenAsync(assignmentId), caller = " + Ut.Who(Ut.Quynh),
            "Started = True, 2 questions, question 2 IsMultiple with CorrectCount = 2, deadline = dueAt");
        var (env, quiz) = await EnvAsync();
        await using var _ = env;
        var r = await E.ReturnsAsync(() => env.Get<AttemptService>().OpenAsync(quiz.Id));
        Assert.True(r.Started);
        Assert.Equal(2, r.Questions.Count);
        Assert.False(r.Questions[0].IsMultiple);
        Assert.Equal(2, r.Questions[1].CorrectCount);
        Assert.Equal(Now.AddDays(1), r.Deadline);
    }

    [UtFact("UTC090", N, "Bài 45 phút chưa bấm Bắt đầu → chưa trả câu hỏi")]
    public async Task UTC090()
    {
        E.Case(Quiz.Pre + "; durationMinutes = 45, not started", "OpenAsync(assignmentId)", "Started = False, Questions = []");
        var (env, quiz) = await EnvAsync(duration: 45);
        await using var _ = env;
        var r = await E.ReturnsAsync(() => env.Get<AttemptService>().OpenAsync(quiz.Id));
        Assert.False(r.Started);
        Assert.Empty(r.Questions);
        Assert.Equal(2, r.QuestionCount);
    }

    [UtFact("UTC091", N, "Bấm Bắt đầu bài 45 phút → ghi giờ bắt đầu, hạn = 09:45")]
    public async Task UTC091()
    {
        E.Case(Quiz.Pre + "; durationMinutes = 45", "StartAsync(assignmentId) at 16/11/2026 09:00", "Started = True, StartedAt = 09:00, Deadline = 09:45, 2 questions");
        var (env, quiz) = await EnvAsync(duration: 45);
        await using var _ = env;
        var r = await E.ReturnsAsync(() => env.Get<AttemptService>().StartAsync(quiz.Id));
        Assert.Equal(Now, r.StartedAt);
        Assert.Equal(Now.AddMinutes(45), r.Deadline);
        Assert.Equal(2, r.Questions.Count);
    }

    [UtFact("UTC092", B, "Bấm Bắt đầu lần hai sau 10 phút → giữ giờ bắt đầu cũ")]
    public async Task UTC092()
    {
        E.Case(Quiz.Pre + "; durationMinutes = 45, started at 09:00", "StartAsync(assignmentId) again at 09:10", "StartedAt = 09:00; only one submission row");
        var (env, quiz) = await EnvAsync(duration: 45);
        await using var _ = env;
        await env.Get<AttemptService>().StartAsync(quiz.Id);
        env.Clock.Now = Now.AddMinutes(10);
        var r = await E.ReturnsAsync(() => env.Fresh<AttemptService>().StartAsync(quiz.Id));
        Assert.Equal(Now, r.StartedAt);
        await using var db = env.NewDb();
        Assert.Equal(1, await db.Submission.CountAsync(s => s.AssignmentId == quiz.Id));
    }

    [UtFact("UTC093", N, "Mở lại bài đang làm dở → trả lại câu trả lời đã lưu nháp")]
    public async Task UTC093()
    {
        E.Case(Quiz.Pre + "; draft of Quỳnh: question 1 = B", "OpenAsync(assignmentId)", "Answers = [question 1: B]");
        var (env, quiz) = await EnvAsync();
        await using var _ = env;
        await quiz.SubmissionAsync(env, Ut.Quynh, Now.AddHours(-1), null, "B", null);
        var r = await E.ReturnsAsync(() => env.Get<AttemptService>().OpenAsync(quiz.Id));
        Assert.Equal([quiz.O1[1]], Assert.Single(r.Answers).OptionIds!);
    }

    [UtFact("UTC094", A, "Học sinh không có trong danh sách được giao → 404")]
    public Task UTC094() => Fails("caller is not a recipient", 404, "Không tìm thấy bài tập trong danh sách được giao của tài khoản này.", pupil: Ut.Quan);

    [UtFact("UTC095", A, "Bài chưa tới giờ mở → 400")]
    public Task UTC095() => Fails("openAt = 17/11/2026 09:00", 400, "Bài chưa mở. Mở lúc 09:00 17/11/2026.", open: Now.AddDays(1), due: Now.AddDays(2));

    [UtFact("UTC096", A, "Đã nộp rồi → 400")]
    public Task UTC096() => Fails("Quỳnh submitted at 08:30", 400, "Đã nộp bài này, mỗi bài chỉ nộp một lần.",
        arrange: (env, q) => q.SubmissionAsync(env, Ut.Quynh, Now.AddHours(-1), Now.AddMinutes(-30), "A", "AC"));

    [UtFact("UTC097", B, "Quá hạn nộp 11 giây (ân hạn 10 giây) → 400 quá hạn nộp")]
    public Task UTC097() => Fails("dueAt = 08:59:49 today (now − 11 seconds)", 400, "Đã quá hạn nộp. Bài đã đóng...", due: Now.AddSeconds(-11));

    [UtFact("UTC098", B, "Hết 45 phút làm bài trước hạn nộp → 400 hết giờ")]
    public Task UTC098() => Fails("durationMinutes = 45, started at 08:14, dueAt tomorrow", 400, "Đã hết giờ làm bài. Bài đã đóng...", duration: 45,
        arrange: (env, q) => q.SubmissionAsync(env, Ut.Quynh, Now.AddMinutes(-46), null, null, null));
}

[Trait("Module", "LRN")]
[Trait("Function", "AttemptService.ListMineAsync")]
public class F13_AttemptService_ListMineAsync(ITestOutputHelper output) : UtTest(output)
{
    [UtFact("UTC099", N, "5 bài ở 5 tình trạng → trạng thái đúng, hạn sớm trước")]
    public async Task UTC099()
    {
        E.Case("Caller = " + Ut.Who(Ut.Quynh) + " has 5 assignments: past due without submission, open, has a draft, submitted, not open yet", "none",
            "States = NotSubmitted, Open, InProgress, Submitted, NotOpen (ordered by dueAt)");
        await using var env = await UtEnv.CreateAsync();
        var now = UtEnv.SeedAt;
        await Quiz.CreateAsync(env, now.AddDays(-5), now.AddDays(-1));
        await Quiz.CreateAsync(env, due: now.AddDays(1));
        await (await Quiz.CreateAsync(env, due: now.AddDays(2))).SubmissionAsync(env, Ut.Quynh, now.AddHours(-1), null, "A", null);
        await (await Quiz.CreateAsync(env, due: now.AddDays(3))).SubmissionAsync(env, Ut.Quynh, now.AddHours(-1), now.AddMinutes(-5), "A", "B");
        await Quiz.CreateAsync(env, now.AddDays(1), now.AddDays(4));
        env.As(Ut.Quynh);
        var r = await E.ReturnsAsync(() => env.Get<AttemptService>().ListMineAsync());
        Assert.Equal(["NotSubmitted", "Open", "InProgress", "Submitted", "NotOpen"], r.Select(x => x.State));
        Assert.Equal(5m, r[3].Score);
    }

    [UtFact("UTC100", A, "Học sinh chưa được giao bài nào → rỗng")]
    public async Task UTC100()
    {
        E.Case("Caller = " + Ut.Who(Ut.Quynh) + "; class 6A1 has no homework in the seed data", "none", "Return: []");
        await using var env = await UtEnv.CreateAsync();
        env.As(Ut.Quynh);
        Assert.Empty(await E.ReturnsAsync(() => env.Get<AttemptService>().ListMineAsync()));
    }
}

[Collection("UT-SQL LRN")]
[Trait("Module", "LRN")]
[Trait("Function", "AttemptService.SubmitAsync")]
public class F14_AttemptService_SubmitAsync(ITestOutputHelper output, UtSqlDb sql) : UtTest(output)
{
    private static readonly DateTime Now = UtEnv.SeedAt;

    private async Task Grades(string? q1, string? q2, decimal score, short correct, string input)
    {
        E.Case(Quiz.Pre, input, $"SubmittedAt = 09:00, score = {score:0.00}, correct = {correct}/2, one AI analysis row is created");
        await using var env = sql.Open();
        var quiz = await Quiz.CreateAsync(env);
        env.As(Ut.Quynh);
        var r = await E.ReturnsAsync(() => env.Get<AttemptService>().SubmitAsync(quiz.Id, quiz.Answers(q1, q2)));
        Assert.Equal(Now, r.SubmittedAt);
        await using var db = env.NewDb();
        var s = await db.Submission.Include(x => x.AiFeedback).SingleAsync(x => x.AssignmentId == quiz.Id);
        E.Actual("score", s.Score);
        Assert.Equal(score, s.Score);
        Assert.Equal(correct, s.CorrectCount);
        Assert.NotNull(s.AiFeedback);
        Assert.Equal(2, await db.SubmissionAnswer.CountAsync(x => x.SubmissionId == s.SubmissionId));
    }

    private async Task Fails(Func<Quiz, SaveAnswersDto> answers, string input, string expected, short? duration = null, Func<UtEnv, Quiz, Task>? arrange = null)
    {
        E.Case(Quiz.Pre, input, $"400 \"{expected}\"");
        await using var env = sql.Open();
        var quiz = await Quiz.CreateAsync(env, duration: duration);
        if (arrange is not null) await arrange(env, quiz);
        env.As(Ut.Quynh);
        await E.ThrowsAsync(400, expected, () => env.Get<AttemptService>().SubmitAsync(quiz.Id, answers(quiz)));
    }

    [UtSqlFact("UTC101", N, "Đúng cả 2 câu → 10 điểm")]
    public Task UTC101() => Grades("A", "AC", 10m, 2, "question 1 = A, question 2 = A, C");

    [UtSqlFact("UTC102", N, "Đúng 1 câu, sai 1 câu → 5 điểm")]
    public Task UTC102() => Grades("A", "B", 5m, 1, "question 1 = A, question 2 = B");

    [UtSqlFact("UTC103", B, "Câu nhiều đáp án chọn thiếu → tính sai cả câu")]
    public Task UTC103() => Grades("A", "A", 5m, 1, "question 1 = A, question 2 = A only (missing C)");

    [UtSqlFact("UTC104", B, "Nộp bài trống → 0 điểm")]
    public Task UTC104() => Grades(null, null, 0m, 0, "answers = []");

    [UtSqlFact("UTC105", B, "Bài 45 phút nộp trễ 5 giây (trong ân hạn) → ghi giờ nộp = hạn 09:45")]
    public async Task UTC105()
    {
        E.Case(Quiz.Pre + "; durationMinutes = 45, started at 09:00", "SubmitAsync at 09:45:05", "Accepted; SubmittedAt = 09:45:00");
        await using var env = sql.Open();
        var quiz = await Quiz.CreateAsync(env, duration: 45);
        env.As(Ut.Quynh);
        await env.Get<AttemptService>().StartAsync(quiz.Id);
        env.Clock.Now = Now.AddMinutes(45).AddSeconds(5);
        var r = await E.ReturnsAsync(() => env.Fresh<AttemptService>().SubmitAsync(quiz.Id, quiz.Answers("A", "AC")));
        Assert.Equal(Now.AddMinutes(45), r.SubmittedAt);
    }

    [UtSqlFact("UTC106", A, "Nộp lần hai → 400")]
    public Task UTC106() => Fails(q => q.Answers("A", "AC"), "second submit of the same pupil", "Đã nộp bài này, mỗi bài chỉ nộp một lần.",
        arrange: (env, q) => q.SubmissionAsync(env, Ut.Quynh, Now.AddHours(-1), Now.AddMinutes(-30), "A", null));

    [UtSqlFact("UTC107", A, "Bài có giới hạn giờ chưa bấm Bắt đầu → 400")]
    public Task UTC107() => Fails(q => q.Answers("A", "AC"), "durationMinutes = 45, not started", "Bài có giới hạn thời gian. Bấm Bắt đầu rồi mới làm bài.", duration: 45);

    [UtSqlFact("UTC108", A, "Câu trả lời không thuộc bài → 400")]
    public Task UTC108() => Fails(_ => new([new(999999, [1])]), "assignmentQuestionId = 999999", "Có câu trả lời không thuộc bài...");

    [UtSqlFact("UTC109", A, "Một câu gửi hai lần → 400")]
    public Task UTC109() => Fails(q => new([new(q.Line1, [q.O1[0]]), new(q.Line1, [q.O1[1]])]), "question 1 sent twice", "Mỗi câu chỉ gửi một lần...");

    [UtSqlFact("UTC110", A, "Lựa chọn của câu khác → 400")]
    public Task UTC110() => Fails(q => new([new(q.Line1, [q.O2[0]])]), "question 1 with an option of question 2", "Có lựa chọn không thuộc câu hỏi...");

    [UtSqlFact("UTC111", B, "Câu một đáp án mà chọn 2 → 400")]
    public Task UTC111() => Fails(q => q.Answers("AB", null), "question 1 (single answer) = A, B", "Câu 1 chỉ chọn một đáp án.");
}

[Collection("UT-SQL LRN")]
[Trait("Module", "LRN")]
[Trait("Function", "AttemptService.SaveDraftAsync")]
public class F15_AttemptService_SaveDraftAsync(ITestOutputHelper output, UtSqlDb sql) : UtTest(output)
{
    private static readonly DateTime Now = UtEnv.SeedAt;

    [UtSqlFact("UTC112", N, "Lưu nháp 1 câu → tạo bài làm, chưa nộp, giữ lựa chọn")]
    public async Task UTC112()
    {
        E.Case(Quiz.Pre, "SaveDraftAsync: question 1 = B", "Return 09:00; submission not submitted, one answer with option B");
        await using var env = sql.Open();
        var quiz = await Quiz.CreateAsync(env);
        env.As(Ut.Quynh);
        var at = await E.ReturnsAsync(() => env.Get<AttemptService>().SaveDraftAsync(quiz.Id, quiz.Answers("B", null)));
        Assert.Equal(Now, at);
        await using var db = env.NewDb();
        var s = await db.Submission.Include(x => x.SubmissionAnswer).ThenInclude(x => x.SubmissionAnswerOption).SingleAsync(x => x.AssignmentId == quiz.Id);
        Assert.Null(s.SubmittedAt);
        Assert.Equal(quiz.O1[1], Assert.Single(Assert.Single(s.SubmissionAnswer).SubmissionAnswerOption).OptionId);
    }

    [UtSqlFact("UTC113", N, "Lưu nháp lần hai → thay toàn bộ nháp cũ")]
    public async Task UTC113()
    {
        E.Case(Quiz.Pre + "; draft: question 1 = B", "SaveDraftAsync: question 2 = A, C", "Only question 2 remains in the draft");
        await using var env = sql.Open();
        var quiz = await Quiz.CreateAsync(env);
        await quiz.SubmissionAsync(env, Ut.Quynh, Now.AddHours(-1), null, "B", null);
        env.As(Ut.Quynh);
        await E.ReturnsAsync(() => env.Get<AttemptService>().SaveDraftAsync(quiz.Id, quiz.Answers(null, "AC")));
        await using var db = env.NewDb();
        var rows = await db.SubmissionAnswer.Include(x => x.SubmissionAnswerOption).Where(x => x.Submission.AssignmentId == quiz.Id).ToListAsync();
        Assert.Equal(quiz.Line2, Assert.Single(rows).AssignmentQuestionId);
        Assert.Equal(2, rows[0].SubmissionAnswerOption.Count);
    }

    [UtSqlFact("UTC114", A, "Lưu nháp sau khi đã nộp → 400")]
    public async Task UTC114()
    {
        E.Case(Quiz.Pre + "; Quỳnh submitted at 08:30", "SaveDraftAsync: question 1 = A", "400 \"Đã nộp bài này, mỗi bài chỉ nộp một lần.\"");
        await using var env = sql.Open();
        var quiz = await Quiz.CreateAsync(env);
        await quiz.SubmissionAsync(env, Ut.Quynh, Now.AddHours(-1), Now.AddMinutes(-30), "A", null);
        env.As(Ut.Quynh);
        await E.ThrowsAsync(400, "Đã nộp bài này, mỗi bài chỉ nộp một lần.", () => env.Get<AttemptService>().SaveDraftAsync(quiz.Id, quiz.Answers("A", null)));
    }

    [UtSqlFact("UTC115", B, "Lưu nháp đúng giây thứ 10 sau hạn → còn nhận")]
    public async Task UTC115()
    {
        E.Case(Quiz.Pre + "; dueAt = now − 10 seconds (end of the grace period)", "SaveDraftAsync: question 1 = A", "Draft saved");
        await using var env = sql.Open();
        var quiz = await Quiz.CreateAsync(env, due: Now.AddSeconds(-10));
        env.As(Ut.Quynh);
        Assert.Equal(Now, await E.ReturnsAsync(() => env.Get<AttemptService>().SaveDraftAsync(quiz.Id, quiz.Answers("A", null))));
    }
}

[Collection("UT-SQL LRN")]
[Trait("Module", "LRN")]
[Trait("Function", "AttemptGrader.FinalizeExpiredAsync")]
public class F16_AttemptGrader_FinalizeExpiredAsync(ITestOutputHelper output, UtSqlDb sql) : UtTest(output)
{
    private static readonly DateTime Now = UtEnv.SeedAt;

    private async Task Check(string pre, DateTime due, string? q1, DateTime? expectedSubmit, decimal? score, short? duration = null, DateTime? started = null)
    {
        E.Case($"{Quiz.Pre}; {pre}", "FinalizeExpiredAsync(assignmentId, null) at 16/11/2026 09:00",
            expectedSubmit is null ? "Draft stays unsubmitted" : $"Submitted automatically at {expectedSubmit:dd/MM HH:mm}, score = {score:0.00}");
        await using var env = sql.Open();
        var quiz = await Quiz.CreateAsync(env, Now.AddDays(-3), due, duration);
        var id = await quiz.SubmissionAsync(env, Ut.Quynh, started ?? Now.AddDays(-2), null, q1, null);
        await E.SucceedsAsync(() => env.Get<AttemptGrader>().FinalizeExpiredAsync(quiz.Id, null));
        await using var db = env.NewDb();
        var s = await db.Submission.SingleAsync(x => x.SubmissionId == id);
        E.Actual("SubmittedAt", s.SubmittedAt);
        Assert.Equal(expectedSubmit, s.SubmittedAt);
        Assert.Equal(score, s.Score);
    }

    [UtSqlFact("UTC116", N, "Nháp có 1 câu đúng, quá hạn → tự nộp lúc hạn, 5 điểm")]
    public Task UTC116() => Check("draft: question 1 = A; dueAt = 15/11/2026 09:00", Now.AddDays(-1), "A", Now.AddDays(-1), 5m);

    [UtSqlFact("UTC117", B, "Nháp rỗng, quá hạn → để là Không nộp")]
    public Task UTC117() => Check("draft without any answer; dueAt = 15/11/2026 09:00", Now.AddDays(-1), null, null, null);

    [UtSqlFact("UTC118", N, "Nháp còn hạn → chưa nộp")]
    public Task UTC118() => Check("draft: question 1 = A; dueAt = 17/11/2026 09:00", Now.AddDays(1), "A", null, null);

    [UtSqlFact("UTC119", B, "Hết 45 phút trước hạn nộp → tự nộp lúc bắt đầu + 45 phút")]
    public Task UTC119() => Check("draft: question 1 = B; durationMinutes = 45, started at 08:00", Now.AddDays(1), "B", Now.AddMinutes(-15), 0m, 45, Now.AddHours(-1));

    [UtSqlFact("UTC120", N, "Lượt quét định kỳ → tự nộp nháp quá hạn của mọi bài")]
    public async Task UTC120()
    {
        E.Case(Quiz.Pre + "; draft: question 1 = A; dueAt = 15/11/2026", "ExpiredDraftJob.RunOnceAsync()", "The draft is submitted with score 5.00");
        await using var env = sql.Open();
        var quiz = await Quiz.CreateAsync(env, Now.AddDays(-3), Now.AddDays(-1));
        var id = await quiz.SubmissionAsync(env, Ut.Thang, Now.AddDays(-2), null, "A", null);
        var job = env.Get<IEnumerable<Microsoft.Extensions.Hosting.IHostedService>>().OfType<ExpiredDraftJob>().Single();
        await E.SucceedsAsync(job.RunOnceAsync);
        await using var db = env.NewDb();
        Assert.Equal(5m, (await db.Submission.SingleAsync(x => x.SubmissionId == id)).Score);
    }
}

[Trait("Module", "LRN")]
[Trait("Function", "ResultService.ClassResultAsync")]
public class F17_ResultService_ClassResultAsync(ITestOutputHelper output) : UtTest(output)
{
    private static readonly DateTime Now = UtEnv.SeedAt;

    [UtFact("UTC121", N, "3 học sinh, 2 em nộp 10 và 5 điểm → trung bình 7,5")]
    public async Task UTC121()
    {
        E.Case(Quiz.Pre + "; Quỳnh submitted 10, Thắng submitted 5, Hiếu not yet", "ClassResultAsync(assignmentId), caller = " + Ut.Who(Ut.Kien),
            "RecipientCount = 3, SubmittedCount = 2, AverageScore = 7.50");
        await using var env = await UtEnv.CreateAsync();
        var quiz = await Quiz.CreateAsync(env);
        await quiz.SubmissionAsync(env, Ut.Quynh, Now.AddHours(-2), Now.AddHours(-1), "A", "AC", AnalysisStatuses.Done, "{}", Now.AddHours(-1));
        await quiz.SubmissionAsync(env, Ut.Thang, Now.AddHours(-2), Now.AddHours(-1), "A", "B");
        env.As(Ut.Kien);
        var r = await E.ReturnsAsync(() => env.Get<ResultService>().ClassResultAsync(quiz.Id));
        Assert.Equal((3, 2, 7.5m), (r.RecipientCount, r.SubmittedCount, r.AverageScore!.Value));
        Assert.Equal(AnalysisStatuses.Done, r.Rows.Single(x => x.StudentId == Ut.Quynh).AnalysisStatus);
        Assert.False(r.Rows.Single(x => x.StudentId == Ut.Hieu).Submitted);
    }

    [UtFact("UTC122", B, "Chưa ai nộp → điểm trung bình trống")]
    public async Task UTC122()
    {
        E.Case(Quiz.Pre + "; nobody submitted", "ClassResultAsync(assignmentId)", "SubmittedCount = 0, AverageScore = null");
        await using var env = await UtEnv.CreateAsync();
        var quiz = await Quiz.CreateAsync(env);
        env.As(Ut.Kien);
        var r = await E.ReturnsAsync(() => env.Get<ResultService>().ClassResultAsync(quiz.Id));
        Assert.Equal(0, r.SubmittedCount);
        Assert.Null(r.AverageScore);
    }

    [UtFact("UTC123", B, "Phân tích AI chờ quá 5 phút → hiện Lỗi")]
    public async Task UTC123()
    {
        E.Case(Quiz.Pre + "; analysis of Quỳnh is Pending since 08:54 (6 minutes)", "ClassResultAsync(assignmentId)", "AnalysisStatus = Failed");
        await using var env = await UtEnv.CreateAsync();
        var quiz = await Quiz.CreateAsync(env);
        await quiz.SubmissionAsync(env, Ut.Quynh, Now.AddHours(-1), Now.AddMinutes(-6), "A", "AC", AnalysisStatuses.Pending, null, Now.AddMinutes(-6));
        env.As(Ut.Kien);
        var r = await E.ReturnsAsync(() => env.Get<ResultService>().ClassResultAsync(quiz.Id));
        Assert.Equal(AnalysisStatuses.Failed, r.Rows.Single(x => x.StudentId == Ut.Quynh).AnalysisStatus);
    }

    [UtFact("UTC124", A, "Tổ trưởng không dạy lớp này → 404")]
    public async Task UTC124()
    {
        E.Case(Quiz.Pre, "ClassResultAsync(assignmentId), caller = " + Ut.Who(Ut.Khoa) + " (department head)", "404 \"Không tìm thấy bài tập.\"");
        await using var env = await UtEnv.CreateAsync();
        var quiz = await Quiz.CreateAsync(env);
        env.As(Ut.Khoa);
        await E.ThrowsAsync(404, "Không tìm thấy bài tập.", () => env.Get<ResultService>().ClassResultAsync(quiz.Id));
    }
}

[Trait("Module", "LRN")]
[Trait("Function", "ResultService.ResultAsync")]
public class F18_ResultService_ResultAsync(ITestOutputHelper output) : UtTest(output)
{
    private static readonly DateTime Now = UtEnv.SeedAt;
    private const string Done = """{"summary":"Bạn làm tốt.","strengths":["Rút gọn phân số"],"weaknesses":["Câu nhiều đáp án"],"mistakes":[{"questionNo":2,"why":"Thiếu đáp án C."}],"suggestions":["Ôn phân số bằng nhau"]}""";

    private async Task<PracticeResultDto> Sees(string pre, int caller, int? studentId, Func<UtEnv, Quiz, Task> arrange, string expected, DateTime? due = null)
    {
        E.Case($"{Quiz.Pre}; {pre}", $"ResultAsync(assignmentId, studentId = {UtEvidence.Format(studentId)}), caller = {Ut.Who(caller)}", expected);
        await using var env = await UtEnv.CreateAsync();
        var quiz = await Quiz.CreateAsync(env, Now.AddDays(-5), due, withLesson: true);
        await arrange(env, quiz);
        env.As(caller);
        return await E.ReturnsAsync(() => env.Get<ResultService>().ResultAsync(quiz.Id, studentId));
    }

    private async Task Fails(string pre, int caller, int? studentId, int status, string expected)
    {
        E.Case($"{Quiz.Pre}; {pre}", $"ResultAsync(assignmentId, studentId = {UtEvidence.Format(studentId)}), caller = {Ut.Who(caller)}", $"{status} \"{expected}\"");
        await using var env = await UtEnv.CreateAsync();
        var quiz = await Quiz.CreateAsync(env);
        env.As(caller);
        await E.ThrowsAsync(status, expected, () => env.Get<ResultService>().ResultAsync(quiz.Id, studentId));
    }

    [UtFact("UTC125", N, "Học sinh xem bài đã nộp → điểm, đáp án, phân tích AI, bài nên ôn")]
    public async Task UTC125()
    {
        var r = await Sees("Quỳnh submitted: question 1 = A, question 2 = A; AI analysis Done", Ut.Quynh, null,
            (env, q) => q.SubmissionAsync(env, Ut.Quynh, Now.AddHours(-2), Now.AddHours(-1), "A", "A", AnalysisStatuses.Done, Done, Now.AddHours(-1)),
            "Score = 5.00, question 2 wrong, analysis Done, StudyRefs points to the source lesson for question 2");
        Assert.Equal(5m, r.Score);
        Assert.Equal([true, false], r.Questions.Select(x => x.IsCorrect!.Value));
        Assert.True(r.Questions[1].Options[2] is { IsCorrect: true, Selected: false });
        Assert.Equal("Bạn làm tốt.", r.Analysis!.Summary);
        Assert.Equal([2], Assert.Single(r.Analysis.StudyRefs!).QuestionNos);
    }

    [UtFact("UTC126", N, "Phụ huynh xem bài của con → thấy kết quả")]
    public async Task UTC126()
    {
        var r = await Sees("Quỳnh submitted, all correct", Ut.Hau, Ut.Quynh,
            (env, q) => q.SubmissionAsync(env, Ut.Quynh, Now.AddHours(-2), Now.AddHours(-1), "A", "AC"), "Score = 10.00, StudentName = Đặng Khánh Quỳnh");
        Assert.Equal(10m, r.Score);
        Assert.Equal(Ut.Name(Ut.Quynh), r.StudentName);
        Assert.Null(r.Analysis);
    }

    [UtFact("UTC127", B, "Quá hạn mà không nộp → Không nộp, không lộ câu hỏi")]
    public async Task UTC127()
    {
        var r = await Sees("dueAt = 15/11/2026, Quỳnh did not submit", Ut.Quynh, null, (_, _) => Task.CompletedTask, "Submitted = False, Questions = []", Now.AddDays(-1));
        Assert.False(r.Submitted);
        Assert.Empty(r.Questions);
    }

    [UtFact("UTC128", A, "Nội dung phân tích AI lưu bị hỏng → Lỗi, vẫn thấy điểm")]
    public async Task UTC128()
    {
        var r = await Sees("AI analysis Done but the stored content is not JSON (test data)", Ut.Quynh, null,
            (env, q) => q.SubmissionAsync(env, Ut.Quynh, Now.AddHours(-2), Now.AddHours(-1), "A", "AC", AnalysisStatuses.Done, "không phải JSON", Now.AddHours(-1)),
            "Score = 10.00, analysis status = Failed");
        Assert.Equal(AnalysisStatuses.Failed, r.Analysis!.Status);
        Assert.Equal(10m, r.Score);
    }

    [UtFact("UTC129", A, "Chưa nộp và còn hạn → 400")]
    public Task UTC129() => Fails("Quỳnh has not submitted, dueAt tomorrow", Ut.Quynh, null, 400, "Bài này chưa nộp nên chưa có kết quả.");

    [UtFact("UTC130", A, "Phụ huynh không chọn học sinh → 400")]
    public Task UTC130() => Fails("caller is the parent of Quỳnh", Ut.Hau, null, 400, "Chọn học sinh cần xem.");

    [UtFact("UTC131", A, "Phụ huynh xem con người khác → 403")]
    public Task UTC131() => Fails("Thắng is not linked to the caller", Ut.Hau, Ut.Thang, 403, "Chỉ xem được kết quả của con đã liên kết với tài khoản.");

    [UtFact("UTC132", A, "Giáo viên gọi màn kết quả của học sinh → 403")]
    public Task UTC132() => Fails("caller is a teacher", Ut.Kien, Ut.Quynh, 403, "Không có quyền xem kết quả bài tập.");

    [UtFact("UTC133", A, "Học sinh không được giao bài này → 404")]
    public Task UTC133() => Fails("Quân (7A1) is not a recipient", Ut.Quan, null, 404, "Không tìm thấy bài tập trong danh sách được giao.");
}

[Trait("Module", "LRN")]
[Trait("Function", "ResultService.ChildResultsAsync")]
public class F19_ResultService_ChildResultsAsync(ITestOutputHelper output) : UtTest(output)
{
    private static readonly DateTime Now = UtEnv.SeedAt;

    [UtFact("UTC134", N, "Con có 1 bài đã nộp, 1 bài quá hạn, 1 bài còn hạn → chỉ hiện 2 bài đầu")]
    public async Task UTC134()
    {
        E.Case("Quỳnh: one submitted (10 points), one past due without submission, one still open", "ChildResultsAsync(32), caller = " + Ut.Who(Ut.Hau),
            "2 items: submitted one first, then the missed one; the open one is not shown");
        await using var env = await UtEnv.CreateAsync();
        var done = await Quiz.CreateAsync(env);
        await done.SubmissionAsync(env, Ut.Quynh, Now.AddHours(-2), Now.AddHours(-1), "A", "AC");
        var missed = await Quiz.CreateAsync(env, Now.AddDays(-5), Now.AddDays(-2));
        await Quiz.CreateAsync(env);
        env.As(Ut.Hau);
        var r = await E.ReturnsAsync(() => env.Get<ResultService>().ChildResultsAsync(Ut.Quynh));
        Assert.Equal([done.Id, missed.Id], r.Select(x => x.AssignmentId));
        Assert.Equal([true, false], r.Select(x => x.Submitted));
    }

    [UtFact("UTC135", N, "Phụ huynh có 2 con → danh sách con kèm lớp")]
    public async Task UTC135()
    {
        E.Case("Đặng Anh Hậu is linked to Quỳnh (6A1) and Nghĩa (8A1)", "MyChildrenAsync(), caller = " + Ut.Who(Ut.Hau), "2 children with classes 6A1 and 8A1");
        await using var env = await UtEnv.CreateAsync();
        env.As(Ut.Hau);
        var r = await E.ReturnsAsync(() => env.Get<ResultService>().MyChildrenAsync());
        Assert.Equal(["6A1", "8A1"], r.Select(x => x.ClassName).Order());
    }

    [UtFact("UTC136", N, "Giáo viên xem bài làm của một học sinh → thấy lựa chọn của em")]
    public async Task UTC136()
    {
        E.Case(Quiz.Pre + "; Thắng submitted question 1 = B", "StudentResultForTeacherAsync(assignmentId, 34), caller = " + Ut.Who(Ut.Kien),
            "Score = 0, option B of question 1 is Selected");
        await using var env = await UtEnv.CreateAsync();
        var quiz = await Quiz.CreateAsync(env);
        await quiz.SubmissionAsync(env, Ut.Thang, Now.AddHours(-2), Now.AddHours(-1), "B", null);
        env.As(Ut.Kien);
        var r = await E.ReturnsAsync(() => env.Get<ResultService>().StudentResultForTeacherAsync(quiz.Id, Ut.Thang));
        Assert.Equal(0m, r.Score);
        Assert.True(r.Questions[0].Options[1].Selected);
    }

    [UtFact("UTC137", A, "Giáo viên xem học sinh không được giao bài → 404")]
    public async Task UTC137()
    {
        E.Case(Quiz.Pre, "StudentResultForTeacherAsync(assignmentId, 54 = Quân of 7A1)", "404 \"Học sinh không thuộc danh sách được giao của bài này.\"");
        await using var env = await UtEnv.CreateAsync();
        var quiz = await Quiz.CreateAsync(env);
        env.As(Ut.Kien);
        await E.ThrowsAsync(404, "Học sinh không thuộc danh sách được giao của bài này.",
            () => env.Get<ResultService>().StudentResultForTeacherAsync(quiz.Id, Ut.Quan));
    }
}
