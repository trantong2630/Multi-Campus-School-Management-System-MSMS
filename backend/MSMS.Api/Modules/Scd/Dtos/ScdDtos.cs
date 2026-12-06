using MSMS.Api.Common.Excel;

namespace MSMS.Api.Modules.Scd.Dtos;

public record CampusOptionDto(int CampusId, string Name);

// ---- Phiên bản & import ----
public record TimetableVersionDto(
    int VersionId, int CampusId, string CampusName, int SemesterId, string SemesterName, string AcademicYearName,
    string Status, string? SourceFileName, DateTime ImportedAt, string? ImportedByName, DateTime? PublishedAt,
    int? DeletedSessionCount, int? CreatedSessionCount, int EntryCount);

public record TimetableImportResult(bool Accepted, int? VersionId, int EntryCount, IReadOnlyList<ImportError> Errors, int TotalErrors);

public record GridClassDto(int ClassId, string Name);
/// <summary>InConflict: ô trùng giáo viên (BR-13). Edited: ô khác với nội dung file import. Cả hai chỉ có nghĩa ở bản Nháp.</summary>
public record GridCellDto(int SubjectId, string SubjectAbbr, string SubjectName, int TeacherId, string TeacherAbbr, string TeacherName,
    bool InConflict, bool Edited);
public record GridRowDto(int DayOfWeek, int PeriodSlotId, string SessionOfDay, byte PeriodNo, IReadOnlyList<GridCellDto?> Cells);
public record VersionGridDto(int VersionId, string Status, string CampusName, string SemesterName,
    IReadOnlyList<GridClassDto> Classes, IReadOnlyList<GridRowDto> Rows, IReadOnlyList<TeacherConflictDto> Conflicts, bool CanReset);

// ---- Sửa bản Nháp ----
public record SubjectOptionDto(int SubjectId, string Abbr, string Name);
public record DraftOptionsDto(IReadOnlyList<SubjectOptionDto> Subjects, IReadOnlyList<TeacherOptionDto> Teachers);
public record MoveEntryRequest(int ClassId, int FromDayOfWeek, int FromPeriodSlotId, int ToDayOfWeek, int ToPeriodSlotId);
public record AddEntryRequest(int ClassId, int DayOfWeek, int PeriodSlotId, int SubjectId, int TeacherId);
public record ChangeTeacherRequest(int ClassId, int DayOfWeek, int PeriodSlotId, int TeacherId);
/// <summary>Tạo bản Nháp thủ công (không qua file): các lớp được chọn, để trống hoặc chép từ thời khóa biểu đang chạy của học kỳ.</summary>
public record CreateDraftRequest(int CampusId, int SemesterId, IReadOnlyList<int> ClassIds, bool CopyPublished);

// ---- Xem trước & phát hành ----
public record PreviewClassRow(string ClassName, int DeleteCount, int CreateCount);
public record PublishWarnings(int ManualEditedCount, int MakeUpCount, int PendingCount)
{
    public bool NeedsConfirmation => ManualEditedCount + MakeUpCount + PendingCount > 0;
}
public record TeacherConflictDto(
    string TeacherName, string TeacherAbbr, int DayOfWeek, string SessionOfDay, byte PeriodNo, string NewClassName,
    string OccupiedCampusName, string OccupiedClassName, string OccupiedSubject,
    int SessionCount, DateOnly FirstDate, DateOnly LastDate);

public record PublishPreviewDto(
    int VersionId, string CampusName, string SemesterName, DateOnly FromDate, DateOnly ToDate,
    int DeleteCount, int CreateCount, IReadOnlyList<PreviewClassRow> ByClass, PublishWarnings Warnings,
    IReadOnlyList<TeacherConflictDto> Conflicts, IReadOnlyList<string> BlockingIssues, IReadOnlyList<string> ClassesWithoutLessons,
    bool CanPublish, string AcademicYearName, int HolidayCount);

public record PublishRequest(bool ConfirmWarnings, DateOnly? EffectiveDate = null);
public record PublishResultDto(int VersionId, int DeletedCount, int CreatedCount, int NotifiedCount);

