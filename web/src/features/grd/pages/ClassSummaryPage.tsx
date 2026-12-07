import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { Button, Card, Empty, Input, Segmented, Select, Table, Tag } from 'antd';
import { FileDown, Lock, LockOpen, Save } from 'lucide-react';
import { useEffect, useMemo, useState } from 'react';
import { useAuth } from '@/app/AuthProvider';
import { FilterBar } from '@/shared/components/FilterBar';
import { InlineAlert } from '@/shared/components/InlineAlert';
import { PageHeader } from '@/shared/components/PageHeader';
import { message } from '@/shared/lib/antdStatic';
import { blobErrorMessage, downloadFile } from '@/shared/lib/download';
import { confirmAction, showError } from '@/shared/lib/feedback';
import { formatDateTime } from '@/shared/lib/format';
import { grdApi } from '../api';
import { PeriodBar } from '../components/PeriodBar';
import { levelLabel, levelOptions, termLabel, titleLabel } from '../labels';
import type { ClassSummary, LevelCode, SummaryRow } from '../types';
import { usePeriod } from '../usePeriod';

const levelColor: Record<LevelCode, string> = { Good: 'green', Fair: 'blue', Pass: 'default', Fail: 'red' };
const LevelTag = ({ level }: { level: LevelCode | null }) => (level ? <Tag color={levelColor[level]}>{levelLabel[level]}</Tag> : <span className="muted">—</span>);

interface Draft { level: LevelCode | null; comment: string }

/**
 * Tổng kết lớp (BR-32): điểm trung bình từng môn, học lực tự tính theo Thông tư 22, rèn luyện do chủ nhiệm đánh giá.
 * Hiệu trưởng hoặc hiệu phó chốt tổng kết khi đủ điểm và đủ rèn luyện; chốt rồi sổ điểm của học kỳ khóa lại.
 */
