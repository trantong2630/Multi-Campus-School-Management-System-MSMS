using System;
using System.Collections.Generic;

namespace MSMS.Api.Data.Entities;

public partial class Subject
{
    public int SubjectId { get; set; }

    public int DepartmentId { get; set; }

    public string Name { get; set; } = null!;

    public string Abbreviation { get; set; } = null!;

    public bool IsActive { get; set; }

    /// <summary>Cách đánh giá (BR-30): Score = chấm điểm kết hợp nhận xét, Comment = chỉ nhận xét (Đạt / Chưa đạt).</summary>
    public string AssessmentType { get; set; } = "Score";

    /// <summary>Số lần đánh giá thường xuyên mỗi học kỳ (2–4, theo số tiết/năm của môn).</summary>
    public byte RegularScoreCount { get; set; } = 4;

    public virtual SubjectDepartment Department { get; set; } = null!;

    public virtual ICollection<Assignment> Assignment { get; set; } = new List<Assignment>();

    public virtual ICollection<Question> Question { get; set; } = new List<Question>();

    public virtual ICollection<StaffSpecialization> StaffSpecialization { get; set; } = new List<StaffSpecialization>();

    public virtual ICollection<TextbookBook> TextbookBook { get; set; } = new List<TextbookBook>();

    public virtual ICollection<TeachingSession> TeachingSession { get; set; } = new List<TeachingSession>();

    public virtual ICollection<TimetableEntry> TimetableEntry { get; set; } = new List<TimetableEntry>();
}
