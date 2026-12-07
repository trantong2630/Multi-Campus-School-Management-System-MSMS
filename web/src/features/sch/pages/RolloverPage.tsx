import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { Button, Card, Empty, Select, Table, Tag } from 'antd';
import dayjs from 'dayjs';
import { ArrowRightLeft, Plus, Undo2 } from 'lucide-react';
import { useMemo, useState } from 'react';
import type { Key } from 'react';
import { grdApi } from '@/features/grd/api';
import { outcomeColor, outcomeLabel } from '@/features/grd/labels';
import { FilterBar } from '@/shared/components/FilterBar';
import { InlineAlert } from '@/shared/components/InlineAlert';
import { PageHeader } from '@/shared/components/PageHeader';
import { message } from '@/shared/lib/antdStatic';
import { confirmAction, showError } from '@/shared/lib/feedback';
import { formatDate } from '@/shared/lib/format';
import { schApi } from '../api';
import { RolloverSuggestModal } from '../components/RolloverSuggestModal';
import { useCampuses, useYears } from '../hooks/useCatalogs';
import type { RolloverRow, RolloverStudent } from '../types';
import '../components/school.css';

/**
 * Kết chuyển năm học (SCH-06, BR-33), do nhân viên hành chính làm sau khi Hiệu trưởng duyệt kết quả năm học và xét hè.
 * Không tích từng học sinh: kết quả đã quyết định ai lên lớp, ở lại hay tốt nghiệp. Mỗi lớp chỉ cần chọn lớp năm mới cho các em lên lớp;
 * em ở lại tự vào danh sách chờ xếp lớp của khối cũ (hiệu phó phân hiệu xếp), lớp 9 hoàn thành chương trình thì tốt nghiệp.
 */
