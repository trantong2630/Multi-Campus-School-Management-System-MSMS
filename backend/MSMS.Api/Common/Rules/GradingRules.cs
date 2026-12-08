namespace MSMS.Api.Common.Rules;

/// <summary>Hằng số đánh giá theo Thông tư 22/2021/TT-BGDĐT (BR-30 – BR-33).</summary>
public static class Grading
{
    public const string Score = "Score";       // môn đánh giá bằng nhận xét kết hợp điểm số
    public const string Comment = "Comment";   // môn chỉ đánh giá bằng nhận xét (Đạt / Chưa đạt)

    public const string Regular = "Regular";   // đánh giá thường xuyên (ĐĐGtx)
    public const string Midterm = "Midterm";   // giữa kỳ (ĐĐGgk)
    public const string Final = "Final";       // cuối kỳ (ĐĐGck)
    public static readonly string[] Kinds = [Regular, Midterm, Final];

    // Mức kết quả học tập và rèn luyện (Tốt / Khá / Đạt / Chưa đạt).
    public const string Good = "Good";
    public const string Fair = "Fair";
    public const string Pass = "Pass";
    public const string Fail = "Fail";
    public static readonly string[] Levels = [Good, Fair, Pass, Fail];

    public const string Outstanding = "Outstanding";   // Học sinh Xuất sắc
    public const string Excellent = "Excellent";       // Học sinh Giỏi

    public const string Promoted = "Promoted";
    public const string Retained = "Retained";
    public const string Graduated = "Graduated";

    public const byte YearTerm = 3;               // ConductResult.Term = 3 là cả năm
    public const decimal MaxAbsentDays = 45m;     // nghỉ quá 45 ngày thì ở lại lớp (TT22 tính 1 buổi/ngày, BR-33)
    public const int KeySubjectCount = 6;         // "ít nhất 6 môn" trong các ngưỡng xếp mức

    public static int Rank(string level) => level switch { Good => 3, Fair => 2, Pass => 1, _ => 0 };
}

/// <summary>Điểm một môn của một học sinh trong một học kỳ. Môn nhận xét dùng Passed, môn điểm dùng Value.</summary>
public sealed record ScoreCell(string Kind, byte Seq, decimal? Value, bool? Passed);

/// <summary>Kết quả một môn để xếp mức: môn điểm có Average, môn nhận xét có Passed. Null là chưa đủ dữ liệu.</summary>
public sealed record SubjectOutcome(int SubjectId, string AssessmentType, decimal? Average, bool? Passed);

/// <summary>
/// Công thức đánh giá theo Thông tư 22 (BR-30, BR-32, BR-33). Hàm thuần, không đọc DB, để mọi màn hình và báo cáo cùng một kết quả.
/// </summary>
public static class GradingRules
{
    /// <summary>
    /// ĐTBmhk = (tổng ĐĐGtx + 2 × ĐĐGgk + 3 × ĐĐGck) / (số ĐĐGtx + 5), làm tròn một chữ số thập phân (BR-30).
    /// Cần đủ ĐĐGgk, ĐĐGck và ít nhất một ĐĐGtx; số cột thường xuyên là số cột đã nhập (tối đa theo cấu hình môn). Thiếu thì null.
    /// </summary>
    public static decimal? SemesterAverage(IEnumerable<ScoreCell> cells)
    {
        var list = cells.ToList();
        var regular = list.Where(c => c.Kind == Grading.Regular && c.Value != null).Select(c => c.Value!.Value).ToList();
        var mid = list.FirstOrDefault(c => c.Kind == Grading.Midterm)?.Value;
        var fin = list.FirstOrDefault(c => c.Kind == Grading.Final)?.Value;
        if (regular.Count == 0 || mid is null || fin is null) return null;
        return Round1((regular.Sum() + 2 * mid.Value + 3 * fin.Value) / (regular.Count + 5));
    }

