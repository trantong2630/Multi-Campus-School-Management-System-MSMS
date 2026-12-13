import type { ImportError } from '@/shared/components/ImportErrorPanel';

export interface CampusOption {
  campusId: number;
  name: string;
}

export interface TimetableVersion {
  versionId: number;
  campusId: number;
  campusName: string;
  semesterId: number;
  semesterName: string;
  academicYearName: string;
  status: 'Draft' | 'Published';
  sourceFileName: string | null;
  importedAt: string;
  importedByName: string | null;
  publishedAt: string | null;
  deletedSessionCount: number | null;
  createdSessionCount: number | null;
  entryCount: number;
}

export interface TimetableImportResult {
  accepted: boolean;
  versionId: number | null;
  entryCount: number;
  errors: ImportError[];
  totalErrors: number;
}

export interface GridClass {
  classId: number;
  name: string;
}

export interface GridCell {
  subjectId: number;
  subjectAbbr: string;
  subjectName: string;
  teacherId: number;
  teacherAbbr: string;
  teacherName: string;
  /** Ô trùng giáo viên (BR-13); chỉ có nghĩa ở bản Nháp. */
  inConflict: boolean;
  /** Ô khác nội dung file import; chỉ có nghĩa ở bản Nháp. */
  edited: boolean;
  /** Giáo viên đã khai chuyên môn mà không có môn của ô; chỉ cảnh báo, không chặn phát hành. */
  offSpecialization: boolean;
}

export interface GridRow {
  dayOfWeek: number;
  periodSlotId: number;
  sessionOfDay: 'Morning' | 'Afternoon';
  periodNo: number;
  cells: (GridCell | null)[];
}

export interface VersionGrid {
  versionId: number;
  status: string;
  campusName: string;
  semesterName: string;
  classes: GridClass[];
  rows: GridRow[];
  conflicts: TeacherConflict[];
  /** Bản Nháp còn lưu nội dung file import nên khôi phục được. */
  canReset: boolean;
}

export interface SubjectOption {
  subjectId: number;
  abbr: string;
  name: string;
  departmentId: number;
}

export interface DraftOptions {
  subjects: SubjectOption[];
  teachers: TeacherOption[];
}

export interface TeacherConflict {
  teacherName: string;
  teacherAbbr: string;
  dayOfWeek: number;
  sessionOfDay: 'Morning' | 'Afternoon';
  periodNo: number;
  newClassName: string;
  occupiedCampusName: string;
  occupiedClassName: string;
  occupiedSubject: string;
  sessionCount: number;
  firstDate: string;
  lastDate: string;
}

export interface PublishPreview {
  versionId: number;
  campusName: string;
  semesterName: string;
  fromDate: string;
  toDate: string;
  deleteCount: number;
  createCount: number;
  byClass: { className: string; deleteCount: number; createCount: number }[];
  warnings: { manualEditedCount: number; makeUpCount: number; pendingCount: number; needsConfirmation: boolean };
  conflicts: TeacherConflict[];
  blockingIssues: string[];
  classesWithoutLessons: string[];
  canPublish: boolean;
  academicYearName: string;
  /** Số ngày nghỉ đã khai trong năm học, áp dụng cho phân hiệu này (toàn trường và riêng phân hiệu). */
  holidayCount: number;
}

export interface PublishResult {
  versionId: number;
  deletedCount: number;
  createdCount: number;
  notifiedCount: number;
}

export interface SessionCell {
  sessionId: number;
  subjectId: number;
  subjectName: string;
  subjectAbbr: string;
  teacherName: string | null;
  teacherAbbr: string | null;
  status: 'Scheduled' | 'Pending' | 'Cancelled';
  source: string;
}

export interface DaySlotRow {
  periodSlotId: number;
  sessionOfDay: 'Morning' | 'Afternoon';
  periodNo: number;
  startTime: string;
  endTime: string;
  cells: (SessionCell | null)[];
}

export interface DaySchedule {
  date: string;
  holidayReason: string | null;
  isHoliday: boolean;
  /** null khi nghỉ cả ngày (hoặc không nghỉ); Morning/Afternoon khi chỉ nghỉ một buổi. */
  holidaySessionOfDay?: 'Morning' | 'Afternoon' | null;
  classes: GridClass[];
  rows: DaySlotRow[];
}

export interface MySession {
  sessionId: number;
  date: string;
  periodSlotId: number;
  sessionOfDay: 'Morning' | 'Afternoon';
  periodNo: number;
  startTime: string;
  endTime: string;
  className: string;
  campusName: string;
  subjectId: number;
  subjectName: string;
  subjectAbbr: string;
  status: 'Scheduled' | 'Pending' | 'Cancelled';
  source: string;
}

export interface TeacherOption {
  teacherId: number;
  name: string;
  abbr: string | null;
  departmentId: number | null;
  /** Các môn chuyên môn của giáo viên, rỗng là chưa khai. */
  subjectIds: number[] | null;
}

export interface StudentClass { className: string; campusName: string }

export interface ViewSession extends Omit<MySession, 'status'> {
  teacherName: string | null;
  status: MySession['status'];
}

// ---- SCD-04: Tải giảng dạy, phụ trách chuyên môn của từng giáo viên (tính từ thời khóa biểu đã phát hành) ----
export interface ResponsibilityItem {
  subjectId: number;
  subjectAbbr: string;
  subjectName: string;
  classId: number;
  className: string;
  periodsPerWeek: number;
  gradeLevel: number;
}

export interface ResponsibilityTeacher {
  teacherId: number;
  teacherName: string;
  teacherAbbr: string | null;
  totalPeriods: number;
  items: ResponsibilityItem[];
}

export interface ResponsibilityList {
  semesterName: string | null;
  teachers: ResponsibilityTeacher[];
}

