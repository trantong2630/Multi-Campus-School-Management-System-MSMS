namespace MSMS.Api.Data.Entities;

/// <summary>
/// Một con điểm thành phần của học sinh ở một môn trong một học kỳ (GRD-01, BR-30): điểm thường xuyên (Regular, thứ tự 1–4), giữa kỳ (Midterm) hoặc cuối kỳ (Final).
/// Môn chấm điểm lưu <see cref="Value"/> (0–10, một chữ số thập phân); môn nhận xét lưu <see cref="Passed"/> (Đạt / Chưa đạt). Xóa ô là xóa dòng.
/// </summary>
public partial class Score
{
    public int ScoreId { get; set; }

    public int StudentId { get; set; }

    public int SubjectId { get; set; }

    public int SemesterId { get; set; }

    public string Kind { get; set; } = null!;

    public byte Seq { get; set; }

    public decimal? Value { get; set; }

    public bool? Passed { get; set; }

    public int UpdatedByPersonId { get; set; }

    public DateTime UpdatedAt { get; set; }

    public virtual StudentProfile Student { get; set; } = null!;

    public virtual Subject Subject { get; set; } = null!;

    public virtual Semester Semester { get; set; } = null!;
}
