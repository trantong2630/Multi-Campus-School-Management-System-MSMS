import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { Button, Card, Empty, InputNumber, Modal, Segmented, Select, Table, Tag } from 'antd';
import { CircleCheck, PenLine, Undo2 } from 'lucide-react';
import { useEffect, useState } from 'react';
import { FilterBar } from '@/shared/components/FilterBar';
import { InlineAlert } from '@/shared/components/InlineAlert';
import { PageHeader } from '@/shared/components/PageHeader';
import { StatCard } from '@/shared/components/StatCard';
import { StatStrip } from '@/shared/components/StatStrip';
import { message } from '@/shared/lib/antdStatic';
import { confirmAction, showError } from '@/shared/lib/feedback';
import { formatDateTime } from '@/shared/lib/format';
import { grdApi } from '../api';
import { PeriodBar } from '../components/PeriodBar';
import { levelLabel, outcomeColor, outcomeLabel, titleLabel } from '../labels';
import type { LevelCode, RetestSubject, YearResultRow, YearStatus } from '../types';
import { usePeriod } from '../usePeriod';

const FILTERS = [
  { value: 'all', label: 'Tất cả' },
  { value: 'summer', label: 'Kiểm tra lại, rèn luyện hè' },
  { value: 'retained', label: 'Ở lại lớp' },
  { value: 'titles', label: 'Danh hiệu' },
];
const levelColor: Record<LevelCode, string> = { Good: 'green', Fair: 'blue', Pass: 'default', Fail: 'red' };

/**
 * Kết quả năm học và xét hè (BR-33): sau khi mọi lớp chốt cả hai học kỳ, Hiệu trưởng duyệt kết quả năm; em học lực yếu có kiểm tra lại
 * (nhân viên hành chính nhập điểm) và rèn luyện hè (chủ nhiệm đánh giá), rồi Hiệu trưởng duyệt kết quả xét hè. Kết chuyển chỉ chạy sau bước này.
 */
