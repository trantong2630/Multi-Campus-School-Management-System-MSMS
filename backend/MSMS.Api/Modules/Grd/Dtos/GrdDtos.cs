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

// ---- GRD-04 Excel của một sổ điểm: tải về (điền sẵn học sinh và điểm đã có) và đọc lại

public record GradeImportError(int Row, string PersonCode, string FullName, string Message);

/// <summary>
/// Kết quả đọc file Excel của một sổ. Chưa ghi gì vào cơ sở dữ liệu: Cells là các ô khác với sổ hiện tại để điền vào bảng, giáo viên soát lại
/// rồi bấm Lưu. Có một ô sai là Accepted = false và Cells rỗng.
/// </summary>
public record GradebookImportDto(bool Accepted, IReadOnlyList<GradebookCellInput> Cells, int PupilCount, IReadOnlyList<GradeImportError> Errors, int TotalErrors);

// ---- GRD-02 Rèn luyện và Kết quả học tập (BR-32)

/// <summary>Lớp người dùng xem được: Hiệu trưởng toàn trường, hiệu phó phân hiệu mình, giáo viên lớp mình chủ nhiệm (Mine).</summary>
public record ClassOptionDto(int ClassId, string ClassName, string CampusName, byte GradeLevel, int StudentCount, string? HomeroomName, bool Mine);

public record SummarySubjectDto(int SubjectId, string Abbreviation, string Name, string AssessmentType);
public record SummaryCellDto(int SubjectId, decimal? Average, bool? Passed);
public record SummaryRowDto(int StudentId, string PersonCode, string FullName, IReadOnlyList<SummaryCellDto> Subjects,
    string? AcademicLevel, string? Conduct, string? ConductComment, decimal AbsentDays, string? Title);

/// <summary>Kết quả học tập của một lớp theo học kỳ I, II hoặc cả năm (Term 3): chỉ xem, tính trực tiếp từ sổ điểm và rèn luyện.</summary>
public record ClassSummaryDto(int ClassId, string ClassName, int AcademicYearId, string YearName, byte Term, bool YearApproved,
    IReadOnlyList<SummarySubjectDto> Subjects, IReadOnlyList<SummaryRowDto> Rows);

/// <summary>Một học sinh ở màn Rèn luyện. Term1Level, Term2Level để chủ nhiệm đối chiếu khi xếp cả năm.</summary>
public record ConductRowDto(int StudentId, string PersonCode, string FullName, string? Level, string? Comment, decimal AbsentDays,
    string? Term1Level, string? Term2Level);

/// <summary>
/// Bảng rèn luyện của một lớp trong học kỳ I, II hoặc cả năm. Mở theo thời hạn nhập điểm của học kỳ (cả năm theo học kỳ II), khóa hẳn khi
/// năm học đã duyệt. CanEdit: người xem là chủ nhiệm lớp và bảng đang mở.
/// </summary>
public record ConductSheetDto(int ClassId, string ClassName, int AcademicYearId, string YearName, byte Term, string LockState, string? LockMessage,
    DateOnly EntryFrom, DateOnly EntryUntil, bool CanEdit, IReadOnlyList<ConductRowDto> Rows);

public record ConductInput(int StudentId, string? Level, string? Comment);
public record SaveConductRequest(byte Term, List<ConductInput> Items);

// ---- GRD-03 Xét duyệt cuối năm (BR-33)

/// <summary>
/// Tình hình xét duyệt trong phạm vi người xem. Trước khi duyệt: số liệu là dự kiến, tính từ sổ điểm và rèn luyện; Incomplete là số học sinh
/// chưa đủ điểm hoặc rèn luyện cả năm, IncompleteClasses kèm số em thiếu. Sau khi duyệt: số liệu lấy từ kết quả đã chụp (YearResult).
/// </summary>
public record YearStatusDto(int AcademicYearId, string YearName, int ClassCount,
    DateTime? ResultsApprovedAt, string? ResultsApprovedByName, DateTime? SummerApprovedAt, string? SummerApprovedByName,
    int Students, int Incomplete, int Promoted, int Graduated, int Retained, int Undecided, int NeedsRetest, int NeedsSummer, int Outstanding, int Excellent,
    IReadOnlyList<string> IncompleteClasses, bool CanApprove, bool CanCancel, bool CanApproveSummer);

/// <summary>Môn phải kiểm tra lại của một học sinh; CanEdit khi còn trong hè và người xem là Hiệu trưởng hoặc giáo viên đã dạy môn đó của lớp trong năm.</summary>
public record RetestSubjectDto(int SubjectId, string SubjectName, string AssessmentType, decimal? YearAverage, bool? YearPassed, decimal? Value, bool? Passed,
    bool CanEdit);

/// <summary>
/// Một học sinh ở màn Xét duyệt cuối năm. Trước khi duyệt là kết quả dự kiến (Incomplete khi chưa đủ dữ liệu, khi đó mức học tập hoặc rèn
/// luyện có thể null); sau khi duyệt là kết quả đã chụp.
/// </summary>
public record YearResultRowDto(int StudentId, string PersonCode, string FullName, int ClassId, string ClassName, string? AcademicLevel, string? Conduct,
    decimal AbsentDays, string? Title, bool NeedsRetest, bool NeedsSummerTraining, bool? SummerPassed, string? RetestAcademicLevel, string? Outcome,
    bool Incomplete, IReadOnlyList<RetestSubjectDto> RetestSubjects, bool CanEditSummerConduct);

