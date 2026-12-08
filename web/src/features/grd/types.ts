/** Điểm & đánh giá (GRD): kiểu dữ liệu khớp DTO của backend (Modules/Grd/Dtos). */

export type AssessmentType = 'Score' | 'Comment';
export type ScoreKind = 'Regular' | 'Midterm' | 'Final';
export type LockState = 'Open' | 'Unlocked' | 'NotYet' | 'Expired' | 'YearApproved';

export interface GradebookOption {
  classId: number;
  className: string;
  campusName: string;
  gradeLevel: number;
  subjectId: number;
  subjectName: string;
  assessmentType: AssessmentType;
  mine: boolean;
}

export interface GradebookColumn { kind: ScoreKind; seq: number; label: string; editable: boolean }
export interface GradebookCell { kind: ScoreKind; seq: number; value: number | null; passed: boolean | null }
export interface GradebookRow {
  studentId: number;
  personCode: string;
  fullName: string;
  cells: GradebookCell[];
  average: number | null;
  passed: boolean | null;
}

export interface Gradebook {
  classId: number;
  className: string;
  subjectId: number;
  subjectName: string;
  assessmentType: AssessmentType;
  regularCount: number;
  semesterId: number;
  semesterName: string;
  entryFrom: string;
  entryUntil: string;
  lockState: LockState;
  lockMessage: string | null;
  unlockedUntil: string | null;
  canUnlock: boolean;
  columns: GradebookColumn[];
  rows: GradebookRow[];
}

export interface GradebookCellInput { studentId: number; kind: ScoreKind; seq: number; value: number | null; passed: boolean | null }

/** Đọc file Excel của sổ: chưa lưu; cells là các ô khác với sổ hiện tại để điền vào bảng cho giáo viên soát rồi Lưu. */
export interface GradeImportError { row: number; personCode: string; fullName: string; message: string }
export interface GradebookImport {
  accepted: boolean;
  cells: GradebookCellInput[];
  pupilCount: number;
  errors: GradeImportError[];
  totalErrors: number;
}

/** Lớp người dùng xem được (Hiệu trưởng toàn trường, hiệu phó phân hiệu mình, giáo viên lớp mình chủ nhiệm: mine). */
export interface ClassOption {
  classId: number;
  className: string;
  campusName: string;
  gradeLevel: number;
  studentCount: number;
  homeroomName: string | null;
  mine: boolean;
}

export type LevelCode = 'Good' | 'Fair' | 'Pass' | 'Fail';
export type TitleCode = 'Outstanding' | 'Excellent';
export type OutcomeCode = 'Promoted' | 'Retained' | 'Graduated';

export interface SummarySubject { subjectId: number; abbreviation: string; name: string; assessmentType: AssessmentType }
export interface SummaryCell { subjectId: number; average: number | null; passed: boolean | null }
export interface SummaryRow {
  studentId: number;
  personCode: string;
  fullName: string;
  subjects: SummaryCell[];
  academicLevel: LevelCode | null;
  conduct: LevelCode | null;
  conductComment: string | null;
  absentDays: number;
  title: TitleCode | null;
}

/** Kết quả học tập của một lớp (term 1, 2 hoặc 3 = cả năm): chỉ xem. */
export interface ClassSummary {
  classId: number;
  className: string;
  academicYearId: number;
  yearName: string;
  term: number;
  yearApproved: boolean;
  subjects: SummarySubject[];
  rows: SummaryRow[];
}

export interface ConductRow {
  studentId: number;
  personCode: string;
  fullName: string;
  level: LevelCode | null;
  comment: string | null;
  absentDays: number;
  term1Level: LevelCode | null;
  term2Level: LevelCode | null;
}

/** Bảng rèn luyện của lớp: mở theo thời hạn nhập điểm của học kỳ (cả năm theo học kỳ II); canEdit khi người xem là chủ nhiệm và đang mở. */
export interface ConductSheet {
  classId: number;
  className: string;
  academicYearId: number;
  yearName: string;
  term: number;
  lockState: LockState;
  lockMessage: string | null;
  entryFrom: string;
  entryUntil: string;
  canEdit: boolean;
  rows: ConductRow[];
}

/** Trước khi duyệt: số dự kiến tính từ sổ điểm và rèn luyện; incomplete là số em chưa đủ dữ liệu cả năm. */
export interface YearStatus {
  academicYearId: number;
  yearName: string;
  classCount: number;
  resultsApprovedAt: string | null;
  resultsApprovedByName: string | null;
  summerApprovedAt: string | null;
  summerApprovedByName: string | null;
  students: number;
  incomplete: number;
  promoted: number;
  graduated: number;
  retained: number;
  undecided: number;
  needsRetest: number;
  needsSummer: number;
  outstanding: number;
  excellent: number;
  incompleteClasses: string[];
  canApprove: boolean;
  canCancel: boolean;
  canApproveSummer: boolean;
}

