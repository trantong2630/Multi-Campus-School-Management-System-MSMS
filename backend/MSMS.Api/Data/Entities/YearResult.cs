namespace MSMS.Api.Data.Entities;

/// <summary>
/// Kết quả cả năm của một học sinh, chụp lại lúc Hiệu trưởng duyệt kết quả năm (GRD-03, BR-33) để kết chuyển và tra cứu về sau không đổi theo dữ liệu sửa muộn.
/// Em phải kiểm tra lại hoặc rèn luyện hè có <see cref="Outcome"/> trống cho tới khi Hiệu trưởng duyệt kết quả xét hè.
/// </summary>
public partial class YearResult
{
    public int YearResultId { get; set; }

    public int StudentId { get; set; }

    public int AcademicYearId { get; set; }

    public int ClassId { get; set; }

    /// <summary>Kết quả học tập cả năm: Good / Fair / Pass / Fail.</summary>
    public string AcademicLevel { get; set; } = null!;

    /// <summary>Kết quả rèn luyện cả năm: Good / Fair / Pass / Fail.</summary>
    public string Conduct { get; set; } = null!;

    /// <summary>Số ngày nghỉ trong năm (có phép và không phép), nghỉ trọn một buổi của ngày học hai buổi tính 0,5 (BR-33).</summary>
    public decimal AbsentDays { get; set; }

    /// <summary>Danh hiệu: Outstanding (Học sinh Xuất sắc) / Excellent (Học sinh Giỏi); trống là không có.</summary>
    public string? Title { get; set; }

    public bool NeedsRetest { get; set; }

    public bool NeedsSummerTraining { get; set; }

    /// <summary>Kết quả rèn luyện hè do chủ nhiệm đánh giá: true = Đạt.</summary>
    public bool? SummerPassed { get; set; }

    /// <summary>Kết quả học tập sau kiểm tra lại.</summary>
    public string? RetestAcademicLevel { get; set; }

    /// <summary>Promoted (lên lớp) / Retained (ở lại lớp) / Graduated (hoàn thành chương trình lớp 9); trống là còn chờ xét hè.</summary>
    public string? Outcome { get; set; }

    public DateTime CreatedAt { get; set; }

    public virtual StudentProfile Student { get; set; } = null!;

    public virtual AcademicYear AcademicYear { get; set; } = null!;

    public virtual Class Class { get; set; } = null!;
}