// ---- Lịch dạy ----
public record SessionCellDto(long SessionId, int SubjectId, string SubjectName, string SubjectAbbr, string? TeacherName, string? TeacherAbbr, string Status, string Source);
public record DaySlotRow(int PeriodSlotId, string SessionOfDay, byte PeriodNo, TimeOnly StartTime, TimeOnly EndTime, IReadOnlyList<SessionCellDto?> Cells);
/// <summary>HolidaySessionOfDay: null khi nghỉ cả ngày (hoặc không nghỉ); "Morning"/"Afternoon" khi chỉ nghỉ một buổi.</summary>
public record DayScheduleDto(DateOnly Date, string? HolidayReason, bool IsHoliday, IReadOnlyList<GridClassDto> Classes, IReadOnlyList<DaySlotRow> Rows,
    string? HolidaySessionOfDay = null);
public record MySessionDto(long SessionId, DateOnly Date, int PeriodSlotId, string SessionOfDay, byte PeriodNo, TimeOnly StartTime, TimeOnly EndTime,
    string ClassName, string CampusName, int SubjectId, string SubjectName, string SubjectAbbr, string Status, string Source);
public record TeacherOptionDto(int TeacherId, string Name, string? Abbr);
public record ViewSessionDto(long SessionId, DateOnly Date, int PeriodSlotId, string SessionOfDay, byte PeriodNo, TimeOnly StartTime, TimeOnly EndTime,
    string ClassName, string CampusName, int SubjectId, string SubjectName, string SubjectAbbr, string? TeacherName, string Status, string Source);

/// <summary>Lớp học sinh đang học (hoặc gần nhất) và phân hiệu của lớp, để hiện đầu trang lịch học kể cả tuần không có tiết.</summary>
public record StudentClassDto(string ClassName, string CampusName);

// ---- SCD-04: Phụ trách chuyên môn (tính từ thời khóa biểu đã phát hành, BR-14) ----
public record ResponsibilityItemDto(int SubjectId, string SubjectAbbr, string SubjectName, int ClassId, string ClassName, int PeriodsPerWeek, int GradeLevel);
public record ResponsibilityTeacherDto(int TeacherId, string TeacherName, string? TeacherAbbr, int TotalPeriods, IReadOnlyList<ResponsibilityItemDto> Items);
public record ResponsibilityDto(string? SemesterName, IReadOnlyList<ResponsibilityTeacherDto> Teachers);
/// <summary>Một cặp (lớp, môn) giáo viên đang phụ trách chuyên môn; các module khác (LRN) dùng để kiểm quyền.</summary>
public record TeacherClassSubject(int ClassId, string ClassName, byte GradeLevel, int CampusId, int SubjectId, string SubjectName);

// ---- SCD-02: Điều chỉnh lịch dạy (BR-15) ----
/// <summary>Locked: tiết bị khóa (ngày đã qua hoặc đã có điểm danh, mục 6.2) nên không đổi giáo viên, không hủy.</summary>
public record AdjustSessionDto(
    long SessionId, DateOnly Date, int PeriodSlotId, int SubjectId, string SubjectName, string SubjectAbbr,
    int? TeacherId, string? TeacherName, string? TeacherAbbr, string Status, string Source, bool Locked, bool IsMakeUp, string? ChangeNote,
    bool AwaitingHead);
/// <summary>SessionOfDay: null = nghỉ cả ngày, "Morning"/"Afternoon" = nghỉ một buổi.</summary>
public record AdjustHolidayDto(DateOnly Date, string? Reason, string? SessionOfDay = null);
public record AdjustWeekDto(int ClassId, string ClassName, int CampusId, DateOnly From, DateOnly To, bool CanManage,
    IReadOnlyList<AdjustSessionDto> Sessions, IReadOnlyList<AdjustHolidayDto> Holidays);

public record ChangeSessionTeacherRequest(int TeacherId);
public record MakeUpRequest(int ClassId, DateOnly Date, int PeriodSlotId, int SubjectId, int TeacherId);
public record AdjustResultDto(long SessionId, int NotifiedCount);

/// <summary>Busy: đã có tiết Đã xếp lịch cùng khung giờ (BR-13). Absent: có khai báo vắng phủ ngày và tiết đó (BR-16). DaySessionCount: số tiết Đã xếp lịch của giáo viên trong ngày đó, để tránh dồn tiết cho một người.</summary>
public record TeacherAvailabilityDto(int TeacherId, string Name, string? Abbr, string CampusName, bool Busy, string? BusyNote, bool Absent, int DaySessionCount);

