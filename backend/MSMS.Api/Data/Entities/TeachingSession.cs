using System;
using System.Collections.Generic;

namespace MSMS.Api.Data.Entities;

public partial class TeachingSession
{
    public long SessionId { get; set; }

    public int ClassId { get; set; }

    public int SubjectId { get; set; }

    public int? TeacherId { get; set; }

    public DateOnly SessionDate { get; set; }

    public int PeriodSlotId { get; set; }

    /// <summary>Giờ của riêng tiết này, chép từ khung giờ lúc tạo: đổi khung giờ sau đó không đổi lịch đã dạy.</summary>
    public TimeOnly StartTime { get; set; }

    public TimeOnly EndTime { get; set; }

    public string Status { get; set; } = null!;

    public string Source { get; set; } = null!;

    public int? VersionId { get; set; }

    public int? TeacherAbsenceId { get; set; }

    public string? ChangeNote { get; set; }

    public int? CreatedByPersonId { get; set; }

    public DateTime CreatedAt { get; set; }

    public int? UpdatedByPersonId { get; set; }

    public DateTime? UpdatedAt { get; set; }

    public virtual ICollection<AttendanceRecord> AttendanceRecord { get; set; } = new List<AttendanceRecord>();

    public virtual Class Class { get; set; } = null!;

    public virtual Person? CreatedByPerson { get; set; }

    public virtual PeriodSlot PeriodSlot { get; set; } = null!;

    public virtual Subject Subject { get; set; } = null!;

    public virtual StaffProfile? Teacher { get; set; }

    public virtual TeacherAbsence? TeacherAbsence { get; set; }

    public virtual Person? UpdatedByPerson { get; set; }

    public virtual TimetableVersion? Version { get; set; }
}
