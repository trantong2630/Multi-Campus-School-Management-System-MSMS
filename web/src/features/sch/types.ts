export interface SchoolProfile {
  name: string | null;
  address: string | null;
  phoneNumber: string | null;
  email: string | null;
  website: string | null;
  hasLogo: boolean;
  logoVersion: number | null;
}

export interface Campus {
  campusId: number;
  code: string;
  name: string;
  address: string | null;
  phoneNumber: string | null;
  isActive: boolean;
  activeClassCount: number;
}

export interface Department {
  departmentId: number;
  name: string;
  description: string | null;
  isActive: boolean;
  subjectCount: number;
}

export interface Subject {
  subjectId: number;
  departmentId: number;
  departmentName: string;
  name: string;
  abbreviation: string;
  isActive: boolean;
  /** Score: môn tính điểm; Comment: môn nhận xét Đạt / Chưa đạt (TT22). */
  assessmentType: 'Score' | 'Comment';
  /** Số cột điểm thường xuyên mỗi học kỳ (2–4), chỉ có nghĩa với môn tính điểm. */
  regularScoreCount: number;
}

export interface Semester {
  semesterId: number;
  semesterNo: number;
  name: string;
  startDate: string;
  endDate: string;
  /** Hạn nhập điểm của học kỳ; trống là mặc định theo ngày đầu và cuối học kỳ. */
  gradeEntryFrom: string | null;
  gradeEntryUntil: string | null;
}

export interface AcademicYear {
  academicYearId: number;
  name: string;
  startDate: string;
  endDate: string;
  isCurrent: boolean;
  semesters: Semester[];
  /** Ngày kết thúc muộn nhất của học kỳ 1 và 2, do backend tính (SemesterRules). */
  semester1LatestEnd: string;
  semester2LatestEnd: string;
  /** Hiệu trưởng đã duyệt kết quả năm học: sổ điểm khóa hẳn. */
  resultsApprovedAt: string | null;
}

export interface Holiday {
  holidayId: number;
  academicYearId: number;
  campusId: number | null;
  campusName: string | null;
  holidayDate: string;
  reason: string | null;
  /** Buổi nghỉ: null = cả ngày, Morning = nghỉ sáng, Afternoon = nghỉ chiều. */
  sessionOfDay?: 'Morning' | 'Afternoon' | null;
  /** Chỉ có khi vừa khai: số tiết chưa khóa đã bị hủy theo ngày nghỉ này. */
  cancelledSessions: number;
}

/** Số tiết sẽ bị hủy nếu khai ngày nghỉ (xem trước khi lưu). */
export interface HolidayImpact {
  sessions: number;
}

export interface HolidayRangeResult {
  created: number;
  skippedExisting: number;
  skippedSundays: number;
  cancelledSessions: number;
  /** Ngày đã nghỉ một buổi, nay khai thêm buổi kia hoặc cả ngày nên thành nghỉ cả ngày. */
  extendedToFullDay: number;
}

export interface PeriodSlot {
  periodSlotId: number;
  sessionOfDay: 'Morning' | 'Afternoon';
  periodNo: number;
  startTime: string;
  endTime: string;
  isActive: boolean;
}

export interface SchoolClass {
  classId: number;
  campusId: number;
  campusName: string;
  academicYearId: number;
  academicYearName: string;
  name: string;
  gradeLevel: number;
  isActive: boolean;
  studentCount: number;
  homeroomName: string | null;
}

export interface RosterItem {
  enrollmentId: number;
  studentId: number;
  personCode: string;
  fullName: string;
  dateOfBirth: string | null;
  gender: string | null;
  startDate: string;
  endDate: string | null;
  reason: string | null;
}

export interface Roster {
  classId: number;
  className: string;
  date: string;
  students: RosterItem[];
}

export interface StudentCandidate {
  studentId: number;
  personCode: string;
  fullName: string;
  dateOfBirth: string | null;
  gender: string | null;
  /** Khối đang chờ xếp lớp và điểm khảo sát đầu vào (nếu có). */
  pendingGradeLevel?: number | null;
  entranceScore?: number | null;
}

