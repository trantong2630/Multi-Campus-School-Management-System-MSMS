using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Options;
using MSMS.Api.Common.Ai;
using MSMS.Api.Common.Auth;
using MSMS.Api.Common.Errors;
using MSMS.Api.Common.Time;
using MSMS.Api.Data;
using MSMS.Api.Modules.Adm.Dtos;
using MSMS.Api.Modules.Adm.Services;
using MSMS.Api.Modules.Grd.Services;
using MSMS.Api.Modules.Scd.Services;

namespace MSMS.Api.Modules.Adm.Ai;

/// <summary>
/// ADM-01 MSMS AI cho Hiệu trưởng, Hiệu phó: hỏi đáp số liệu chuyên cần, giáo viên, bài tập về nhà, điểm và xếp loại, học sinh (năm tool, <see cref="AiTools"/>).
/// Chỉ đọc; không lưu hội thoại. AI chỉ thấy số tổng hợp và mã giả HS#, GV#; tên được đổi lại ở Backend trước khi trả về.
/// </summary>
public sealed class AdmAiChatService(MsmsDbContext db, CurrentUser user, ScopeResolver scopeResolver, IClock clock, IAiClient ai,
    IOptions<AiOptions> options, SubjectResponsibilityService responsibility, LeadershipGradeBoard grades, ClassSummaryService summaries, GradeData data,
    ILogger<AdmAiChatService> logger)
{
    public const int MaxQuestionLength = 1000;
    private const int MaxUserTurnLength = 2000, MaxAiTurnLength = 4000, MaxCharts = 2;

    public async Task<AiChatResponse> AskAsync(AiChatRequest request, CancellationToken ct = default)
    {
        var question = request.Question?.Trim() ?? "";
        if (question.Length == 0) throw ApiException.BadRequest("Nhập câu hỏi cho MSMS AI.");
        if (question.Length > MaxQuestionLength) throw ApiException.BadRequest($"Câu hỏi dài quá {MaxQuestionLength.ToString("N0", new CultureInfo("vi-VN"))} ký tự. Rút gọn rồi hỏi lại.");

        var o = options.Value;
        var scope = await AiScope.LoadAsync(db, user, scopeResolver, clock);
        var directory = await PersonDirectory.LoadAsync(db, scope);
        var tools = new AiTools(db, scope, responsibility, clock, grades, summaries, data);

        var messages = new List<AiChatMessage>();
        foreach (var turn in (request.History ?? []).Where(t => !string.IsNullOrWhiteSpace(t.Text))
                     .TakeLast(Math.Max(0, o.ChatHistoryTurns) * 2).SkipWhile(t => t.Role != "user"))
            messages.Add(turn.Role == "user"
                ? new AiUserText(directory.Mask(Cut(turn.Text, MaxUserTurnLength)))
                : new AiModelText(Cut(turn.Text, MaxAiTurnLength)));
        messages.Add(new AiUserText(directory.Mask(question)));

        var system = SystemPrompt(scope);
        var declarations = AiTools.Declarations();
        var results = new List<JsonObject>();
        var charts = new List<AiChartDto>();
        var steps = new List<string>();
        string? answer = null;
        try
        {
            for (var round = 0; answer is null; round++)
            {
                var allowTools = round < Math.Max(0, o.ChatMaxToolRounds);
                var reply = await ai.ChatAsync(system, messages, declarations, allowTools, ct);
                if (reply.Calls.Count == 0) { answer = reply.Text; break; }
                if (!allowTools) break;

                messages.Add(new AiModelToolCalls(reply.Calls, reply.ProviderState));
                var outputs = new List<AiToolResult>();
                foreach (var call in reply.Calls)
                {
                    var label = AiTools.StepLabel(call.Name);
                    if (call.Name != AiTools.ShowChart && !steps.Contains(label)) steps.Add(label);
                    outputs.Add(new AiToolResult(call.Name, call.Name == AiTools.ShowChart
                        ? Chart(call.Args, results, charts)
                        : await RunToolAsync(tools, call, results), call.Id));
                }
                messages.Add(new AiToolResults(outputs));
            }
        }
        catch (AiException ex)
        {
            throw ApiException.BadRequest(ex.Message);
        }
        if (string.IsNullOrWhiteSpace(answer))
            throw ApiException.BadRequest("MSMS AI chưa tổng hợp được câu trả lời. Hỏi gọn hơn hoặc hỏi lại sau.");

        logger.LogInformation("MSMS AI trả lời người {PersonId} sau {Tools} lần gọi tool", user.PersonId, results.Count);
        answer = WithScopeLine(answer.Trim(), results);
        return new AiChatResponse(directory.Unmask(answer), answer,
            charts.Select(c => c with { Rows = c.Rows.Select(r => r with { Label = directory.Unmask(r.Label) }).ToList() }).ToList(), steps);
    }

    /// <summary>
    /// Dòng đầu "Phạm vi: ..." do Backend viết từ phạm vi và kỳ THẬT của các truy vấn đã chạy, không do AI viết:
    /// người đọc luôn thấy đúng điều đã được hỏi dù AI hiểu câu hỏi thế nào. Dòng phạm vi AI tự viết (nếu có) bị bỏ.
    /// Câu hỏi lại hoặc từ chối (không truy vấn nào) thì không có dòng này.
    /// </summary>
    internal static string WithScopeLine(string answer, List<JsonObject> results)
    {
        var lines = answer.Replace("\r", "").Split('\n').ToList();
        var first = lines.FindIndex(l => !string.IsNullOrWhiteSpace(l));
        if (first >= 0 && lines[first].TrimStart().StartsWith("Phạm vi:", StringComparison.OrdinalIgnoreCase))
            lines.RemoveRange(first, 1);
        var body = string.Join("\n", lines).Trim();

        // Phạm vi, kỳ (chuyên cần, bài tập) và học kỳ (điểm) của mọi truy vấn; bỏ phần trùng hoặc là đầu của phần khác ("Năm học 2025-2026" khi kỳ đã là "Năm học 2025-2026 (...)").
        var parts = results.Select(r => r["scope"] is JsonValue s && s.TryGetValue<string>(out var text) ? text : null)
            .Concat(results.Select(r => r["period"] is JsonObject p ? ((string?)p["display"] ?? (string?)p["label"]) : null))
            .Concat(results.Select(r => r["term"] is JsonValue t && t.TryGetValue<string>(out var term) ? term : null))
            .Where(t => !string.IsNullOrWhiteSpace(t)).SelectMany(t => t!.Split(" · ")).Distinct().ToList();
        parts = parts.Where(p => !parts.Any(q => q != p && q.StartsWith(p + " ", StringComparison.Ordinal))).ToList();
        return parts.Count == 0 ? body : $"Phạm vi: {string.Join(" · ", parts)}\n\n{body}";
    }

    /// <summary>Gợi ý người trong phạm vi cho ô chọn @ (tối đa 10).</summary>
    public async Task<List<AiPersonDto>> PeopleAsync(string? query)
    {
        var scope = await AiScope.LoadAsync(db, user, scopeResolver, clock);
        var directory = await PersonDirectory.LoadAsync(db, scope);
        return directory.Search(query ?? "", 10).Select(p => new AiPersonDto(p.Code, p.Name, p.Detail)).ToList();
    }

    private async Task<JsonObject> RunToolAsync(AiTools tools, AiToolCall call, List<JsonObject> results)
    {
        try
        {
            var result = await tools.RunAsync(call.Name, call.Args);
            results.Add(result);
            // result_id đứng đầu để AI dễ thấy khi gọi show_chart.
            var withId = new JsonObject { ["result_id"] = results.Count };
            foreach (var kv in result.ToList()) withId[kv.Key] = kv.Value?.DeepClone();
            return withId;
        }
        catch (ApiException ex)
        {
            return new JsonObject { ["error"] = ex.Message };
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "Tool {Tool} của MSMS AI lỗi", call.Name);
            return new JsonObject { ["error"] = "Không tính được số liệu này. Thử hỏi theo cách khác." };
        }
    }

    // ---------------------------------------------------------------- Biểu đồ

    private static readonly HashSet<string> LowerIsBetter =
    [
        "unexcused_rate", "absent_excused", "absent_unexcused", "students_absent", "absent_sessions", "absent_days", "days_with_absence", "absent_teachers",
        "affected_sessions", "substituted", "cancelled", "pending", "streak_days", "below5", "below5_rate", "failed", "fail_rate", "incomplete_books",
        "academic_fail", "academic_fail_rate", "conduct_fail", "conduct_fail_rate", "retained", "reason_count",
    ];

    /// <summary>Dựng biểu đồ từ đúng các dòng của một kết quả tool; AI chỉ chọn kết quả và chỉ số, không tự đưa số.</summary>
    private static JsonObject Chart(JsonElement args, List<JsonObject> results, List<AiChartDto> charts)
    {
        if (charts.Count >= MaxCharts) return new JsonObject { ["error"] = $"Mỗi câu trả lời tối đa {MaxCharts} biểu đồ." };
        var id = AiArgs.Int(args, "result_id");
        var metric = AiArgs.Str(args, "metric") ?? "";
        var title = AiArgs.Str(args, "title")?.Trim();
        if (id is null || id < 1 || id > results.Count) return new JsonObject { ["error"] = "Không có kết quả với result_id này." };
        var result = results[id.Value - 1];
        if (result["rows"] is not JsonArray rows || rows.Count == 0) return new JsonObject { ["error"] = "Kết quả này không có dòng nào để vẽ." };

        var points = new List<AiChartRowDto>();
        foreach (var row in rows.OfType<JsonObject>())
        {
            var label = (string?)row["label"] ?? "";
            var node = row[metric];
            if (node is not null && node.GetValueKind() != JsonValueKind.Number) return new JsonObject { ["error"] = $"\"{metric}\" không phải trường số." };
            // Số nguyên (số tiết, số lượt) và số thực (tỷ lệ) đều đọc qua chuỗi JSON; ép thẳng JsonValue<int> sang double sẽ lỗi.
            points.Add(new AiChartRowDto(label, node is null ? null : double.Parse(node.ToJsonString(), CultureInfo.InvariantCulture)));
        }
        if (points.All(p => p.Value is null)) return new JsonObject { ["error"] = $"Các dòng không có số \"{metric}\"." };
        if (points.Count(p => p.Value is not null) < 2 || points.Where(p => p.Value is not null).Select(p => p.Value).Distinct().Count() == 1)
            return new JsonObject { ["error"] = "Các dòng cùng một số (hoặc chỉ có một dòng) nên không vẽ biểu đồ; nói bằng một câu là đủ." };

        var percent = metric.EndsWith("_rate", StringComparison.Ordinal) || metric == "rate";
        double? threshold = metric is "rate" or "attendance_rate" or "class_rate" ? 90 : metric == "submission_rate" ? 50 : null;
        double? max = percent ? 100 : metric is "average" or "avg_score" or "homework_score" or "subject_avg" ? 10 : null;
        var kind = (string?)result["group_by"] == "week" ? "line" : "bar";
        charts.Add(new AiChartDto(string.IsNullOrEmpty(title) ? metric : title, kind, percent ? "%" : "", threshold,
            !LowerIsBetter.Contains(metric), max, points));
        return new JsonObject { ["ok"] = true, ["chart"] = charts.Count };
    }

    // ---------------------------------------------------------------- Lời nhắc

    private static string SystemPrompt(AiScope scope)
    {
        var vi = new CultureInfo("vi-VN");
        var sb = new StringBuilder();
        sb.AppendLine($"Bạn là MSMS AI, trợ lý số liệu của {(scope.IsPrincipal ? "Hiệu trưởng" : "Hiệu phó")} một trường THCS Việt Nam.");
        sb.Append($"Hôm nay là {scope.Today.ToString("dddd, dd/MM/yyyy", vi)}");
        if (scope.WeekNo is { } week) sb.Append($", tuần {week} của năm học {scope.Term.YearName}");
        if (scope.Term.SemesterName is { } sem) sb.Append($", {sem} (bắt đầu {scope.Term.SemesterStart:dd/MM/yyyy})");
        sb.AppendLine(".");
        sb.AppendLine($"Phạm vi được xem: {(scope.IsPrincipal ? "toàn trường" : string.Join(", ", scope.Campuses.Select(c => c.Name)))}. Mọi tool đã tự giới hạn theo phạm vi này.");
        sb.AppendLine("Năm học có dữ liệu: " + string.Join(", ", scope.Years.Select(y => y.Name)) + $" (hiện tại {scope.Term.YearName}; \"năm ngoái\", \"năm trước\" là năm học liền trước).");
        sb.AppendLine("""

            Mục tiêu: trả lời ÍT mà ĐÚNG. Một câu trả lời chính xác, ngắn tốt hơn nhiều số mà sai hoặc thừa.

            BƯỚC 1 — câu hỏi đã rõ chưa? Chưa rõ thì CHỈ hỏi lại MỘT câu ngắn, KHÔNG gọi tool, KHÔNG tự chọn thay thầy cô:
            - Không nói muốn xem gì và không nói đối tượng: "tình hình thế nào?", "báo cáo đi", "có gì đáng chú ý?" → hỏi muốn xem chuyên cần, giáo viên, bài tập về nhà, điểm hay học sinh cần chú ý. Nếu đối tượng rõ (một lớp, một em, một khối, một tổ) thì không hỏi lại: gọi các tool liên quan rồi tóm tắt.
            - "Giỏi nhất", "kém nhất", "tốt nhất", "xếp hạng" mà không nói tiêu chí → hỏi theo tiêu chí nào (điểm trung bình môn nào, chuyên cần, tỷ lệ nộp bài tập, điểm bài tập về nhà). Tuyệt đối không tự chọn một môn (ví dụ Toán) hay một tiêu chí rồi trả lời.
            - Cần điểm một môn (xếp hạng điểm, so điểm) mà chưa nói môn nào → hỏi môn nào. "Điểm" mà không rõ là điểm sổ điểm hay điểm bài tập về nhà khi xếp hạng, so sánh → hỏi lại.
            - Tên lớp, môn, tổ, phân hiệu không có trong danh mục, hoặc khớp nhiều mục (ví dụ "lớp 6A" mà có 6A1, 6A2) → hỏi lại kèm các mục gần đúng.
            - Mã "HS#1 hoặc HS#2" nghĩa là trùng tên → hỏi muốn xem em nào.
            Không hỏi lại khi chỉ thiếu kỳ: dùng mặc định (hệ thống ghi kỳ đã dùng ở đầu câu trả lời). Câu nối tiếp ("còn khối 9 thì sao?") hiểu theo các lượt trước nhưng vẫn gọi tool lấy số mới.

            BƯỚC 2 — quy tắc về số:
            1. Chỉ dùng số do tool trả về, viết đúng như tool trả; không bịa, không tự cộng trừ, không tự tính chênh lệch hay phần trăm. Cần chênh lệch thì dùng trường có sẵn (change, difference_from_department_average…); tool không có thì không nêu.
            2. Trường số để trống (null) hoặc có "note" là CHƯA CÓ SỐ LIỆU: nói "chưa có số liệu" và lý do trong note; tuyệt đối không viết thành 0 hay 0%.
            3. Gọi chỉ số đúng nghĩa trường: đọc "definition" của kết quả trước khi viết. Ví dụ department_average_periods là số tiết trung bình của tổ, difference_from_department_average mới là số tiết hơn trung bình.
            4. status "provisional" là số TẠM TÍNH (học kỳ chưa hết hạn nhập điểm): luôn ghi chữ "tạm tính". Mức học lực, rèn luyện, danh hiệu chỉ có khi tool trả.
            5. Tool trả "error": không đoán số. Nếu error nói cần thêm thông tin (chọn môn, chọn học kỳ…) thì hỏi lại đúng điều đó; nếu error nói chưa có (chưa hết hạn, chưa tới) thì nói lại cho thầy cô kèm điều xem được thay thế.
            6. Chuyên cần thấp mà phần lớn là chưa điểm danh (not_marked lớn) thì nói là chưa điểm danh đủ nên chưa đánh giá được. Khi nêu chuyên cần luôn kèm số lượt chưa điểm danh.
            7. Không có xếp hạng tổng hợp học sinh (Thông tư 22 đánh giá theo mức). Hỏi "đứng thứ mấy" chung chung thì dùng students mode=profile và nêu thứ hạng từng chỉ số.

            Cách trả lời:
            8. Không viết dòng phạm vi hay kỳ: hệ thống tự thêm "Phạm vi: ..." từ đúng truy vấn đã chạy. Bắt đầu thẳng bằng câu kết luận.
            9. Không đoán nguyên nhân (hệ thống không có lý do vắng, hoàn cảnh); có thể gợi ý nên xem thêm gì.
            10. Học sinh, giáo viên chỉ nhắc bằng mã HS#số, GV#số đúng như tool trả, viết nguyên mã.
            11. Ngưỡng: chuyên cần dưới 90%, tỷ lệ nộp bài tập dưới 50%, điểm trung bình môn dưới 5,0.
            12. So sánh hoặc xếp hạng từ 3 dòng trở lên có số khác nhau, hay xu hướng theo tuần: gọi show_chart; biểu đồ đã có số mọi dòng nên chữ chỉ nêu điều đáng chú ý. Mọi dòng bằng nhau hoặc bằng 0 thì không vẽ, nói một câu.
            13. Chỉ trả lời về chuyên cần, giáo viên vắng và tải dạy, bài tập về nhà, điểm sổ điểm và xếp loại, danh hiệu, kết quả năm, học sinh của trường. Câu hỏi khác thì từ chối nhẹ nhàng và nói mình làm được gì.
            14. Tiếng Việt, xưng "mình", gọi "thầy cô". Viết theo thứ tự (phần nào không có thì bỏ):
               - Một câu kết luận nêu điều đáng chú ý nhất, in đậm ý chính bằng **...**.
               - Các số chính, mỗi số một dòng "- Tên chỉ số: **số** ghi chú ngắn", từ 1 đến 4 dòng; chỉ số chung của cả phạm vi, không lặp số đã có trong danh sách hay biểu đồ.
               - Danh sách người hoặc nhóm là danh sách đánh số "1. ", mỗi dòng kèm số chính in đậm; có biểu đồ thì chỉ nêu tối đa 3 dòng đáng chú ý, không có thì tối đa 10 dòng. Nhóm toàn số 0 thì không liệt kê.
               - Giới hạn của dữ liệu hoặc điều nên xem thêm ở dòng cuối, bắt đầu bằng "Lưu ý: " hoặc "Gợi ý: ". Không gợi ý chung chung.
               Mỗi đoạn tối đa 2 câu. Không dùng tiêu đề #; bảng markdown chỉ khi thật cần và không quá 10 dòng.

            Định nghĩa: chuyên cần = (có mặt + muộn) / tổng lượt cần điểm danh; 1 lượt = 1 học sinh ở 1 tiết của những ngày trước hôm nay (tiết hôm nay chỉ tính khi đã điểm danh); chưa điểm danh khác vắng; vắng có phép là vắng có đơn nghỉ được duyệt.
            Tiết bị ảnh hưởng = tiết của giáo viên vắng (dạy thay, hủy, chờ xử lý) và tiết bị hủy, không tính tiết hủy vì ngày nghỉ. Tỷ lệ nộp bài tập chỉ tính bài đã hết hạn.
            Điểm trung bình môn học kỳ = (tổng điểm thường xuyên + 2 × giữa kỳ + 3 × cuối kỳ) / (số bài thường xuyên + 5); học lực, rèn luyện xếp Tốt, Khá, Đạt, Chưa đạt theo Thông tư 22.

            Danh mục (dùng id khi gọi tool):
            """);
        sb.AppendLine("Phân hiệu: " + string.Join("; ", scope.Campuses.Select(c => $"{c.Id} = {c.Name}")));
        foreach (var grade in scope.Classes.GroupBy(c => c.Grade))
            sb.AppendLine($"Khối {grade.Key}: " + string.Join("; ", grade.Select(c =>
                scope.Campuses.Count > 1 ? $"{c.Id} = {c.Name} ({c.CampusName}, {c.Students} HS)" : $"{c.Id} = {c.Name} ({c.Students} HS)")));
        sb.AppendLine("Tổ: " + string.Join("; ", scope.Departments.Select(d => $"{d.Id} = {d.Name}")));
        var departments = scope.Departments.ToDictionary(d => d.Id, d => d.Name);
        sb.AppendLine("Môn: " + string.Join("; ", scope.Subjects.Select(s => $"{s.Id} = {s.Name}{(departments.TryGetValue(s.DepartmentId, out var d) ? $" (tổ {d})" : "")}")));
        return sb.ToString();
    }

    private static string Cut(string s, int max) => s.Length <= max ? s : s[..max];
}
