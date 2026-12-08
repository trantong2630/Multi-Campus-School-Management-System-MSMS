import { useQuery } from '@tanstack/react-query';
import { Select } from 'antd';
import { schApi } from '@/features/sch/api';
import { filterByLabel } from '@/shared/lib/search';

interface Props {
  /** Tên các môn ngăn bằng dấu phẩy, đúng dạng đang lưu ở hồ sơ cán bộ. */
  value?: string;
  onChange?: (value: string | undefined) => void;
}

/**
 * Chuyên môn giảng dạy: chọn nhiều môn từ danh mục môn học đang hoạt động. Dùng trực tiếp trong Form.Item.
 * Chữ đã lưu trước đây mà không trùng môn nào vẫn hiện thành thẻ để người sửa thấy và bỏ đi.
 */
export function SpecializationSelect({ value, onChange }: Props) {
  const subjects = useQuery({ queryKey: ['sch', 'subjects', 'all'], queryFn: () => schApi.subjects.list() });
  const picked = (value ?? '').split(',').map((s) => s.trim()).filter(Boolean);
  return (
    <Select
      mode="multiple" allowClear showSearch filterOption={filterByLabel} placeholder="Chọn môn" loading={subjects.isLoading}
      value={picked}
      onChange={(names: string[]) => onChange?.(names.join(', ') || undefined)}
      options={subjects.data?.filter((s) => s.isActive).map((s) => ({ value: s.name, label: s.name }))}
    />
  );
}
