import { useQuery } from '@tanstack/react-query';
import { schApi } from '../api';

/** Danh mục dùng ở nhiều màn hình (bộ lọc, ô chọn). Mọi màn hình lấy qua đây để dùng chung cache. */
export const useCampuses = () => useQuery({ queryKey: ['sch', 'campuses'], queryFn: schApi.campuses.list });
export const useYears = () => useQuery({ queryKey: ['sch', 'years'], queryFn: schApi.years.list });
export const useDepartments = () => useQuery({ queryKey: ['sch', 'departments'], queryFn: schApi.departments.list });
export const usePeriodSlots = () => useQuery({ queryKey: ['sch', 'slots'], queryFn: schApi.periodSlots.list });

/** Năm học hiện hành, hoặc năm đầu tiên nếu chưa đánh dấu. */
export function useCurrentYear() {
  const years = useYears();
  const current = years.data?.find((y) => y.isCurrent) ?? years.data?.[0];
  return { ...years, current };
}

/** Thống kê cấu trúc của màn Thiết lập. Cùng tiền tố ['sch'] nên sửa danh mục xong là tự làm mới. */
export const useCampusStats = () => useQuery({ queryKey: ['sch', 'stats', 'campuses'], queryFn: schApi.stats.campuses });
export const useCatalogStats = () => useQuery({ queryKey: ['sch', 'stats', 'catalog'], queryFn: schApi.stats.catalog });
export const useClassStats = () => useQuery({ queryKey: ['sch', 'stats', 'classes'], queryFn: schApi.stats.classes });

export const GRADE_LEVELS = [6, 7, 8, 9] as const;
export const GRADE_FILTER_OPTIONS = GRADE_LEVELS.map((g) => ({ value: g, label: `Khối ${g}` }));

const fold = (v: string) => v.normalize('NFD').replace(/[̀-ͯ]/g, '').replace(/đ/gi, 'd').toLowerCase();

/**
 * Phân hiệu chọn sẵn cho bộ lọc: Hiệu phó lấy phân hiệu mình phụ trách; người khác lấy phân hiệu có tên chứa "chính",
 * không có thì phân hiệu tạo đầu tiên. Bảng phân hiệu chưa có cờ "phân hiệu chính" nên tạm suy ra như vậy.
 */
export function useDefaultCampusId(ledCampusIds?: number[] | null): number | undefined {
  const campuses = useCampuses();
  const active = (campuses.data ?? []).filter((c) => c.isActive);
  if (ledCampusIds?.length) return active.find((c) => ledCampusIds.includes(c.campusId))?.campusId ?? ledCampusIds[0];
  return (active.find((c) => fold(c.name).includes('chinh'))
    ?? [...active].sort((a, b) => a.campusId - b.campusId)[0])?.campusId;
}
