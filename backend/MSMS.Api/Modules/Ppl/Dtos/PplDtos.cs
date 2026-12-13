using MSMS.Api.Common.Excel;
using MSMS.Api.Modules.Att.Dtos;

namespace MSMS.Api.Modules.Ppl.Dtos;

// PPL-01 Danh bạ cán bộ
public record StaffDto(
    int StaffId, string PersonCode, string FullName, DateOnly? DateOfBirth, string? NationalId, string? Gender, string? PhoneNumber, string? Email,
    int PrimaryCampusId, string PrimaryCampusName, int? DepartmentId, string? DepartmentName,
    string? TeacherAbbr, string? Position, bool IsActive,
    int? AccountId, string? AccountType, string? AccountStatus,
    string? Qualification = null, IReadOnlyList<SpecializationDto>? Specializations = null, string? GraduatedFrom = null, short? GraduationYear = null,
    DateOnly? HireDate = null);

/// <summary>Một môn trong chuyên môn giảng dạy của cán bộ.</summary>
public record SpecializationDto(int SubjectId, string Name);

// PPL-01 Hồ sơ cán bộ (4.3.2), chỉ xem.
public record StaffDetailDto(
    StaffDto Profile, string? Address, DateOnly? HireDate,
    IReadOnlyList<StaffResponsibilityDto> Responsibilities,
    IReadOnlyList<StaffTeachingDto> Teaching);

/// <summary>Một trách nhiệm của cán bộ. Kind: campus, department, homeroom. EndDate để trống là chưa có ngày kết thúc.</summary>
public record StaffResponsibilityDto(string Kind, string TargetName, string? TargetGroup, DateOnly StartDate, DateOnly? EndDate, bool IsCurrent);

/// <summary>Một cặp lớp – môn cán bộ đang dạy theo thời khóa biểu đã phát hành của học kỳ hiện hành, kèm số tiết mỗi tuần.</summary>
public record StaffTeachingDto(int ClassId, string ClassName, string CampusName, int SubjectId, string SubjectName, int PeriodsPerWeek);

/// <summary>
/// Qualification: bằng cấp cao nhất (College, Bachelor, Master, Doctor); SpecializationSubjectIds: chuyên môn giảng dạy, các môn chọn từ danh mục;
/// GraduatedFrom, GraduationYear: nơi đào tạo và năm tốt nghiệp của bằng cấp đó. HireDate: ngày vào làm, không ở tương lai.
/// </summary>
public record StaffRequest(
    string FullName, DateOnly? DateOfBirth, string? NationalId, string? Gender, string? PhoneNumber, string? Email,
    int PrimaryCampusId, int? DepartmentId, string? TeacherAbbr, string? Position,
    string? Qualification = null, IReadOnlyList<int>? SpecializationSubjectIds = null, string? GraduatedFrom = null, short? GraduationYear = null,
    DateOnly? HireDate = null);

public record StaffImportSkipped(int Row, string FullName, string Reason, string? PersonCode = null);

public record StaffImportResult(bool Accepted, int Created, IReadOnlyList<StaffImportSkipped> Skipped,
    IReadOnlyList<ImportError> Errors, int TotalErrors);

// PPL-04 Trách nhiệm
public record ResponsibilityRow(
    string Kind, int TargetId, string TargetName, string? TargetGroup,
    int? RecordId, int? StaffId, string? StaffName, DateOnly? StartDate,
    string? NextStaffName = null, DateOnly? NextStartDate = null,
    string? StaffCode = null, DateOnly? EndDate = null, string? EndedStaffName = null, DateOnly? EndedDate = null, string? TargetCode = null,
    int? NextStaffId = null, DateTime? StartedAt = null, int? NextRecordId = null);

public record ResponsibilityAssignRequest(string Kind, int TargetId, int StaffId, DateOnly StartDate);
public record ResponsibilityEndRequest(string Kind, int RecordId, DateOnly EndDate);
public record ResponsibilityCancelRequest(string Kind, int RecordId);
public record ResponsibilityHistoryRow(int RecordId, int StaffId, string StaffName, DateOnly StartDate, DateOnly? EndDate, bool IsEffective, DateTime AssignedAt, DateTime? EndedAt);

