import { useQuery, useQueryClient } from '@tanstack/react-query';
import { Button, Card, DatePicker, Form, Input, Segmented, Select } from 'antd';
import dayjs from 'dayjs';
import type { Dayjs } from 'dayjs';
import { ArrowRight, CalendarClock, LockKeyhole, LockOpen, Save } from 'lucide-react';
import { useState } from 'react';
import { schApi } from '@/features/sch/api';
import { DataTable } from '@/shared/components/DataTable';
import { FilterBar } from '@/shared/components/FilterBar';
import { FormModal } from '@/shared/components/FormModal';
import { InlineAlert } from '@/shared/components/InlineAlert';
import { PageHeader } from '@/shared/components/PageHeader';
import { message } from '@/shared/lib/antdStatic';
import { confirmAction, showError } from '@/shared/lib/feedback';
import { formatDate, formatDateTime, toDateString } from '@/shared/lib/format';
import { filterByLabel } from '@/shared/lib/search';
import { grdApi } from '../api';
import { PeriodBar } from '../components/PeriodBar';
import { termLabel } from '../labels';
import { usePeriod } from '../usePeriod';
import type { GradeUnlockRow, GradeWindowSemester } from '../types';
import '../components/grade-window.css';

const DATE_FORMAT = 'DD/MM/YYYY';
const MAX_UNLOCK_DAYS = 30;
/** Hạn nhập điểm kết thúc muộn nhất 30 ngày sau ngày cuối học kỳ (khớp kiểm tra ở backend). */
const LATEST_AFTER_SEMESTER = 30;

const short = (d: Dayjs) => d.format('DD/MM');
const daysLeft = (until: string) => dayjs(until).startOf('day').diff(dayjs().startOf('day'), 'day');
const leftText = (n: number) => (n <= 0 ? 'hết hôm nay' : `còn ${n} ngày`);

/**
 * Thời hạn nhập điểm (BR-31). Mỗi học kỳ một thẻ: khoảng được nhập điểm trên dải thời gian của học kỳ, đổi hạn ngay trên thẻ.
 * Dưới là các sổ đang mở lại riêng sau hạn. Hiệu trưởng thay đổi; hiệu phó chỉ xem. Năm học chọn ở thanh lọc như các màn điểm khác.
 */
