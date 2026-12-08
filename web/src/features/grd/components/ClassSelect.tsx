import { useQuery } from '@tanstack/react-query';
import { Select } from 'antd';
import type { SelectProps } from 'antd';
import { useMemo, useState } from 'react';
import { grdApi } from '../api';
import { termLabel } from '../labels';
import type { ClassOption } from '../types';

/** Lớp xem được trong năm học (lớp mình chủ nhiệm lên đầu) và lớp đang chọn; dùng chung cho Rèn luyện và Kết quả học tập. */
export function useGradeClasses(yearId?: number) {
  const query = useQuery({ queryKey: ['grd', 'classes', yearId], queryFn: () => grdApi.classes(yearId!), enabled: !!yearId });
  const list = useMemo(
    () => [...(query.data ?? [])].sort((a, b) => Number(b.mine) - Number(a.mine) || a.gradeLevel - b.gradeLevel || a.className.localeCompare(b.className, 'vi')),
    [query.data],
  );
  const [picked, setPicked] = useState<number>();
  const current = list.find((c) => c.classId === picked) ?? list[0];
  return { list, current, loading: query.isLoading, setClassId: setPicked };
}
export type GradeClasses = ReturnType<typeof useGradeClasses>;

/** Một mục trong ô chọn lớp hoặc môn; group là tên nhóm trong danh sách (phân hiệu, "Lớp tôi dạy", "Chỉ xem"…). */
export interface PickItem { value: number; label: string; group?: string }

/** Gom mục theo nhóm, giữ thứ tự xuất hiện; chỉ một nhóm thì để danh sách phẳng. */
function grouped(items: PickItem[]): SelectProps['options'] {
  const groups = [...new Set(items.map((i) => i.group ?? ''))];
  const item = (i: PickItem) => ({ value: i.value, label: i.label });
  return groups.length > 1
    ? groups.map((g) => ({ label: g, title: g, options: items.filter((i) => (i.group ?? '') === g).map(item) }))
    : items.map(item);
}

/** Ô chọn dùng chung của các màn điểm (lớp, môn): chỉ ghi tên, nhóm hiện trong danh sách khi có từ hai nhóm. */
export function PickSelect({ items, value, onChange, loading, placeholder, label, width = 150, allowClear }: {
  items: PickItem[]; value?: number; onChange: (v: number | undefined) => void; loading?: boolean; placeholder: string; label: string; width?: number; allowClear?: boolean;
}) {
  return (
    <Select
      showSearch allowClear={allowClear} style={{ width }} placeholder={placeholder} value={value} onChange={onChange}
      loading={loading} optionFilterProp="label" aria-label={label} options={grouped(items)}
    />
  );
}

/** Ô chọn lớp của Rèn luyện và Kết quả học tập: nhiều phân hiệu thì gom nhóm theo phân hiệu. */
export function ClassSelect({ classes }: { classes: GradeClasses }) {
  return (
    <PickSelect
      label="Lớp" placeholder="Chọn lớp" loading={classes.loading} value={classes.current?.classId} onChange={(v) => v && classes.setClassId(v)}
      items={classes.list.map((c) => ({ value: c.classId, label: c.className, group: c.campusName }))}
    />
  );
}

/** Thẻ nhận dạng sổ hoặc lớp đang xem: kỳ, phân hiệu, chủ nhiệm, sĩ số, thêm nhãn phụ nếu có (ví dụ Chỉ xem). */
export function ClassFacts({ term, campus, homeroom, count, tag }: { term: number; campus: string; homeroom?: string | null; count: number; tag?: string }) {
  return (
    <div className="grd-facts">
      <span className="grd-fact grd-fact--term">{termLabel(term)}</span>
      <span className="grd-fact">{campus}</span>
      {homeroom && <span className="grd-fact">CN {homeroom}</span>}
      <span className="grd-fact"><strong>{count}</strong> học sinh</span>
      {tag && <span className="grd-fact grd-fact--tag">{tag}</span>}
    </div>
  );
}

/** ClassFacts cho một lớp của danh sách lớp. */
export const classFacts = (cls: ClassOption) => ({ campus: cls.campusName, homeroom: cls.homeroomName, count: cls.studentCount });
