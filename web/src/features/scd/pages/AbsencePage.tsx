import { useQuery, useQueryClient } from '@tanstack/react-query';
import { Button, Card, DatePicker, Select, Switch, Tabs, Tag, Tooltip } from 'antd';
import type { Dayjs } from 'dayjs';
import { BadgeCheck, ClipboardPen, X } from 'lucide-react';
import { useState } from 'react';
import { useAuth } from '@/app/AuthProvider';
import { schApi } from '@/features/sch/api';
import { DataTable } from '@/shared/components/DataTable';
import { FilterBar } from '@/shared/components/FilterBar';
import { InlineAlert } from '@/shared/components/InlineAlert';
import { PageHeader } from '@/shared/components/PageHeader';
import { message } from '@/shared/lib/antdStatic';
import { confirmAction, showError } from '@/shared/lib/feedback';
import { formatDate, formatTime, sessionOfDayLabel, toDateString, weekdayOfDate } from '@/shared/lib/format';
import { filterByLabel } from '@/shared/lib/search';
import { scdApi } from '../api';
import { RejectLeaveModal, ResolveModal } from '../components/AbsenceModals';
import type { ResolveTarget } from '../components/AbsenceModals';
import { AbsenceSessionList } from '../components/AbsenceSessionList';
import { LeaveStatusTag } from '../components/LeaveStatusTag';
import { absenceScopeLabel } from '../labels';
import type { Absence, PendingSession } from '../types';
import { useScdCampus } from '../useScdCampus';

/**
 * SCD-03: đơn nghỉ của giáo viên. Hiệu trưởng duyệt hoặc từ chối đơn; đơn đã duyệt thì tổ trưởng xếp người dạy thay cho từng tiết.
 * Hiệu phó xem các đơn ảnh hưởng phân hiệu mình và chỉ xử lý tiết của môn chưa có tổ trưởng (BR-16).
 */
export function AbsencePage() {
  const qc = useQueryClient();
  const accountType = useAuth().user?.accountType;
  const isPrincipal = accountType === 'Principal';
  const { campuses, effective: effectiveCampus, select: campusSelect, head: campusHead } = useScdCampus();
  const [tab, setTab] = useState(isPrincipal ? 'requests' : 'absences');
  const refresh = () => qc.invalidateQueries({ queryKey: ['scd'], predicate: (q) => q.queryKey[1] !== 'teacherAvailability' });

  return (
    <>
      <PageHeader title="Giáo viên vắng" />
      {campusHead}
      {campuses.isSuccess && campuses.data.length === 0 && !isPrincipal && (
        <InlineAlert type="warning" title="Chưa có phân hiệu nào để thao tác" description="Hiệu phó cần được gán phụ trách phân hiệu ở Hồ sơ → Trách nhiệm." />
      )}
      <Tabs
        activeKey={tab} onChange={setTab}
        items={[
          ...(isPrincipal ? [{ key: 'requests', label: 'Chờ duyệt', children: <RequestsTab onChanged={refresh} /> }] : []),
          ...(effectiveCampus !== undefined ? [
            { key: 'absences', label: 'Đơn nghỉ', children: <AbsenceTab campusId={effectiveCampus} lead={campusSelect} /> },
            { key: 'pending', label: 'Tiết chờ xử lý', children: <PendingTab campusId={effectiveCampus} lead={campusSelect} canResolve={accountType === 'VicePrincipal'} onChanged={refresh} /> },
          ] : []),
        ]}
      />
    </>
  );
}