public record YearReviewDto(YearStatusDto Status, IReadOnlyList<YearResultRowDto> Rows);

public record RetestInput(int SubjectId, decimal? Value, bool? Passed);
public record SaveRetestRequest(int StudentId, List<RetestInput> Items);
public record SaveSummerConductRequest(int StudentId, bool? Passed);

/// <summary>Kết quả học tập theo năm trên hồ sơ học sinh.</summary>
public record StudentYearResultDto(int AcademicYearId, string YearName, string ClassName, string AcademicLevel, string Conduct, decimal AbsentDays,
    string? Title, string? RetestAcademicLevel, string? Outcome);

// ---- Thời hạn nhập điểm (BR-31): Hiệu trưởng sửa, hiệu phó chỉ xem

/// <summary>
/// Hạn nhập điểm của một học kỳ. EntryFrom/EntryUntil null là chưa đặt riêng, khi đó EffectiveFrom/EffectiveUntil theo ngày học kỳ.
/// State: Open (đang trong hạn), NotYet (chưa tới), Expired (đã hết), Locked (năm học đã duyệt kết quả, khóa hẳn).
/// </summary>
public record GradeWindowSemesterDto(int SemesterId, byte SemesterNo, string Name, DateOnly StartDate, DateOnly EndDate,
    DateOnly? EntryFrom, DateOnly? EntryUntil, DateOnly EffectiveFrom, DateOnly EffectiveUntil, string State);

/// <summary>Một sổ (lớp × môn × học kỳ) đang được mở lại riêng sau hạn, còn hiệu lực tới hết ngày Until.</summary>
public record GradeUnlockDto(int GradeUnlockId, int ClassId, string ClassName, string CampusName, int SubjectId, string SubjectName,
    int SemesterId, string SemesterName, DateOnly Until, string? Reason, string? UnlockedByName, DateTime UnlockedAt);

public record GradeWindowBoardDto(int YearId, string YearName, bool ResultsApproved, bool CanEdit,
    IReadOnlyList<GradeWindowSemesterDto> Semesters, IReadOnlyList<GradeUnlockDto> Unlocks);

/// <summary>Lớp và các môn có trong thời khóa biểu đã phát hành của học kỳ, để chọn sổ cần mở lại.</summary>
public record GradeWindowSubjectDto(int SubjectId, string Name);
public record GradeWindowClassDto(int ClassId, string ClassName, string CampusName, byte GradeLevel, IReadOnlyList<GradeWindowSubjectDto> Subjects);

// ---- Kết quả học tập của em (GRD-05): học sinh xem của mình, phụ huynh xem của con

public record PupilYearOptionDto(int AcademicYearId, string Name, bool IsCurrent);

/// <summary>Một ô điểm: môn điểm có Value, môn nhận xét có Passed; null là chưa nhập.</summary>
public record PupilMarkDto(decimal? Value, bool? Passed);

/// <summary>Một môn trong một học kỳ: các ô thường xuyên theo số cột của môn, giữa kỳ, cuối kỳ và ĐTBmhk hoặc Đạt / Chưa đạt.</summary>
public record PupilSubjectDto(int SubjectId, string Name, string AssessmentType, IReadOnlyList<PupilMarkDto?> Regular, PupilMarkDto? Midterm,
    PupilMarkDto? Final, decimal? Average, bool? Passed);

/// <summary>
/// Một học kỳ. Điểm hiện ngay khi giáo viên lưu; mức học tập, rèn luyện và nhận xét chỉ có khi học kỳ đã khóa (hết hạn nhập điểm hoặc năm đã duyệt).
/// </summary>
public record PupilTermDto(byte Term, string Name, bool Closed, string? AcademicLevel, string? Conduct, string? ConductComment, decimal AbsentDays,
    IReadOnlyList<PupilSubjectDto> Subjects);

/// <summary>Một môn cả năm: ĐTBmhk hai học kỳ, ĐTBmcn hoặc Đạt / Chưa đạt, và điểm kiểm tra lại nếu có.</summary>
public record PupilYearSubjectDto(int SubjectId, string Name, string AssessmentType, decimal? First, bool? FirstPassed, decimal? Second, bool? SecondPassed,
    decimal? Average, bool? Passed,
    bool NeedsRetest, decimal? RetestValue, bool? RetestPassed);

/// <summary>Cả năm. Mức, danh hiệu và quyết định chỉ có sau khi Hiệu trưởng duyệt kết quả năm học (lấy từ kết quả đã chụp).</summary>
public record PupilYearDto(bool Approved, string? AcademicLevel, string? Conduct, string? ConductComment, decimal AbsentDays, string? Title,
    bool NeedsRetest, bool NeedsSummerTraining, bool? SummerPassed, string? RetestAcademicLevel, string? Outcome, IReadOnlyList<PupilYearSubjectDto> Subjects);

public record PupilReportDto(int StudentId, string FullName, int AcademicYearId, string YearName, string? ClassName,
    IReadOnlyList<PupilYearOptionDto> Years, IReadOnlyList<PupilTermDto> Terms, PupilYearDto Year);
