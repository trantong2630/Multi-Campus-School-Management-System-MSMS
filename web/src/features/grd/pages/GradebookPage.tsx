import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { Button, Card, DatePicker, Empty, Form, Input, InputNumber, Modal, Select, Table, Tag } from 'antd';
import dayjs from 'dayjs';
import { FileDown, FileUp, LockOpen, Save, Undo2 } from 'lucide-react';
import { useEffect, useMemo, useRef, useState } from 'react';
import { useSearchParams } from 'react-router-dom';
import { DataTable } from '@/shared/components/DataTable';
import { FilterBar } from '@/shared/components/FilterBar';
import { InlineAlert } from '@/shared/components/InlineAlert';
import { PageHeader } from '@/shared/components/PageHeader';
import { message } from '@/shared/lib/antdStatic';
import { blobErrorMessage, downloadFile } from '@/shared/lib/download';
import { showError } from '@/shared/lib/feedback';
import { formatDate, toDateString } from '@/shared/lib/format';
import { grdApi, type BookKey } from '../api';
import { ClassFacts, GradeFilter, PickSelect, PupilSearch, gradesOf, matchesPupil, type PickItem } from '../components/ClassSelect';
import { PeriodBar } from '../components/PeriodBar';
import '../components/grd.css';
import { lockLabel } from '../labels';
import type { Gradebook, GradebookCellInput, GradebookOption, GradebookColumn, GradebookImport, GradebookRow, GradeImportError } from '../types';
import { usePeriod } from '../usePeriod';

const cellKey = (studentId: number, c: Pick<GradebookColumn, 'kind' | 'seq'>) => `${studentId}:${c.kind}:${c.seq}`;
const fmt = (v: number | null) => (v === null ? '' : v.toFixed(1));

/**
 * Sổ điểm (BR-30, BR-31): chọn học kỳ, lớp rồi môn (cùng thanh chọn với các màn điểm khác) và nhập thẳng vào bảng. Giáo viên: lớp mình dạy
 * lên đầu, lớp chủ nhiệm không dạy môn nào xếp nhóm riêng; trong lớp chủ nhiệm, môn mình dạy tách khỏi môn chỉ xem. Đổi lớp giữ nguyên môn
 * nếu lớp mới có môn đó. Giáo viên dạy sổ nhập thường xuyên, giữa kỳ, cuối kỳ; nhập nhanh bằng
 * file Excel của sổ (tải file mẫu đã điền sẵn học sinh và điểm đã có → điền → nhập lại → soát các ô được tô → Lưu). Người chỉ xem có nút Xuất Excel.
 * Mở thẳng một sổ qua ?classId=&subjectId=&semesterId= (từ màn Kết quả học tập).
 */
