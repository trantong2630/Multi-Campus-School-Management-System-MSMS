namespace MSMS.Api.Data.Entities;

/// <summary>Chủ nhiệm chốt tổng kết lớp của một học kỳ (GRD-02, BR-32): có dòng là đã chốt; Hiệu trưởng, Hiệu phó mở lại thì xóa dòng.</summary>
public partial class ClassReview
{
    public int ClassReviewId { get; set; }

    public int ClassId { get; set; }

    /// <summary>1 = học kỳ I, 2 = học kỳ II (kèm cả năm).</summary>
    public byte Term { get; set; }

    public int ClosedByPersonId { get; set; }

    public DateTime ClosedAt { get; set; }

    public virtual Class Class { get; set; } = null!;
}
