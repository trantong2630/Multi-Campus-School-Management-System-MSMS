import { apiClient } from '@/app/apiClient';
import type {
  ClassProgress, ClassSummary, FinalScoreImportResult, Gradebook, GradebookCellInput, GradebookOption, StudentYearResult, YearResultRow, YearStatus,
} from './types';

const get = <T>(url: string, params?: object) => apiClient.get<T>(url, { params }).then((r) => r.data);
const post = <T>(url: string, body?: object, params?: object) => apiClient.post<T>(url, body, { params }).then((r) => r.data);
const put = <T>(url: string, body?: object) => apiClient.put<T>(url, body).then((r) => r.data);

export const grdApi = {
  gradebooks: (semesterId: number) => get<GradebookOption[]>('/grd/gradebooks', { semesterId }),
  gradebook: (classId: number, subjectId: number, semesterId: number) => get<Gradebook>('/grd/gradebook', { classId, subjectId, semesterId }),
  saveGradebook: (b: { classId: number; subjectId: number; semesterId: number; cells: GradebookCellInput[] }) => put<Gradebook>('/grd/gradebook', b),
  unlock: (b: { classId: number; subjectId: number; semesterId: number; until: string; reason: string }) => post<Gradebook>('/grd/gradebook/unlock', b),

  classes: (yearId: number) => get<ClassProgress[]>('/grd/classes', { yearId }),
  summary: (classId: number, term: number) => get<ClassSummary>(`/grd/classes/${classId}/summary`, { term }),
  saveConduct: (classId: number, b: { term: number; items: { studentId: number; level: string | null; comment: string | null }[] }) =>
    put<ClassSummary>(`/grd/classes/${classId}/conduct`, b),
  closeClass: (classId: number, term: number) => post<ClassSummary>(`/grd/classes/${classId}/close`, undefined, { term }),
  reopenClass: (classId: number, term: number) => post<ClassSummary>(`/grd/classes/${classId}/reopen`, undefined, { term }),

  yearStatus: (yearId: number) => get<YearStatus>(`/grd/years/${yearId}/status`),
  yearResults: (yearId: number, params: { classId?: number; filter?: string }) => get<YearResultRow[]>(`/grd/years/${yearId}/results`, params),
  approveYear: (yearId: number) => post<YearStatus>(`/grd/years/${yearId}/approve`),
  cancelYear: (yearId: number) => post<YearStatus>(`/grd/years/${yearId}/cancel-approval`),
  saveRetest: (yearId: number, b: { studentId: number; items: { subjectId: number; value: number | null; passed: boolean | null }[] }) =>
    put<YearResultRow>(`/grd/years/${yearId}/retest`, b),
  saveSummerConduct: (yearId: number, b: { studentId: number; passed: boolean | null }) => put<YearResultRow>(`/grd/years/${yearId}/summer-conduct`, b),
  approveSummer: (yearId: number) => post<YearStatus>(`/grd/years/${yearId}/approve-summer`),

  importFinal: (file: File) => {
    const fd = new FormData();
    fd.append('file', file);
    return apiClient.post<FinalScoreImportResult>('/grd/final-scores/import', fd).then((r) => r.data);
  },
  studentResults: (studentId: number) => get<StudentYearResult[]>(`/grd/students/${studentId}/results`),
};
