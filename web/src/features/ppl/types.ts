import type { ImportError, SkippedRow } from '@/shared/components/ImportErrorPanel';

export interface Staff {
  staffId: number;
  personCode: string;
  fullName: string;
  dateOfBirth: string | null;
  nationalId: string | null;
  gender: string | null;
  phoneNumber: string | null;
  email: string | null;
  primaryCampusId: number;
  primaryCampusName: string;
  departmentId: number | null;
  departmentName: string | null;
  teacherAbbr: string | null;
  position: string | null;
  isActive: boolean;
  accountId: number | null;
  accountType: string | null;
  accountStatus: string | null;
  /** Bằng cấp cao nhất: College, Bachelor, Master hoặc Doctor. */
  qualification: string | null;
  /** Chuyên môn giảng dạy: các môn cán bộ dạy được, theo tên môn. */
  specializations: { subjectId: number; name: string }[];
  /** Nơi đào tạo và năm tốt nghiệp của bằng cấp cao nhất. */
  graduatedFrom: string | null;
  graduationYear: number | null;
  hireDate: string | null;
}

/** Bằng cấp cao nhất của cán bộ (lưu mã tiếng Anh). */
export const QUALIFICATIONS = [
  { value: 'College', label: 'Cao đẳng' }, { value: 'Bachelor', label: 'Đại học' },
  { value: 'Master', label: 'Thạc sĩ' }, { value: 'Doctor', label: 'Tiến sĩ' },
];

export interface Student {
  studentId: number;
  personCode: string;
  fullName: string;
  dateOfBirth: string | null;
  nationalId: string;
  gender: string | null;
  phoneNumber: string | null;
  address: string | null;
  status: 'Studying' | 'Transferred' | 'Graduated';
  note: string | null;
  campusId: number | null;
  campusName: string | null;
  classId: number | null;
  className: string | null;
  guardianName: string | null;
  guardianPhone: string | null;
  /** Học sinh chưa có lớp: khối và phân hiệu đang chờ Hiệu phó xếp lớp. */
  pendingGradeLevel: number | null;
  pendingCampusId: number | null;
  pendingCampusName: string | null;
  /** Điểm khảo sát đầu vào (tổng Toán, Tiếng Việt, Tiếng Anh, 0–30), tham khảo khi chia lớp. */
  entranceScore: number | null;
}

/** Hồ sơ một học sinh, chỉ xem (PPL-02, 4.3.12). */
export interface StudentDetail {
  studentId: number;
  personCode: string;
  fullName: string;
  dateOfBirth: string | null;
  nationalId: string | null;
  gender: string | null;
  phoneNumber: string | null;
  address: string | null;
  status: Student['status'];
  note: string | null;
  admissionDate: string | null;
  leftDate: string | null;
  classId: number | null;
  className: string | null;
  campusName: string | null;
  guardian: StudentGuardian | null;
  enrollments: StudentEnrollment[];
  pendingGradeLevel: number | null;
  pendingCampusName: string | null;
  entranceScore: number | null;
}

export interface StudentGuardian {
  parentId: number;
  personCode: string;
  fullName: string;
  relationship: string | null;
  phoneNumber: string | null;
  email: string | null;
}

export interface StudentEnrollment {
  enrollmentId: number;
  academicYearName: string;
  classId: number;
  className: string;
  campusName: string;
  startDate: string;
  /** Ngày kết thúc thực tế: để trống ở lượt xếp lớp nghĩa là hết năm học. */
  endDate: string;
  reason: string | null;
  isCurrent: boolean;
}

export interface Guardian {
  parentId: number;
  personCode: string;
  fullName: string;
  phoneNumber: string | null;
  email: string | null;
  address: string | null;
  childCount: number;
  childrenSummary: string | null;
  gender: string | null;
  accountId: number | null;
  accountStatus: string | null;
}

export interface GuardianChild {
  studentId: number;
  personCode: string;
  fullName: string;
  className: string | null;
  campusName: string | null;
  studentStatus: string;
  relationship: string | null;
  isPrimary: boolean;
}

export interface ChangeGuardianBody {
  existingParentId?: number;
  newGuardian?: { fullName: string; phoneNumber: string; email?: string; address?: string };
  relationship?: string;
}

export interface Paged<T> {
  items: T[];
  total: number;
}

export interface StaffImportResult {
  accepted: boolean;
  created: number;
  skipped: SkippedRow[];
  errors: ImportError[];
  totalErrors: number;
}

export interface StudentImportWarning {
  row: number;
  fullName: string;
  message: string;
  personCode: string | null;
}

export interface StudentImportResult {
  accepted: boolean;
  students: number;
  enrollments: number;
  parents: number;
  skipped: SkippedRow[];
  errors: ImportError[];
  totalErrors: number;
  /** Cảnh báo không chặn: dòng vẫn được nhập nhưng nên kiểm tra lại. */
  warnings?: StudentImportWarning[];
}

export type ResponsibilityKind = 'campus' | 'department' | 'homeroom';

export interface ResponsibilityRow {
  kind: ResponsibilityKind;
  targetId: number;
  targetName: string;
  targetGroup: string | null;
  recordId: number | null;
  staffId: number | null;
  staffName: string | null;
  startDate: string | null;
  /** Người đã được xếp nhưng chưa tới ngày hiệu lực. */
  nextStaffName: string | null;
  nextStartDate: string | null;
  staffCode: string | null;
  endDate: string | null;
  /** Người giữ gần nhất đã kết thúc, khi đích không còn ai đảm nhiệm. */
  endedStaffName: string | null;
  endedDate: string | null;
  /** Giờ người đang giữ nhận trách nhiệm (thời điểm tạo bản ghi). */
  startedAt?: string | null;
  targetCode: string | null;
  nextStaffId: number | null;
  /** Bản ghi của lịch hẹn chưa bắt đầu, dùng để hủy lịch hẹn. */
  nextRecordId: number | null;
}

export interface ResponsibilityHistoryRow {
  recordId: number;
  staffId: number;
  staffName: string;
  startDate: string;
  endDate: string | null;
  isEffective: boolean;
  /** Thời điểm bản ghi được tạo (giờ nhận trách nhiệm khi nhận ngay). */
  assignedAt: string;
  /** Giờ mất quyền, khi thay người hoặc kết thúc có hiệu lực ngay. */
  endedAt: string | null;
}

/** Hồ sơ một cán bộ, chỉ xem (PPL-01, 4.3.2). */
export interface StaffDetail {
  profile: Staff;
  address: string | null;
  hireDate: string | null;
  responsibilities: StaffResponsibility[];
  teaching: StaffTeaching[];
}

export interface StaffResponsibility {
  kind: ResponsibilityKind;
  targetName: string;
  targetGroup: string | null;
  startDate: string;
  endDate: string | null;
  isCurrent: boolean;
}

export interface StaffTeaching {
  classId: number;
  className: string;
  campusName: string;
  subjectId: number;
  subjectName: string;
  periodsPerWeek: number;
}
