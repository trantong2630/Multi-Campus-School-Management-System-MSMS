import { useQuery, useQueryClient } from '@tanstack/react-query';
import { Badge, Button, Card, DatePicker, Select, Switch, Tabs, Tag, Tooltip } from 'antd';
import type { Dayjs } from 'dayjs';
import { BadgeCheck, X } from 'lucide-react';
import { useState } from 'react';
import { DataTable } from '@/shared/components/DataTable';
import { FilterBar } from '@/shared/components/FilterBar';
import { PageHeader } from '@/shared/components/PageHeader';
import { message } from '@/shared/lib/antdStatic';
import { confirmAction, showError } from '@/shared/lib/feedback';
import { formatDate, formatTime, sessionOfDayLabel, toDateString, weekdayOfDate } from '@/shared/lib/format';
import { filterByLabel } from '@/shared/lib/search';
import { scdApi } from '../api';
import { RejectLeaveModal } from '../components/AbsenceModals';
import { AbsenceSessionList } from '../components/AbsenceSessionList';
import { LeaveStatusTag } from '../components/LeaveStatusTag';
import type { Absence, PendingSession } from '../types';
import { useScdCampus } from '../useScdCampus';

/**
 * SCD-03: màn Giáo viên vắng của Hiệu trưởng, hai tab.
 * - Đơn nghỉ: mọi đơn toàn trường, lọc theo trạng thái (mặc định Chờ duyệt), duyệt hoặc từ chối ngay trên dòng, bấm dòng mở các tiết của đơn.
 * - Tiết chờ xử lý: các tiết còn thiếu giáo viên của một phân hiệu, chỉ xem. Tổ trưởng xếp người dạy thay; tổ chưa có tổ trưởng hoặc tiết trống
 *   do khóa tài khoản thì hiệu phó xử lý trên lưới Điều chỉnh của màn Lịch dạy (BR-16).
 */
export function AbsencePage() {
  const qc = useQueryClient();
  const { effective: effectiveCampus, select: campusSelect, head: campusHead } = useScdCampus();
  const [tab, setTab] = useState('absences');
  const refresh = () => qc.invalidateQueries({ queryKey: ['scd'], predicate: (q) => q.queryKey[1] !== 'teacherAvailability' });
  // Số đơn chờ duyệt hiện cạnh tên tab; cùng khóa với danh sách trong tab nên không tải hai lần.
  const requests = useQuery({ queryKey: ['scd', 'leaveRequests'], queryFn: scdApi.leaveRequests });
  const waiting = requests.data?.filter((a) => a.status === 'Requested' && !a.isPast).length ?? 0;

  return (
    <>
      <PageHeader title="Giáo viên vắng" />
      {campusHead}
      <Tabs
        activeKey={tab} onChange={setTab}
        items={[
          {
            key: 'absences',
            label: <span>Đơn nghỉ{waiting > 0 && <Badge count={waiting} color="#C26A0A" size="small" style={{ marginLeft: 8 }} />}</span>,
            children: <AbsenceTab onChanged={refresh} />,
          },
          ...(effectiveCampus !== undefined ? [
            { key: 'pending', label: 'Tiết chờ xử lý', children: <PendingTab campusId={effectiveCampus} lead={campusSelect} /> },
          ] : []),
        ]}
      />
    </>
  );
}

// ---------------------------------------------------------------- Đơn nghỉ toàn trường
type StatusFilter = Absence['status'] | 'All';
const STATUS_OPTIONS: { value: StatusFilter; label: string }[] = [
  { value: 'Requested', label: 'Chờ duyệt' },
  { value: 'Approved', label: 'Đã duyệt' },
  { value: 'Rejected', label: 'Bị từ chối' },
  { value: 'Withdrawn', label: 'Đã rút' },
  { value: 'All', label: 'Tất cả trạng thái' },
];

/** Số tiết chỉ có nghĩa với đơn đã duyệt; đơn chưa duyệt, bị từ chối hay đã rút thì để gạch. */
const countCell = (a: Absence, v: number, warn = false) =>
  a.status !== 'Approved' ? <span className="muted">—</span> : warn && v > 0 ? <span style={{ color: 'var(--c-amber)' }}>{v}</span> : v;