export function RolloverPage() {
  const qc = useQueryClient();
  const years = useYears();
  const campuses = useCampuses();
  const [fromId, setFromId] = useState<number>();
  const [campusId, setCampusId] = useState<number>();
  const [picked, setPicked] = useState<Record<number, number | undefined>>({});
  const [selected, setSelected] = useState<Key[]>([]);
  const [creating, setCreating] = useState(false);

  const sorted = useMemo(() => [...(years.data ?? [])].sort((a, b) => a.startDate.localeCompare(b.startDate)), [years.data]);
  const from = sorted.find((y) => y.academicYearId === fromId) ?? sorted.find((y) => y.isCurrent) ?? sorted[0];
  const to = from ? sorted.find((y) => y.startDate > from.startDate) : undefined;   // năm học liền sau
  const started = !!to && !dayjs(to.startDate).isAfter(dayjs(), 'day');

  const status = useQuery({ queryKey: ['grd', 'yearStatus', from?.academicYearId], queryFn: () => grdApi.yearStatus(from!.academicYearId), enabled: !!from });
  const overview = useQuery({
    queryKey: ['sch', 'rollover', from?.academicYearId, to?.academicYearId, campusId],
    queryFn: () => schApi.rollover.overview({ fromYearId: from!.academicYearId, toYearId: to!.academicYearId, campusId }),
    enabled: !!from && !!to,
  });
  const newClasses = useQuery({
    queryKey: ['sch', 'classes', 'rollover', to?.academicYearId],
    queryFn: () => schApi.classes.list({ yearId: to!.academicYearId }),
    enabled: !!to,
  });
  const rows = overview.data ?? [];

  const targetOf = (r: RolloverRow) => (r.promoted > 0 ? (r.sourceClassId in picked ? picked[r.sourceClassId] : r.target?.classId) : undefined);
  const optionsOf = (r: RolloverRow) => (newClasses.data ?? []).filter((c) => c.isActive && c.campusId === r.campusId && c.gradeLevel === (r.suggestedGrade ?? -1));
  const ready = (r: RolloverRow) => !r.done && r.studentCount > 0 && r.undecided === 0 && (r.promoted === 0 || targetOf(r) !== undefined);
  const missingClasses = rows.filter((r) => !r.target && r.suggestedGrade !== null && r.promoted > 0 && !r.done);

  const refresh = () => Promise.all([qc.invalidateQueries({ queryKey: ['sch'] }), qc.invalidateQueries({ queryKey: ['grd'] })]);

  const move = useMutation({
    mutationFn: (list: RolloverRow[]) => schApi.rollover.move(list.map((r) => ({ sourceClassId: r.sourceClassId, targetClassId: targetOf(r) ?? null }))),
    onSuccess: async (res) => {
      setSelected([]);
      await refresh();
      message.success(`Đã kết chuyển: ${res.promoted} lên lớp, ${res.retained} ở lại lớp chờ xếp, ${res.graduated} tốt nghiệp.`);
    },
    onError: (e) => showError(e, 'Không kết chuyển được'),
  });

  const undo = (r: RolloverRow) => confirmAction({
    title: `Hoàn tác kết chuyển lớp ${r.sourceName}?`,
    content: `Gỡ việc xếp lớp năm ${to!.name} do kết chuyển tạo ra và đưa các em ở lại lớp ra khỏi danh sách chờ. Chỉ làm được khi năm học mới chưa bắt đầu.`,
    okText: 'Hoàn tác', danger: true,
    onOk: async () => {
      try { const n = await schApi.rollover.undo(r.sourceClassId, to!.academicYearId); await refresh(); message.success(`Đã hoàn tác ${n} học sinh.`); }
      catch (e) { showError(e, 'Không hoàn tác được'); }
    },
  });

  const run = () => {
    const list = rows.filter((r) => selected.includes(r.sourceClassId) && ready(r));
    const total = list.reduce((n, r) => ({ up: n.up + r.promoted, stay: n.stay + r.retained, grad: n.grad + r.graduated }), { up: 0, stay: 0, grad: 0 });
    confirmAction({
      title: `Kết chuyển ${list.length} lớp?`,
      content: `${total.up} học sinh lên lớp, ${total.stay} ở lại lớp (chờ hiệu phó xếp lớp), ${total.grad} hoàn thành chương trình lớp 9 và tốt nghiệp (tài khoản bị khóa).`,
      okText: 'Kết chuyển',
      onOk: () => move.mutateAsync(list),
    });
  };

  const banner = () => {
    if (!from || !status.data) return null;
    const s = status.data;
    if (!to) return <InlineAlert type="warning" title={`Chưa có năm học sau năm ${from.name}. Tạo năm học mới ở màn Năm học & Học kỳ trước.`} />;
    if (!s.resultsApprovedAt) return <InlineAlert type="warning" title={`Hiệu trưởng chưa duyệt kết quả năm học ${from.name} nên chưa kết chuyển được.`} />;
    if (s.undecided > 0) return <InlineAlert type="warning" title={`Còn ${s.undecided} học sinh chờ kiểm tra lại hoặc rèn luyện hè. Kết chuyển được sau khi Hiệu trưởng duyệt kết quả xét hè.`} />;
    if (missingClasses.length > 0) return <InlineAlert type="info" title={`Chưa có lớp năm ${to.name} cho ${missingClasses.length} lớp có học sinh lên lớp. Bấm Tạo lớp năm mới.`} />;
    return null;
  };

  return (
    <>
      <PageHeader
        title="Kết chuyển năm học"
        extra={(
          <>
            {to && rows.some((r) => !r.target && r.suggestedGrade !== null) && <Button icon={<Plus size={16} />} onClick={() => setCreating(true)}>Tạo lớp năm mới</Button>}
            <Button type="primary" icon={<ArrowRightLeft size={16} />} disabled={!selected.some((k) => ready(rows.find((r) => r.sourceClassId === k)!))} loading={move.isPending} onClick={run}>
              Kết chuyển {selected.length > 0 ? `${selected.length} lớp` : ''}
            </Button>
          </>
        )}
      />
      <FilterBar>
        <Select
          style={{ minWidth: 190 }} value={from?.academicYearId} loading={years.isLoading} aria-label="Năm học cũ"
          onChange={(v) => { setFromId(v); setSelected([]); setPicked({}); }}
          options={sorted.map((y) => ({ value: y.academicYearId, label: `Từ năm học ${y.name}` }))}
        />
        <Select
          allowClear placeholder="Mọi phân hiệu" style={{ minWidth: 170 }} value={campusId} onChange={setCampusId}
          options={(campuses.data ?? []).filter((c) => c.isActive).map((c) => ({ value: c.campusId, label: c.name }))}
        />
        {to && <span className="muted">Sang năm học {to.name}, bắt đầu {formatDate(to.startDate)}</span>}
      </FilterBar>
      {banner()}

      {!to || !status.data?.resultsApprovedAt ? (
        <Card><Empty description="Danh sách lớp hiện sau khi Hiệu trưởng duyệt kết quả năm học." /></Card>
      ) : (
        <Card className="table-card">
          <Table<RolloverRow>
            rowKey="sourceClassId" size="middle" loading={overview.isLoading} dataSource={rows} pagination={false}
            rowSelection={{ selectedRowKeys: selected, onChange: setSelected, getCheckboxProps: (r) => ({ disabled: !ready(r) }) }}
            expandable={{ expandedRowRender: (r) => <PupilList row={r} toYearId={to.academicYearId} /> }}
            columns={[
              { title: 'Lớp năm học cũ', render: (_, r) => <><strong>{r.sourceName}</strong><div className="muted">Khối {r.gradeLevel} · {r.campusName}</div></> },
              { title: 'Sĩ số cuối năm', dataIndex: 'studentCount', width: 120, align: 'center' },
              {
                title: 'Kết quả năm học',
                render: (_, r) => (
                  <>
                    {r.promoted > 0 && <Tag color={outcomeColor.Promoted}>Lên lớp {r.promoted}</Tag>}
                    {r.retained > 0 && <Tag color={outcomeColor.Retained}>Ở lại {r.retained}</Tag>}
                    {r.graduated > 0 && <Tag color={outcomeColor.Graduated}>Tốt nghiệp {r.graduated}</Tag>}
                    {r.undecided > 0 && <Tag color="orange">Chờ xét hè {r.undecided}</Tag>}
                  </>
                ),
              },
              {
                title: `Lớp năm ${to.name} cho em lên lớp`, width: 260,
                render: (_, r) => r.promoted === 0
                  ? <span className="muted">{r.graduated > 0 ? 'Tốt nghiệp, không cần lớp' : '—'}</span>
                  : <Select
                      size="small" style={{ width: 220 }} placeholder="Chọn lớp" disabled={r.done} value={targetOf(r)}
                      status={!r.done && targetOf(r) === undefined ? 'warning' : undefined}
                      options={optionsOf(r).map((c) => ({ value: c.classId, label: c.name }))}
                      onChange={(v) => setPicked((p) => ({ ...p, [r.sourceClassId]: v }))}
                      notFoundContent="Chưa có lớp khối kế tiếp. Bấm Tạo lớp năm mới."
                    />,
              },
              {
                title: 'Trạng thái', width: 190,
                render: (_, r) => r.done
                  ? <><Tag color="green">Đã kết chuyển</Tag>{!started && <Button type="link" size="small" icon={<Undo2 size={14} />} onClick={() => undo(r)}>Hoàn tác</Button>}</>
                  : r.undecided > 0 ? <Tag color="orange">Chưa đủ kết quả</Tag> : <Tag>Chưa kết chuyển</Tag>,
              },
            ]}
          />
        </Card>
      )}
      {creating && from && to && (
        <RolloverSuggestModal fromYear={from} toYear={to} rows={rows.filter((r) => !r.target && r.suggestedGrade !== null)} onClose={() => setCreating(false)} />
      )}
    </>
  );
}

function PupilList({ row, toYearId }: { row: RolloverRow; toYearId: number }) {
  const list = useQuery({ queryKey: ['sch', 'rollover', 'students', row.sourceClassId, toYearId], queryFn: () => schApi.rollover.students(row.sourceClassId, toYearId) });
  return (
    <Table<RolloverStudent>
      rowKey="studentId" size="small" pagination={false} loading={list.isLoading} dataSource={list.data ?? []}
      columns={[
        { title: 'Họ và tên', render: (_, s) => <>{s.fullName} <span className="muted">{s.personCode}</span></> },
        { title: 'Kết quả', width: 160, render: (_, s) => s.outcome ? <Tag color={outcomeColor[s.outcome]}>{outcomeLabel[s.outcome]}</Tag> : <Tag color="orange">Chờ xét hè</Tag> },
        { title: 'Sau kết chuyển', render: (_, s) => s.graduated ? 'Đã tốt nghiệp' : s.newClassName ? s.newClassName : s.waiting ? 'Chờ hiệu phó xếp lớp' : <span className="muted">Chưa kết chuyển</span> },
      ]}
    />
  );
}
