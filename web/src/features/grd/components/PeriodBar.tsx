import { Segmented, Select } from 'antd';
import { termLabel } from '../labels';
import type { Period } from '../usePeriod';

/** Chọn kỳ dạng nút bấm, dùng chung cho các màn điểm: Học kỳ I · Học kỳ II, thêm Cả năm khi màn có kết quả cả năm. */
export function TermSwitch({ value, onChange, withYear = false }: { value: number; onChange: (term: number) => void; withYear?: boolean }) {
  return (
    <Segmented
      value={value} onChange={(v) => onChange(Number(v))} aria-label="Kỳ"
      options={(withYear ? [1, 2, 3] : [1, 2]).map((t) => ({ value: t, label: termLabel(t) }))}
    />
  );
}

/** Chọn năm học và (tùy màn) học kỳ của năm đó; các màn điểm đều bắt đầu từ đây. */
export function PeriodBar({ period, withSemester = true }: { period: Period; withSemester?: boolean }) {
  const semesters = period.year?.semesters ?? [];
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
      {withSemester && period.semester && (
        <TermSwitch
          value={period.semester.semesterNo}
          onChange={(no) => { const s = semesters.find((x) => x.semesterNo === no); if (s) period.setSemester(s.semesterId); }}
        />
      )}
    </>
  );
}
