import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { Button, Card, DatePicker, Form, Input, Segmented, Select } from 'antd';
import { message } from '@/shared/lib/antdStatic';
import dayjs from 'dayjs';
import type { Dayjs } from 'dayjs';
import { Plus, Trash2 } from 'lucide-react';
import { useMemo, useState } from 'react';
import { useAuth } from '@/app/AuthProvider';
import { DataTable } from '@/shared/components/DataTable';
import { FilterBar } from '@/shared/components/FilterBar';
import { FormModal } from '@/shared/components/FormModal';
import { InlineAlert } from '@/shared/components/InlineAlert';
import { PageHeader } from '@/shared/components/PageHeader';
import { RowActions } from '@/shared/components/RowActions';
import { confirmAction, showError } from '@/shared/lib/feedback';
import { formatDate, sessionOfDayLabel, toDateString, weekdayOfDate } from '@/shared/lib/format';
import { schApi } from '../api';
import { HolidayCalendar } from '../components/HolidayCalendar';
import { groupHolidays, type HolidayGroup } from '../holidayGroups';
import { useCampuses, useCurrentYear, useYears } from '../hooks/useCatalogs';
import '../components/school.css';
import type { Holiday } from '../types';

interface FormValues { dates: [Dayjs, Dayjs]; scope: number | 0; session: SessionChoice; reason?: string }

/** Buổi nghỉ trong form: cả ngày hoặc một buổi; gửi lên server là null / Morning / Afternoon. */
type SessionChoice = 'AllDay' | 'Morning' | 'Afternoon';
const SESSION_OPTIONS: { value: SessionChoice; label: string }[] = [
  { value: 'AllDay', label: 'Cả ngày' },
  { value: 'Morning', label: 'Sáng' },
  { value: 'Afternoon', label: 'Chiều' },
];
const toSessionOfDay = (v?: SessionChoice) => (v === 'Morning' || v === 'Afternoon' ? v : undefined);

const WHOLE_SCHOOL = 0;
/** Khớp CalendarService.MaxHolidayRangeDays ở server. */
const MAX_RANGE_DAYS = 31;
type ScopeFilter = 'all' | 'school' | number;

