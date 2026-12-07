using System;
using System.Collections.Generic;

namespace MSMS.Api.Data.Entities;

public partial class StudentProfile
{
    public int StudentId { get; set; }

    public string Status { get; set; } = null!;

    public DateOnly? AdmissionDate { get; set; }

    public DateOnly? LeftDate { get; set; }

    public string? Note { get; set; }

    /// <summary>Khối chờ xếp lớp: học sinh mới tiếp nhận chưa có lớp, hoặc học sinh ở lại lớp sau kết chuyển (SCH-05). Xếp lớp xong thì xóa.</summary>
    public byte? PendingGradeLevel { get; set; }

    /// <summary>Phân hiệu sẽ xếp lớp cho học sinh đang chờ xếp lớp; hiệu phó phân hiệu đó xếp (SCH-05).</summary>
    public int? PendingCampusId { get; set; }

    /// <summary>Tổng điểm khảo sát đầu vào, dùng để chia lớp đều trình độ (SCH-05).</summary>
    public decimal? EntranceScore { get; set; }


    public virtual ICollection<AttendanceRecord> AttendanceRecord { get; set; } = new List<AttendanceRecord>();

    public virtual ICollection<Conversation> Conversation { get; set; } = new List<Conversation>();

    public virtual ICollection<Enrollment> Enrollment { get; set; } = new List<Enrollment>();

    public virtual ICollection<LeaveRequest> LeaveRequest { get; set; } = new List<LeaveRequest>();

    public virtual ICollection<ParentStudentLink> ParentStudentLink { get; set; } = new List<ParentStudentLink>();

    public virtual Person Student { get; set; } = null!;

    public virtual Campus? PendingCampus { get; set; }

    public virtual ICollection<AssignmentRecipient> AssignmentRecipient { get; set; } = new List<AssignmentRecipient>();

    public virtual ICollection<Submission> Submission { get; set; } = new List<Submission>();
}
