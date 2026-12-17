import { apiClient } from '@/app/apiClient';
import type {
  ClassOption, ClassSummary, ConductSheet, Gradebook, GradebookCellInput, GradebookImport, GradebookOption, GradeWindowBoard, GradeWindowClass,
  PupilReport, StudentYearResult, YearResultRow, YearReview,
} from './types';

const get = <T>(url: string, params?: object) => apiClient.get<T>(url, { params }).then((r) => r.data);
const post = <T>(url: string, body?: object, params?: object) => apiClient.post<T>(url, body, { params }).then((r) => r.data);
const put = <T>(url: string, body?: object) => apiClient.put<T>(url, body).then((r) => r.data);
const del = <T>(url: string) => apiClient.delete<T>(url).then((r) => r.data);

export interface BookKey { classId: number; subjectId: number; semesterId: number }

export const grdApi = {
  // Sổ điểm
  gradebooks: (semesterId: number) => get<GradebookOption[]>('/grd/gradebooks', { semesterId }),
  gradebook: (k: BookKey) => get<Gradebook>('/grd/gradebook', k),
  saveGradebook: (b: BookKey & { cells: GradebookCellInput[] }) => put<Gradebook>('/grd/gradebook', b),
  unlock: (b: BookKey & { until: string; reason: string }) => post<Gradebook>('/grd/gradebook/unlock', b),
  /** Đọc file Excel của sổ: trả các ô thay đổi, chưa lưu. Tải file của sổ qua downloadFile('/grd/gradebook/excel', key). */
  readGradebookFile: (k: BookKey, file: File) => {
    const fd = new FormData();
    fd.append('file', file);
    return apiClient.post<GradebookImport>('/grd/gradebook/excel', fd, { params: k }).then((r) => r.data);
  },

  // Rèn luyện, Kết quả học tập
  classes: (yearId: number) => get<ClassOption[]>('/grd/classes', { yearId }),
  summary: (classId: number, term: number) => get<ClassSummary>(`/grd/classes/${classId}/summary`, { term }),
  conduct: (classId: number, term: number) => get<ConductSheet>(`/grd/classes/${classId}/conduct`, { term }),
  saveConduct: (classId: number, b: { term: number; items: { studentId: number; level: string | null; comment: string | null }[] }) =>
    put<ConductSheet>(`/grd/classes/${classId}/conduct`, b),

  // Xét duyệt cuối năm
  review: (yearId: number) => get<YearReview>(`/grd/years/${yearId}/review`),
  approveYear: (yearId: number) => post<YearReview>(`/grd/years/${yearId}/approve`),
  cancelYear: (yearId: number) => post<YearReview>(`/grd/years/${yearId}/cancel-approval`),
  approveSummer: (yearId: number) => post<YearReview>(`/grd/years/${yearId}/approve-summer`),
  saveRetest: (yearId: number, b: { studentId: number; items: { subjectId: number; value: number | null; passed: boolean | null }[] }) =>
    put<YearResultRow>(`/grd/years/${yearId}/retest`, b),
  saveSummerConduct: (yearId: number, b: { studentId: number; passed: boolean | null }) => put<YearResultRow>(`/grd/years/${yearId}/summer-conduct`, b),

  studentResults: (studentId: number) => get<StudentYearResult[]>(`/grd/students/${studentId}/results`),

  /** Kết quả học tập của em: học sinh bỏ trống studentId, phụ huynh truyền mã của con; bỏ trống yearId là năm hiện tại. */
  pupilReport: (p: { studentId?: number; yearId?: number }) => get<PupilReport>('/grd/pupil-report', p),

  // Thời hạn nhập điểm: hạn chung của học kỳ đặt qua schApi.years.setGradeWindow.
  gradeWindows: (yearId: number) => get<GradeWindowBoard>('/grd/grade-windows', { yearId }),
  gradeWindowBooks: (semesterId: number) => get<GradeWindowClass[]>('/grd/grade-windows/gradebooks', { semesterId }),
  openGradebook: (b: BookKey & { until: string; reason: string }) => post<GradeWindowBoard>('/grd/grade-windows/unlocks', b),
  closeGradebook: (unlockId: number) => del<GradeWindowBoard>(`/grd/grade-windows/unlocks/${unlockId}`),
};