export function GradeWindowPage() {
  const qc = useQueryClient();
  const period = usePeriod();
  const [opening, setOpening] = useState(false);
  const effectiveYear = period.year?.academicYearId;

  const board = useQuery({
    queryKey: ['grd', 'gradeWindows', effectiveYear],
    queryFn: () => grdApi.gradeWindows(effectiveYear!),
    enabled: effectiveYear !== undefined,
  });
  const refresh = () => Promise.all([
    qc.invalidateQueries({ queryKey: ['grd'] }),
    qc.invalidateQueries({ queryKey: ['sch', 'years'] }),
  ]);
  const b = board.data;

  const close = (u: GradeUnlockRow) => confirmAction({
    title: `Đóng sổ ${u.subjectName} lớp ${u.className}?`,
    content: 'Sổ quay về theo hạn chung của học kỳ. Nếu học kỳ đã hết hạn thì giáo viên không nhập, sửa được nữa.',
    okText: 'Đóng sổ',
    onOk: async () => {
      try {
        await grdApi.closeGradebook(u.gradeUnlockId);
        await refresh();
        message.success('Đã đóng sổ.');
      } catch (e) {
        showError(e, 'Không đóng được sổ');
      }
    },
  });

  return (
    <>
      <PageHeader
        title="Thời hạn nhập điểm"
      />
      <FilterBar>
        <PeriodBar period={period} withSemester={false} />
      </FilterBar>
      {b?.resultsApproved && (
        <InlineAlert type="success" title={`Năm học ${b.yearName} đã duyệt kết quả, sổ điểm khóa hẳn.`} />
      )}

      <div className="gw-terms">
        {board.isLoading && <Card loading className="gw-term" />}
        {b && b.semesters.length === 0 && <Card className="gw-term"><p className="muted">Năm học chưa khai báo học kỳ.</p></Card>}
        {b?.semesters.map((s) => (
          <TermCard key={s.semesterId} s={s} yearId={b.yearId} canEdit={b.canEdit} onSaved={refresh} />
        ))}
      </div>

      <Card className="gw-unlocks">
        <div className="gw-unlocks__head">
          <h2 className="gw-unlocks__title">
            Sổ đang mở lại riêng {b && b.unlocks.length > 0 && <span className="gw-count">{b.unlocks.length}</span>}
          </h2>
          {b?.canEdit && b.semesters.length > 0 && (
            <Button icon={<LockOpen size={16} />} onClick={() => setOpening(true)}>Mở lại một sổ</Button>
          )}
        </div>
        <DataTable<GradeUnlockRow>
          rowKey="gradeUnlockId" loading={board.isLoading} dataSource={b?.unlocks ?? []} pagination={false}
          emptyText="Không có sổ nào đang mở ngoài hạn."
          columns={[
            {
              title: 'Sổ điểm', key: 'book',
              render: (_: unknown, u: GradeUnlockRow) => (
                <>
                  <strong>{u.subjectName}</strong> · Lớp {u.className}
                  <span className="cell-sub">{u.semesterName} · {u.campusName}</span>
                </>
              ),
            },
            {
              title: 'Mở đến', key: 'until', width: 160, className: 'tabular',
              render: (_: unknown, u: GradeUnlockRow) => {
                const n = daysLeft(u.until);
                return <>{formatDate(u.until)}<span className={`cell-sub${n <= 1 ? ' gw-soon' : ''}`}>{leftText(n)}</span></>;
              },
            },
            { title: 'Lý do', dataIndex: 'reason', render: (v: string | null) => v ?? <span className="muted">—</span> },
            {
              title: 'Người mở', key: 'by', width: 200,
              render: (_: unknown, u: GradeUnlockRow) => <>{u.unlockedByName ?? '—'}<span className="cell-sub tabular">{formatDateTime(u.unlockedAt)}</span></>,
            },
            ...(b?.canEdit ? [{
              title: '', key: 'actions', width: 120, align: 'right' as const,
              render: (_: unknown, u: GradeUnlockRow) => (
                <Button size="small" icon={<LockKeyhole size={14} />} onClick={() => close(u)}>Đóng sổ</Button>
              ),
            }] : []),
          ]}
        />
      </Card>

      {b && (
        <OpenGradebookModal
          open={opening} semesters={b.semesters} onClose={() => setOpening(false)}
          onDone={async () => { setOpening(false); await refresh(); }}
        />
      )}
    </>
  );
}

// ---------------------------------------------------------------- Thẻ một học kỳ

const PILL: Record<GradeWindowSemester['state'], string> = { Open: 'Đang mở', NotYet: 'Chưa tới hạn', Expired: 'Đã hết hạn', Locked: 'Khóa hẳn' };