/** Mọi đơn toàn trường, số tiết tính trên mọi phân hiệu; nút Duyệt / Từ chối trên dòng đơn chờ. */
function AbsenceTab({ onChanged }: { onChanged: () => void }) {
  const list = useQuery({ queryKey: ['scd', 'leaveRequests'], queryFn: scdApi.leaveRequests });
  const [status, setStatus] = useState<StatusFilter>('Requested');
  const [showPast, setShowPast] = useState(false);
  const [rejecting, setRejecting] = useState<{ absenceId: number; title: string } | null>(null);

  const ofStatus = (s: StatusFilter) => (list.data ?? []).filter((a) => (s === 'All' || a.status === s) && (showPast || !a.isPast));
  const visible = ofStatus(status);
  const hiddenPast = (list.data ?? []).filter((a) => (status === 'All' || a.status === status) && a.isPast).length;

  const approve = (a: Absence) => confirmAction({
    title: `Duyệt đơn nghỉ của ${a.teacherName}?`,
    content: 'Các tiết bị ảnh hưởng chuyển sang Chờ xử lý để tổ trưởng xếp người dạy thay (không có tổ trưởng thì hiệu phó xử lý). Giáo viên được thông báo.',
    okText: 'Duyệt',
    onOk: async () => {
      try {
        const res = await scdApi.approveLeave(a.absenceId);
        onChanged();
        message.success(`Đã duyệt đơn: ${res.pendingCount} tiết chuyển sang Chờ xử lý.`);
      } catch (e) {
        showError(e, 'Không duyệt được đơn');
      }
    },
  });

  return (
    <>
      <FilterBar>
        <Select<StatusFilter>
          value={status} onChange={setStatus} style={{ width: 200 }}
          options={STATUS_OPTIONS.map((o) => ({ value: o.value, label: `${o.label} (${ofStatus(o.value).length})` }))}
        />
        <label className="filter-switch">
          <Switch size="small" checked={showPast} onChange={setShowPast} />
          <span>Hiện cả đơn đã qua{hiddenPast > 0 && !showPast ? ` (${hiddenPast})` : ''}</span>
        </label>
      </FilterBar>
      <Card className="table-card">
        <DataTable<Absence>
          rowKey="absenceId" loading={list.isLoading} dataSource={visible}
          emptyText={status === 'Requested' ? 'Không có đơn nghỉ nào đang chờ duyệt.' : 'Không có đơn nghỉ nào ở trạng thái này.'}
          expandable={{
            expandRowByClick: true,
            // Đơn bị từ chối hoặc đã rút không gắn tiết nào nên không có gì để mở.
            rowExpandable: (a) => a.status === 'Requested' || a.status === 'Approved',
            expandedRowRender: (a) => (
              <AbsenceSessionList
                queryKey={['scd', 'requestSessions', a.absenceId, a.status]} load={() => scdApi.requestSessions(a.absenceId)}
                showCampus waitingHint="Chờ xếp người dạy thay" preview={a.status === 'Requested'}
              />
            ),
          }}
          columns={[
            { title: 'Giáo viên', key: 't', width: 220, render: (_: unknown, a: Absence) => <>{a.teacherName} {a.teacherAbbr && <code className="mono">{a.teacherAbbr}</code>}<span className="cell-sub">{a.departmentName ?? ''}</span></> },
            {
              title: 'Khoảng ngày', key: 'range', width: 190, className: 'tabular',
              render: (_: unknown, a: Absence) => a.fromDate === a.toDate ? formatDate(a.fromDate) : `${formatDate(a.fromDate)} – ${formatDate(a.toDate)}`,
            },
            { title: 'Phạm vi', key: 'scope', render: (_: unknown, a: Absence) => a.scopeLabel },
            { title: 'Lý do', dataIndex: 'reason', render: (v: string | null) => v ?? <span className="muted">—</span> },
            {
              title: 'Trạng thái', key: 'state', width: 200, align: 'center',
              render: (_: unknown, a: Absence) => <><LeaveStatusTag a={a} />{a.status === 'Rejected' && a.rejectReason && <span className="cell-sub">{a.rejectReason}</span>}</>,
            },
            { title: 'Còn chờ', key: 'pending', width: 90, align: 'right', className: 'tabular', render: (_: unknown, a: Absence) => countCell(a, a.pendingCount) },
            { title: 'Bỏ lỡ', key: 'missed', width: 80, align: 'right', className: 'tabular', render: (_: unknown, a: Absence) => countCell(a, a.missedCount, true) },
            { title: 'Đã xử lý', key: 'handled', width: 90, align: 'right', className: 'tabular', render: (_: unknown, a: Absence) => countCell(a, a.handledCount) },
            {
              title: 'Thao tác', key: 'actions', width: 110, align: 'center',
              // Chỉ đơn đang chờ mới có nút; bấm nút không mở dòng.
              render: (_: unknown, a: Absence) => a.status !== 'Requested' ? null : (
                <div className="row-actions" onClick={(e) => e.stopPropagation()}>
                  <Tooltip title="Duyệt"><Button type="text" className="icon-btn" aria-label="Duyệt đơn" icon={<BadgeCheck size={16} />} disabled={!a.canDecide} onClick={() => approve(a)} /></Tooltip>
                  <Tooltip title="Từ chối kèm lý do"><Button type="text" className="icon-btn" aria-label="Từ chối đơn" icon={<X size={16} />} disabled={!a.canDecide} onClick={() => setRejecting({ absenceId: a.absenceId, title: a.teacherName })} /></Tooltip>
                </div>
              ),
            },
          ]}
        />
      </Card>
      <RejectLeaveModal target={rejecting} onClose={() => setRejecting(null)} onDone={() => { setRejecting(null); onChanged(); }} />
    </>
  );
}