// ---------------------------------------------------------------- Chờ duyệt (Hiệu trưởng)
function RequestsTab({ onChanged }: { onChanged: () => void }) {
  const requests = useQuery({ queryKey: ['scd', 'leaveRequests'], queryFn: scdApi.leaveRequests });
  const slots = useQuery({ queryKey: ['sch', 'slots'], queryFn: schApi.periodSlots.list });
  const [rejecting, setRejecting] = useState<{ absenceId: number; title: string } | null>(null);
  const waiting = (requests.data ?? []).filter((a) => a.status === 'Requested');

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
      <Card className="table-card">
        <DataTable<Absence>
          rowKey="absenceId" loading={requests.isLoading} dataSource={waiting} emptyText="Không có đơn nghỉ nào đang chờ duyệt."
          columns={[
            { title: 'Giáo viên', key: 't', width: 220, render: (_: unknown, a: Absence) => <>{a.teacherName} {a.teacherAbbr && <code className="mono">{a.teacherAbbr}</code>}<span className="cell-sub">{a.departmentName ?? ''}</span></> },
            {
              title: 'Khoảng ngày', key: 'range', width: 190, className: 'tabular',
              render: (_: unknown, a: Absence) => a.fromDate === a.toDate ? formatDate(a.fromDate) : `${formatDate(a.fromDate)} – ${formatDate(a.toDate)}`,
            },
            { title: 'Phạm vi', key: 'scope', render: (_: unknown, a: Absence) => absenceScopeLabel(a.slotIds, slots.data) },
            { title: 'Lý do', dataIndex: 'reason', render: (v: string | null) => v ?? <span className="muted">—</span> },
            {
              title: 'Thao tác', key: 'actions', width: 110, align: 'center' as const,
              render: (_: unknown, a: Absence) => (
                <div className="row-actions">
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

// ---------------------------------------------------------------- Đơn nghỉ theo phân hiệu
function AbsenceTab({ campusId, lead }: { campusId: number; lead: React.ReactNode }) {
  const absences = useQuery({ queryKey: ['scd', 'absences', campusId], queryFn: () => scdApi.absences(campusId) });
  const slots = useQuery({ queryKey: ['sch', 'slots'], queryFn: schApi.periodSlots.list });
  const [showPast, setShowPast] = useState(false);

  const all = (absences.data ?? []).filter((a) => a.status === 'Approved');
  const visible = all.filter((a) => showPast || !a.isPast);
  const hiddenPast = all.length - all.filter((a) => !a.isPast).length;

  return (
    <>
      <FilterBar>
        {lead}
        <label className="filter-switch">
          <Switch size="small" checked={showPast} onChange={setShowPast} />
          <span>Hiện cả đơn đã qua{hiddenPast > 0 && !showPast ? ` (${hiddenPast})` : ''}</span>
        </label>
      </FilterBar>
      <Card className="table-card">
        <DataTable<Absence>
          rowKey="absenceId" loading={absences.isLoading} dataSource={visible}
          emptyText="Chưa có đơn nghỉ nào được duyệt ảnh hưởng phân hiệu này."
          expandable={{
            expandRowByClick: true,
            expandedRowRender: (a) => (
              <AbsenceSessionList queryKey={['scd', 'absenceSessions', a.absenceId, campusId]} load={() => scdApi.absenceSessions(a.absenceId, campusId)} waitingHint="Tổ trưởng hoặc hiệu phó xử lý" />
            ),
          }}
          columns={[
            { title: 'Giáo viên', key: 't', width: 200, render: (_: unknown, a: Absence) => <>{a.teacherName} {a.teacherAbbr && <code className="mono">{a.teacherAbbr}</code>}</> },
            {
              title: 'Khoảng ngày', key: 'range', width: 190, className: 'tabular',
              render: (_: unknown, a: Absence) => a.fromDate === a.toDate ? formatDate(a.fromDate) : `${formatDate(a.fromDate)} – ${formatDate(a.toDate)}`,
            },
            { title: 'Phạm vi', key: 'scope', render: (_: unknown, a: Absence) => absenceScopeLabel(a.slotIds, slots.data) },
            { title: 'Lý do', dataIndex: 'reason', render: (v: string | null) => v ?? <span className="muted">—</span> },
            { title: 'Trạng thái', key: 'state', width: 200, align: 'center', render: (_: unknown, a: Absence) => <LeaveStatusTag a={a} /> },
            { title: 'Còn chờ', dataIndex: 'pendingCount', width: 90, align: 'right', className: 'tabular' },
            { title: 'Bỏ lỡ', dataIndex: 'missedCount', width: 80, align: 'right', className: 'tabular', render: (v: number) => v > 0 ? <span style={{ color: 'var(--c-amber)' }}>{v}</span> : v },
            { title: 'Đã xử lý', dataIndex: 'handledCount', width: 90, align: 'right', className: 'tabular' },
          ]}
        />
      </Card>
    </>
  );
}

// ---------------------------------------------------------------- Tiết chờ xử lý
function PendingTab({ campusId, lead, canResolve, onChanged }: { campusId: number; lead: React.ReactNode; canResolve: boolean; onChanged: () => void }) {
  const [range, setRange] = useState<[Dayjs, Dayjs] | null>(null);
  const [classId, setClassId] = useState<number | undefined>();
  const [resolving, setResolving] = useState<ResolveTarget | null>(null);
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
      {canResolve && (
        <InlineAlert type="info" title="Hiệu phó chỉ xử lý tiết của môn chưa có tổ trưởng" description="Tiết của môn có tổ trưởng do tổ trưởng xếp người dạy thay." />
      )}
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
            { title: 'Tình trạng', key: 'state', width: 120, align: 'center', render: () => <Tag color="gold">Chờ xử lý</Tag> },
            ...(canResolve ? [{
              title: 'Thao tác', key: 'actions', width: 90, align: 'center' as const,
              render: (_: unknown, s: PendingSession) => (
                <div className="row-actions">
                  <Tooltip title="Xử lý tiết">
                    <Button
                      type="text" className="icon-btn" aria-label="Xử lý tiết" icon={<ClipboardPen size={16} />}
                      onClick={() => setResolving({
                        sessionId: s.sessionId, title: `${s.subjectName} — lớp ${s.className}`,
                        summary: `${weekdayOfDate(s.date)}, ${formatDate(s.date)} · ${sessionOfDayLabel(s.sessionOfDay)} tiết ${s.periodNo}${s.absentTeacherName ? ` · ${s.absentTeacherName} nghỉ` : ''}`,
                      })}
                    />
                  </Tooltip>
                </div>
              ),
            }] : []),
          ]}
        />
      </Card>
      <ResolveModal target={resolving} onClose={() => setResolving(null)} onDone={() => { setResolving(null); onChanged(); }} />
    </>
  );
}