function TermCard({ s, yearId, canEdit, onSaved }: { s: GradeWindowSemester; yearId: number; canEdit: boolean; onSaved: () => Promise<unknown> }) {
  const [editing, setEditing] = useState(false);
  const [range, setRange] = useState<[Dayjs, Dayjs] | null>(null);
  const [saving, setSaving] = useState(false);

  const today = dayjs().startOf('day');
  const semStart = dayjs(s.startDate);
  const semEnd = dayjs(s.endDate);
  const from = dayjs(s.effectiveFrom);
  const until = dayjs(s.effectiveUntil);
  const custom = s.entryFrom !== null;

  // Dải thời gian bao cả học kỳ và khoảng nhập điểm (hạn có thể kéo dài sau ngày cuối học kỳ).
  const start = from.isBefore(semStart) ? from : semStart;
  const end = until.isAfter(semEnd) ? until : semEnd;
  const span = Math.max(1, end.diff(start, 'day'));
  const pct = (d: Dayjs) => Math.min(100, Math.max(0, (d.diff(start, 'day') / span) * 100));
  const showToday = !today.isBefore(start) && !today.isAfter(end);

  const pill = s.state === 'Open' ? `Đang mở · ${leftText(until.diff(today, 'day'))}`
    : s.state === 'NotYet' ? `Mở sau ${from.diff(today, 'day')} ngày` : PILL[s.state];

  const save = async (value: [Dayjs, Dayjs] | null) => {
    setSaving(true);
    try {
      await schApi.years.setGradeWindow(yearId, s.semesterId, {
        from: value ? toDateString(value[0]) : null, until: value ? toDateString(value[1]) : null,
      });
      await onSaved();
      setEditing(false);
      message.success(value ? `Đã đổi hạn nhập điểm ${termLabel(s.semesterNo)}.` : `${termLabel(s.semesterNo)}: hạn nhập điểm về theo ngày học kỳ.`);
    } catch (e) {
      showError(e, 'Không lưu được thời hạn');
    } finally {
      setSaving(false);
    }
  };

  const startEdit = () => { setRange([from, until]); setEditing(true); };
  const outside = (d: Dayjs) => d.isBefore(semStart, 'day') || d.isAfter(semEnd.add(LATEST_AFTER_SEMESTER, 'day'), 'day');

  return (
    <article className={`gw-term gw-term--${s.state}`}>
      <header className="gw-term__head">
        <span className="gw-term__name">{termLabel(s.semesterNo)}</span>
        <span className={`gw-pill gw-pill--${s.state}`}>{pill}</span>
      </header>

      <div className="gw-term__range tabular">
        <span>{formatDate(s.effectiveFrom)}</span>
        <ArrowRight size={18} className="gw-term__arrow" />
        <span>{formatDate(s.effectiveUntil)}</span>
      </div>

      <div className="gw-track" aria-hidden>
        <div className="gw-track__sem" style={{ left: `${pct(semStart)}%`, width: `${pct(semEnd) - pct(semStart)}%` }} />
        <div className="gw-track__win" style={{ left: `${pct(from)}%`, width: `${Math.max(1, pct(until) - pct(from))}%` }} />
        {showToday && <div className="gw-track__today" style={{ left: `${pct(today)}%` }}><span>Hôm nay</span></div>}
      </div>
      <div className="gw-track__labels tabular"><span>{short(start)}</span><span>{short(end)}</span></div>

      {canEdit && s.state !== 'Locked' && (editing ? (
        <div className="gw-term__edit">
          <DatePicker.RangePicker
            format={DATE_FORMAT} value={range} allowClear={false} disabledDate={outside}
            onChange={(v) => setRange(v && v[0] && v[1] ? [v[0], v[1]] : null)} style={{ flex: 1, minWidth: 240 }}
          />
          <Button onClick={() => setEditing(false)}>Đóng</Button>
          <Button type="primary" icon={<Save size={16} />} loading={saving} disabled={!range} onClick={() => save(range)}>Lưu</Button>
        </div>
      ) : (
        <div className="gw-term__actions">
          <Button icon={<CalendarClock size={16} />} onClick={startEdit}>Đổi hạn</Button>
          {custom && <Button type="link" loading={saving} onClick={() => save(null)}>Về theo ngày học kỳ</Button>}
        </div>
      ))}
    </article>
  );
}

// ---------------------------------------------------------------- Mở lại một sổ

interface OpenValues { semesterId: number; classId: number; subjectId: number; until: Dayjs; reason: string }

