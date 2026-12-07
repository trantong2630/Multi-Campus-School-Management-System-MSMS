import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { Button, Card, DatePicker, Empty, Form, Input, InputNumber, Modal, Select, Table, Tag } from 'antd';
import dayjs from 'dayjs';
import { LockOpen, Save } from 'lucide-react';
import { useEffect, useMemo, useState } from 'react';
import { useAuth } from '@/app/AuthProvider';
import { FilterBar } from '@/shared/components/FilterBar';
import { InlineAlert } from '@/shared/components/InlineAlert';
import { PageHeader } from '@/shared/components/PageHeader';
import { message } from '@/shared/lib/antdStatic';
import { showError } from '@/shared/lib/feedback';
import { formatDate, toDateString } from '@/shared/lib/format';
import { grdApi } from '../api';
import { PeriodBar } from '../components/PeriodBar';
import { lockLabel } from '../labels';
import type { Gradebook, GradebookCellInput, GradebookColumn, GradebookRow } from '../types';
import { usePeriod } from '../usePeriod';

const cellKey = (studentId: number, c: Pick<GradebookColumn, 'kind' | 'seq'>) => `${studentId}:${c.kind}:${c.seq}`;
const fmt = (v: number | null) => (v === null ? '' : v.toFixed(1));

/**
 * Sổ điểm (BR-30, BR-31): chọn một sổ (lớp × môn) rồi nhập thẳng vào bảng. Môn tính điểm nhập 0–10, môn nhận xét chọn Đạt / Chưa đạt.
 * Cột nào không thuộc quyền của người đang xem thì chỉ đọc (cuối kỳ của môn tính điểm do nhân viên hành chính nhập từ file).
 * Sổ ngoài hạn nhập khóa lại, nêu rõ lý do; Hiệu trưởng mở lại được tới một ngày.
 */
export function GradebookPage() {
  const { user } = useAuth();
  const qc = useQueryClient();
  const period = usePeriod();
  const semesterId = period.semester?.semesterId;
  const [book, setBook] = useState<string>();
  const [edits, setEdits] = useState<Record<string, GradebookCellInput>>({});
  const [unlocking, setUnlocking] = useState(false);

  const options = useQuery({ queryKey: ['grd', 'gradebooks', semesterId], queryFn: () => grdApi.gradebooks(semesterId!), enabled: !!semesterId });
  const list = useMemo(
    () => [...(options.data ?? [])].sort((a, b) => Number(b.mine) - Number(a.mine) || a.className.localeCompare(b.className, 'vi') || a.subjectName.localeCompare(b.subjectName, 'vi')),
    [options.data],
  );
  const selected = list.find((o) => `${o.classId}:${o.subjectId}` === book) ?? list[0];
  useEffect(() => { setEdits({}); }, [selected?.classId, selected?.subjectId, semesterId]);

  const key = ['grd', 'gradebook', selected?.classId, selected?.subjectId, semesterId];
  const data = useQuery({
    queryKey: key,
    queryFn: () => grdApi.gradebook(selected!.classId, selected!.subjectId, semesterId!),
    enabled: !!selected && !!semesterId,
  });
  const gb = data.data;

  const save = useMutation({
    mutationFn: () => grdApi.saveGradebook({ classId: gb!.classId, subjectId: gb!.subjectId, semesterId: gb!.semesterId, cells: Object.values(edits) }),
    onSuccess: (fresh) => {
      qc.setQueryData(key, fresh);
      setEdits({});
      message.success('Đã lưu sổ điểm.');
    },
    onError: (e) => showError(e, 'Không lưu được sổ điểm'),
  });

  const editable = gb && (gb.lockState === 'Open' || gb.lockState === 'Unlocked');
  const dirty = Object.keys(edits).length;

  const setValue = (row: GradebookRow, col: GradebookColumn, value: number | null, passed: boolean | null) => {
    const original = row.cells.find((c) => c.kind === col.kind && c.seq === col.seq);
    const k = cellKey(row.studentId, col);
    setEdits((prev) => {
      const next = { ...prev };
      if ((original?.value ?? null) === value && (original?.passed ?? null) === passed) delete next[k];
      else next[k] = { studentId: row.studentId, kind: col.kind, seq: col.seq, value, passed };
      return next;
    });
  };

  const columns = [
    { title: 'STT', width: 56, render: (_: unknown, __: GradebookRow, i: number) => i + 1 },
    { title: 'Họ và tên', dataIndex: 'fullName', fixed: 'left' as const, width: 220, render: (v: string, r: GradebookRow) => <><strong>{v}</strong><div className="muted">{r.personCode}</div></> },
    ...(gb?.columns ?? []).map((col) => ({
      title: col.label,
      width: 104,
      align: 'center' as const,
      render: (_: unknown, row: GradebookRow) => {
        const cell = row.cells.find((c) => c.kind === col.kind && c.seq === col.seq);
        const e = edits[cellKey(row.studentId, col)];
        const value = e ? e.value : cell?.value ?? null;
        const passed = e ? e.passed : cell?.passed ?? null;
        const canEdit = editable && col.editable;
        if (gb!.assessmentType === 'Comment') {
          return canEdit
            ? <Select size="small" allowClear style={{ width: 96 }} value={passed === null ? undefined : passed ? 'yes' : 'no'} placeholder="—"
                options={[{ value: 'yes', label: 'Đạt' }, { value: 'no', label: 'Chưa đạt' }]}
                onChange={(v) => setValue(row, col, null, v === undefined ? null : v === 'yes')} />
            : passed === null ? '—' : <Tag color={passed ? 'green' : 'red'}>{passed ? 'Đạt' : 'Chưa đạt'}</Tag>;
        }
        return canEdit
          ? <InputNumber size="small" min={0} max={10} step={0.1} precision={1} controls={false} style={{ width: 72 }} value={value}
              status={e ? 'warning' : undefined} onChange={(v) => setValue(row, col, v === null ? null : Number(v), null)} />
          : <span>{fmt(value) || '—'}</span>;
      },
    })),
    {
      title: gb?.assessmentType === 'Comment' ? 'Kết quả' : 'ĐTB học kỳ', width: 110, align: 'center' as const, fixed: 'right' as const,
      render: (_: unknown, row: GradebookRow) => gb?.assessmentType === 'Comment'
        ? (row.passed === null ? '—' : <Tag color={row.passed ? 'green' : 'red'}>{row.passed ? 'Đạt' : 'Chưa đạt'}</Tag>)
        : <strong>{row.average === null ? '—' : row.average.toFixed(1)}</strong>,
    },
  ];

  return (
    <>
      <PageHeader
        title="Sổ điểm"
        extra={editable && (
          <Button type="primary" icon={<Save size={16} />} disabled={!dirty} loading={save.isPending} onClick={() => save.mutate()}>
            {dirty ? `Lưu ${dirty} ô đã sửa` : 'Lưu'}
          </Button>
        )}
      />
      <FilterBar>
        <PeriodBar period={period} />
        <Select
          showSearch
          style={{ minWidth: 280 }}
          placeholder="Chọn lớp và môn"
          value={selected ? `${selected.classId}:${selected.subjectId}` : undefined}
          onChange={setBook}
          loading={options.isLoading}
          optionFilterProp="label"
          options={list.map((o) => ({
            value: `${o.classId}:${o.subjectId}`,
            label: `${o.className} · ${o.subjectName}${o.mine ? ' (tôi dạy)' : ''}`,
          }))}
        />
      </FilterBar>

      {!selected && !options.isLoading && (
        <Card><Empty description="Chưa có sổ điểm nào trong học kỳ này. Sổ điểm lấy từ thời khóa biểu đã phát hành." /></Card>
      )}
      {gb && (
        <>
          <div className="grd-meta">
            <Tag color={editable ? 'green' : 'default'}>{lockLabel[gb.lockState]}</Tag>
            <span className="muted">
              Hạn nhập {formatDate(gb.entryFrom)} – {formatDate(gb.entryUntil)}
              {gb.unlockedUntil && ` · được mở lại tới ${formatDate(gb.unlockedUntil)}`}
              {gb.assessmentType === 'Score' ? ` · ${gb.regularCount} cột thường xuyên` : ' · môn nhận xét'}
            </span>
            {gb.canUnlock && !editable && gb.lockState !== 'YearApproved' && (
              <Button size="small" icon={<LockOpen size={14} />} onClick={() => setUnlocking(true)}>Mở lại sổ</Button>
            )}
          </div>
          {!editable && gb.lockMessage && <InlineAlert type="info" title={gb.lockMessage} />}
          {editable && user?.accountType !== 'Teacher' && <InlineAlert type="info" title="Bạn đang xem sổ điểm. Giáo viên bộ môn nhập điểm thường xuyên và giữa kỳ." />}
          <Card className="table-card">
            <Table<GradebookRow>
              rowKey="studentId" size="small" pagination={false} loading={data.isFetching} columns={columns} dataSource={gb.rows}
              scroll={{ x: 'max-content' }}
            />
          </Card>
          <UnlockModal open={unlocking} gb={gb} onClose={() => setUnlocking(false)} onDone={(fresh) => { qc.setQueryData(key, fresh); setUnlocking(false); message.success('Đã mở lại sổ điểm.'); }} />
        </>
      )}
    </>
  );
}

