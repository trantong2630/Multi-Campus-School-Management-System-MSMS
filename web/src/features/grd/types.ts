/** Điểm & đánh giá (GRD): kiểu dữ liệu khớp DTO của backend (Modules/Grd/Dtos). */

export type AssessmentType = 'Score' | 'Comment';
export type ScoreKind = 'Regular' | 'Midterm' | 'Final';
export type LockState = 'Open' | 'Unlocked' | 'NotYet' | 'Expired' | 'Closed' | 'YearApproved';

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

export interface ClassProgress {
  classId: number;
  className: string;
  campusName: string;
  gradeLevel: number;
  studentCount: number;
  homeroomName: string | null;
  term1Closed: boolean;
  term2Closed: boolean;
  mine: boolean;
}

export type LevelCode = 'Good' | 'Fair' | 'Pass' | 'Fail';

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
  absentSessions: number;
  title: 'Outstanding' | 'Excellent' | null;
}

export interface ClassSummary {
  classId: number;
  className: string;
  academicYearId: number;
  yearName: string;
  term: number;
  closed: boolean;
  closedByName: string | null;
  closedAt: string | null;
  yearApproved: boolean;
  canEditConduct: boolean;
  canClose: boolean;
  subjects: SummarySubject[];
  rows: SummaryRow[];
}

export interface YearStatus {
  academicYearId: number;
  yearName: string;
  classCount: number;
  classesClosed: number;
  resultsApprovedAt: string | null;
  resultsApprovedByName: string | null;
  summerApprovedAt: string | null;
  summerApprovedByName: string | null;
  students: number;
  promoted: number;
  graduated: number;
  retained: number;
  undecided: number;
  needsRetest: number;
  needsSummer: number;
  outstanding: number;
  excellent: number;
  canApprove: boolean;
  canCancel: boolean;
  canApproveSummer: boolean;
  canEnterRetest: boolean;
}

export interface RetestSubject {
  subjectId: number;
  subjectName: string;
  assessmentType: AssessmentType;
  yearAverage: number | null;
  yearPassed: boolean | null;
  value: number | null;
  passed: boolean | null;
}

export interface YearResultRow {
  studentId: number;
  personCode: string;
  fullName: string;
  classId: number;
  className: string;
  academicLevel: LevelCode;
  conduct: LevelCode;
  absentSessions: number;
  title: 'Outstanding' | 'Excellent' | null;
  needsRetest: boolean;
  needsSummerTraining: boolean;
  summerPassed: boolean | null;
  retestAcademicLevel: LevelCode | null;
  outcome: 'Promoted' | 'Retained' | 'Graduated' | null;
  retestSubjects: RetestSubject[];
  canEditSummerConduct: boolean;
}

export interface StudentYearResult {
  academicYearId: number;
  yearName: string;
  className: string;
  academicLevel: LevelCode;
  conduct: LevelCode;
  absentSessions: number;
  title: 'Outstanding' | 'Excellent' | null;
  retestAcademicLevel: LevelCode | null;
  outcome: 'Promoted' | 'Retained' | 'Graduated' | null;
}

export interface FinalScoreImportError { row: number; personCode: string; fullName: string; message: string }
export interface FinalScoreImportResult {
  accepted: boolean;
  updated: number;
  cleared: number;
  errors: FinalScoreImportError[];
  totalErrors: number;
}