// Import học sinh kèm ghi danh và phụ huynh (PPL-02, 4.3.16–4.3.18)
public record StudentImportSkipped(int Row, string FullName, string Reason, string? PersonCode = null);
/// <summary>Cảnh báo không chặn import: dòng vẫn được nhập nhưng người dùng nên kiểm tra lại (ví dụ số điện thoại đã thuộc phụ huynh khác họ tên).</summary>
public record StudentImportWarning(int Row, string FullName, string Message, string? PersonCode = null);

public record StudentImportResult(bool Accepted, int Students, int Enrollments, int Parents, IReadOnlyList<StudentImportSkipped> Skipped,
    IReadOnlyList<ImportError> Errors, int TotalErrors, IReadOnlyList<StudentImportWarning>? Warnings = null);

// PPL-02 Danh bạ học sinh (4.3.12–4.3.15)
public record StudentDto(
    int StudentId, string PersonCode, string FullName, DateOnly? DateOfBirth, string NationalId, string? Gender, string? PhoneNumber, string? Address,
    string Status, string? Note, int? CampusId, string? CampusName, int? ClassId, string? ClassName, string? GuardianName, string? GuardianPhone,
    byte? PendingGradeLevel = null, int? PendingCampusId = null, string? PendingCampusName = null, decimal? EntranceScore = null);

/// <summary>
/// ClassId chỉ dùng khi tạo mới: có thì ghi danh luôn vào lớp đó (cùng transaction); khi sửa hồ sơ thì bỏ qua.
/// Không chọn lớp thì bắt buộc khai khối và phân hiệu chờ xếp lớp (SCH-05); điểm khảo sát đầu vào không bắt buộc.
/// </summary>
public record StudentRequest(string FullName, DateOnly? DateOfBirth, string? NationalId, string? Gender, string? PhoneNumber, string? Address, string? Note,
    int? ClassId = null, byte? PendingGradeLevel = null, int? PendingCampusId = null, decimal? EntranceScore = null);

// PPL-03 Danh bạ phụ huynh (4.3.22–4.3.26)
public record GuardianDto(
    int ParentId, string PersonCode, string FullName, string? PhoneNumber, string? Email, string? Address,
    int ChildCount, string? ChildrenSummary, int? AccountId, string? AccountStatus, string? Gender = null);

public record GuardianRequest(string FullName, string? PhoneNumber, string? Email, string? Address, string? Gender = null);

public record GuardianChildDto(
    int StudentId, string PersonCode, string FullName, string? ClassName, string? CampusName, string StudentStatus, string? Relationship, bool IsPrimary);

/// <summary>Đổi phụ huynh đại diện: chọn phụ huynh có sẵn (ExistingParentId) hoặc khai mới (NewGuardian).</summary>
public record ChangeGuardianRequest(int? ExistingParentId, GuardianRequest? NewGuardian, string? Relationship);
// PPL-02 Hồ sơ học sinh (4.3.12): một học sinh, chỉ xem. Lớp hiện tại là ghi danh hiệu lực hôm nay (BR-09).
public record StudentDetailDto(
    int StudentId, string PersonCode, string FullName, DateOnly? DateOfBirth, string? NationalId, string? Gender, string? PhoneNumber, string? Address,
    string Status, string? Note, DateOnly? AdmissionDate, DateOnly? LeftDate,
    int? ClassId, string? ClassName, string? CampusName,
    StudentGuardianDto? Guardian,
    IReadOnlyList<StudentEnrollmentDto> Enrollments,
    byte? PendingGradeLevel = null, string? PendingCampusName = null, decimal? EntranceScore = null);

public record StudentGuardianDto(int ParentId, string PersonCode, string FullName, string? Relationship, string? PhoneNumber, string? Email);

/// <summary>Một ghi danh trong lịch sử lớp. EndDate là ngày kết thúc thực tế (để trống nghĩa là hết năm học).</summary>
public record StudentEnrollmentDto(
    int EnrollmentId, string AcademicYearName, int ClassId, string ClassName, string CampusName,
    DateOnly StartDate, DateOnly EndDate, string? Reason, bool IsCurrent);


/// <summary>Chuyển trường (SchoolTransfer) hoặc tốt nghiệp (Graduated) cho một hoặc nhiều học sinh (4.3.19–4.3.20).</summary>
public record StudentLeaveRequest(List<int> StudentIds, string Reason);

