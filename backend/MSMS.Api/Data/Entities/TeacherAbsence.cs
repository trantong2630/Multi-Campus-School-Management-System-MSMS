using System;
using System.Collections.Generic;

namespace MSMS.Api.Data.Entities;

public partial class TeacherAbsence
{
    public int AbsenceId { get; set; }

    public int TeacherId { get; set; }

    public DateOnly FromDate { get; set; }

    public DateOnly ToDate { get; set; }

    /// <summary>Mã khung giờ các tiết vắng, cách nhau bằng dấu phẩy, chỉ khi FromDate = ToDate. Trống nghĩa là vắng cả ngày (LeaveScope, như đơn xin nghỉ của học sinh).</summary>
    public string? SlotIds { get; set; }

    public string? Reason { get; set; }

    public int? DeclaredByPersonId { get; set; }

    public DateTime CreatedAt { get; set; }

    /// <summary>Requested (chờ Hiệu trưởng duyệt) / Approved / Rejected / Withdrawn (giáo viên rút khi còn chờ). Chỉ đơn Approved mới đưa tiết về Chờ xử lý (BR-16).</summary>
    public string Status { get; set; } = "Approved";

    public int? DecidedByPersonId { get; set; }

    public DateTime? DecidedAt { get; set; }

    /// <summary>Lý do Hiệu trưởng từ chối; giáo viên thấy lý do này.</summary>
    public string? RejectReason { get; set; }

    public virtual Person? DeclaredByPerson { get; set; }

    public virtual StaffProfile Teacher { get; set; } = null!;

    public virtual ICollection<TeachingSession> TeachingSession { get; set; } = new List<TeachingSession>();
}
