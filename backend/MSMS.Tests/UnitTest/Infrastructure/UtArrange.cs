using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using MSMS.Api.Data;
using MSMS.Api.Data.Entities;

namespace MSMS.Tests.UnitTest.Infrastructure;

/// <summary>Dựng dữ liệu Pre-conditions thường gặp. Gọi trong <see cref="UtEnv.ArrangeAsync(System.Action{MsmsDbContext})"/>.</summary>
internal static class UtArrange
{
    public static readonly DateTime Created = new(2026, 9, 1, 8, 0, 0);

    public static TeachingSession Lesson(this MsmsDbContext db, int classId, int subjectId, int? teacherId, DateOnly date,
        int slotId, string status = "Scheduled", string source = "Timetable")
    {
        var s = new TeachingSession
        {
            ClassId = classId, SubjectId = subjectId, TeacherId = teacherId, SessionDate = date, PeriodSlotId = slotId,
            Status = status, Source = source, CreatedAt = Created,
        };
        db.TeachingSession.Add(s);
        return s;
    }

    /// <summary>
    /// Bỏ các tiết có sẵn trong dữ liệu nền của một giáo viên trong khoảng ngày (gồm tiết đã khai vắng của người đó),
    /// cho các Pre-conditions ghi "(test data)": giáo viên không có tiết nào khác ngoài tiết test tự thêm.
    /// </summary>
    public static void ClearLessons(this MsmsDbContext db, int teacherId, DateOnly from, DateOnly to)
    {
        var lessons = db.TeachingSession.Where(s => s.SessionDate >= from && s.SessionDate <= to
            && (s.TeacherId == teacherId || (s.TeacherAbsence != null && s.TeacherAbsence.TeacherId == teacherId))).ToList();
        var ids = lessons.Select(s => s.SessionId).ToList();
        db.AttendanceRecord.RemoveRange(db.AttendanceRecord.Where(a => ids.Contains(a.SessionId)));
        db.TeachingSession.RemoveRange(lessons);
    }

    public static AttendanceRecord Mark(this MsmsDbContext db, TeachingSession lesson, int studentId, string status,
        int recordedBy, string? note = null)
    {
        var r = new AttendanceRecord
        {
            Session = lesson, StudentId = studentId, Status = status, Note = note, RecordedByPersonId = recordedBy,
            RecordedAt = Created,
        };
        db.AttendanceRecord.Add(r);
        return r;
    }

    public static Class NewClass(this MsmsDbContext db, string name, byte grade, int campusId = Ut.PH1, int yearId = Ut.Year)
    {
        var c = new Class { Name = name, GradeLevel = grade, CampusId = campusId, AcademicYearId = yearId, IsActive = true, CreatedAt = Created };
        db.Class.Add(c);
        return c;
    }

    public static PeriodSlot NewSlot(this MsmsDbContext db, string sessionOfDay, byte periodNo, TimeOnly start, TimeOnly end)
    {
        var s = new PeriodSlot { SessionOfDay = sessionOfDay, PeriodNo = periodNo, StartTime = start, EndTime = end, IsActive = true };
        db.PeriodSlot.Add(s);
        return s;
    }

    public static Campus NewCampus(this MsmsDbContext db, string code, string name, bool active = true)
    {
        var c = new Campus { Code = code, Name = name, IsActive = active, CreatedAt = Created };
        db.Campus.Add(c);
        return c;
    }

    public static LeaveRequest Leave(this MsmsDbContext db, int studentId, int parentId, int classId, DateOnly from, DateOnly to,
        string? slotIds = null, string status = "Pending")
    {
        var l = new LeaveRequest
        {
            StudentId = studentId, ParentId = parentId, ClassId = classId, FromDate = from, ToDate = to,
            SlotIds = slotIds, Status = status, Reason = "Ốm", CreatedAt = Created,
        };
        db.LeaveRequest.Add(l);
        return l;
    }

    public static Notification Notify(this MsmsDbContext db, int recipientId, string type, string? refType = null, long? refId = null,
        bool read = false, DateTime? readAt = null)
    {
        var n = new Notification
        {
            RecipientPersonId = recipientId, NotificationType = type, Title = "Thông báo kiểm thử", Body = "Nội dung",
            RefEntityType = refType, RefEntityId = refId, IsRead = read, ReadAt = readAt, CreatedAt = Created,
        };
        db.Notification.Add(n);
        return n;
    }

    public static Post NewPost(this MsmsDbContext db, int authorId, string status = "Posted", string visibility = "School",
        int? hiddenBy = null)
    {
        var p = new Post
        {
            AuthorPersonId = authorId, Title = "Lịch họp tổ", Content = "Họp tổ chuyên môn lúc 15:00 thứ Sáu.",
            Visibility = visibility, Status = status, CreatedAt = Created,
            HiddenByPersonId = hiddenBy, HiddenAt = hiddenBy is null ? null : Created, HiddenReason = hiddenBy is null ? null : "Sai thông tin",
        };
        db.Post.Add(p);
        return p;
    }

    /// <summary>OTP khôi phục mật khẩu với mã đã biết (băm như PasswordResetService).</summary>
    public static PasswordResetOtp Otp(this MsmsDbContext db, int accountId, string code, DateTime sentAt, byte attempts = 0)
    {
        var otp = new PasswordResetOtp
        {
            AccountId = accountId, CreatedAt = sentAt, ExpiresAt = sentAt.AddMinutes(10), AttemptCount = attempts,
        };
        otp.OtpHash = new PasswordHasher<PasswordResetOtp>().HashPassword(otp, code);
        db.PasswordResetOtp.Add(otp);
        return otp;
    }

    public static AccountSession Session(this MsmsDbContext db, int accountId, DateTime now)
    {
        var s = new AccountSession
        {
            SessionId = Guid.NewGuid(), AccountId = accountId, RefreshTokenHash = Guid.NewGuid().ToString("N"),
            CreatedAt = now, LastUsedAt = now, ExpiresAt = now.AddDays(7),
        };
        db.AccountSession.Add(s);
        return s;
    }

    // Ảnh mẫu theo nội dung file (PNG/JPG kiểm bằng chữ ký đầu file).
    public static byte[] Png(int size)
    {
        var b = new byte[size];
        byte[] sig = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];
        Array.Copy(sig, b, Math.Min(sig.Length, size));
        return b;
    }

    public static byte[] Jpg(int size)
    {
        var b = new byte[size];
        byte[] sig = [0xFF, 0xD8, 0xFF, 0xE0];
        Array.Copy(sig, b, Math.Min(sig.Length, size));
        return b;
    }

    public static byte[] Gif(int size)
    {
        var b = new byte[size];
        var sig = "GIF89a"u8.ToArray();
        Array.Copy(sig, b, Math.Min(sig.Length, size));
        return b;
    }

    public static byte[] Text(int size) => Enumerable.Repeat((byte)'a', size).ToArray();

    public static IFormFile File(byte[] bytes, string fileName, string contentType = "application/octet-stream") =>
        new FormFile(new MemoryStream(bytes), 0, bytes.Length, "file", fileName)
        {
            Headers = new HeaderDictionary(), ContentType = contentType,
        };

    public const int KB = 1024;
    public const int MB2 = 2 * 1024 * 1024;
}