export function YearResultsPage() {
  const qc = useQueryClient();
  const period = usePeriod();
  const yearId = period.year?.academicYearId;
  const [filter, setFilter] = useState('all');
  const [retest, setRetest] = useState<YearResultRow | null>(null);

  const status = useQuery({ queryKey: ['grd', 'yearStatus', yearId], queryFn: () => grdApi.yearStatus(yearId!), enabled: !!yearId });
  const rows = useQuery({ queryKey: ['grd', 'yearResults', yearId, filter], queryFn: () => grdApi.yearResults(yearId!, { filter }), enabled: !!yearId && !!status.data?.resultsApprovedAt });
  const st = status.data;
  useEffect(() => { setFilter('all'); }, [yearId]);

  const refresh = () => qc.invalidateQueries({ queryKey: ['grd'] });
  const act = (title: string, content: string, run: (id: number) => Promise<YearStatus>, done: string, danger = false) => confirmAction({
    title, content, okText: title, danger,
    onOk: async () => { try { await run(yearId!); await refresh(); message.success(done); } catch (e) { showError(e, `Không thực hiện được: ${title.toLowerCase()}`); } },
  });

  const summerConduct = useMutation({
    mutationFn: (v: { studentId: number; passed: boolean | null }) => grdApi.saveSummerConduct(yearId!, v),
    onSuccess: () => { void refresh(); },
    onError: (e) => showError(e, 'Không lưu được rèn luyện hè'),
  });

  const approved = !!st?.resultsApprovedAt;
  const columns = [
    { title: 'Họ và tên', fixed: 'left' as const, width: 210, render: (_: unknown, r: YearResultRow) => <><strong>{r.fullName}</strong><div className="muted">{r.personCode} · {r.className}</div></> },
    { title: 'Học lực', width: 96, align: 'center' as const, render: (_: unknown, r: YearResultRow) => <Tag color={levelColor[r.retestAcademicLevel ?? r.academicLevel]}>{levelLabel[r.retestAcademicLevel ?? r.academicLevel]}</Tag> },
    { title: 'Rèn luyện', width: 96, align: 'center' as const, render: (_: unknown, r: YearResultRow) => <Tag color={levelColor[r.conduct]}>{levelLabel[r.conduct]}</Tag> },
    { title: 'Nghỉ (buổi)', dataIndex: 'absentSessions', width: 92, align: 'center' as const },
    { title: 'Danh hiệu', width: 140, render: (_: unknown, r: YearResultRow) => r.title ? <Tag color={r.title === 'Outstanding' ? 'gold' : 'cyan'}>{titleLabel[r.title]}</Tag> : <span className="muted">—</span> },
    {
      title: 'Kiểm tra lại', width: 140, align: 'center' as const,
      render: (_: unknown, r: YearResultRow) => !r.needsRetest ? <span className="muted">—</span>
        : st?.canEnterRetest && !st.summerApprovedAt
          ? <Button size="small" icon={<PenLine size={14} />} onClick={() => setRetest(r)}>{r.retestAcademicLevel ? 'Sửa điểm' : 'Nhập điểm'}</Button>
          : r.retestAcademicLevel ? <Tag>{levelLabel[r.retestAcademicLevel]}</Tag> : <span className="muted">Chưa nhập</span>,
    },
    {
      title: 'Rèn luyện hè', width: 150, align: 'center' as const,
      render: (_: unknown, r: YearResultRow) => !r.needsSummerTraining ? <span className="muted">—</span>
        : <Select size="small" allowClear placeholder="Chưa đánh giá" style={{ width: 130 }} disabled={!r.canEditSummerConduct || !!st?.summerApprovedAt}
            value={r.summerPassed === null ? undefined : r.summerPassed ? 'yes' : 'no'} options={[{ value: 'yes', label: 'Đạt' }, { value: 'no', label: 'Chưa đạt' }]}
            onChange={(v) => summerConduct.mutate({ studentId: r.studentId, passed: v === undefined ? null : v === 'yes' })} />,
    },
    {
      title: 'Kết quả', width: 150, align: 'center' as const,
      render: (_: unknown, r: YearResultRow) => r.outcome ? <Tag color={outcomeColor[r.outcome]}>{outcomeLabel[r.outcome]}</Tag> : <Tag color="orange">Chờ xét hè</Tag>,
    },
  ];

  return (
    <>
      <PageHeader
        title="Kết quả năm học"
        extra={st && (
          <>
            {st.canApprove && <Button type="primary" icon={<CircleCheck size={16} />} onClick={() => act('Duyệt kết quả năm học', `Duyệt kết quả năm học ${st.yearName} cho ${st.students} học sinh. Sau khi duyệt, sổ điểm khóa hẳn và hồ sơ kết quả được chụp lại.`, grdApi.approveYear, 'Đã duyệt kết quả năm học.')}>Duyệt kết quả năm</Button>}
            {st.canApproveSummer && <Button type="primary" icon={<CircleCheck size={16} />} onClick={() => act('Duyệt kết quả xét hè', 'Em chưa có điểm kiểm tra lại hoặc chưa đạt rèn luyện hè sẽ ở lại lớp. Duyệt xong là có đủ kết quả để kết chuyển.', grdApi.approveSummer, 'Đã duyệt kết quả xét hè.')}>Duyệt kết quả xét hè</Button>}
            {st.canCancel && <Button icon={<Undo2 size={16} />} onClick={() => act('Hủy duyệt', 'Kết quả năm học trở về chưa duyệt, sổ điểm mở lại theo hạn nhập. Chỉ hủy được khi chưa duyệt xét hè và chưa kết chuyển.', grdApi.cancelYear, 'Đã hủy duyệt.', true)}>Hủy duyệt</Button>}
          </>
        )}
      />
      <FilterBar>
        <PeriodBar period={period} withSemester={false} />
        {approved && <Segmented value={filter} onChange={(v) => setFilter(String(v))} options={FILTERS} />}
      </FilterBar>

      {st && (
        <>
          <StatStrip>
            <StatCard label="Lớp đã chốt cả năm" value={`${st.classesClosed}/${st.classCount}`} />
            <StatCard label="Học sinh" value={st.students} />
            <StatCard label="Lên lớp" value={st.promoted + st.graduated} hint={st.graduated ? `${st.graduated} hoàn thành chương trình` : undefined} />
            <StatCard label="Ở lại lớp" value={st.retained} />
            <StatCard label="Chờ xét hè" value={st.undecided} attention={st.undecided > 0} />
            <StatCard label="Xuất sắc / Giỏi" value={`${st.outstanding} / ${st.excellent}`} />
          </StatStrip>
          {!approved && (
            <InlineAlert
              type={st.classesClosed === st.classCount && st.classCount > 0 ? 'success' : 'info'}
              title={st.classesClosed === st.classCount && st.classCount > 0
                ? 'Mọi lớp đã chốt cả hai học kỳ. Hiệu trưởng có thể duyệt kết quả năm học.'
                : `Còn ${st.classCount - st.classesClosed} lớp chưa chốt tổng kết học kỳ II. Chốt ở màn Tổng kết lớp.`}
            />
          )}
          {approved && (
            <InlineAlert
              type={st.summerApprovedAt ? 'success' : 'info'}
              title={st.summerApprovedAt
                ? `Đã duyệt kết quả xét hè lúc ${formatDateTime(st.summerApprovedAt)}. Nhân viên hành chính có thể kết chuyển.`
                : `Đã duyệt kết quả năm lúc ${formatDateTime(st.resultsApprovedAt)}.${st.needsRetest + st.needsSummer > 0 ? ` Còn ${st.undecided} học sinh chờ kiểm tra lại hoặc rèn luyện hè.` : ''}`}
            />
          )}
          {approved ? (
            <Card className="table-card">
              <Table<YearResultRow> rowKey="studentId" size="small" loading={rows.isFetching} columns={columns} dataSource={rows.data ?? []} pagination={{ pageSize: 20, hideOnSinglePage: true }} scroll={{ x: 'max-content' }} />
            </Card>
          ) : <Card><Empty description="Danh sách kết quả từng học sinh hiện sau khi Hiệu trưởng duyệt kết quả năm học." /></Card>}
        </>
      )}
      <RetestModal row={retest} yearId={yearId} onClose={() => setRetest(null)} onSaved={() => { setRetest(null); void refresh(); }} />
    </>
  );
}

