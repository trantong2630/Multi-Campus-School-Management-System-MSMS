using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using MSMS.Api.Common.Ai;
using MSMS.Api.Common.Auth;
using MSMS.Api.Common.Errors;
using MSMS.Api.Common.Time;
using MSMS.Api.Data;
using MSMS.Api.Data.Entities;
using MSMS.Api.Modules.Adm.Ai;
using MSMS.Api.Modules.Adm.Dtos;
using MSMS.Api.Modules.Adm.Services;
using MSMS.Api.Modules.Grd.Services;
using MSMS.Api.Modules.Scd.Services;
using MSMS.Tests.Modules.Iam;

namespace MSMS.Tests.Modules.Adm;

/// <summary>ADM-01 MSMS AI của quản lý: phạm vi, không lộ tên, dừng vòng gọi tool, biểu đồ lấy từ số của tool. Dùng AI giả, không gọi Gemini.</summary>
public class AiChatTests
{
    /// <summary>AI giả chạy theo kịch bản; ghi lại hội thoại nhận được ở mỗi lượt.</summary>
    private sealed class ScriptedAi(params Func<AiChatReply>[] steps) : IAiClient
    {
        public List<(List<AiChatMessage> Messages, bool AllowTools)> Calls { get; } = [];

        public Task<string> GenerateJsonAsync(string systemInstruction, string prompt, IReadOnlyList<AiImage> images, JsonObject? responseSchema = null, CancellationToken ct = default) =>
            throw new NotSupportedException();

        public Task<AiChatReply> ChatAsync(string systemInstruction, IReadOnlyList<AiChatMessage> messages, IReadOnlyList<AiTool> tools, bool allowTools,
            CancellationToken ct = default)
        {
            Calls.Add((messages.ToList(), allowTools));
            return Task.FromResult(steps[Math.Min(Calls.Count - 1, steps.Length - 1)]());
        }

        /// <summary>Kết quả các tool Backend gửi lại cho AI ở lượt thứ <paramref name="call"/> (đếm từ 0).</summary>
        public List<JsonObject> ToolResults(int call) =>
            Calls[call].Messages.OfType<AiToolResults>().Last().Results.Select(r => r.Result).ToList();
    }

    private static Func<AiChatReply> Tool(string name, string args = "{}") =>
        () => new AiChatReply(null, [new AiToolCall(name, JsonDocument.Parse(args).RootElement.Clone())], null);

    private static Func<AiChatReply> Say(string text) => () => new AiChatReply(text, [], null);

    private static AdmAiChatService Chat(AccountTestFixture f, string role, int personId, IAiClient ai, int rounds = 4) =>
        Chat(f.Db, f.Clock, role, personId, ai, rounds);

    private static AdmAiChatService Chat(MsmsDbContext db, IClock clock, string role, int personId, IAiClient ai, int rounds = 4)
    {
        var user = AccountTestFixture.User(role, personId);
        var data = new GradeData(db);
        var summaries = new ClassSummaryService(db, clock, null!, data);
        return new AdmAiChatService(db, user, new ScopeResolver(db, user, clock), clock, ai,
            Options.Create(new AiOptions { ChatMaxToolRounds = rounds, ChatHistoryTurns = 20 }),
            new SubjectResponsibilityService(db, clock), new LeadershipGradeBoard(db, clock, summaries, data), summaries, data,
            NullLogger<AdmAiChatService>.Instance);
    }

    /// <summary>Hiệu phó 1 phụ trách phân hiệu 1, Hiệu trưởng 2; Trần Thị Lan (100) lớp 6A phân hiệu 1, Lê Văn Minh (101) lớp 6B phân hiệu 2, cả hai vắng hôm qua.</summary>
    private static AccountTestFixture Seed()
    {
        var f = new AccountTestFixture();
        f.AddAccount(1, AccountTypes.VicePrincipal);
        f.AddAccount(2, AccountTypes.Principal);
        f.Db.CampusLeadership.Add(new CampusLeadership { StaffId = 1, CampusId = 1, StartDate = f.Clock.Today.AddDays(-10) });
        f.AddPerson(100, "Student", "Trần Thị Lan");
        f.AddPerson(101, "Student", "Lê Văn Minh", campusId: 2);
        f.Db.Enrollment.Add(new Enrollment { StudentId = 100, ClassId = 1, StartDate = f.Clock.Today.AddDays(-30) });
        f.Db.Enrollment.Add(new Enrollment { StudentId = 101, ClassId = 2, StartDate = f.Clock.Today.AddDays(-30) });
        f.Db.SaveChanges();
        Absent(f, 1, 100);
        Absent(f, 2, 101);
        return f;
    }