    /// <summary>
    /// Môn nhận xét trong một học kỳ: Đạt khi có đủ số lần đánh giá (số cột thường xuyên theo cấu hình, giữa kỳ, cuối kỳ) và tất cả đều Đạt.
    /// Còn thiếu lần nào thì null (chưa đủ để kết luận), có lần Chưa đạt thì Chưa đạt.
    /// </summary>
    public static bool? SemesterPassed(IEnumerable<ScoreCell> cells, int regularCount)
    {
        var list = cells.ToList();
        if (list.Any(c => c.Passed == false)) return false;
        var regular = list.Count(c => c.Kind == Grading.Regular && c.Passed == true);
        var mid = list.Any(c => c.Kind == Grading.Midterm && c.Passed == true);
        var fin = list.Any(c => c.Kind == Grading.Final && c.Passed == true);
        return regular >= regularCount && mid && fin ? true : null;
    }

    /// <summary>ĐTBmcn = (ĐTBmhk I + 2 × ĐTBmhk II) / 3, làm tròn một chữ số. Thiếu một học kỳ thì null.</summary>
    public static decimal? YearAverage(decimal? first, decimal? second) =>
        first is null || second is null ? null : Round1((first.Value + 2 * second.Value) / 3);

    /// <summary>Môn nhận xét cả năm: theo kết quả học kỳ II.</summary>
    public static bool? YearPassed(bool? second) => second;

    /// <summary>
    /// Xếp mức kết quả học tập học kỳ hoặc cả năm (BR-32). Ngưỡng "ít nhất 6 môn" lấy theo số môn điểm thực có nếu trường có ít hơn 6.
    /// Tốt: mọi môn nhận xét Đạt, mọi môn điểm ≥ 6,5, ít nhất 6 môn ≥ 8,0.
    /// Khá: mọi môn nhận xét Đạt, mọi môn điểm ≥ 5,0, ít nhất 6 môn ≥ 6,5.
    /// Đạt: nhiều nhất một môn nhận xét Chưa đạt, ít nhất 6 môn ≥ 5,0, không môn nào dưới 3,5.
    /// Còn lại Chưa đạt. Môn nào chưa đủ dữ liệu thì chưa xếp được (null).
    /// </summary>
    public static string? AcademicLevel(IReadOnlyCollection<SubjectOutcome> subjects)
    {
        if (subjects.Count == 0) return null;
        var scored = subjects.Where(s => s.AssessmentType == Grading.Score).ToList();
        var commented = subjects.Where(s => s.AssessmentType == Grading.Comment).ToList();
        if (scored.Any(s => s.Average is null) || commented.Any(s => s.Passed is null)) return null;

        var avgs = scored.Select(s => s.Average!.Value).ToList();
        var need = Math.Min(Grading.KeySubjectCount, avgs.Count);
        var commentFails = commented.Count(s => s.Passed == false);

        if (commentFails == 0 && avgs.All(a => a >= 6.5m) && avgs.Count(a => a >= 8.0m) >= need) return Grading.Good;
        if (commentFails == 0 && avgs.All(a => a >= 5.0m) && avgs.Count(a => a >= 6.5m) >= need) return Grading.Fair;
        if (commentFails <= 1 && avgs.Count(a => a >= 5.0m) >= need && avgs.All(a => a >= 3.5m)) return Grading.Pass;
        return Grading.Fail;
    }

    /// <summary>
    /// Danh hiệu cuối năm (BR-33): Xuất sắc khi học tập và rèn luyện cả năm Tốt và ít nhất 6 môn ĐTBmcn ≥ 9,0; Giỏi khi học tập và rèn luyện
    /// cả năm Tốt. Không có danh hiệu thì null.
    /// </summary>
    public static string? Title(string academic, string conduct, IReadOnlyCollection<SubjectOutcome> subjects)
    {
        if (academic != Grading.Good || conduct != Grading.Good) return null;
        var avgs = subjects.Where(s => s.AssessmentType == Grading.Score && s.Average != null).Select(s => s.Average!.Value).ToList();
        var need = Math.Min(Grading.KeySubjectCount, avgs.Count);
        return avgs.Count > 0 && avgs.Count(a => a >= 9.0m) >= need ? Grading.Outstanding : Grading.Excellent;
    }

