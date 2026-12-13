import { useQuery } from '@tanstack/react-query';
import { Select } from 'antd';
import { schApi } from '@/features/sch/api';
import { filterByLabel } from '@/shared/lib/search';

interface Props {
  /** Mã các môn đã chọn. */
  value?: number[];
  onChange?: (value: number[]) => void;
}

/**
 * Chuyên môn giảng dạy: chọn nhiều môn từ danh mục môn học. Dùng trực tiếp trong Form.Item.
 * Môn đã ngừng hoạt động không chọn mới được, nhưng môn cán bộ đang có vẫn hiện để giữ hoặc bỏ đi.
 */
export function SpecializationSelect({ value, onChange }: Props) {
  const subjects = useQuery({ queryKey: ['sch', 'subjects', 'all'], queryFn: () => schApi.subjects.list() });
  const picked = value ?? [];
  return (
    <Select
      mode="multiple" allowClear showSearch filterOption={filterByLabel} placeholder="Chọn môn" loading={subjects.isLoading}
      value={picked}
      onChange={(ids: number[]) => onChange?.(ids)}
      options={subjects.data?.filter((s) => s.isActive || picked.includes(s.subjectId))
        .map((s) => ({ value: s.subjectId, label: s.isActive ? s.name : `${s.name} (đã ngừng)` }))}
    />
  );
}