    private static void Absent(AccountTestFixture f, int classId, int studentId)
    {
        var lesson = f.AddLesson(5, classId, days: -1);
        lesson.AttendanceRecord.Add(new AttendanceRecord { StudentId = studentId, Status = "Absent", RecordedByPersonId = 5, RecordedAt = f.Clock.Now });
        f.Db.SaveChanges();
    }

    [Fact]
    public async Task VicePrincipal_AskingAnotherCampus_ToolRefuses()
    {
        using var f = Seed();
        var ai = new ScriptedAi(Tool("attendance", """{"campus_ids":[2]}"""), Say("Không xem được."));
        await Chat(f, AccountTypes.VicePrincipal, 1, ai).AskAsync(new AiChatRequest("Chuyên cần phân hiệu 2?", null));

        var result = Assert.Single(ai.ToolResults(1));
        Assert.Contains("Không có quyền", (string?)result["error"]);
        Assert.Null(result["rows"]);
    }

    [Fact]
    public async Task Tools_SendCodesNotNames_AndOnlyInScopeCodesBecomeNames()
    {
        using var f = Seed();
        var ai = new ScriptedAi(Tool("attendance", """{"mode":"students","period":"this_week"}"""), Say("HS#100 và HS#101 vắng nhiều nhất."));
        var answer = await Chat(f, AccountTypes.VicePrincipal, 1, ai).AskAsync(new AiChatRequest("Em nào vắng nhiều nhất tuần này?", null));

        var sent = ai.ToolResults(1)[0].ToJsonString(new JsonSerializerOptions { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
        Assert.Contains("HS#100", sent);
        Assert.DoesNotContain("HS#101", sent);
        Assert.DoesNotContain("Trần Thị Lan", sent);
        Assert.DoesNotContain("HS000100", sent);

        Assert.Contains("Trần Thị Lan", answer.Text);
        Assert.Contains("HS#101", answer.Text);
        Assert.DoesNotContain("Lê Văn Minh", answer.Text);
        Assert.StartsWith("Phạm vi:", answer.HistoryText);
        Assert.EndsWith("HS#100 và HS#101 vắng nhiều nhất.", answer.HistoryText);
        Assert.Contains("Chuyên cần", answer.Steps);
    }

    [Fact]
    public async Task NamesInQuestionAndHistory_AreMaskedBeforeReachingAi()
    {
        using var f = Seed();
        var ai = new ScriptedAi(Say("Được."));
        await Chat(f, AccountTypes.Principal, 2, ai).AskAsync(new AiChatRequest("Còn em trần thị lan thì sao?",
            [new AiChatTurnDto("user", "Em Lê Văn Minh (HS000101) vắng mấy buổi?"), new AiChatTurnDto("ai", "HS#101 vắng 1 buổi.")]));

        var texts = ai.Calls[0].Messages.Select(m => m switch { AiUserText u => u.Text, AiModelText t => t.Text, _ => "" }).ToList();
        Assert.Equal("Em HS#101 (HS#101) vắng mấy buổi?", texts[0]);
        Assert.Equal("HS#101 vắng 1 buổi.", texts[1]);
        Assert.Equal("Còn em HS#100 thì sao?", texts[2]);
    }

    [Fact]
    public async Task ToolLoop_StopsAtLimit_LastRoundForbidsTools()
    {
        using var f = Seed();
        var ai = new ScriptedAi(Tool("attendance"));
        var ex = await Assert.ThrowsAsync<ApiException>(() => Chat(f, AccountTypes.Principal, 2, ai, rounds: 2).AskAsync(new AiChatRequest("Chuyên cần?", null)));

        Assert.Equal(400, ex.StatusCode);
        Assert.Equal(3, ai.Calls.Count);
        Assert.Equal([true, true, false], ai.Calls.Select(c => c.AllowTools));
    }

    [Fact]
    public async Task Ranking_SkipsStudentsWithFewerThanThreeSubmissions()
    {
        using var f = Seed();
        f.AddPerson(102, "Student", "Phạm Hồng Nhung");
        f.Db.Enrollment.Add(new Enrollment { StudentId = 102, ClassId = 1, StartDate = f.Clock.Today.AddDays(-30) });
        decimal[] lanScores = [7, 8, 9];
        for (var i = 0; i < 3; i++)
        {
            var a = new Assignment { AssignmentId = 10 + i, ClassId = 1, SubjectId = 1, Title = $"Bài {i}", AssignedByPersonId = 5,
                OpenAt = f.Clock.Now.AddDays(-5), DueAt = f.Clock.Now.AddDays(-1), CreatedAt = f.Clock.Now };
            a.AssignmentRecipient.Add(new AssignmentRecipient { StudentId = 100 });
            a.AssignmentRecipient.Add(new AssignmentRecipient { StudentId = 102 });
            a.Submission.Add(new Submission { StudentId = 100, StartedAt = f.Clock.Now.AddDays(-2), SubmittedAt = f.Clock.Now.AddDays(-2), Score = lanScores[i] });
            if (i == 0) a.Submission.Add(new Submission { StudentId = 102, StartedAt = f.Clock.Now.AddDays(-2), SubmittedAt = f.Clock.Now.AddDays(-2), Score = 10 });
            f.Db.Assignment.Add(a);
        }
        f.Db.SaveChanges();

        var ai = new ScriptedAi(Tool("students", """{"mode":"ranking","metric":"homework_score"}"""), Say("Xong."));
        await Chat(f, AccountTypes.Principal, 2, ai).AskAsync(new AiChatRequest("Em nào điểm cao nhất?", null));

        var result = ai.ToolResults(1)[0];
        var row = Assert.Single(result["rows"]!.AsArray());
        Assert.Equal("HS#100", (string?)row!["code"]);
        Assert.Equal(8.0, (double?)row["homework_score"]);
        Assert.Equal(1, (int?)result["eligible_students"]);
    }

    [Fact]
    public async Task Chart_IsBuiltFromToolRows_NotFromAiText()
    {
        using var f = Seed();
        f.AddPerson(106, "Student", "Hồ Văn Tâm", campusId: 2);
        f.Db.Enrollment.Add(new Enrollment { StudentId = 106, ClassId = 2, StartDate = f.Clock.Today.AddDays(-30) });
        f.Db.SaveChanges();
        f.Db.TeachingSession.Single(s => s.ClassId == 2).AttendanceRecord
            .Add(new AttendanceRecord { StudentId = 106, Status = "Present", RecordedByPersonId = 5, RecordedAt = f.Clock.Now });
        f.Db.SaveChanges();
        var ai = new ScriptedAi(Tool("attendance", """{"group_by":"class","period":"this_week"}"""),
            Tool("show_chart", """{"result_id":1,"metric":"rate","title":"Chuyên cần theo lớp"}"""), Say("6A thấp hơn."));
        var answer = await Chat(f, AccountTypes.Principal, 2, ai).AskAsync(new AiChatRequest("So sánh chuyên cần các lớp tuần này", null));

        var chart = Assert.Single(answer.Charts);
        Assert.Equal("bar", chart.Kind);
        Assert.Equal("%", chart.Unit);
        Assert.Equal(90, chart.Threshold);
        Assert.Equal(0, chart.Rows.Single(r => r.Label == "6A").Value);
        Assert.Equal(50, chart.Rows.Single(r => r.Label == "6B").Value);
    }

    [Fact]
    public async Task Chart_AllSameValues_IsRefused()
    {
        using var f = Seed();
        var ai = new ScriptedAi(Tool("attendance", """{"group_by":"class","period":"this_week"}"""),
            Tool("show_chart", """{"result_id":1,"metric":"rate","title":"Chuyên cần theo lớp"}"""), Say("Hai lớp đều vắng."));
        var answer = await Chat(f, AccountTypes.Principal, 2, ai).AskAsync(new AiChatRequest("So sánh chuyên cần các lớp tuần này", null));

        Assert.Empty(answer.Charts);
        Assert.Contains("không vẽ", (string?)ai.ToolResults(2)[0]["error"]);
    }

    [Fact]
    public async Task Chart_AcceptsIntegerMetrics()
    {
        using var f = Seed();
        f.AddAccount(5, AccountTypes.Teacher);
        f.AddAccount(6, AccountTypes.Teacher);
        f.Publish(1, 1, 5);
        f.Publish(2, 2, 5);
        f.Db.TimetableVersion.Single(v => v.VersionId == 2).TimetableEntry
            .Add(new TimetableEntry { ClassId = 2, TeacherId = 6, SubjectId = 1, PeriodSlotId = 1, DayOfWeek = 3 });
        f.Db.SaveChanges();
        var ai = new ScriptedAi(Tool("teaching", """{"mode":"load"}"""), Tool("show_chart", """{"result_id":1,"metric":"periods_per_week","title":"Tải dạy"}"""), Say("Xong."));
        var answer = await Chat(f, AccountTypes.Principal, 2, ai).AskAsync(new AiChatRequest("Tải dạy của giáo viên", null));

        var rows = Assert.Single(answer.Charts).Rows;
        Assert.Equal(2, rows.Single(r => r.Label == "Nguyễn An 5").Value);
        Assert.Equal(1, rows.Single(r => r.Label == "Nguyễn An 6").Value);
    }

    [Fact]
    public async Task TeachingLoad_TooFewPeers_HasNoDepartmentComparison_ButHasSummary()
    {
        using var f = Seed();
        f.AddAccount(5, AccountTypes.Teacher);
        f.Publish(1, 1, 5);
        var ai = new ScriptedAi(Tool("teaching", """{"mode":"load"}"""), Say("Xong."));
        await Chat(f, AccountTypes.Principal, 2, ai).AskAsync(new AiChatRequest("Tải dạy của giáo viên", null));

        var result = ai.ToolResults(1)[0];
        var row = Assert.Single(result["rows"]!.AsArray())!;
        Assert.Equal(1, (int?)row["department_teachers"]);
        Assert.Null(row["department_average_periods"]);
        Assert.Null(row["difference_from_department_average"]);
        Assert.Equal(1, (int?)result["summary"]!["teachers_with_load"]);
        Assert.Equal(1, (int?)result["summary"]!["max_periods"]);
    }

    /// <summary>Em 103 học 6A rồi chuyển sang 6B, vắng một tiết ở 6A; em 104 vắng ở 6A rồi rời trường.</summary>
    private static AccountTestFixture SeedMoves()
    {
        var f = Seed();
        f.AddPerson(103, "Student", "Đỗ Văn Nam");
        f.AddPerson(104, "Student", "Vũ Thị Hạnh");
        f.Db.Enrollment.Add(new Enrollment { StudentId = 103, ClassId = 1, StartDate = f.Clock.Today.AddDays(-30), EndDate = f.Clock.Today.AddDays(-5) });
        f.Db.Enrollment.Add(new Enrollment { StudentId = 103, ClassId = 2, StartDate = f.Clock.Today.AddDays(-4) });
        f.Db.Enrollment.Add(new Enrollment { StudentId = 104, ClassId = 1, StartDate = f.Clock.Today.AddDays(-30), EndDate = f.Clock.Today.AddDays(-5) });
        var lesson = f.AddLesson(5, 1, days: -6);
        lesson.AttendanceRecord.Add(new AttendanceRecord { StudentId = 103, Status = "Absent", RecordedByPersonId = 5, RecordedAt = f.Clock.Now });
        lesson.AttendanceRecord.Add(new AttendanceRecord { StudentId = 104, Status = "Absent", RecordedByPersonId = 5, RecordedAt = f.Clock.Now });
        f.Db.SaveChanges();
        return f;
    }

    [Fact]
    public async Task StudentProfile_CountsOldClass_AfterMovingClass()
    {
        using var f = SeedMoves();
        var ai = new ScriptedAi(Tool("students", """{"mode":"profile","student":"HS#103"}"""), Say("Xong."));
        await Chat(f, AccountTypes.Principal, 2, ai).AskAsync(new AiChatRequest("Tình hình em HS#103", null));

        var result = ai.ToolResults(1)[0];
        Assert.Equal("6B", (string?)result["student"]!["class"]);
        Assert.Equal(1, (int?)result["attendance"]!["marked"]);
        Assert.Equal(1, (int?)result["attendance"]!["absent_unexcused"]);
    }

    [Fact]
    public async Task AbsentStudents_ListsOnlyCurrentStudents_InTheirCurrentClass()
    {
        using var f = SeedMoves();
        var ai = new ScriptedAi(Tool("attendance", """{"mode":"students"}"""), Say("Xong."));
        await Chat(f, AccountTypes.Principal, 2, ai).AskAsync(new AiChatRequest("Em nào vắng nhiều nhất?", null));

        var rows = ai.ToolResults(1)[0]["rows"]!.AsArray();
        Assert.DoesNotContain(rows, r => (string?)r!["code"] == "HS#104");
        Assert.Equal("6B", (string?)rows.Single(r => (string?)r!["code"] == "HS#103")!["class"]);
    }

    [Fact]
    public async Task AttendanceSummary_RateIsOverAllExpectedRecords_AndUnmarkedIsShownSeparately()
    {
        // Lớp 1 có hai em (100 vắng, 105 có mặt) ở tiết hôm qua đã điểm danh; tiết kia (hai ngày trước) đã diễn ra nhưng chưa điểm danh.
        using var f = Seed();
        f.AddPerson(105, "Student", "Phạm Văn Bình");
        f.Db.Enrollment.Add(new Enrollment { StudentId = 105, ClassId = 1, StartDate = f.Clock.Today.AddDays(-30) });
        f.Db.SaveChanges();
        var marked = f.Db.TeachingSession.Single(s => s.ClassId == 1);
        marked.AttendanceRecord.Add(new AttendanceRecord { StudentId = 105, Status = "Present", RecordedByPersonId = 5, RecordedAt = f.Clock.Now });
        f.AddLesson(5, 1, days: -2);
        f.AddLesson(5, 1, days: -3, status: "Cancelled");   // tiết hủy không tính vào tổng lượt
        f.AddLesson(5, 1, days: 2);                          // tiết chưa diễn ra không tính vào tổng lượt
        f.AddLesson(5, 1, days: 0);                          // tiết hôm nay chưa điểm danh không tính vào tổng lượt
        f.Db.SaveChanges();

        var ai = new ScriptedAi(Tool("attendance", """{"campus_ids":[1]}"""), Say("Xong."));
        await Chat(f, AccountTypes.Principal, 2, ai).AskAsync(new AiChatRequest("Chuyên cần phân hiệu 1?", null));

        var row = Assert.Single(ai.ToolResults(1)[0]["rows"]!.AsArray())!;
        Assert.Equal(4, (int?)row["total"]);          // 2 em x 2 tiết đã diễn ra
        Assert.Equal(2, (int?)row["marked"]);
        Assert.Equal(2, (int?)row["not_marked"]);
        Assert.Equal(1, (int?)row["present"]);
        Assert.Equal(1, (int?)row["absent_unexcused"]);
        Assert.Equal(25.0, (double?)row["rate"]);     // 1 có mặt / 4 lượt cần điểm danh
    }

    [Fact]
    public async Task StudentProfile_AttendanceIsOverAllExpectedRecords_NotOnlyMarkedOnes()
    {
        // Em 105 học lớp 1 có mặt ở tiết hôm qua; tiết hai ngày trước đã diễn ra nhưng chưa điểm danh: 1 có mặt trên 2 lượt cần điểm danh.
        using var f = Seed();
        f.AddPerson(105, "Student", "Phạm Văn Bình");
        f.Db.Enrollment.Add(new Enrollment { StudentId = 105, ClassId = 1, StartDate = f.Clock.Today.AddDays(-30) });
        f.Db.SaveChanges();
        f.Db.TeachingSession.Single(x => x.ClassId == 1).AttendanceRecord
            .Add(new AttendanceRecord { StudentId = 105, Status = "Present", RecordedByPersonId = 5, RecordedAt = f.Clock.Now });
        f.AddLesson(5, 1, days: -2);
        f.Db.SaveChanges();

        var ai = new ScriptedAi(Tool("students", """{"mode":"profile","student":"HS#105"}"""), Say("Xong."));
        await Chat(f, AccountTypes.Principal, 2, ai).AskAsync(new AiChatRequest("Tình hình em HS#105", null));

        var attendance = ai.ToolResults(1)[0]["attendance"]!;
        Assert.Equal(2, (int?)attendance["total"]);
        Assert.Equal(1, (int?)attendance["marked"]);
        Assert.Equal(1, (int?)attendance["not_marked"]);
        Assert.Equal(50.0, (double?)attendance["rate"]);
    }

    [Fact]
    public async Task ScopeLine_IsWrittenByBackendFromTheRealQuery_NotByTheAi()
    {
        using var f = Seed();
        var ai = new ScriptedAi(Tool("attendance", """{"period":"this_week"}"""),
            Say("Phạm vi: Một phạm vi AI tự bịa · 1 năm\n\nChuyên cần cao."));
        var answer = await Chat(f, AccountTypes.Principal, 2, ai).AskAsync(new AiChatRequest("Chuyên cần tuần này?", null));

        var first = answer.Text.Split('\n')[0];
        Assert.StartsWith("Phạm vi: Toàn trường · Tuần này (", first);   // kỳ và phạm vi thật của truy vấn
        Assert.DoesNotContain("tự bịa", answer.Text);
        Assert.EndsWith("Chuyên cần cao.", answer.Text);
        Assert.Single(answer.Text.Split('\n'), l => l.StartsWith("Phạm vi:"));
    }

    [Fact]
    public async Task ClarifyingQuestion_HasNoScopeLine()
    {
        using var f = Seed();
        var ai = new ScriptedAi(Say("Thầy cô muốn xem chuyên cần hay điểm?"));
        var answer = await Chat(f, AccountTypes.Principal, 2, ai).AskAsync(new AiChatRequest("Tình hình thế nào?", null));

        Assert.Equal("Thầy cô muốn xem chuyên cần hay điểm?", answer.Text);
    }

    [Fact]
    public async Task FuturePeriod_ToolSaysNotYet()
    {
        using var f = Seed();
        var from = f.Clock.Today.AddDays(5).ToString("yyyy-MM-dd");
        var to = f.Clock.Today.AddDays(9).ToString("yyyy-MM-dd");
        var ai = new ScriptedAi(Tool("attendance", $$"""{"period":"custom","from":"{{from}}","to":"{{to}}"}"""), Say("Xong."));
        await Chat(f, AccountTypes.Principal, 2, ai).AskAsync(new AiChatRequest("Chuyên cần tuần sau?", null));

        Assert.Contains("chưa tới", (string?)ai.ToolResults(1)[0]["error"]);
    }

    [Fact]
    public async Task PendingNow_FollowsTeacherFilter()
    {
        using var f = Seed();
        f.AddAccount(5, AccountTypes.Teacher);
        f.AddAccount(6, AccountTypes.Teacher);
        foreach (var teacher in new[] { 5, 6 })
        {
            var absence = new TeacherAbsence { TeacherId = teacher, FromDate = f.Clock.Today.AddDays(2), ToDate = f.Clock.Today.AddDays(2), CreatedAt = f.Clock.Now };
            f.Db.TeacherAbsence.Add(absence);
            var lesson = f.AddLesson(teacher, 1, days: 2, status: "Pending");
            lesson.TeacherAbsence = absence;
        }
        f.Db.SaveChanges();

        var ai = new ScriptedAi(Tool("teaching", """{"teacher":"GV#5"}"""), Tool("teaching"), Say("Xong."));
        await Chat(f, AccountTypes.Principal, 2, ai).AskAsync(new AiChatRequest("Tiết chờ người dạy", null));

        Assert.Equal(1, (int?)ai.ToolResults(1)[0]["pending_now"]);
        Assert.Equal(2, (int?)ai.ToolResults(2)[0]["pending_now"]);
    }

    [Fact]
    public async Task Practice_ByTeacher_CountsGivenAndOpen_AndFiltersByAssigner()
    {
        using var f = Seed();
        f.AddAccount(5, AccountTypes.Teacher);
        f.AddAccount(6, AccountTypes.Teacher);
        void Give(int id, int teacher, int openDays, int dueDays) => f.Db.Assignment.Add(new Assignment { AssignmentId = id, ClassId = 1, SubjectId = 1,
            Title = $"Bài {id}", AssignedByPersonId = teacher, OpenAt = f.Clock.Now.AddDays(openDays), DueAt = f.Clock.Now.AddDays(dueDays), CreatedAt = f.Clock.Now });
        Give(20, 5, -6, -2);  // GV 5: một bài đã hết hạn
        Give(21, 5, -1, 3);   // GV 5: một bài đang mở
        Give(22, 6, -5, -1);  // GV 6: một bài đã hết hạn
        f.Db.SaveChanges();

        var ai = new ScriptedAi(Tool("homework", """{"group_by":"teacher"}"""), Tool("homework", """{"teacher":"GV#5"}"""), Say("Xong."));
        await Chat(f, AccountTypes.Principal, 2, ai).AskAsync(new AiChatRequest("Tiến độ giao bài theo giáo viên", null));

        var rows = ai.ToolResults(1)[0]["rows"]!.AsArray();
        var five = rows.Single(r => (string?)r!["label"] == "GV#5")!;
        Assert.Equal(2, (int?)five["given"]);
        Assert.Equal(1, (int?)five["open_now"]);
        Assert.Equal(1, (int?)five["assignments"]);
        Assert.Equal(1, (int?)rows.Single(r => (string?)r!["label"] == "GV#6")!["given"]);

        var one = ai.ToolResults(2)[0];
        Assert.Contains("GV#5", (string?)one["scope"]);
        Assert.Equal(2, (int?)Assert.Single(one["rows"]!.AsArray())!["given"]);
    }

    [Fact]
    public async Task AiFailure_ReturnsReadableError()
    {
        using var f = Seed();
        var ai = new ScriptedAi(() => throw new AiException("AI đang hết hạn mức gọi. Chờ một lúc rồi chạy lại."));
        var ex = await Assert.ThrowsAsync<ApiException>(() => Chat(f, AccountTypes.Principal, 2, ai).AskAsync(new AiChatRequest("Chuyên cần?", null)));
        Assert.Equal(400, ex.StatusCode);
        Assert.Contains("hết hạn mức", ex.Message);
    }

    [Fact]
    public async Task PeopleSearch_IgnoresAccents_AndStaysInScope()
    {
        using var f = Seed();
        var vp = Chat(f, AccountTypes.VicePrincipal, 1, new ScriptedAi(Say("")));
        var lan = Assert.Single(await vp.PeopleAsync("tran thi"));
        Assert.Equal("HS#100", lan.Code);
        Assert.Equal("Trần Thị Lan", lan.Name);
        Assert.Empty(await vp.PeopleAsync("minh"));
    }

    [Fact]
    public async Task Teacher_CannotUseAssistant()
    {
        using var f = Seed();
        f.AddAccount(5, AccountTypes.Teacher);
        var ex = await Assert.ThrowsAsync<ApiException>(() => Chat(f, AccountTypes.Teacher, 5, new ScriptedAi(Say(""))).AskAsync(new AiChatRequest("Chuyên cần?", null)));
        Assert.Equal(403, ex.StatusCode);
    }

    // ---------------------------------------------------------------- Điểm và năm học cũ, trên dữ liệu demo (giữa học kỳ I năm 2026-2027, năm 2025-2026 đã duyệt)

    private static async Task<(AuthTestFixture F, int Principal)> DemoAsync()
    {
        var f = new AuthTestFixture();
        var n = 0;
        await DemoSeeder.RunAsync(f.Db, f.Clock, NullLogger.Instance, _ => Task.FromResult(++n));
        var principal = await f.Db.Account.Where(a => a.AccountType == AccountTypes.Principal && a.Status == AccountStatuses.Active).Select(a => a.PersonId).FirstAsync();
        return (f, principal);
    }

    private static async Task<ScriptedAi> AskDemoAsync(string tool, string args)
    {
        var (f, principal) = await DemoAsync();
        using var _ = f;
        var ai = new ScriptedAi(Tool(tool, args), Say("Xong."));
        await Chat(f.Db, f.Clock, AccountTypes.Principal, principal, ai).AskAsync(new AiChatRequest("Câu hỏi", null));
        return ai;
    }

    [Fact]
    public async Task Levels_BeforeEntryDeadline_SaysNotYet()
    {
        var ai = await AskDemoAsync("grades", """{"view":"results","metric":"levels","semester":"1"}""");
        Assert.NotNull((string?)ai.ToolResults(1)[0]["error"]);
        Assert.Null(ai.ToolResults(1)[0]["rows"]);
    }

    [Fact]
    public async Task SubjectAverage_WithoutSubject_AsksWhichSubject()
    {
        var ai = await AskDemoAsync("grades", """{"view":"results","metric":"subject_avg"}""");
        Assert.Contains("môn", (string?)ai.ToolResults(1)[0]["error"]);
    }

    [Fact]
    public async Task SubjectAverage_MidSemester_IsProvisional()
    {
        var ai = await AskDemoAsync("grades", """{"view":"results","metric":"subject_avg","group_by":"subject","grade_levels":[8]}""");
        var result = ai.ToolResults(1)[0];
        Assert.Equal("provisional", (string?)result["status"]);
        Assert.Contains(result["rows"]!.AsArray(), r => (string?)r!["label"] == "Toán" && (double?)r["average"] > 0);
    }

    [Fact]
    public async Task PastYear_Levels_ReadApprovedResults()
    {
        var ai = await AskDemoAsync("grades", """{"view":"results","metric":"levels","semester":"year","school_year":"2025-2026"}""");
        var result = ai.ToolResults(1)[0];
        Assert.Equal("approved", (string?)result["status"]);
        Assert.True((int?)Assert.Single(result["rows"]!.AsArray())!["promoted"] > 0);
    }

    [Fact]
    public async Task PastYear_Attendance_UsesThatYear()
    {
        var (f, principal) = await DemoAsync();
        using var _ = f;
        var ai = new ScriptedAi(Tool("attendance", """{"school_year":"2025-2026"}"""), Say("Xong."));
        var answer = await Chat(f.Db, f.Clock, AccountTypes.Principal, principal, ai).AskAsync(new AiChatRequest("Chuyên cần năm học 2025-2026", null));

        Assert.Contains("2025-2026", answer.Text.Split('\n')[0]);
        var period = ai.ToolResults(1)[0]["period"]!;
        Assert.StartsWith("2025", (string?)period["from"]);
    }

    [Fact]
    public async Task AtRisk_ListsPupilBelowFive_WithSubjectReason()
    {
        var (f, principal) = await DemoAsync();
        using var _ = f;
        var dat = await f.Db.Person.Where(p => p.FullName == "Mai Xuân Đạt").Select(p => p.PersonId).SingleAsync();
        var ai = new ScriptedAi(Tool("students", """{"mode":"at_risk"}"""), Say("Xong."));
        await Chat(f.Db, f.Clock, AccountTypes.Principal, principal, ai).AskAsync(new AiChatRequest("Em nào cần chú ý?", null));

        var row = ai.ToolResults(1)[0]["rows"]!.AsArray().Single(r => (string?)r!["code"] == $"HS#{dat}")!;
        Assert.Contains(row["reasons"]!.AsArray(), r => (string?)r!["kind"] == "below5" && (string?)r["subject"] == "Toán");
    }

    [Fact]
    public async Task Ranking_WithoutMetric_AsksWhichCriterion()
    {
        using var f = Seed();
        var ai = new ScriptedAi(Tool("students", """{"mode":"ranking"}"""), Say("Thầy cô muốn xếp theo tiêu chí nào?"));
        await Chat(f, AccountTypes.Principal, 2, ai).AskAsync(new AiChatRequest("Em nào giỏi nhất?", null));

        Assert.Contains("tiêu chí", (string?)ai.ToolResults(1)[0]["error"]);
    }
}