// ---- SCD-02: Điều chỉnh lịch dạy (BR-15) ----
export type SessionStatus = 'Scheduled' | 'Pending' | 'Cancelled';

export interface AdjustSession {
  sessionId: number;
  date: string;
  periodSlotId: number;
  subjectId: number;
  subjectName: string;
  subjectAbbr: string;
  teacherId: number | null;
  teacherName: string | null;
  teacherAbbr: string | null;
  status: SessionStatus;
  source: 'Generated' | 'Manual';
  /** Tiết bị khóa (mục 6.2): ngày đã qua hoặc đã có điểm danh — không đổi giáo viên, không hủy. */
  locked: boolean;
  isMakeUp: boolean;
  changeNote: string | null;
  /** Tiết Chờ xử lý của khai báo vắng tổ trưởng chưa gửi duyệt (BR-16): hiệu phó chưa xử lý được. */
  awaitingHead: boolean;
}

export interface AdjustWeek {
  classId: number;
  className: string;
  campusId: number;
  from: string;
  to: string;
  canManage: boolean;
  sessions: AdjustSession[];
  /** sessionOfDay: null = nghỉ cả ngày, Morning/Afternoon = nghỉ một buổi. */
  holidays: { date: string; reason: string | null; sessionOfDay?: 'Morning' | 'Afternoon' | null }[];
}

export interface TeacherAvailability {
  teacherId: number;
  name: string;
  abbr: string | null;
  campusName: string;
  busy: boolean;
  busyNote: string | null;
  absent: boolean;
  /** Số tiết Đã xếp lịch của giáo viên trong ngày của tiết, để tránh dồn tiết cho một người. */
  daySessionCount: number;
  /** Các môn chuyên môn của giáo viên, rỗng là chưa khai. */
  subjectIds: number[];
}

export interface MakeUpBody {
  classId: number;
  date: string;
  periodSlotId: number;
  subjectId: number;
  teacherId: number;
}

export interface AdjustResult {
  sessionId: number;
  notifiedCount: number;
}

// ---- SCD-03: Đơn nghỉ của giáo viên (BR-16) ----
/** Một đơn nghỉ: giáo viên gửi, Hiệu trưởng duyệt, tổ trưởng xếp người dạy thay cho từng tiết của đơn đã duyệt. */
export interface Absence {
  absenceId: number;
  teacherId: number;
  teacherName: string;
  teacherAbbr: string | null;
  departmentName: string | null;
  fromDate: string;
  toDate: string;
  /** Rỗng nghĩa là nghỉ cả ngày. */
  slotIds: number[];
  /** "Cả ngày", "Buổi sáng", "Tiết 2, 3 chiều"… (cùng cách ghi với đơn xin nghỉ của học sinh). */
  scopeLabel: string;
  reason: string | null;
  createdAt: string;
  /** Requested: chờ Hiệu trưởng duyệt; Approved; Rejected (kèm rejectReason); Withdrawn: giáo viên đã rút. */
  status: 'Requested' | 'Approved' | 'Rejected' | 'Withdrawn';
  decidedByName: string | null;
  decidedAt: string | null;
  rejectReason: string | null;
  /** Tiết Chờ xử lý chưa kết thúc, tiết đã xử lý và tiết Chờ xử lý đã kết thúc mà không ai xử lý (bỏ lỡ). */
  pendingCount: number;
  handledCount: number;
  missedCount: number;
  /** Các ngày nghỉ đã qua: chỉ để tra cứu. */
  isPast: boolean;
  /** Hiệu trưởng duyệt hoặc từ chối được; giáo viên rút được. */
  canDecide: boolean;
  canWithdraw: boolean;
}

export interface SubmitLeaveBody {
  fromDate: string;
  toDate: string;
  slotIds?: number[];
  reason: string;
}

export interface AbsenceState {
  absenceId: number;
  status: Absence['status'];
  /** Số tiết chuyển sang Chờ xử lý khi duyệt. */
  pendingCount: number;
}

export interface PendingSession {
  sessionId: number;
  date: string;
  periodSlotId: number;
  sessionOfDay: 'Morning' | 'Afternoon';
  periodNo: number;
  startTime: string;
  endTime: string;
  classId: number;
  className: string;
  subjectId: number;
  subjectName: string;
  subjectAbbr: string;
  absenceId: number | null;
  absentTeacherName: string | null;
  note: string | null;
  campusName: string;
  /** Đơn nghỉ chứa tiết: lý do và khoảng ngày, để người xử lý biết bối cảnh. */
  absenceReason: string | null;
  absenceFrom: string | null;
  absenceTo: string | null;
  /** Tiết của đơn nghỉ mà tổ có tổ trưởng: tổ trưởng xử lý, hiệu phó chỉ xem. */
  awaitingHead: boolean;
}

/** Một tiết của đơn nghỉ theo tình trạng hiện tại, kể cả khi đã xử lý hay đã qua. */
export interface AbsenceSession {
  sessionId: number;
  date: string;
  sessionOfDay: 'Morning' | 'Afternoon';
  periodNo: number;
  startTime: string;
  endTime: string;
  className: string;
  subjectName: string;
  campusName: string;
  /** Pending: còn chờ; Scheduled: có người dạy; Cancelled: đã hủy. */
  status: 'Pending' | 'Scheduled' | 'Cancelled';
  /** Người đang dạy tiết, chỉ có khi Scheduled. */
  teacherName: string | null;
  /** Tiết đã kết thúc; Pending mà đã kết thúc là tiết bỏ lỡ. */
  ended: boolean;
}

export type ResolveAction = 'Substitute' | 'Cancel';

export interface ResolveBody {
  action: ResolveAction;
  teacherId?: number;
}
