using System;
using System.Collections.Generic;

namespace MSMS.Api.Data.Entities;

public partial class Semester
{
    public int SemesterId { get; set; }

    public int AcademicYearId { get; set; }

    public byte SemesterNo { get; set; }

    public string Name { get; set; } = null!;

    public DateOnly StartDate { get; set; }

    public DateOnly EndDate { get; set; }

    /// <summary>Ngày mở nhập điểm của học kỳ (BR-31); trống là chưa mở.</summary>
    public DateOnly? GradeEntryFrom { get; set; }

    /// <summary>Ngày khóa điểm: hết ngày này sổ điểm của học kỳ chỉ còn xem (BR-31).</summary>
    public DateOnly? GradeEntryUntil { get; set; }

    public virtual AcademicYear AcademicYear { get; set; } = null!;

    public virtual ICollection<TimetableVersion> TimetableVersion { get; set; } = new List<TimetableVersion>();
}