function UnlockModal({ open, gb, onClose, onDone }: { open: boolean; gb: Gradebook; onClose: () => void; onDone: (g: Gradebook) => void }) {
  const [form] = Form.useForm<{ until: dayjs.Dayjs; reason: string }>();
  const run = useMutation({
    mutationFn: (v: { until: dayjs.Dayjs; reason: string }) =>
      grdApi.unlock({ classId: gb.classId, subjectId: gb.subjectId, semesterId: gb.semesterId, until: toDateString(v.until), reason: v.reason }),
    onSuccess: onDone,
    onError: (e) => showError(e, 'Không mở lại được sổ điểm'),
  });
  return (
    <Modal title={`Mở lại sổ ${gb.className} · ${gb.subjectName}`} open={open} onCancel={onClose} okText="Mở lại sổ" cancelText="Đóng"
      confirmLoading={run.isPending} onOk={() => form.validateFields().then((v) => run.mutate(v))} destroyOnClose centered>
      <p className="muted">Giáo viên nhập, sửa được tới hết ngày bạn chọn (tối đa 30 ngày). Việc mở lại được ghi vào nhật ký.</p>
      <Form form={form} layout="vertical" initialValues={{ until: dayjs().add(7, 'day') }}>
        <Form.Item name="until" label="Cho phép sửa đến hết ngày" rules={[{ required: true, message: 'Chọn ngày.' }]}>
          <DatePicker format="DD/MM/YYYY" disabledDate={(d) => d.isBefore(dayjs(), 'day') || d.isAfter(dayjs().add(30, 'day'), 'day')} />
        </Form.Item>
        <Form.Item name="reason" label="Lý do" rules={[{ required: true, message: 'Nhập lý do.' }, { max: 300, message: 'Tối đa 300 ký tự.' }]}>
          <Input.TextArea rows={3} maxLength={300} placeholder="Ví dụ: sửa điểm nhập nhầm sau khi đối chiếu bài kiểm tra" />
        </Form.Item>
      </Form>
    </Modal>
  );
}
