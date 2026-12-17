import { useQuery } from '@tanstack/react-query';
import { Input, Select } from 'antd';
import { useMemo, useState } from 'react';
import { DataTable } from '@/shared/components/DataTable';
import { FilterBar } from '@/shared/components/FilterBar';
import { InlineAlert } from '@/shared/components/InlineAlert';
import { PageHeader } from '@/shared/components/PageHeader';
import { schApi } from '@/features/sch/api';
import { GRADE_FILTER_OPTIONS } from '@/features/sch/hooks/useCatalogs';
import { scdApi } from '../api';
import { subjectColorStyle } from '../subjectColor';
import type { ResponsibilityItem, ResponsibilityTeacher } from '../types';
import { useScdCampus } from '../useScdCampus';
import '../components/scd.css';
import { filterByLabel } from '@/shared/lib/search';

const fold = (v: string) => v.normalize('NFD').replace(/[̀-ͯ]/g, '').replace(/đ/gi, 'd').toLowerCase();

/** SCD-04, màn Tải giảng dạy: phụ trách chuyên môn của từng giáo viên và tổng tiết mỗi tuần, tính từ thời khóa biểu đã phát hành, chỉ đọc. Muốn đổi thì sửa thời khóa biểu rồi Phát hành lại (BR-14). */
export function ResponsibilityPage() {
  const { campuses, effective: effectiveCampus, select: campusSelect, head: campusHead } = useScdCampus();
  const [subjectId, setSubjectId] = useState<number | undefined>();
  const [gradeLevel, setGradeLevel] = useState<number | undefined>();
  const [search, setSearch] = useState('');

  const subjects = useQuery({ queryKey: ['sch', 'subjects', 'all'], queryFn: () => schApi.subjects.list() });
  const list = useQuery({
    queryKey: ['scd', 'responsibilities', effectiveCampus, subjectId],
    queryFn: () => scdApi.responsibilities(effectiveCampus, subjectId),
    enabled: campuses.isSuccess,
  });

  /** Lọc khối (giáo viên có dạy ít nhất một lớp của khối đó) rồi tìm theo tên giáo viên, môn hoặc lớp đang phụ trách. */
  const teachers = useMemo(() => {
    const key = fold(search.trim());
    const inGrade = list.data?.teachers.filter((t) => gradeLevel === undefined || t.items.some((i) => i.gradeLevel === gradeLevel));
    if (!key) return inGrade;
    return inGrade?.filter((t) => fold(`${t.teacherName} ${t.items.map((i) => `${i.subjectName} ${i.className}`).join(' ')}`).includes(key));
  }, [list.data, search, gradeLevel]);

  return (
    <>
      <PageHeader
        title="Tải giảng dạy"
      />
      {campusHead}
      {campuses.isSuccess && campuses.data.length === 0 && (
        <InlineAlert type="warning" title="Chưa có phân hiệu nào để xem" description="Hiệu phó cần được gán phụ trách phân hiệu ở Hồ sơ → Trách nhiệm." />
      )}
      <FilterBar>
        {campusSelect}
        <Input allowClear placeholder="Tìm giáo viên, môn hoặc lớp" value={search} onChange={(e) => setSearch(e.target.value)} style={{ width: 260 }} />
        <Select
          allowClear showSearch filterOption={filterByLabel} placeholder="Môn" value={subjectId} onChange={setSubjectId}
          style={{ minWidth: 180 }}
          options={subjects.data?.map((s) => ({ value: s.subjectId, label: s.name }))}
        />
        <Select allowClear placeholder="Khối" value={gradeLevel} onChange={setGradeLevel} style={{ width: 110 }} options={GRADE_FILTER_OPTIONS} />
      </FilterBar>
      <DataTable<ResponsibilityTeacher>
        rowKey="teacherId" loading={list.isLoading} dataSource={teachers} pagination={false}
        emptyText="Chưa có thời khóa biểu nào được phát hành, hoặc không có giáo viên khớp bộ lọc."
        columns={[
          { title: 'Giáo viên', dataIndex: 'teacherName', width: 220 },
          { title: 'Phụ trách', key: 'items', render: (_: unknown, t) => <ItemBoxes items={t.items} /> },
          { title: 'Tổng tiết/tuần', dataIndex: 'totalPeriods', width: 140, align: 'right', className: 'tabular' },
        ]}
      />
    </>
  );
}

/** Mỗi mục một hộp "Môn Lớp — số tiết", tự xuống dòng. */
function ItemBoxes({ items }: { items: ResponsibilityItem[] }) {
  return (
    <div className="resp-boxes">
      {items.map((i) => (
        <span key={`${i.subjectId}-${i.classId}`} className="resp-box" style={subjectColorStyle(i.subjectId)}>
          <strong>{i.subjectName}</strong> {i.className} — {i.periodsPerWeek} tiết
        </span>
      ))}
    </div>
  );
}
