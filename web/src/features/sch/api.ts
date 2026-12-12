import { apiClient } from '@/app/apiClient';
import type { AcademicYear, Campus, CampusStat, CatalogStats, ClassStats, Department, Holiday, HolidayImpact, HolidayRangeResult, PeriodSlot, Roster, RolloverCreateResult, RolloverMoveResult, RolloverRow, PlacementBoard, PlacementClass, WaitingCount, RolloverStudent, SchoolClass, SchoolProfile, StudentCandidate, Subject } from './types';

/** Đường dẫn ảnh logo; tham số v đổi theo lần cập nhật để trình duyệt không giữ logo cũ. */
export const schoolLogoUrl = (version: number | null) => `/api/school/logo?v=${version ?? 0}`;

const get = <T>(url: string, params?: object) => apiClient.get<T>(url, { params }).then((r) => r.data);
const post = <T>(url: string, body?: object) => apiClient.post<T>(url, body).then((r) => r.data);
const put = <T = void>(url: string, body?: object) => apiClient.put<T>(url, body).then((r) => r.data);

export const schApi = {
  school: {
    get: () => get<SchoolProfile>('/school'),
    principal: () => get<{ fullName: string | null }>('/school/principal'),
    update: (b: object) => put<SchoolProfile>('/school', b),
    uploadLogo: (file: File) => {
      const fd = new FormData();
      fd.append('file', file);
      return apiClient.post<SchoolProfile>('/school/logo', fd).then((r) => r.data);
    },
    removeLogo: () => apiClient.delete<SchoolProfile>('/school/logo').then((r) => r.data),
  },
  campuses: {
    list: () => get<Campus[]>('/sch/campuses'),
    create: (b: object) => post<Campus>('/sch/campuses', b),
    update: (id: number, b: object) => put(`/sch/campuses/${id}`, b),
    setActive: (id: number, isActive: boolean) => put(`/sch/campuses/${id}/active`, { isActive }),
  },
  departments: {
    list: () => get<Department[]>('/sch/departments'),
    create: (b: object) => post<Department>('/sch/departments', b),
    update: (id: number, b: object) => put(`/sch/departments/${id}`, b),
    setActive: (id: number, isActive: boolean) => put(`/sch/departments/${id}/active`, { isActive }),
  },
  subjects: {
    list: (departmentId?: number) => get<Subject[]>('/sch/subjects', { departmentId }),
    create: (b: object) => post<Subject>('/sch/subjects', b),
    update: (id: number, b: object) => put(`/sch/subjects/${id}`, b),
    setActive: (id: number, isActive: boolean) => put(`/sch/subjects/${id}/active`, { isActive }),
  },
  years: {
    list: () => get<AcademicYear[]>('/sch/academic-years'),
    create: (b: object) => post<AcademicYear>('/sch/academic-years', b),
    update: (id: number, b: object) => put(`/sch/academic-years/${id}`, b),
    setCurrent: (id: number) => put(`/sch/academic-years/${id}/current`),
    remove: (id: number) => apiClient.delete(`/sch/academic-years/${id}`),
    setGradeWindow: (id: number, semesterId: number, b: { from: string | null; until: string | null }) => put<AcademicYear>(`/sch/academic-years/${id}/semesters/${semesterId}/grade-window`, b),
    configureSemesters: (id: number, b: object) => put<AcademicYear>(`/sch/academic-years/${id}/semesters`, b),
  },
  holidays: {
    list: (params: { yearId?: number; campusId?: number }) => get<Holiday[]>('/sch/holidays', params),
    impact: (params: { campusId?: number; date: string; endDate?: string; sessionOfDay?: string }) => get<HolidayImpact>('/sch/holidays/impact', params),
    create: (b: object) => post<Holiday>('/sch/holidays', b),
    /** Khai một đợt nghỉ từ startDate đến endDate; server bỏ qua Chủ nhật và ngày đã khai. */
    createRange: (b: object) => post<HolidayRangeResult>('/sch/holidays/range', b),
    remove: (id: number) => apiClient.delete(`/sch/holidays/${id}`),
    /** Xóa cả một đợt nghỉ trong một lần lưu. */
    removeMany: (holidayIds: number[]) => post('/sch/holidays/delete', { holidayIds }),
  },
  periodSlots: {
    list: () => get<PeriodSlot[]>('/sch/period-slots'),
    create: (b: object) => post<PeriodSlot>('/sch/period-slots', b),
    updateTimes: (id: number, b: object) => put(`/sch/period-slots/${id}`, b),
    setActive: (id: number, isActive: boolean) => put(`/sch/period-slots/${id}/active`, { isActive }),
  },
  classes: {
    list: (params: { campusId?: number; yearId?: number; includeInactive?: boolean }) => get<SchoolClass[]>('/sch/classes', params),
    create: (b: object) => post<SchoolClass>('/sch/classes', b),
    update: (id: number, b: object) => put(`/sch/classes/${id}`, b),
    setActive: (id: number, isActive: boolean) => put(`/sch/classes/${id}/active`, { isActive }),
  },
  /** Thống kê cấu trúc: School Admin, Hiệu trưởng toàn trường; Hiệu phó theo phân hiệu đang phụ trách. */
  stats: {
    campuses: () => get<CampusStat[]>('/sch/stats/campuses'),
    catalog: () => get<CatalogStats>('/sch/stats/catalog'),
    classes: () => get<ClassStats>('/sch/stats/classes'),
  },
  rollover: {
    overview: (params: { fromYearId: number; toYearId: number; campusId?: number }) => get<RolloverRow[]>('/sch/rollover', params),
    createClasses: (b: object) => post<RolloverCreateResult>('/sch/rollover/classes', b),
    move: (pairs: { sourceClassId: number; targetClassId: number | null }[]) => post<RolloverMoveResult>('/sch/rollover/move', { pairs }),
    students: (fromClassId: number, toYearId: number) => get<RolloverStudent[]>('/sch/rollover/students', { fromClassId, toYearId }),
    undo: (sourceClassId: number, toYearId: number) => post<number>('/sch/rollover/undo', { sourceClassId, toYearId }),
  },
  enrollments: {
    roster: (classId: number, date: string) => get<Roster>(`/sch/classes/${classId}/roster`, { date }),
    candidates: (yearId: number, search: string, limit?: number, gradeLevel?: number, campusId?: number, date?: string) =>
      get<StudentCandidate[]>('/sch/enrollments/candidates', { yearId, search, limit, gradeLevel, campusId, date }),
    /** Số học sinh chờ xếp lớp theo phân hiệu và khối trong phạm vi hiệu phó. */
    waitingCounts: (yearId: number) => get<WaitingCount[]>('/sch/enrollments/waiting-counts', { yearId }),
    /** Bảng chia lớp đầu năm của một khối tại một phân hiệu: các lớp (sĩ số, nam nữ, điểm) và học sinh chờ xếp lớp. */
    placementBoard: (yearId: number, campusId: number, gradeLevel: number) =>
      get<PlacementBoard>('/sch/enrollments/placement-board', { yearId, campusId, gradeLevel }),
    /** Đề xuất chia tự động học sinh chờ xếp lớp vào các lớp chọn (chưa lưu). */
    autoPlan: (b: { yearId: number; campusId: number; gradeLevel: number; classIds: number[]; balanceScore: boolean; balanceGender: boolean }) =>
      post<PlacementClass[]>('/sch/enrollments/auto-plan', b),
    applyPlan: (b: { items: { studentId: number; classId: number }[]; startDate: string }) => post<number>('/sch/enrollments/apply-plan', b),
    enrollMany: (classId: number, b: object) => post(`/sch/classes/${classId}/enrollments/bulk`, b),
    transferMany: (b: object) => post('/sch/enrollments/transfer-bulk', b),
    closeMany: (b: object) => post('/sch/enrollments/close-bulk', b),
    enroll: (classId: number, b: object) => post(`/sch/classes/${classId}/enrollments`, b),
    transfer: (id: number, b: object) => post(`/sch/enrollments/${id}/transfer`, b),
    close: (id: number, b: object) => post(`/sch/enrollments/${id}/close`, b),
  },
};