export interface RetestSubject {
  subjectId: number;
  subjectName: string;
  assessmentType: AssessmentType;
  yearAverage: number | null;
  yearPassed: boolean | null;
  value: number | null;
  passed: boolean | null;
  /** Còn trong hè và người xem là Hiệu trưởng hoặc giáo viên đã dạy môn đó của lớp trong năm. */
  canEdit: boolean;
}

export interface YearResultRow {
  studentId: number;
  personCode: string;
  fullName: string;
  classId: number;
  className: string;
  academicLevel: LevelCode | null;
  conduct: LevelCode | null;
  absentDays: number;
  title: TitleCode | null;
  needsRetest: boolean;
  needsSummerTraining: boolean;
  summerPassed: boolean | null;
  retestAcademicLevel: LevelCode | null;
  outcome: OutcomeCode | null;
  /** Chưa đủ điểm hoặc rèn luyện cả năm (chỉ có trước khi duyệt). */
  incomplete: boolean;
  retestSubjects: RetestSubject[];
  canEditSummerConduct: boolean;
}

export interface YearReview { status: YearStatus; rows: YearResultRow[] }

export interface StudentYearResult {
  academicYearId: number;
  yearName: string;
  className: string;
  academicLevel: LevelCode;
  conduct: LevelCode;
  absentDays: number;
  title: TitleCode | null;
  retestAcademicLevel: LevelCode | null;
  outcome: OutcomeCode | null;
}

// ---- Thời hạn nhập điểm (BR-31): Hiệu trưởng sửa, hiệu phó chỉ xem
/** Open: đang trong hạn · NotYet: chưa tới · Expired: đã hết · Locked: năm học đã duyệt kết quả, khóa hẳn. */
export type GradeWindowState = 'Open' | 'NotYet' | 'Expired' | 'Locked';

export interface GradeWindowSemester {
  semesterId: number;
  semesterNo: number;
  name: string;
  startDate: string;
  endDate: string;
  /** Hạn đặt riêng; null là theo ngày học kỳ. */
  entryFrom: string | null;
  entryUntil: string | null;
  effectiveFrom: string;
  effectiveUntil: string;
  state: GradeWindowState;
}

/** Một sổ (lớp × môn × học kỳ) đang được mở lại riêng sau hạn. */
export interface GradeUnlockRow {
  gradeUnlockId: number;
  classId: number;
  className: string;
  campusName: string;
  subjectId: number;
  subjectName: string;
  semesterId: number;
  semesterName: string;
  until: string;
  reason: string | null;
  unlockedByName: string | null;
  unlockedAt: string;
}

export interface GradeWindowBoard {
  yearId: number;
  yearName: string;
  resultsApproved: boolean;
  canEdit: boolean;
  semesters: GradeWindowSemester[];
  unlocks: GradeUnlockRow[];
}

export interface GradeWindowClass {
  classId: number;
  className: string;
  campusName: string;
  gradeLevel: number;
  subjects: { subjectId: number; name: string }[];
}

// ---- Kết quả học tập của em (GRD-05): học sinh xem của mình, phụ huynh xem của con

export interface PupilMark { value: number | null; passed: boolean | null }

export interface PupilSubject {
  subjectId: number;
  name: string;
  assessmentType: AssessmentType;
  /** Mỗi cột thường xuyên một ô; null là chưa nhập. */
  regular: (PupilMark | null)[];
  midterm: PupilMark | null;
  final: PupilMark | null;
  average: number | null;
  passed: boolean | null;
}

export interface PupilTerm {
  term: number;
  name: string;
  /** Học kỳ đã khóa: mới có mức học tập, rèn luyện và nhận xét. */
  closed: boolean;
  academicLevel: LevelCode | null;
  conduct: LevelCode | null;
  conductComment: string | null;
  absentDays: number;
  subjects: PupilSubject[];
}

export interface PupilYearSubject {
  subjectId: number;
  name: string;
  assessmentType: AssessmentType;
  first: number | null;
  firstPassed: boolean | null;
  second: number | null;
  secondPassed: boolean | null;
  average: number | null;
  passed: boolean | null;
  needsRetest: boolean;
  retestValue: number | null;
  retestPassed: boolean | null;
}

export interface PupilYear {
  /** Hiệu trưởng đã duyệt kết quả năm học: mới có mức, danh hiệu và quyết định. */
  approved: boolean;
  academicLevel: LevelCode | null;
  conduct: LevelCode | null;
  conductComment: string | null;
  absentDays: number;
  title: TitleCode | null;
  needsRetest: boolean;
  needsSummerTraining: boolean;
  summerPassed: boolean | null;
  retestAcademicLevel: LevelCode | null;
  outcome: OutcomeCode | null;
  subjects: PupilYearSubject[];
}

export interface PupilReport {
  studentId: number;
  fullName: string;
  academicYearId: number;
  yearName: string;
  className: string | null;
  years: { academicYearId: number; name: string; isCurrent: boolean }[];
  terms: PupilTerm[];
  year: PupilYear;
}
