namespace MSMS.Api.Modules.Grd.Dtos;

// ---- GRD-01 Sổ điểm (BR-30, BR-31)

/// <summary>Một sổ điểm (lớp × môn) người dùng mở được trong học kỳ, lấy từ thời khóa biểu đã phát hành.</summary>
public record GradebookOptionDto(int ClassId, string ClassName, string CampusName, byte GradeLevel, int SubjectId, string SubjectName,
    string AssessmentType, bool Mine);

/// <summary>Một cột của sổ: Regular (thường xuyên, Seq 1..n), Midterm, Final. Editable là người đang xem có được nhập cột này không.</summary>
public record GradebookColumnDto(string Kind, byte Seq, string Label, bool Editable);
public record GradebookCellDto(string Kind, byte Seq, decimal? Value, bool? Passed);
public record GradebookRowDto(int StudentId, string PersonCode, string FullName, IReadOnlyList<GradebookCellDto> Cells, decimal? Average, bool? Passed);

/// <summary>
/// LockState: Open (đang trong hạn), Unlocked (Hiệu trưởng mở lại sổ tới UnlockedUntil), NotYet (chưa tới hạn), Expired (hết hạn),
/// YearApproved (đã duyệt kết quả năm học, khóa hẳn). LockMessage giải thích khi không nhập được.
/// </summary>
public record GradebookDto(int ClassId, string ClassName, int SubjectId, string SubjectName, string AssessmentType, int RegularCount,
    int SemesterId, string SemesterName, DateOnly EntryFrom, DateOnly EntryUntil, string LockState, string? LockMessage, DateOnly? UnlockedUntil,
    bool CanUnlock, IReadOnlyList<GradebookColumnDto> Columns, IReadOnlyList<GradebookRowDto> Rows);

public record GradebookCellInput(int StudentId, string Kind, byte Seq, decimal? Value, bool? Passed);
public record GradebookSaveRequest(int ClassId, int SubjectId, int SemesterId, List<GradebookCellInput> Cells);
public record UnlockGradebookRequest(int ClassId, int SubjectId, int SemesterId, DateOnly Until, string? Reason);

// ---- GRD-02 Tổng kết lớp (BR-32)

/// <summary>Lớp người dùng xem được tổng kết, kèm tiến độ chốt từng học kỳ.</summary>
public record ClassProgressDto(int ClassId, string ClassName, string CampusName, byte GradeLevel, int StudentCount, string? HomeroomName,
    bool Term1Closed, bool Term2Closed, bool Mine);

public record SummarySubjectDto(int SubjectId, string Abbreviation, string Name, string AssessmentType);
public record SummaryCellDto(int SubjectId, decimal? Average, bool? Passed);
public record SummaryRowDto(int StudentId, string PersonCode, string FullName, IReadOnlyList<SummaryCellDto> Subjects,
    string? AcademicLevel, string? Conduct, string? ConductComment, int AbsentSessions, string? Title);

/// <summary>Term: 1, 2 hoặc 3 (cả năm). Kết quả cả năm khóa theo học kỳ II.</summary>
public record ClassSummaryDto(int ClassId, string ClassName, int AcademicYearId, string YearName, byte Term,
    bool Closed, string? ClosedByName, DateTime? ClosedAt, bool YearApproved,
    bool CanEditConduct, bool CanClose, IReadOnlyList<SummarySubjectDto> Subjects, IReadOnlyList<SummaryRowDto> Rows);

public record ConductInput(int StudentId, string? Level, string? Comment);
public record SaveConductRequest(byte Term, List<ConductInput> Items);

// ---- GRD-03 Kết quả năm học, xét hè (BR-33)

public record YearStatusDto(int AcademicYearId, string YearName, int ClassCount, int ClassesClosed,
    DateTime? ResultsApprovedAt, string? ResultsApprovedByName, DateTime? SummerApprovedAt, string? SummerApprovedByName,
    int Students, int Promoted, int Graduated, int Retained, int Undecided, int NeedsRetest, int NeedsSummer, int Outstanding, int Excellent,
    bool CanApprove, bool CanCancel, bool CanApproveSummer, bool CanEnterRetest);

public record RetestSubjectDto(int SubjectId, string SubjectName, string AssessmentType, decimal? YearAverage, bool? YearPassed, decimal? Value, bool? Passed);

public record YearResultRowDto(int StudentId, string PersonCode, string FullName, int ClassId, string ClassName, string AcademicLevel, string Conduct,
    int AbsentSessions, string? Title, bool NeedsRetest, bool NeedsSummerTraining, bool? SummerPassed, string? RetestAcademicLevel, string? Outcome,
    IReadOnlyList<RetestSubjectDto> RetestSubjects, bool CanEditSummerConduct);

public record RetestInput(int SubjectId, decimal? Value, bool? Passed);
public record SaveRetestRequest(int StudentId, List<RetestInput> Items);
public record SaveSummerConductRequest(int StudentId, bool? Passed);

/// <summary>Kết quả học tập theo năm trên hồ sơ học sinh.</summary>
public record StudentYearResultDto(int AcademicYearId, string YearName, string ClassName, string AcademicLevel, string Conduct, int AbsentSessions,
    string? Title, string? RetestAcademicLevel, string? Outcome);

// ---- GRD-04 Import điểm cuối kỳ (BR-30)

public record FinalScoreImportError(int Row, string PersonCode, string FullName, string Message);
public record FinalScoreImportResult(bool Accepted, int Updated, int Cleared, IReadOnlyList<FinalScoreImportError> Errors, int TotalErrors);