export function HolidaysPage() {
  const { user } = useAuth();
  const canWrite = user?.accountType === 'SchoolAdmin';
  const qc = useQueryClient();
  const years = useYears();
  const { current } = useCurrentYear();
  const campuses = useCampuses();
  const [yearId, setYearId] = useState<number | undefined>();
  // Bộ lọc phạm vi: 'all' = mọi ngày nghỉ, 'school' = chỉ ngày nghỉ toàn trường, số = chỉ ngày nghỉ riêng của phân hiệu đó.
  const [scopeFilter, setScopeFilter] = useState<ScopeFilter>('all');
  const campusId = typeof scopeFilter === 'number' ? scopeFilter : undefined;
  const [view, setView] = useState<'calendar' | 'list'>('calendar');
  const [monthPick, setMonthPick] = useState<Dayjs | null>(null);
  const [adding, setAdding] = useState<{ date?: Dayjs } | null>(null);
  const [form] = Form.useForm<FormValues>();
  const pickedDates = Form.useWatch('dates', form);
  const [pickedFrom, pickedTo] = pickedDates ?? [];
  const pickedScope = Form.useWatch('scope', form);
  const pickedSession = toSessionOfDay(Form.useWatch('session', form));

  const effectiveYear = yearId ?? current?.academicYearId;
  // Tải cả năm một lần rồi lọc ở trình duyệt: một năm chỉ vài chục ngày nghỉ.
  const allHolidays = useQuery({
    queryKey: ['sch', 'holidays', effectiveYear],
    queryFn: () => schApi.holidays.list({ yearId: effectiveYear }),
    enabled: effectiveYear !== undefined,
  });
  const holidays = {
    ...allHolidays,
    data: allHolidays.data?.filter((h) => scopeFilter === 'all'
      || (scopeFilter === 'school' ? h.campusId === null : h.campusId === scopeFilter)),
  };
  const campusCode = new Map((campuses.data ?? []).map((c) => [c.campusId, c.code]));
  /** Nhãn ngắn của phạm vi để ghi lên viên lịch: "Toàn trường" hoặc mã phân hiệu (PH2…). */
  const scopeShort = (h: Holiday) => h.campusId === null ? 'Toàn trường' : campusCode.get(h.campusId) ?? h.campusName ?? 'Phân hiệu';

  const refresh = () => qc.invalidateQueries({ queryKey: ['sch', 'holidays'] });
  const remove = useMutation({
    mutationFn: (h: Holiday) => schApi.holidays.remove(h.holidayId),
    onSuccess: () => { void refresh(); message.success('Đã xóa ngày nghỉ.'); },
    onError: (e) => showError(e),
  });
  const removeGroup = useMutation({
    mutationFn: (g: HolidayGroup) => schApi.holidays.removeMany(g.days.map((d) => d.holidayId)),
    onSuccess: (_, g) => { void refresh(); message.success(`Đã xóa đợt nghỉ ${g.days.length} ngày.`); },
    onError: (e) => showError(e),
  });
  const groups = useMemo(() => groupHolidays(holidays.data ?? []), [holidays.data]);

  // Khai ngày nghỉ hủy luôn các tiết chưa khóa trong các ngày đó, nên báo số tiết trước khi lưu (BR-08).
  const impact = useQuery({
    queryKey: ['sch', 'holidays', 'impact', pickedFrom ? toDateString(pickedFrom) : null, pickedTo ? toDateString(pickedTo) : null, pickedScope, pickedSession ?? null],
    queryFn: () => schApi.holidays.impact({
      campusId: pickedScope ? pickedScope : undefined, date: toDateString(pickedFrom!), endDate: toDateString(pickedTo!), sessionOfDay: pickedSession,
    }),
    enabled: adding !== null && !!pickedFrom && !!pickedTo && pickedScope !== undefined,
  });
  const manyDays = !!pickedFrom && !!pickedTo && !pickedFrom.isSame(pickedTo, 'day');
  const impactWhen = pickedSession
    ? `Buổi ${sessionOfDayLabel(pickedSession).toLowerCase()} ${manyDays ? 'các ngày này' : 'ngày này'}`
    : manyDays ? 'Các ngày này' : 'Ngày này';

  // Một ngày hay cả đợt (nghỉ Tết) đều gửi một khoảng; server bỏ qua Chủ nhật và ngày đã khai, lưu tất cả trong một lần.
  const save = async (v: FormValues) => {
    const [from, to] = v.dates;
    const r = await schApi.holidays.createRange({
      academicYearId: effectiveYear, campusId: v.scope === WHOLE_SCHOOL ? null : v.scope,
      startDate: toDateString(from), endDate: toDateString(to), reason: v.reason, sessionOfDay: toSessionOfDay(v.session) ?? null,
    });
    await refresh();
    const skipped = [
      r.skippedSundays > 0 && `bỏ qua ${r.skippedSundays} Chủ nhật`,
      r.skippedExisting > 0 && `${r.skippedExisting} ngày đã khai từ trước`,
    ].filter(Boolean).join(', ');
    const half = toSessionOfDay(v.session);
    message.success((r.created > 0 ? `Đã khai báo ${r.created} ${half ? `ngày nghỉ buổi ${sessionOfDayLabel(half).toLowerCase()}` : 'ngày nghỉ'}` : 'Đã cập nhật ngày nghỉ')
      + (r.extendedToFullDay > 0 ? `, ${r.extendedToFullDay} ngày đã nghỉ một buổi nay thành nghỉ cả ngày` : '')
      + (r.cancelledSessions > 0 ? ` và hủy ${r.cancelledSessions} tiết` : '')
      + (skipped ? ` (${skipped})` : '') + '.');
  };

  const yearRange = years.data?.find((y) => y.academicYearId === effectiveYear);

  // Mở lịch ở tháng hiện tại nếu nằm trong năm học, không thì ở tháng đầu hoặc cuối năm học gần nhất; đổi năm học thì chọn lại.
  const defaultMonth = () => {
    const now = dayjs();
    if (!yearRange) return now.startOf('month');
    if (now.isBefore(yearRange.startDate, 'day')) return dayjs(yearRange.startDate).startOf('month');
    if (now.isAfter(yearRange.endDate, 'day')) return dayjs(yearRange.endDate).startOf('month');
    return now.startOf('month');
  };
  const month = monthPick ?? defaultMonth();

  const askRemove = (h: Holiday) => confirmAction({
    title: `Xóa ngày nghỉ ${formatDate(h.holidayDate)}?`,
    content: 'Xóa không khôi phục các tiết đã bị hủy trước đó. Muốn dạy lại thì thêm tiết bù.',
    okText: 'Xóa', danger: true, onOk: () => remove.mutateAsync(h).catch(() => undefined),
  });
  const askRemoveGroup = (g: HolidayGroup) => g.days.length === 1 ? askRemove(g.days[0]) : confirmAction({
    title: `Xóa đợt nghỉ ${formatDate(g.from)} – ${formatDate(g.to)} (${g.days.length} ngày)?`,
    content: 'Xóa cả đợt trong một lần. Xóa không khôi phục các tiết đã bị hủy trước đó. Muốn dạy lại thì thêm tiết bù hoặc phát hành lại thời khóa biểu.',
    okText: 'Xóa cả đợt', danger: true, onOk: () => removeGroup.mutateAsync(g).catch(() => undefined),
  });

  return (
    <>
      <PageHeader
        title="Ngày nghỉ"
        extra={canWrite && <Button type="primary" icon={<Plus size={16} />} onClick={() => setAdding({})} disabled={!effectiveYear}>Thêm ngày nghỉ</Button>}
      />
      <FilterBar>
        <Segmented<'calendar' | 'list'>
          value={view} onChange={setView}
          options={[{ value: 'calendar', label: 'Lịch' }, { value: 'list', label: 'Danh sách' }]}
        />
        <Select
          placeholder="Năm học" value={effectiveYear} onChange={(v) => { setYearId(v); setMonthPick(null); }}
          options={years.data?.map((y) => ({ value: y.academicYearId, label: `Năm học ${y.name}` }))}
        />
        <Select<ScopeFilter>
          value={scopeFilter} onChange={setScopeFilter} style={{ minWidth: 220 }}
          options={[
            { value: 'all', label: 'Tất cả' },
            { value: 'school', label: 'Toàn trường' },
            ...(campuses.data?.map((c) => ({ value: c.campusId, label: c.name })) ?? []),
          ]}
        />
      </FilterBar>
      {view === 'calendar' && yearRange && (
        <HolidayCalendar
          month={month} onMonthChange={setMonthPick} yearStart={yearRange.startDate} yearEnd={yearRange.endDate}
          holidays={holidays.data ?? []} canWrite={canWrite} onAdd={(date) => setAdding({ date })} onRemove={askRemove}
          scopeLabel={scopeShort}
        />
      )}
      {view === 'list' && (
      <Card className="table-card">
        {/* Mỗi dòng là một đợt (các ngày liền nhau, cùng phạm vi, cùng lý do); mở ra để xem hoặc xóa lẻ từng ngày. */}
        <DataTable<HolidayGroup>
          rowKey="key" loading={holidays.isLoading || years.isLoading} dataSource={groups}
          emptyText="Chưa khai ngày nghỉ nào trong năm học này."
          expandable={{
            rowExpandable: (g) => g.days.length > 1,
            expandedRowRender: (g) => (
              <ul className="holiday-days">
                {g.days.map((d) => (
                  <li key={d.holidayId}>
                    <span className="tabular">{weekdayOfDate(d.holidayDate)}, {formatDate(d.holidayDate)}</span>
                    {canWrite && (
                      <Button type="text" size="small" danger icon={<Trash2 size={14} />} onClick={() => askRemove(d)}>Xóa ngày này</Button>
                    )}
                  </li>
                ))}
              </ul>
            ),
          }}
          columns={[
            {
              title: 'Thời gian', key: 'range', width: 260, className: 'tabular',
              render: (_: unknown, g: HolidayGroup) => g.days.length === 1
                ? `${weekdayOfDate(g.from)}, ${formatDate(g.from)}`
                : `${formatDate(g.from)} – ${formatDate(g.to)}`,
            },
            {
              title: 'Buổi', dataIndex: 'sessionOfDay', width: 100,
              render: (v: string | null) => v ? sessionOfDayLabel(v) : 'Cả ngày',
            },
            { title: 'Số ngày', key: 'count', width: 100, align: 'right', className: 'tabular', render: (_: unknown, g: HolidayGroup) => g.days.length },
            {
              title: 'Phạm vi', dataIndex: 'campusName', width: 220,
              render: (v: string | null, g: HolidayGroup) => (
                <span className={`hol-chip hol-chip--inline ${g.campusId === null ? 'hol-chip--school' : 'hol-chip--campus'}`}>
                  {v ?? 'Toàn trường'}
                </span>
              ),
            },
            { title: 'Lý do', dataIndex: 'reason', render: (v: string | null) => v ?? <span className="muted">—</span> },
            ...(canWrite ? [{
              title: 'Thao tác', key: 'actions', width: 100, align: 'center' as const, fixed: 'right' as const,
              render: (_: unknown, g: HolidayGroup) => (
                <RowActions actions={[{
                  key: 'delete', label: g.days.length > 1 ? 'Xóa cả đợt' : 'Xóa ngày nghỉ', icon: <Trash2 size={16} />, danger: true,
                  onClick: () => askRemoveGroup(g),
                }]} />
              ),
            }] : []),
          ]}
        />
      </Card>
      )}

      <FormModal<FormValues>
        variant="drawer" width={640}
        open={adding !== null} title="Thêm ngày nghỉ" form={form} onClose={() => setAdding(null)} onSubmit={save}
        initialValues={{ scope: campusId ?? WHOLE_SCHOOL, session: 'AllDay', dates: adding?.date ? [adding.date, adding.date] : undefined }}
      >
        {!!impact.data?.sessions && (
          <InlineAlert
            type="warning" title={`${impactWhen} còn ${impact.data.sessions} tiết chưa kết thúc`}
            description="Khai ngày nghỉ sẽ hủy các tiết đó và thông báo cho giáo viên, học sinh của lớp. Tiết đã kết thúc hoặc đã điểm danh giữ nguyên."
          />
        )}
        <div className="form-grid">
          <Form.Item
            label="Từ ngày – đến ngày" name="dates"
            rules={[
              { required: true, message: 'Chọn ngày nghỉ. Nghỉ một ngày thì chọn cùng một ngày hai lần.' },
              {
                validator: (_, v?: [Dayjs, Dayjs]) => v && v[1].diff(v[0], 'day') + 1 > MAX_RANGE_DAYS
                  ? Promise.reject(new Error(`Một đợt nghỉ dài tối đa ${MAX_RANGE_DAYS} ngày. Chia thành nhiều đợt.`))
                  : Promise.resolve(),
              },
            ]}
            extra="Nghỉ dài như Tết thì chọn cả khoảng, tối đa 31 ngày. Chủ nhật và ngày đã khai được bỏ qua."
          >
            <DatePicker.RangePicker
              format="DD/MM/YYYY" style={{ width: '100%' }} placeholder={['Từ ngày', 'Đến ngày']}
              disabledDate={(d) => !!yearRange && (d.isBefore(yearRange.startDate, 'day') || d.isAfter(yearRange.endDate, 'day'))}
            />
          </Form.Item>
          <Form.Item label="Buổi nghỉ" name="session" extra="Nghỉ nửa ngày thì chọn Sáng hoặc Chiều: chỉ tiết của buổi đó bị hủy.">
            <Segmented<SessionChoice> block options={SESSION_OPTIONS} />
          </Form.Item>
          <Form.Item label="Phạm vi" name="scope" rules={[{ required: true }]}>
            <Select options={[
              { value: WHOLE_SCHOOL, label: 'Toàn trường (mọi phân hiệu cùng nghỉ)' },
              ...(campuses.data?.filter((c) => c.isActive).map((c) => ({ value: c.campusId, label: c.name })) ?? []),
            ]} />
          </Form.Item>
          <Form.Item label="Lý do" name="reason" style={{ gridColumn: '1 / -1' }}><Input maxLength={255} /></Form.Item>
        </div>
      </FormModal>
    </>
  );
}