    /// <summary>
    /// Xét cuối năm (BR-33). Nghỉ quá 45 ngày: ở lại, không kiểm tra lại. Học tập Chưa đạt: kiểm tra lại các môn chưa đạt.
    /// Rèn luyện Chưa đạt: rèn luyện trong hè. Còn lại lên lớp (lớp cuối cấp: hoàn thành chương trình). Cần xét hè thì Outcome để trống.
    /// </summary>
    public static (bool Retest, bool Summer, string? Outcome) YearDecision(string academic, string conduct, decimal absentDays, bool finalGrade)
    {
        if (absentDays > Grading.MaxAbsentDays) return (false, false, Grading.Retained);
        var retest = academic == Grading.Fail;
        var summer = conduct == Grading.Fail;
        if (retest || summer) return (retest, summer, null);
        return (false, false, finalGrade ? Grading.Graduated : Grading.Promoted);
    }

    /// <summary>Môn phải kiểm tra lại: môn điểm có ĐTBmcn dưới 5,0 và môn nhận xét Chưa đạt.</summary>
    public static bool NeedsRetest(SubjectOutcome s) =>
        s.AssessmentType == Grading.Score ? s.Average is < 5.0m : s.Passed == false;

    /// <summary>
    /// Sau hè (BR-33): lấy điểm kiểm tra lại thay cho kết quả cả năm của môn đó rồi xếp lại mức học tập; lên lớp khi học tập (nếu phải kiểm tra lại)
    /// đạt từ mức Đạt và rèn luyện hè (nếu phải rèn luyện) được đánh giá Đạt. Môn không dự kiểm tra lại giữ nguyên kết quả cũ (tức vẫn chưa đạt).
    /// </summary>
    public static (string? AcademicLevel, string Outcome) SummerDecision(
        IReadOnlyCollection<SubjectOutcome> yearSubjects, IReadOnlyDictionary<int, (decimal? Value, bool? Passed)> retest,
        bool needsRetest, bool needsSummer, bool? summerPassed, bool finalGrade)
    {
        string? level = null;
        var academicOk = true;
        if (needsRetest)
        {
            var replaced = yearSubjects.Select(s => retest.TryGetValue(s.SubjectId, out var r) && NeedsRetest(s)
                ? s with { Average = s.AssessmentType == Grading.Score ? r.Value ?? s.Average : s.Average, Passed = s.AssessmentType == Grading.Comment ? r.Passed ?? s.Passed : s.Passed }
                : s).ToList();
            level = AcademicLevel(replaced);
            academicOk = level is not null && level != Grading.Fail;
        }
        var conductOk = !needsSummer || summerPassed == true;
        return (level, academicOk && conductOk ? (finalGrade ? Grading.Graduated : Grading.Promoted) : Grading.Retained);
    }

    /// <summary>
    /// Số ngày nghỉ (BR-33; TT22 tính mốc 45 theo 1 buổi/ngày nên một ngày nghỉ là 1 dù trường học một hay hai buổi). Vắng mọi tiết đã điểm danh
    /// trong ngày tính 1; ngày có tiết cả sáng lẫn chiều mà chỉ vắng trọn một buổi tính 0,5; vắng lẻ vài tiết không tính.
    /// Vào là danh sách tiết của học sinh (ngày, buổi, có vắng không).
    /// </summary>
    public static decimal AbsentDays(IEnumerable<(DateOnly Date, string SessionOfDay, bool Absent)> periods) =>
        periods.GroupBy(p => p.Date).Sum(day =>
        {
            var halves = day.GroupBy(p => p.SessionOfDay).Select(h => h.All(p => p.Absent)).ToList();
            return halves.All(a => a) ? 1m : halves.Any(a => a) ? 0.5m : 0m;
        });

    public static decimal Round1(decimal v) => Math.Round(v, 1, MidpointRounding.AwayFromZero);
}