function RetestModal({ row, yearId, onClose, onSaved }: { row: YearResultRow | null; yearId?: number; onClose: () => void; onSaved: () => void }) {
  const [values, setValues] = useState<Record<number, { value: number | null; passed: boolean | null }>>({});
  useEffect(() => {
    setValues(Object.fromEntries((row?.retestSubjects ?? []).map((s) => [s.subjectId, { value: s.value, passed: s.passed }])));
  }, [row]);
  const save = useMutation({
    mutationFn: () => grdApi.saveRetest(yearId!, { studentId: row!.studentId, items: Object.entries(values).map(([id, v]) => ({ subjectId: Number(id), ...v })) }),
    onSuccess: () => { message.success('Đã lưu điểm kiểm tra lại.'); onSaved(); },
    onError: (e) => showError(e, 'Không lưu được điểm kiểm tra lại'),
  });
  const set = (s: RetestSubject, patch: Partial<{ value: number | null; passed: boolean | null }>) =>
    setValues((v) => ({ ...v, [s.subjectId]: { ...v[s.subjectId], ...patch } }));
  return (
    <Modal open={!!row} title={row ? `Kiểm tra lại · ${row.fullName} (${row.className})` : ''} onCancel={onClose} okText="Lưu" cancelText="Đóng" confirmLoading={save.isPending} onOk={() => save.mutate()} destroyOnClose centered>
      <p className="muted">Chỉ các môn có kết quả cả năm chưa đạt. Điểm kiểm tra lại thay thế kết quả cả năm của môn đó.</p>
      <Table<RetestSubject> rowKey="subjectId" size="small" pagination={false} dataSource={row?.retestSubjects ?? []} columns={[
        { title: 'Môn', dataIndex: 'subjectName' },
        { title: 'Cả năm', width: 90, align: 'center', render: (_, s) => s.assessmentType === 'Comment' ? 'Chưa đạt' : s.yearAverage?.toFixed(1) ?? '—' },
        {
          title: 'Kiểm tra lại', width: 130, align: 'center',
          render: (_, s) => s.assessmentType === 'Comment'
            ? <Select size="small" allowClear placeholder="—" style={{ width: 110 }} value={values[s.subjectId]?.passed === null || values[s.subjectId]?.passed === undefined ? undefined : values[s.subjectId].passed ? 'yes' : 'no'}
                options={[{ value: 'yes', label: 'Đạt' }, { value: 'no', label: 'Chưa đạt' }]} onChange={(v) => set(s, { passed: v === undefined ? null : v === 'yes' })} />
            : <InputNumber size="small" min={0} max={10} step={0.1} precision={1} controls={false} style={{ width: 80 }} value={values[s.subjectId]?.value ?? null} onChange={(v) => set(s, { value: v === null ? null : Number(v) })} />,
        },
      ]} />
    </Modal>
  );
}
