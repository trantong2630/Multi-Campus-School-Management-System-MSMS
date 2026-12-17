namespace MSMS.Api.Modules.Sch.Dtos;

public record ActiveRequest(bool IsActive);

// SCH-01 Phân hiệu
public record CampusDto(int CampusId, string Code, string Name, string? Address, string? PhoneNumber, bool IsActive, int ActiveClassCount);
public record CampusRequest(string Code, string Name, string? Address, string? PhoneNumber);

// SCH-02 Tổ chuyên môn & Môn học
public record DepartmentDto(int DepartmentId, string Name, string? Description, bool IsActive, int SubjectCount);
public record DepartmentRequest(string Name, string? Description);
/// <summary>AssessmentType: Score (chấm điểm kết hợp nhận xét) hoặc Comment (chỉ nhận xét); RegularScoreCount: số cột thường xuyên mỗi học kỳ (2–4, BR-30).</summary>
public record SubjectDto(int SubjectId, int DepartmentId, string DepartmentName, string Name, string Abbreviation, bool IsActive,
    string AssessmentType = "Score", byte RegularScoreCount = 4);
public record SubjectRequest(int DepartmentId, string Name, string Abbreviation, string? AssessmentType = null, byte? RegularScoreCount = null);

// SCH-03 Năm học, Học kỳ, Ngày nghỉ
/// <summary>GradeEntryFrom/Until: thời hạn nhập điểm của học kỳ (BR-31); để trống là theo đúng ngày đầu, ngày cuối học kỳ.</summary>
public record SemesterDto(int SemesterId, byte SemesterNo, string Name, DateOnly StartDate, DateOnly EndDate,
    DateOnly? GradeEntryFrom = null, DateOnly? GradeEntryUntil = null);
public record AcademicYearDto(int AcademicYearId, string Name, DateOnly StartDate, DateOnly EndDate, bool IsCurrent, IReadOnlyList<SemesterDto> Semesters,
    DateOnly Semester1LatestEnd, DateOnly Semester2LatestEnd, DateTime? ResultsApprovedAt = null);
public record GradeWindowRequest(DateOnly? From, DateOnly? Until);
public record AcademicYearRequest(string Name, DateOnly StartDate, DateOnly EndDate);
public record SemesterRange(DateOnly StartDate, DateOnly EndDate);
public record SemestersRequest(SemesterRange Semester1, SemesterRange Semester2);
/// <summary>SessionOfDay: null = nghỉ cả ngày, "Morning" = nghỉ sáng, "Afternoon" = nghỉ chiều.</summary>
public record HolidayDto(int HolidayId, int AcademicYearId, int? CampusId, string? CampusName, DateOnly HolidayDate, string? Reason, int CancelledSessions,
    string? SessionOfDay = null);
public record HolidayImpactDto(int Sessions);
public record HolidayRequest(int AcademicYearId, int? CampusId, DateOnly HolidayDate, string? Reason, string? SessionOfDay = null);
/// <summary>Khai một đợt nghỉ từ StartDate đến EndDate (bằng nhau khi chỉ nghỉ một ngày).</summary>
public record HolidayRangeRequest(int AcademicYearId, int? CampusId, DateOnly StartDate, DateOnly EndDate, string? Reason, string? SessionOfDay = null);
public record HolidayDeleteRequest(IReadOnlyList<int>? HolidayIds);
/// <summary>
/// Created: số ngày đã lưu. SkippedExisting: ngày đã khai từ trước. SkippedSundays: Chủ nhật trong khoảng.
/// ExtendedToFullDay: ngày đã khai nghỉ một buổi, nay khai thêm buổi kia hoặc cả ngày nên thành nghỉ cả ngày.
/// </summary>
public record HolidayRangeResultDto(int Created, int SkippedExisting, int SkippedSundays, int CancelledSessions, int ExtendedToFullDay = 0);