// ---- SCD-03: Giáo viên vắng (BR-16) ----
/// <summary>
/// SlotIds trống nghĩa là vắng cả ngày; có thì chỉ vắng các tiết đó và FromDate = ToDate. PendingCount chỉ tính tiết Chờ xử lý chưa kết thúc; MissedCount là tiết Chờ xử lý đã kết thúc mà không ai xử lý. IsPast: mọi tiết của khai báo đã kết thúc, chỉ để tra cứu.
/// Status: Draft (tổ trưởng đang quyết định), Returned (hiệu phó trả về, kèm ReturnReason) hoặc Submitted (đã gửi, chờ hiệu phó duyệt). AwaitingCount là mọi tiết còn chờ;
/// DecidableCount là các tiết tổ trưởng quyết định được (môn thuộc tổ) và DecidedCount là số tiết trong đó đã có đề xuất. CanSubmit: tổ trưởng gửi được; CanApprove, CanReturn: hiệu phó duyệt hoặc trả lại được.
/// </summary>
public record AbsenceDto(
    int AbsenceId, int TeacherId, string TeacherName, string? TeacherAbbr, DateOnly FromDate, DateOnly ToDate, IReadOnlyList<int> SlotIds,
    string? Reason, string? DeclaredByName, DateTime CreatedAt, int PendingCount, int HandledCount, bool CanDelete, int MissedCount, bool IsPast,
    int AwaitingCount, int DecidedCount, bool CanApprove, string Status, DateTime? SubmittedAt, string? ReturnReason, int DecidableCount, bool CanSubmit, bool CanReturn);
/// <summary>
/// Một tiết của khai báo vắng, theo tình trạng HIỆN TẠI (kể cả khi hiệu phó sửa tay sau khi duyệt). Status: Pending (còn chờ, kèm đề xuất của tổ trưởng nếu có),
/// Scheduled (có người dạy, TeacherName) hoặc Cancelled (đã hủy). Ended: tiết đã kết thúc; Pending mà Ended là tiết bỏ lỡ.
/// </summary>
public record AbsenceSessionDto(
    long SessionId, DateOnly Date, string SessionOfDay, byte PeriodNo, TimeOnly StartTime, TimeOnly EndTime,
    string ClassName, string SubjectName, string CampusName, string Status, string? TeacherName,
    string? ProposedAction, string? ProposedTeacherName, bool Ended);
public record DeclareAbsenceRequest(int TeacherId, DateOnly FromDate, DateOnly ToDate, IReadOnlyList<int>? SlotIds, string? Reason);
public record DeclareAbsenceResultDto(int AbsenceId, int PendingCount);
public record DeleteAbsenceResultDto(int RestoredCount);

public record PendingSessionDto(
    long SessionId, DateOnly Date, int PeriodSlotId, string SessionOfDay, byte PeriodNo, TimeOnly StartTime, TimeOnly EndTime,
    int ClassId, string ClassName, int SubjectId, string SubjectName, string SubjectAbbr,
    int? AbsenceId, string? AbsentTeacherName, string? Note,
    string CampusName, string? ProposedAction, int? ProposedTeacherId, string? ProposedTeacherName,
    string? AbsenceReason, DateOnly? AbsenceFrom, DateOnly? AbsenceTo);
/// <summary>Tổ trưởng quyết định một tiết Chờ xử lý bằng đề xuất. Action: Substitute (cần TeacherId), Cancel hoặc Clear (bỏ đề xuất). Hiệu phó duyệt.</summary>
public record ProposeSessionRequest(string Action, int? TeacherId);
/// <summary>
/// Kết quả hiệu phó duyệt một khai báo: số tiết dạy thay và hủy đã áp ở phân hiệu mình; OtherCampusPendingCount là tiết còn chờ hiệu phó phân hiệu khác duyệt;
/// LeftPendingCount là tiết ở phân hiệu mình chưa có đề xuất (môn của tổ khác), hiệu phó xử lý riêng trên lưới Điều chỉnh.
/// </summary>
public record ApproveAbsenceResultDto(int AbsenceId, int SubstitutedCount, int CancelledCount, int OtherCampusPendingCount, int LeftPendingCount);
/// <summary>Lý do hiệu phó trả khai báo về cho tổ trưởng (bắt buộc, tối đa 300 ký tự).</summary>
public record ReturnAbsenceRequest(string Reason);
/// <summary>Trạng thái khai báo sau khi tổ trưởng gửi duyệt hoặc hiệu phó trả lại.</summary>
public record AbsenceStateDto(int AbsenceId, string Status);
/// <summary>Action: Substitute (chọn giáo viên dạy thay) hoặc Cancel (hủy).</summary>
public record ResolvePendingRequest(string Action, int? TeacherId);
