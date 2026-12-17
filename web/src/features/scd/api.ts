import { apiClient } from '@/app/apiClient';
import type {
  Absence, AbsenceState, AdjustResult, AdjustWeek, CampusOption, DaySchedule, DraftOptions,
  AbsenceSession, GridClass, MakeUpBody, MySession, PendingSession, PublishPreview, PublishResult, ResolveBody, ResponsibilityList, SubmitLeaveBody, TeacherAvailability, TeacherOption,
  StudentClass, TimetableImportResult, TimetableVersion, VersionGrid, ViewSession,
} from './types';

export const scdApi = {
  campuses: () => apiClient.get<CampusOption[]>('/scd/timetable/campuses').then((r) => r.data),
  versions: (campusId: number, semesterId: number) =>
    apiClient.get<TimetableVersion[]>('/scd/timetable/versions', { params: { campusId, semesterId } }).then((r) => r.data),
  versionGrid: (id: number) => apiClient.get<VersionGrid>(`/scd/timetable/versions/${id}`).then((r) => r.data),
  preview: (id: number, effectiveDate?: string) =>
    apiClient.get<PublishPreview>(`/scd/timetable/versions/${id}/preview`, { params: { effectiveDate } }).then((r) => r.data),
  publish: (id: number, confirmWarnings: boolean, effectiveDate?: string) =>
    apiClient.post<PublishResult>(`/scd/timetable/versions/${id}/publish`, { confirmWarnings, effectiveDate }).then((r) => r.data),
  draftOptions: (campusId: number) =>
    apiClient.get<DraftOptions>('/scd/timetable/draft-options', { params: { campusId } }).then((r) => r.data),
  moveEntry: (id: number, body: { classId: number; fromDayOfWeek: number; fromPeriodSlotId: number; toDayOfWeek: number; toPeriodSlotId: number }) =>
    apiClient.post<VersionGrid>(`/scd/timetable/versions/${id}/entries/move`, body).then((r) => r.data),
  addEntry: (id: number, body: { classId: number; dayOfWeek: number; periodSlotId: number; subjectId: number; teacherId: number }) =>
    apiClient.post<VersionGrid>(`/scd/timetable/versions/${id}/entries`, body).then((r) => r.data),
  changeEntryTeacher: (id: number, body: { classId: number; dayOfWeek: number; periodSlotId: number; teacherId: number }) =>
    apiClient.put<VersionGrid>(`/scd/timetable/versions/${id}/entries/teacher`, body).then((r) => r.data),
  removeEntry: (id: number, params: { classId: number; dayOfWeek: number; periodSlotId: number }) =>
    apiClient.delete<VersionGrid>(`/scd/timetable/versions/${id}/entries`, { params }).then((r) => r.data),
  resetDraft: (id: number) => apiClient.post<VersionGrid>(`/scd/timetable/versions/${id}/reset`).then((r) => r.data),
  deleteDraft: (id: number) => apiClient.delete(`/scd/timetable/versions/${id}`),
  draftClasses: (campusId: number, semesterId: number) =>
    apiClient.get<GridClass[]>('/scd/timetable/draft-classes', { params: { campusId, semesterId } }).then((r) => r.data),
  createDraft: (body: { campusId: number; semesterId: number; classIds: number[]; copyPublished: boolean }) =>
    apiClient.post<TimetableImportResult>('/scd/timetable/versions', body).then((r) => r.data),
  import: (file: File) => {
    const fd = new FormData();
    fd.append('file', file);
    return apiClient.post<TimetableImportResult>('/scd/timetable/import', fd).then((r) => r.data);
  },
  day: (campusId: number, date: string) =>
    apiClient.get<DaySchedule>('/scd/schedule/day', { params: { campusId, date } }).then((r) => r.data),
  mine: (from: string, to: string) =>
    apiClient.get<MySession[]>('/scd/schedule/mine', { params: { from, to } }).then((r) => r.data),
  classes: (campusId: number) => apiClient.get<GridClass[]>('/scd/schedule/classes', { params: { campusId } }).then((r) => r.data),
  teachers: (campusId: number) => apiClient.get<TeacherOption[]>('/scd/schedule/teachers', { params: { campusId } }).then((r) => r.data),
  byClass: (classId: number, from: string, to: string) =>
    apiClient.get<ViewSession[]>('/scd/schedule/class', { params: { classId, from, to } }).then((r) => r.data),
  studentWeek: (from: string, to: string) =>
    apiClient.get<ViewSession[]>('/scd/schedule/student', { params: { from, to } }).then((r) => r.data),
  childWeek: (studentId: number, from: string, to: string) =>
    apiClient.get<ViewSession[]>('/scd/schedule/child', { params: { studentId, from, to } }).then((r) => r.data),
  studentClass: (date: string) =>
    apiClient.get<StudentClass | null>('/scd/schedule/student/class', { params: { date } }).then((r) => r.data),
  childClass: (studentId: number, date: string) =>
    apiClient.get<StudentClass | null>('/scd/schedule/child/class', { params: { studentId, date } }).then((r) => r.data),
  responsibilities: (campusId?: number, subjectId?: number) =>
    apiClient.get<ResponsibilityList>('/scd/responsibilities', { params: { campusId, subjectId } }).then((r) => r.data),
  byTeacher: (teacherId: number, from: string, to: string) =>
    apiClient.get<ViewSession[]>('/scd/schedule/teacher', { params: { teacherId, from, to } }).then((r) => r.data),
  departmentTeacherWeek: (teacherId: number, from: string, to: string) =>
    apiClient.get<ViewSession[]>('/scd/schedule/department/teacher', { params: { teacherId, from, to } }).then((r) => r.data),

  // ---- SCD-02: điều chỉnh lịch dạy ----
  adjustWeek: (classId: number, weekStart: string) =>
    apiClient.get<AdjustWeek>('/scd/adjust/week', { params: { classId, weekStart } }).then((r) => r.data),
  adjustTeachers: (date: string, periodSlotId: number, excludeSessionId?: number) =>
    apiClient.get<TeacherAvailability[]>('/scd/adjust/teachers', { params: { date, periodSlotId, excludeSessionId } }).then((r) => r.data),
  changeSessionTeacher: (sessionId: number, teacherId: number) =>
    apiClient.put<AdjustResult>(`/scd/adjust/sessions/${sessionId}/teacher`, { teacherId }).then((r) => r.data),
  cancelSession: (sessionId: number) =>
    apiClient.post<AdjustResult>(`/scd/adjust/sessions/${sessionId}/cancel`).then((r) => r.data),
  addMakeUp: (body: MakeUpBody) => apiClient.post<AdjustResult>('/scd/adjust/makeup', body).then((r) => r.data),

  // ---- SCD-03: đơn nghỉ của giáo viên ----
  /** Đơn nghỉ theo phân hiệu (Hiệu trưởng, Hiệu phó): các tiết ảnh hưởng tính ở phân hiệu đó. */
  absences: (campusId: number) => apiClient.get<Absence[]>('/scd/absences', { params: { campusId } }).then((r) => r.data),
  pending: (campusId: number, params: { from?: string; to?: string; classId?: number }) =>
    apiClient.get<PendingSession[]>('/scd/absences/pending', { params: { campusId, ...params } }).then((r) => r.data),
  absenceSessions: (id: number, campusId: number) =>
    apiClient.get<AbsenceSession[]>(`/scd/absences/${id}/sessions`, { params: { campusId } }).then((r) => r.data),
  pendingSuggestions: (sessionId: number) =>
    apiClient.get<TeacherAvailability[]>(`/scd/absences/pending/${sessionId}/suggestions`).then((r) => r.data),
  resolvePending: (sessionId: number, body: ResolveBody) =>
    apiClient.post<AdjustResult>(`/scd/absences/pending/${sessionId}/resolve`, body).then((r) => r.data),

  // Giáo viên: đơn của mình
  myAbsences: () => apiClient.get<Absence[]>('/scd/absences/mine').then((r) => r.data),
  submitLeave: (body: SubmitLeaveBody) => apiClient.post<AbsenceState>('/scd/absences/mine', body).then((r) => r.data),
  withdrawLeave: (id: number) => apiClient.post<AbsenceState>(`/scd/absences/mine/${id}/withdraw`).then((r) => r.data),
  requestSessions: (id: number) => apiClient.get<AbsenceSession[]>(`/scd/absences/requests/${id}/sessions`).then((r) => r.data),

  // Hiệu trưởng: duyệt đơn
  leaveRequests: () => apiClient.get<Absence[]>('/scd/absences/requests').then((r) => r.data),
  approveLeave: (id: number) => apiClient.post<AbsenceState>(`/scd/absences/requests/${id}/approve`).then((r) => r.data),
  rejectLeave: (id: number, reason: string) => apiClient.post<AbsenceState>(`/scd/absences/requests/${id}/reject`, { reason }).then((r) => r.data),

  // Tổ trưởng: xếp người dạy thay hoặc hủy từng tiết của đơn đã duyệt
  departmentTeachers: () => apiClient.get<TeacherOption[]>('/scd/absences/department/teachers').then((r) => r.data),
  departmentAbsences: () => apiClient.get<Absence[]>('/scd/absences/department').then((r) => r.data),
  departmentAbsenceSessions: (id: number) =>
    apiClient.get<AbsenceSession[]>(`/scd/absences/department/${id}/sessions`).then((r) => r.data),
  departmentPending: () => apiClient.get<PendingSession[]>('/scd/absences/department/pending').then((r) => r.data),
  departmentSuggestions: (sessionId: number) =>
    apiClient.get<TeacherAvailability[]>(`/scd/absences/department/pending/${sessionId}/suggestions`).then((r) => r.data),
  resolveDepartmentPending: (sessionId: number, body: ResolveBody) =>
    apiClient.post<AdjustResult>(`/scd/absences/department/pending/${sessionId}/resolve`, body).then((r) => r.data),
};