function OpenGradebookModal({ open, semesters, onClose, onDone }: {
  open: boolean; semesters: GradeWindowSemester[]; onClose: () => void; onDone: () => Promise<void>;
}) {
  const [form] = Form.useForm<OpenValues>();
  const semesterId = Form.useWatch('semesterId', form);
  const classId = Form.useWatch('classId', form);
  const today = dayjs().startOf('day');
  // Mặc định học kỳ đang diễn ra; ngoài học kỳ thì học kỳ vừa qua gần nhất.
  const defaultSemester = semesters.find((s) => !today.isBefore(s.startDate) && !today.isAfter(s.endDate))
    ?? [...semesters].reverse().find((s) => today.isAfter(s.endDate)) ?? semesters[0];

  const books = useQuery({
    queryKey: ['grd', 'gradeWindowBooks', semesterId],
    queryFn: () => grdApi.gradeWindowBooks(semesterId),
    enabled: open && semesterId !== undefined,
  });
  const byGrade = new Map<number, { value: number; label: string }[]>();
  for (const c of books.data ?? []) byGrade.set(c.gradeLevel, [...(byGrade.get(c.gradeLevel) ?? []), { value: c.classId, label: `${c.className} · ${c.campusName}` }]);
  const classOptions = [...byGrade.entries()].map(([g, items]) => ({ label: `Khối ${g}`, options: items }));
  const subjects = books.data?.find((c) => c.classId === classId)?.subjects ?? [];

  const submit = async (v: OpenValues) => {
    await grdApi.openGradebook({ classId: v.classId, subjectId: v.subjectId, semesterId: v.semesterId, until: toDateString(v.until), reason: v.reason.trim() });
    message.success('Đã mở lại sổ.');
    await onDone();
  };

  return (
    <FormModal<OpenValues>
      open={open} title="Mở lại một sổ điểm" form={form} onClose={onClose} onSubmit={submit} okText="Mở sổ"
      initialValues={defaultSemester ? { semesterId: defaultSemester.semesterId, until: today.add(7, 'day') } : undefined}
    >
      <Form.Item label="Học kỳ" name="semesterId" rules={[{ required: true, message: 'Chọn học kỳ.' }]}>
        <Segmented
          options={semesters.map((s) => ({ value: s.semesterId, label: termLabel(s.semesterNo) }))}
          onChange={() => form.setFieldsValue({ classId: undefined, subjectId: undefined })}
        />
      </Form.Item>
      <div className="form-grid">
        <Form.Item label="Lớp" name="classId" rules={[{ required: true, message: 'Chọn lớp.' }]}>
          <Select
            showSearch filterOption={filterByLabel} placeholder="Chọn lớp" loading={books.isLoading} options={classOptions}
            onChange={() => form.setFieldValue('subjectId', undefined)}
            notFoundContent={books.isSuccess ? 'Học kỳ này chưa có thời khóa biểu phát hành.' : undefined}
          />
        </Form.Item>
        <Form.Item label="Môn" name="subjectId" rules={[{ required: true, message: 'Chọn môn.' }]}>
          <Select
            showSearch filterOption={filterByLabel} placeholder={classId ? 'Chọn môn' : 'Chọn lớp trước'} disabled={!classId}
            options={subjects.map((s) => ({ value: s.subjectId, label: s.name }))}
          />
        </Form.Item>
      </div>
      <Form.Item label="Mở đến hết ngày" name="until" rules={[{ required: true, message: 'Chọn ngày sổ tự khóa lại.' }]}>
        <DatePicker
          format={DATE_FORMAT} style={{ width: '100%' }} allowClear={false}
          disabledDate={(d) => d.isBefore(today, 'day') || d.isAfter(today.add(MAX_UNLOCK_DAYS, 'day'), 'day')}
          presets={[3, 7, 14, 30].map((n) => ({ label: `${n} ngày`, value: today.add(n, 'day') }))}
        />
      </Form.Item>
      <Form.Item label="Lý do" name="reason" rules={[{ required: true, whitespace: true, message: 'Ghi lý do mở lại sổ.' }]}>
        <Input.TextArea rows={2} maxLength={255} showCount placeholder="Ví dụ: giáo viên nhập nhầm điểm giữa kỳ của 2 em" />
      </Form.Item>
    </FormModal>
  );
}