export function GradebookPage() {
  const qc = useQueryClient();
  const period = usePeriod();
  const [params] = useSearchParams();
  const semesterId = period.semester?.semesterId;
  const [pickedClass, setPickedClass] = useState<number>();
  const [pickedSubject, setPickedSubject] = useState<number>();
  const [edits, setEdits] = useState<Record<string, GradebookCellInput>>({});
  const [unlocking, setUnlocking] = useState(false);
  const [importErrors, setImportErrors] = useState<GradebookImport | null>(null);
  const fileInput = useRef<HTMLInputElement>(null);

  // Mở từ liên kết: chọn đúng năm, học kỳ và sổ một lần khi danh sách năm học đã tải.
  const linked = useRef(false);
  useEffect(() => {
    if (linked.current || period.years.length === 0) return;
    linked.current = true;
    const sem = Number(params.get('semesterId'));
    const year = period.years.find((y) => y.semesters.some((s) => s.semesterId === sem));
    if (year) { period.setYear(year.academicYearId); period.setSemester(sem); }
    if (params.get('classId') && params.get('subjectId')) { setPickedClass(Number(params.get('classId'))); setPickedSubject(Number(params.get('subjectId'))); }
  }, [period, params]);

  const options = useQuery({ queryKey: ['grd', 'gradebooks', semesterId], queryFn: () => grdApi.gradebooks(semesterId!), enabled: !!semesterId });
  const books = useMemo(() => options.data ?? [], [options.data]);
  const teacher = books.some((o) => o.mine);
  const grades = useMemo(() => gradesOf(books), [books]);
  const [grade, setGrade] = useState<number>();
  const [search, setSearch] = useState('');
  const classItems = useMemo<PickItem[]>(() => {
    const byClass = new Map<number, { o: GradebookOption; mine: boolean }>();
    for (const o of books) {
      if (grade !== undefined && o.gradeLevel !== grade) continue;
      const e = byClass.get(o.classId);
      if (!e) byClass.set(o.classId, { o, mine: o.mine });
      else if (o.mine) e.mine = true;
    }
    return [...byClass.values()]
      .sort((a, b) => Number(b.mine) - Number(a.mine) || a.o.gradeLevel - b.o.gradeLevel || a.o.className.localeCompare(b.o.className, 'vi'))
      .map(({ o, mine }) => ({ value: o.classId, label: o.className, group: teacher ? (mine ? 'Lớp tôi dạy' : 'Lớp chủ nhiệm') : o.campusName }));
  }, [books, teacher, grade]);
  const classId = classItems.find((c) => c.value === pickedClass)?.value ?? classItems[0]?.value;
  const subjects = books.filter((o) => o.classId === classId)
    .sort((a, b) => Number(b.mine) - Number(a.mine) || a.subjectName.localeCompare(b.subjectName, 'vi'));
  const mixed = subjects.some((o) => o.mine) && subjects.some((o) => !o.mine);
  const subjectItems: PickItem[] = subjects.map((o) => ({ value: o.subjectId, label: o.subjectName, group: mixed ? (o.mine ? 'Tôi dạy' : 'Chỉ xem') : undefined }));
  const selected = subjects.find((o) => o.subjectId === pickedSubject) ?? subjects.find((o) => o.mine) ?? subjects[0];
  useEffect(() => { setEdits({}); }, [selected?.classId, selected?.subjectId, semesterId]);

  const bookKey: BookKey | undefined = selected && semesterId ? { classId: selected.classId, subjectId: selected.subjectId, semesterId } : undefined;
  const key = ['grd', 'gradebook', bookKey?.classId, bookKey?.subjectId, bookKey?.semesterId];
  const data = useQuery({ queryKey: key, queryFn: () => grdApi.gradebook(bookKey!), enabled: !!bookKey });
  const gb = data.data;

  const save = useMutation({
    mutationFn: () => grdApi.saveGradebook({ ...bookKey!, cells: Object.values(edits) }),
    onSuccess: (fresh) => {
      qc.setQueryData(key, fresh);
      setEdits({});
      message.success('Đã lưu sổ điểm.');
    },
    onError: (e) => showError(e, 'Không lưu được sổ điểm'),
  });

  const readFile = useMutation({
    mutationFn: (file: File) => grdApi.readGradebookFile(bookKey!, file),
    onSuccess: (r) => {
      if (!r.accepted) { setImportErrors(r); return; }
      if (r.cells.length === 0) { message.info('File không khác gì sổ hiện tại.'); return; }
      setEdits((prev) => {
        const next = { ...prev };
        for (const c of r.cells) next[cellKey(c.studentId, c)] = c;
        return next;
      });
      message.success(`Đã điền ${r.cells.length} ô từ file. Soát lại các ô được tô rồi bấm Lưu.`);
    },
    onError: (e) => showError(e, 'Không đọc được file'),
  });

  const canEnter = !!gb?.columns.some((c) => c.editable);
  const dirty = Object.keys(edits).length;

  const download = async () => {
    try { await downloadFile('/grd/gradebook/excel', { ...bookKey }); }
    catch (e) { message.error(await blobErrorMessage(e) ?? 'Không tải được file.'); }
  };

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
    { title: 'STT', width: 56, render: (_: unknown, r: GradebookRow) => (gb?.rows ?? []).indexOf(r) + 1 },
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
        if (gb!.assessmentType === 'Comment') {
          return col.editable
            ? <Select size="small" allowClear style={{ width: 96 }} value={passed === null ? undefined : passed ? 'yes' : 'no'} placeholder="—"
                status={e ? 'warning' : undefined}
                options={[{ value: 'yes', label: 'Đạt' }, { value: 'no', label: 'Chưa đạt' }]}
                onChange={(v) => setValue(row, col, null, v === undefined ? null : v === 'yes')} />
            : passed === null ? '—' : <Tag color={passed ? 'green' : 'red'}>{passed ? 'Đạt' : 'Chưa đạt'}</Tag>;
        }
        return col.editable
          ? <InputNumber size="small" min={0} max={10} step={0.1} precision={1} controls={false} style={{ width: 72 }} value={value}
              status={e ? 'warning' : undefined} onChange={(v) => setValue(row, col, v === null ? null : Number(v), null)} />
          : <span>{fmt(value) || '—'}</span>;
      },
    })),
    {
      title: gb?.assessmentType === 'Comment' ? 'Kết quả' : 'ĐTB học kỳ', width: 110, align: 'center' as const, fixed: 'right' as const,
      render: (_: unknown, row: GradebookRow) => gb?.assessmentType === 'Comment'
        ? (row.passed === null ? '—' : <Tag color={row.passed ? 'green' : 'red'}>{row.passed ? 'Đạt' : 'Chưa đạt'}</Tag>)
        : <strong className={row.average !== null && row.average < 5 ? 'grd-low' : undefined}>{row.average === null ? '—' : row.average.toFixed(1)}</strong>,
    },
  ];

  return (
    <>
      <PageHeader
        title={selected ? `Sổ điểm · Lớp ${selected.className} · ${selected.subjectName}` : 'Sổ điểm'}
        extra={gb && (canEnter ? (
          <>
            <Button icon={<FileDown size={16} />} onClick={download}>Tải file mẫu</Button>
            <Button icon={<FileUp size={16} />} loading={readFile.isPending} onClick={() => fileInput.current?.click()}>Nhập từ Excel</Button>
            {dirty > 0 && <Button icon={<Undo2 size={16} />} onClick={() => setEdits({})}>Bỏ thay đổi</Button>}
            <Button type="primary" icon={<Save size={16} />} disabled={!dirty} loading={save.isPending} onClick={() => save.mutate()}>
              {dirty ? `Lưu ${dirty} ô` : 'Lưu'}
            </Button>
          </>
        ) : <Button icon={<FileDown size={16} />} onClick={download}>Xuất Excel</Button>)}
      />
      <input
        ref={fileInput} type="file" accept=".xlsx" hidden
        onChange={(e) => { const f = e.target.files?.[0]; e.target.value = ''; if (f) readFile.mutate(f); }}
      />
      <FilterBar>
        <PeriodBar period={period} />
        <GradeFilter grades={grades} value={grade} onChange={setGrade} />
        <PickSelect label="Lớp" placeholder="Chọn lớp" loading={options.isLoading} items={classItems} value={classId} onChange={setPickedClass} />
        <PickSelect label="Môn" placeholder="Chọn môn" width={190} items={subjectItems} value={selected?.subjectId} onChange={setPickedSubject} />
        <PupilSearch value={search} onChange={setSearch} />
      </FilterBar>

      {!selected && !options.isLoading && (
        <Card><Empty description="Chưa có sổ điểm nào trong học kỳ này." /></Card>
      )}
      {gb && (
        <>
          <div className="grd-panel">
            <div className="grd-panel__row">
              <ClassFacts
                term={period.semester?.semesterNo ?? 1} campus={selected!.campusName} count={gb.rows.length}
                tag={!canEnter && (gb.lockState === 'Open' || gb.lockState === 'Unlocked') ? 'Chỉ xem' : undefined}
              />
              <div className="grd-meta" style={{ marginBottom: 0 }}>
                <span className={`grd-state grd-state--${gb.lockState}`}>{lockLabel[gb.lockState]}</span>
                <span className="grd-meta__range">
                  {gb.unlockedUntil ? `Mở lại tới ${formatDate(gb.unlockedUntil)}` : `${formatDate(gb.entryFrom)} – ${formatDate(gb.entryUntil)}`}
                </span>
                {gb.canUnlock && gb.lockState !== 'Open' && gb.lockState !== 'Unlocked' && gb.lockState !== 'YearApproved' && (
                  <Button size="small" icon={<LockOpen size={14} />} onClick={() => setUnlocking(true)}>Mở lại sổ</Button>
                )}
              </div>
            </div>
          </div>
          {gb.lockMessage && <InlineAlert type="info" title={gb.lockMessage} />}
          <Card className="table-card">
            <Table<GradebookRow>
              rowKey="studentId" size="small" pagination={false} loading={data.isFetching} columns={columns} dataSource={gb.rows.filter((r) => matchesPupil(r, search))}
              scroll={{ x: 'max-content' }}
            />
          </Card>
          <UnlockModal open={unlocking} gb={gb} onClose={() => setUnlocking(false)} onDone={(fresh) => { qc.setQueryData(key, fresh); setUnlocking(false); message.success('Đã mở lại sổ điểm.'); }} />
        </>
      )}
      <ImportErrorsModal result={importErrors} onClose={() => setImportErrors(null)} />
    </>
  );
}

