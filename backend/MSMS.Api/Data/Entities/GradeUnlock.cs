namespace MSMS.Api.Data.Entities;

/// <summary>Hiệu trưởng mở lại sổ điểm của một (lớp, môn, học kỳ) sau hạn khóa, tới hết ngày <see cref="Until"/> (GRD-01, BR-31).</summary>
public partial class GradeUnlock
{
    public int GradeUnlockId { get; set; }

    public int ClassId { get; set; }

    public int SubjectId { get; set; }

    public int SemesterId { get; set; }

    public DateOnly Until { get; set; }

    public string? Reason { get; set; }

    public int UnlockedByPersonId { get; set; }

    public DateTime UnlockedAt { get; set; }

    public virtual Class Class { get; set; } = null!;

    public virtual Subject Subject { get; set; } = null!;

    public virtual Semester Semester { get; set; } = null!;
}