// SCH-04 Khung giờ tiết
public record PeriodSlotDto(int PeriodSlotId, string SessionOfDay, byte PeriodNo, TimeOnly StartTime, TimeOnly EndTime, bool IsActive);
public record PeriodSlotRequest(string SessionOfDay, byte PeriodNo, TimeOnly StartTime, TimeOnly EndTime);
public record PeriodSlotTimesRequest(TimeOnly StartTime, TimeOnly EndTime);

// SCH-05 Lớp
public record ClassDto(int ClassId, int CampusId, string CampusName, int AcademicYearId, string AcademicYearName,
    string Name, byte GradeLevel, bool IsActive, int StudentCount, string? HomeroomName);
public record ClassRequest(int CampusId, int AcademicYearId, string Name, byte GradeLevel);
public record ClassUpdateRequest(string Name, byte GradeLevel);

// SCH-07 Thông tin trường
public record SchoolProfileDto(string? Name, string? Address, string? PhoneNumber, string? Email, string? Website, bool HasLogo, long? LogoVersion);
public record SchoolProfileRequest(string Name, string? Address, string? PhoneNumber, string? Email, string? Website);
/// <summary>Hiệu trưởng hiện tại: tài khoản Principal chưa khóa (BR-01 cho phép tối đa một); null là chưa có.</summary>
public record SchoolPrincipalDto(string? FullName);

// SCH-05 Ghi danh
public record RosterItemDto(int EnrollmentId, int StudentId, string PersonCode, string FullName, DateOnly? DateOfBirth,
    string? Gender, DateOnly StartDate, DateOnly? EndDate, string? Reason);
public record RosterDto(int ClassId, string ClassName, DateOnly Date, IReadOnlyList<RosterItemDto> Students);
public record StudentCandidateDto(int StudentId, string PersonCode, string FullName, DateOnly? DateOfBirth, string? Gender = null,
    byte? PendingGradeLevel = null, decimal? EntranceScore = null, bool Retained = false);
/// <summary>Chia tự động danh sách chờ xếp lớp của một khối, một phân hiệu vào các lớp được chọn (SCH-05).</summary>
/// <summary>BalanceScore: chia đều học lực theo điểm khảo sát; BalanceGender: cân bằng nam nữ. Cả hai mặc định bật.</summary>
public record AutoPlacementRequest(int YearId, int CampusId, byte GradeLevel, List<int> ClassIds, bool BalanceScore = true, bool BalanceGender = true);
/// <summary>Một lớp trên bảng chia lớp: sĩ số, số nam nữ, tổng điểm khảo sát và số em có điểm của học sinh đang học trong lớp.</summary>
public record PlacementBoardClassDto(int ClassId, string ClassName, int Existing, int Male, int Female, decimal ScoreSum, int Scored);
/// <summary>Bảng chia lớp đầu năm của một khối tại một phân hiệu: các lớp đang hoạt động và học sinh chờ xếp lớp.</summary>
/// <summary>Số học sinh chờ xếp lớp của một khối tại một phân hiệu.</summary>
public record WaitingCountDto(int CampusId, byte GradeLevel, int Count);
public record PlacementBoardDto(IReadOnlyList<PlacementBoardClassDto> Classes, IReadOnlyList<PlacementPupilDto> Waiting);
/// <summary>Một em chờ xếp lớp; <c>Retained</c>: kết quả năm học gần nhất của em là ở lại lớp.</summary>
public record PlacementPupilDto(int StudentId, string PersonCode, string FullName, string? Gender, decimal? EntranceScore, bool Retained);
public record PlacementClassDto(int ClassId, string ClassName, int Existing, int Male, int Female, IReadOnlyList<PlacementPupilDto> Added);
public record PlacementItem(int StudentId, int ClassId);
public record PlacementApplyRequest(List<PlacementItem> Items, DateOnly StartDate);
public record EnrollRequest(int StudentId, DateOnly StartDate);
public record TransferRequest(int ToClassId, DateOnly EffectiveDate);
public record CloseEnrollmentRequest(string Reason);
public record EnrollManyRequest(List<int> StudentIds, DateOnly StartDate);
public record TransferManyRequest(List<int> EnrollmentIds, int ToClassId, DateOnly EffectiveDate);
public record CloseManyRequest(List<int> EnrollmentIds, string Reason);