/** File có ô sai: không điền gì vào sổ, liệt kê đúng dòng và lý do để sửa file rồi nhập lại. */
function ImportErrorsModal({ result, onClose }: { result: GradebookImport | null; onClose: () => void }) {
  return (
    <Modal open={!!result} title={result ? `File chưa nhận · ${result.totalErrors} lỗi` : ''} onCancel={onClose} footer={<Button onClick={onClose}>Đóng</Button>} width={720} centered>
      <DataTable<GradeImportError>
        rowKey={(r) => `${r.row}|${r.message}`}
        dataSource={result?.errors ?? []}
        pagination={{ pageSize: 10, hideOnSinglePage: true }}
        columns={[
          { title: 'Dòng', dataIndex: 'row', width: 70, align: 'center' },
          { title: 'Mã HS', dataIndex: 'personCode', width: 120 },
          { title: 'Họ và tên', dataIndex: 'fullName', width: 200 },
          { title: 'Lỗi', dataIndex: 'message' },
        ]}
      />
    </Modal>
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
      <Form form={form} layout="vertical" initialValues={{ until: dayjs().add(7, 'day') }}>
        <Form.Item name="until" label="Cho phép sửa đến hết ngày" rules={[{ required: true, message: 'Chọn ngày.' }]}>
          <DatePicker format="DD/MM/YYYY" disabledDate={(d) => d.isBefore(dayjs(), 'day') || d.isAfter(dayjs().add(30, 'day'), 'day')} />
        </Form.Item>
        <Form.Item name="reason" label="Lý do" rules={[{ required: true, message: 'Nhập lý do.' }, { max: 255, message: 'Tối đa 255 ký tự.' }]}>
          <Input.TextArea rows={3} maxLength={255} />
        </Form.Item>
      </Form>
    </Modal>
  );
}
