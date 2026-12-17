import { useQuery } from '@tanstack/react-query';
import dayjs from 'dayjs';
import { useMemo, useState } from 'react';
import { schApi } from '@/features/sch/api';
import { semesterAt } from '@/features/sch/semester';

/**
 * Năm học và học kỳ đang xem ở các màn điểm: mặc định năm hiện hành, học kỳ đang diễn ra (hết học kỳ II thì học kỳ II).
 * Người dùng đổi được; chưa chọn thì dùng giá trị mặc định.
 */
export function usePeriod() {
  const years = useQuery({ queryKey: ['sch', 'years'], queryFn: schApi.years.list });
  const [pickedYear, setPickedYear] = useState<number>();
  const [pickedSemester, setPickedSemester] = useState<number>();

  const year = useMemo(
    () => years.data?.find((y) => y.academicYearId === pickedYear) ?? years.data?.find((y) => y.isCurrent) ?? years.data?.[0],
    [years.data, pickedYear],
  );
  const semester = useMemo(() => {
    if (!year) return undefined;
    const picked = year.semesters.find((s) => s.semesterId === pickedSemester);
    if (picked) return picked;
    return semesterAt(year, dayjs()) ?? [...year.semesters].reverse().find((s) => !dayjs().isBefore(dayjs(s.startDate))) ?? year.semesters[0];
  }, [year, pickedSemester]);

  return {
    years: years.data ?? [],
    loading: years.isLoading,
    year,
    semester,
    setYear: (id: number) => { setPickedYear(id); setPickedSemester(undefined); },
    setSemester: setPickedSemester,
  };
}
export type Period = ReturnType<typeof usePeriod>;
