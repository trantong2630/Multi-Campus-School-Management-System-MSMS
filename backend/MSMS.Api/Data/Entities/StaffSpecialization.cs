namespace MSMS.Api.Data.Entities;

/// <summary>Chuyên môn giảng dạy: một môn cán bộ dạy được, lấy từ danh mục môn học. Một cán bộ có thể có nhiều môn (BR-10).</summary>
public partial class StaffSpecialization
{
    public int StaffId { get; set; }

    public int SubjectId { get; set; }

    public virtual StaffProfile Staff { get; set; } = null!;

    public virtual Subject Subject { get; set; } = null!;
}
