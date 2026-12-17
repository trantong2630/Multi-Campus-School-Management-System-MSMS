namespace MSMS.Api.Data.Entities;

/// <summary>
/// Kết quả rèn luyện của học sinh do chủ nhiệm xếp (GRD-02, BR-32): theo học kỳ I, học kỳ II hoặc cả năm, mức Good / Fair / Pass / Fail
/// (Tốt / Khá / Đạt / Chưa đạt), kèm nhận xét của chủ nhiệm.
/// </summary>
public partial class ConductResult
{
    public int ConductResultId { get; set; }

    public int StudentId { get; set; }

    public int AcademicYearId { get; set; }

    /// <summary>1 = học kỳ I, 2 = học kỳ II, 3 = cả năm.</summary>
    public byte Term { get; set; }

    public int ClassId { get; set; }

    public string? Level { get; set; }

    public string? Comment { get; set; }

    public int UpdatedByPersonId { get; set; }

    public DateTime UpdatedAt { get; set; }

    public virtual StudentProfile Student { get; set; } = null!;

    public virtual AcademicYear AcademicYear { get; set; } = null!;

    public virtual Class Class { get; set; } = null!;
}