export function ClassSummaryPage() {
  const { user } = useAuth();
  const qc = useQueryClient();
  const period = usePeriod();
  const yearId = period.year?.academicYearId;
  const [classId, setClassId] = useState<number>();
  const [term, setTerm] = useState<number>(1);
  const [drafts, setDrafts] = useState<Record<number, Draft>>({});
  const isTeacher = user?.accountType === 'Teacher';

  const classes = useQuery({ queryKey: ['grd', 'classes', yearId], queryFn: () => grdApi.classes(yearId!), enabled: !!yearId });
  const list = useMemo(() => [...(classes.data ?? [])].sort((a, b) => Number(b.mine) - Number(a.mine) || a.className.localeCompare(b.className, 'vi')), [classes.data]);
  const current = list.find((c) => c.classId === classId) ?? list[0];

  const key = ['grd', 'summary', current?.classId, term];
  const summary = useQuery({ queryKey: key, queryFn: () => grdApi.summary(current!.classId, term), enabled: !!current });
  const s = summary.data;
  useEffect(() => { setDrafts({}); }, [current?.classId, term]);

  const refresh = (fresh: ClassSummary) => {
    qc.setQueryData(key, fresh);
    void qc.invalidateQueries({ queryKey: ['grd', 'classes'] });
    void qc.invalidateQueries({ queryKey: ['grd', 'gradebook'] });
  };

  const saveConduct = useMutation({
    mutationFn: () => grdApi.saveConduct(current!.classId, {
      term, items: Object.entries(drafts).map(([id, d]) => ({ studentId: Number(id), level: d.level, comment: d.comment.trim() || null })),
    }),
    onSuccess: (fresh) => { refresh(fresh); setDrafts({}); message.success('Đã lưu đánh giá rèn luyện.'); },
    onError: (e) => showError(e, 'Không lưu được đánh giá rèn luyện'),
  });

  const closeOrReopen = (close: boolean) => confirmAction({
    title: close ? `Chốt tổng kết ${termLabel(term)} lớp ${s!.className}?` : `Mở lại tổng kết ${termLabel(term)} lớp ${s!.className}?`,
    content: close
      ? 'Sau khi chốt, sổ điểm của học kỳ này khóa lại; muốn sửa điểm phải mở lại tổng kết hoặc nhờ Hiệu trưởng mở lại sổ.'
      : 'Sổ điểm của học kỳ này mở lại theo hạn nhập điểm. Việc mở lại được ghi vào nhật ký.',
    okText: close ? 'Chốt tổng kết' : 'Mở lại',
    onOk: async () => {
      try { refresh(await (close ? grdApi.closeClass : grdApi.reopenClass)(current!.classId, term)); message.success(close ? 'Đã chốt tổng kết.' : 'Đã mở lại tổng kết.'); }
      catch (e) { showError(e, close ? 'Không chốt được tổng kết' : 'Không mở lại được tổng kết'); }
    },
  });

  const exportExcel = async () => {
    try { await downloadFile(`/grd/years/${yearId}/export`, { term: term === 3 ? 2 : term }); }
    catch (e) { message.error(await blobErrorMessage(e) ?? 'Không xuất được file.'); }
  };

  const editing = !!s?.canEditConduct && !s.closed && term !== 3;
  const dirty = Object.keys(drafts).length;
  const draftOf = (r: SummaryRow): Draft => drafts[r.studentId] ?? { level: r.conduct, comment: r.conductComment ?? '' };
  const patch = (r: SummaryRow, change: Partial<Draft>) => setDrafts((d) => ({ ...d, [r.studentId]: { ...draftOf(r), ...change } }));

  const columns = [
    { title: 'STT', width: 56, render: (_: unknown, __: SummaryRow, i: number) => i + 1 },
    { title: 'Họ và tên', fixed: 'left' as const, width: 210, render: (_: unknown, r: SummaryRow) => <><strong>{r.fullName}</strong><div className="muted">{r.personCode}</div></> },
    ...(s?.subjects ?? []).map((sub) => ({
      title: <span title={sub.name}>{sub.abbreviation}</span>, width: 72, align: 'center' as const,
      render: (_: unknown, r: SummaryRow) => {
        const c = r.subjects.find((x) => x.subjectId === sub.subjectId);
        if (!c) return '—';
        if (sub.assessmentType === 'Comment') return c.passed === null ? '—' : <Tag color={c.passed ? 'green' : 'red'}>{c.passed ? 'Đ' : 'CĐ'}</Tag>;
        return c.average === null ? '—' : <span className={c.average < 5 ? 'grd-low' : undefined}>{c.average.toFixed(1)}</span>;
      },
    })),
    { title: 'Học lực', width: 96, align: 'center' as const, render: (_: unknown, r: SummaryRow) => <LevelTag level={r.academicLevel} /> },
    {
      title: 'Rèn luyện', width: 128, align: 'center' as const,
      render: (_: unknown, r: SummaryRow) => editing
        ? <Select size="small" allowClear placeholder="Chọn" style={{ width: 110 }} value={draftOf(r).level ?? undefined} options={levelOptions} onChange={(v) => patch(r, { level: v ?? null })} />
        : <LevelTag level={r.conduct} />,
    },
    ...(editing ? [{
      title: 'Nhận xét', width: 200,
      render: (_: unknown, r: SummaryRow) => <Input size="small" maxLength={300} value={draftOf(r).comment} onChange={(e) => patch(r, { comment: e.target.value })} />,
    }] : []),
    { title: 'Nghỉ (buổi)', dataIndex: 'absentSessions', width: 92, align: 'center' as const },
    { title: 'Danh hiệu', width: 140, render: (_: unknown, r: SummaryRow) => r.title ? <Tag color={r.title === 'Outstanding' ? 'gold' : 'cyan'}>{titleLabel[r.title]}</Tag> : <span className="muted">—</span> },
  ];

  return (
    <>
      <PageHeader
        title="Tổng kết lớp"
        extra={(
          <>
            {!isTeacher && <Button icon={<FileDown size={16} />} onClick={exportExcel}>Xuất Excel</Button>}
            {editing && <Button type="primary" icon={<Save size={16} />} disabled={!dirty} loading={saveConduct.isPending} onClick={() => saveConduct.mutate()}>{dirty ? `Lưu ${dirty} học sinh` : 'Lưu rèn luyện'}</Button>}
            {s?.canClose && !s.closed && term !== 3 && <Button type="primary" icon={<Lock size={16} />} onClick={() => closeOrReopen(true)}>Chốt tổng kết</Button>}
            {s?.canClose && s.closed && !s.yearApproved && term !== 3 && <Button icon={<LockOpen size={16} />} onClick={() => closeOrReopen(false)}>Mở lại</Button>}
          </>
        )}
      />
      <FilterBar>
        <PeriodBar period={period} withSemester={false} />
        <Segmented value={term} onChange={(v) => setTerm(Number(v))} options={[1, 2, 3].map((t) => ({ value: t, label: termLabel(t) }))} />
        <Select
          showSearch style={{ minWidth: 300 }} placeholder="Chọn lớp" value={current?.classId} onChange={setClassId} loading={classes.isLoading} optionFilterProp="label"
          options={list.map((c) => ({
            value: c.classId,
            label: `${c.className} · ${c.campusName}${c.homeroomName ? ` · CN ${c.homeroomName}` : ''}${(term === 2 ? c.term2Closed : c.term1Closed) ? ' · đã chốt' : ''}`,
          }))}
        />
      </FilterBar>

      {!current && !classes.isLoading && <Card><Empty description="Chưa có lớp nào trong năm học này." /></Card>}
      {s && (
        <>
          {s.closed
            ? <InlineAlert type="success" title={`${termLabel(term)} đã chốt${s.closedByName ? ` bởi ${s.closedByName}` : ''}${s.closedAt ? ` lúc ${formatDateTime(s.closedAt)}` : ''}.`} />
            : term === 3
              ? <InlineAlert type="info" title="Kết quả cả năm tổng hợp từ hai học kỳ và khóa theo học kỳ II." />
              : s.canEditConduct
                ? <InlineAlert type="info" title="Đánh giá rèn luyện từng học sinh rồi lưu. Học lực tự tính từ điểm; cần đủ điểm và đủ rèn luyện mới chốt được." />
                : null}
          <Card className="table-card">
            <Table<SummaryRow> rowKey="studentId" size="small" pagination={false} loading={summary.isFetching} columns={columns} dataSource={s.rows} scroll={{ x: 'max-content' }} />
          </Card>
        </>
      )}
    </>
  );
}
