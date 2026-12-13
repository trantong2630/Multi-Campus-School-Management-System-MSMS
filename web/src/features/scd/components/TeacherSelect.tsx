import { useQuery } from '@tanstack/react-query';
import { Select } from 'antd';
import { scdApi } from '../api';
import { filterByLabel } from '@/shared/lib/search';
import { byFit, fitOf, TeacherOptionLine } from './SpecializationFit';

interface Props {
  value?: number;
  onChange?: (teacherId: number) => void;
  /** Chọn cho một (ngày, khung giờ): hiện giáo viên TOÀN TRƯỜNG, ai đang bận hoặc vắng thì mờ đi (BR-13, BR-16, mục 2.3). */
  date?: string;
  slotId?: number;
  excludeSessionId?: number;
  /** Chọn dạy thay cho tiết Chờ xử lý: chỉ hiện gợi ý giáo viên rảnh, tối đa 10, đúng chuyên môn trước. */
  suggestForSessionId?: number;
  /** Tổ trưởng đề xuất người dạy thay: gợi ý tính theo tổ của mình thay vì phân hiệu của hiệu phó. */
  asDepartmentHead?: boolean;
  /** Môn của tiết: giáo viên đúng chuyên môn lên trước, kèm nhãn đúng hoặc trái chuyên môn (chỉ gợi ý, không chặn). */
  subjectId?: number;
  placeholder?: string;
}

/** Ô chọn giáo viên có kiểm rảnh/bận ngay trong danh sách, để người dùng khỏi chọn nhầm rồi mới nhận lỗi trùng lịch. */
export function TeacherSelect({ value, onChange, date, slotId, excludeSessionId, suggestForSessionId, asDepartmentHead, subjectId, placeholder = 'Chọn giáo viên' }: Props) {
  const suggest = suggestForSessionId !== undefined;
  const ready = suggest || (!!date && slotId !== undefined);
  const list = useQuery({
    queryKey: ['scd', 'teacherAvailability', asDepartmentHead ? 'department' : 'vice', suggestForSessionId ?? 'all', date, slotId, excludeSessionId],
    queryFn: () => (suggest
      ? (asDepartmentHead ? scdApi.departmentSuggestions(suggestForSessionId) : scdApi.pendingSuggestions(suggestForSessionId))
      : scdApi.adjustTeachers(date!, slotId!, excludeSessionId)),
    enabled: ready,
    gcTime: 0,
  });

  return (
    <Select
      showSearch filterOption={filterByLabel} placeholder={ready ? placeholder : 'Chọn ngày và tiết trước'} disabled={!ready}
      loading={list.isLoading} value={value} onChange={onChange}
      notFoundContent={suggest && list.isSuccess ? 'Không có giáo viên rảnh trong tổ ở khung giờ này' : undefined}
      optionRender={(o) => <TeacherOptionLine label={o.label} fit={(o.data as { fit?: ReturnType<typeof fitOf> }).fit} />}
      labelRender={(o) => <TeacherOptionLine label={o.label ?? o.value} fit={fitOf(list.data?.find((t) => t.teacherId === o.value)?.subjectIds, subjectId)} />}
      options={byFit(list.data ?? [], (t) => fitOf(t.subjectIds, subjectId)).map((t) => ({
        value: t.teacherId,
        disabled: t.busy || t.absent,
        fit: fitOf(t.subjectIds, subjectId),
        label: `${t.name}${t.abbr ? ` (${t.abbr})` : ''} · ${t.campusName}${t.busy ? ` — đang dạy ${t.busyNote}` : t.absent ? ' — đang vắng' : t.daySessionCount > 0 ? ` — hôm đó đã dạy ${t.daySessionCount} tiết` : ' — hôm đó chưa có tiết'}`,
      }))}
    />
  );
}
