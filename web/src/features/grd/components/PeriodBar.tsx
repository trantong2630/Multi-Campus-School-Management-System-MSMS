import { Select } from 'antd';
import type { Period } from '../usePeriod';

/** Chọn năm học và (tùy màn) học kỳ; các màn điểm đều bắt đầu từ đây. */
export function PeriodBar({ period, withSemester = true }: { period: Period; withSemester?: boolean }) {
  return (
    <>
      <Select
        value={period.year?.academicYearId}
        onChange={period.setYear}
        loading={period.loading}
        style={{ minWidth: 150 }}
        aria-label="Năm học"
        options={period.years.map((y) => ({ value: y.academicYearId, label: `Năm học ${y.name}` }))}
      />
      {withSemester && (
        <Select
          value={period.semester?.semesterId}
          onChange={period.setSemester}
          style={{ minWidth: 130 }}
          aria-label="Học kỳ"
          options={(period.year?.semesters ?? []).map((s) => ({ value: s.semesterId, label: s.name }))}
        />
      )}
    </>
  );
}
