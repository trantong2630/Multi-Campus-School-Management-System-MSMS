namespace MSMS.Api.Data.Entities;

/// <summary>Điểm kiểm tra lại trong hè của một môn (GRD-03, BR-33): môn chấm điểm lưu <see cref="Value"/>, môn nhận xét lưu <see cref="Passed"/>.</summary>
public partial class RetestScore
{
    public int RetestScoreId { get; set; }

    public int StudentId { get; set; }

    public int AcademicYearId { get; set; }

    public int SubjectId { get; set; }

    public decimal? Value { get; set; }

    public bool? Passed { get; set; }

    public int UpdatedByPersonId { get; set; }

    public DateTime UpdatedAt { get; set; }

    public virtual StudentProfile Student { get; set; } = null!;

    public virtual Subject Subject { get; set; } = null!;
}