// ---------------------------------------------------------------- Tiết chờ xử lý (chỉ xem)
function PendingTab({ campusId, lead }: { campusId: number; lead: React.ReactNode }) {
  const [range, setRange] = useState<[Dayjs, Dayjs] | null>(null);
  const [classId, setClassId] = useState<number | undefined>();
  const from = range ? toDateString(range[0]) : undefined;
  const to = range ? toDateString(range[1]) : undefined;

  const classes = useQuery({
    queryKey: ['scd', 'adjustClasses', campusId],
    queryFn: async () => (await scdApi.classes(campusId)).map((c) => ({ value: c.classId, label: c.name })),
  });
  const pending = useQuery({
    queryKey: ['scd', 'pending', campusId, from, to, classId],
    queryFn: () => scdApi.pending(campusId, { from, to, classId }),
  });

  return (
    <>
      <FilterBar>
        {lead}
        <DatePicker.RangePicker
          format="DD/MM/YYYY" allowClear value={range} placeholder={['Từ ngày', 'Đến ngày']}
          onChange={(v) => setRange(v && v[0] && v[1] ? [v[0], v[1]] : null)}
        />
        <Select allowClear showSearch filterOption={filterByLabel} placeholder="Lớp" style={{ minWidth: 140 }} value={classId} onChange={setClassId} options={classes.data} />
      </FilterBar>
      <Card className="table-card">
        <DataTable<PendingSession>
          rowKey="sessionId" loading={pending.isLoading} dataSource={pending.data ?? []}
          emptyText="Không có tiết nào đang chờ xử lý."
          columns={[
            {
              title: 'Ngày', dataIndex: 'date', width: 150, className: 'tabular',
              render: (v: string) => <>{weekdayOfDate(v)}<span className="cell-sub cell-sub--date">{formatDate(v)}</span></>,
            },
            {
              title: 'Tiết', key: 'slot', width: 170,
              render: (_: unknown, s: PendingSession) => (
                <>{sessionOfDayLabel(s.sessionOfDay)} · Tiết {s.periodNo}<span className="cell-sub">{formatTime(s.startTime)}–{formatTime(s.endTime)}</span></>
              ),
            },
            { title: 'Lớp', dataIndex: 'className', width: 100 },
            { title: 'Môn', dataIndex: 'subjectName', width: 160 },
            {
              title: 'Nguyên nhân', key: 'cause',
              render: (_: unknown, s: PendingSession) => s.absentTeacherName ? `${s.absentTeacherName} nghỉ` : (s.note ?? '—'),
            },
            {
              // Ai đang lo tiết: tổ trưởng của giáo viên nghỉ, hoặc hiệu phó phân hiệu khi tổ chưa có tổ trưởng hay tiết trống do khóa tài khoản.
              title: 'Người xử lý', key: 'state', width: 180, align: 'center',
              render: (_: unknown, s: PendingSession) => s.awaitingHead ? <Tag color="blue">Tổ trưởng</Tag> : <Tag color="gold">Hiệu phó</Tag>,
            },
          ]}
        />
      </Card>
    </>
  );
}