// Thống kê cấu trúc đặt ngay trên các màn Cơ cấu nhà trường (thay cho các bảng cấu trúc trước đây nằm ở Dashboard).
// Tính tại hôm nay, năm học hiện hành; không lưu số liệu suy ra.
// Hiệu phó thấy mọi phân hiệu nhưng số lớp, học sinh, cán bộ chỉ có ở phân hiệu mình phụ trách; phân hiệu khác để null.
public record CampusStatDto(int CampusId, int? ClassCount, int? StudentCount, int? StaffCount, IReadOnlyList<string> Leaders);
public record DepartmentStatDto(int DepartmentId, string? HeadName, int TeacherCount);
/// <summary>Giáo viên và lớp đang học môn theo thời khóa biểu đã phát hành của học kỳ hiện hành (BR-14).</summary>
public record SubjectStatDto(int SubjectId, int TeacherCount, int ClassCount);
public record CatalogStatsDto(string? SemesterName, IReadOnlyList<DepartmentStatDto> Departments, IReadOnlyList<SubjectStatDto> Subjects,
    int? TeachersWithoutDepartment);
/// <summary>Số học sinh đang chờ xếp lớp ở phân hiệu mình phụ trách. Chỉ hiệu phó nhận (người xếp lớp); vai trò khác nhận null.</summary>
public record ClassStatsDto(int? StudentsWithoutClass);

// SCH-06 Kết chuyển năm học
public record RolloverTargetDto(int ClassId, string Name, byte GradeLevel, bool IsActive);
/// <summary>
/// Một lớp năm cũ: Target là lớp năm mới nhận học sinh lên lớp (tạo từ lớp này hoặc trùng tên đề xuất: khối kế tiếp, cùng phân hiệu; khối 9 không có).
/// SuggestedName/SuggestedGrade là gợi ý khi tạo lớp đó. Promoted/Retained/Graduated/Undecided đếm theo kết quả năm học đã duyệt (BR-33);
/// Done là lớp đã kết chuyển xong.
/// </summary>
public record RolloverRowDto(int SourceClassId, string SourceName, int CampusId, string CampusName, byte GradeLevel,
    int StudentCount, int AlreadyEnrolled, string SuggestedName, byte? SuggestedGrade, RolloverTargetDto? Target,
    int Promoted = 0, int Retained = 0, int Graduated = 0, int Undecided = 0, bool Done = false);
public record RolloverClassItem(int SourceClassId, string Name, byte GradeLevel);
public record RolloverCreateRequest(int FromYearId, int ToYearId, List<RolloverClassItem> Items);
public record RolloverCreateResult(int Created, IReadOnlyList<ClassDto> Classes);
/// <summary>TargetClassId: lớp năm mới nhận học sinh lên lớp; lớp cuối cấp (chỉ có tốt nghiệp và ở lại) để trống.</summary>
public record RolloverMovePair(int SourceClassId, int? TargetClassId);
public record RolloverMoveRequest(List<RolloverMovePair> Pairs);
public record RolloverMoveItemResult(int SourceClassId, int? TargetClassId, int Promoted, int Retained, int Graduated);
public record RolloverMoveResult(int Promoted, int Retained, int Graduated, IReadOnlyList<RolloverMoveItemResult> Items);
/// <summary>Học sinh còn học ở cuối năm cũ của một lớp, kèm kết quả năm học và lớp năm mới em đã được xếp (nếu có).</summary>
public record RolloverStudentDto(int StudentId, string PersonCode, string FullName, int? NewClassId, string? NewClassName, bool Graduated = false,
    DateOnly? DateOfBirth = null, string? Gender = null, string? Outcome = null, bool Waiting = false);
public record GraduateRequest(List<int> StudentIds);
/// <summary>Hoàn tác kết chuyển một lớp năm cũ (trước khi năm mới bắt đầu).</summary>
public record RolloverUndoRequest(int SourceClassId, int ToYearId);