/** Một lớp trong đề xuất chia tự động: sĩ số hiện có, số nam, nữ sau khi chia và các em được thêm vào. */
export interface PlacementPupil {
  studentId: number;
  personCode: string;
  fullName: string;
  gender: string | null;
  entranceScore: number | null;
  retained: boolean;
}

export interface PlacementClass {
  classId: number;
  className: string;
  existing: number;
  male: number;
  female: number;
  added: PlacementPupil[];
}

/** Một lớp trên bảng chia lớp: số liệu của học sinh đang học trong lớp (chưa tính em sắp xếp vào). */
export interface PlacementBoardClass {
  classId: number;
  className: string;
  existing: number;
  male: number;
  female: number;
  /** Tổng điểm khảo sát và số em có điểm, để tính điểm trung bình của lớp. */
  scoreSum: number;
  scored: number;
}

export interface WaitingCount {
  campusId: number;
  gradeLevel: number;
  count: number;
}

export interface PlacementBoard {
  classes: PlacementBoardClass[];
  waiting: PlacementPupil[];
}

export interface RolloverTarget {
  classId: number;
  name: string;
  gradeLevel: number;
  isActive: boolean;
}

export interface RolloverRow {
  sourceClassId: number;
  sourceName: string;
  campusId: number;
  campusName: string;
  gradeLevel: number;
  studentCount: number;
  alreadyEnrolled: number;
  suggestedName: string;
  suggestedGrade: number | null;
  /** Lớp năm mới nhận học sinh lên lớp (khối kế tiếp); khối 9 không có. */
  target: RolloverTarget | null;
  /** Số học sinh theo kết quả năm học đã duyệt; undecided là em chưa có kết quả (chờ xét hè hoặc chưa duyệt). */
  promoted: number;
  retained: number;
  graduated: number;
  undecided: number;
  /** Mọi học sinh của lớp đã được kết chuyển. */
  done: boolean;
}

export interface RolloverCreateResult {
  created: number;
  classes: SchoolClass[];
}

/** Học sinh còn học ở cuối năm cũ của một lớp, kèm lớp năm mới đã xếp (nếu có). */
export interface RolloverStudent {
  studentId: number;
  personCode: string;
  fullName: string;
  newClassId: number | null;
  newClassName: string | null;
  graduated: boolean;
  dateOfBirth: string | null;
  gender: string | null;
  /** Promoted / Retained / Graduated; trống là chưa có kết quả. */
  outcome: 'Promoted' | 'Retained' | 'Graduated' | null;
  /** Học sinh ở lại lớp đang chờ hiệu phó xếp vào lớp khối cũ. */
  waiting: boolean;
}

export interface RolloverMoveResult {
  promoted: number;
  retained: number;
  graduated: number;
  items: { sourceClassId: number; targetClassId: number | null; promoted: number; retained: number; graduated: number }[];
}

// ---- Thống kê cấu trúc trên màn Thiết lập (tính tại hôm nay, năm học hiện hành) ----

/** Hiệu phó: phân hiệu ngoài phạm vi phụ trách có số liệu null. */
export interface CampusStat {
  campusId: number;
  classCount: number | null;
  studentCount: number | null;
  staffCount: number | null;
  leaders: string[];
}

export interface DepartmentStat { departmentId: number; headName: string | null; teacherCount: number }
/** Theo thời khóa biểu đã phát hành của học kỳ hiện hành. */
export interface SubjectStat { subjectId: number; teacherCount: number; classCount: number }

export interface CatalogStats {
  semesterName: string | null;
  departments: DepartmentStat[];
  subjects: SubjectStat[];
  /** Chỉ School Admin nhận số; vai trò khác là null. */
  teachersWithoutDepartment: number | null;
}

export interface ClassStats {
  /** Chỉ School Admin nhận số; vai trò khác là null. */
  studentsWithoutClass: number | null;
}
