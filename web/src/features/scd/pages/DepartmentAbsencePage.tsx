import { useQuery, useQueryClient } from '@tanstack/react-query';
import { Button, Card, Tabs, Tooltip } from 'antd';
import { ClipboardPen } from 'lucide-react';
import { useState } from 'react';
import { schApi } from '@/features/sch/api';
import { DataTable } from '@/shared/components/DataTable';
import { PageHeader } from '@/shared/components/PageHeader';
import { formatDate, formatTime, sessionOfDayLabel, weekdayOfDate } from '@/shared/lib/format';
import { scdApi } from '../api';
import { ResolveModal } from '../components/AbsenceModals';
import type { ResolveTarget } from '../components/AbsenceModals';
import { AbsenceSessionList } from '../components/AbsenceSessionList';
import { LeaveStatusTag } from '../components/LeaveStatusTag';
import { absenceScopeLabel } from '../labels';
import type { Absence, PendingSession } from '../types';

/**
 * SCD-03 cho tổ trưởng: Hiệu trưởng đã duyệt đơn nghỉ thì các tiết của giáo viên trong tổ chuyển sang Chờ xử lý;
 * tổ trưởng chọn giáo viên dạy thay (gợi ý người rảnh cùng tổ) hoặc hủy tiết, có hiệu lực ngay (BR-16).
 */
export function DepartmentAbsencePage() {
  const qc = useQueryClient();
  const [resolving, setResolving] = useState<ResolveTarget | null>(null);
  const pending = useQuery({ queryKey: ['scd', 'departmentPending'], queryFn: scdApi.departmentPending });
  const absences = useQuery({ queryKey: ['scd', 'departmentAbsences'], queryFn: scdApi.departmentAbsences });
  const slots = useQuery({ queryKey: ['sch', 'slots'], queryFn: schApi.periodSlots.list });
  // Không làm mới gợi ý giáo viên: ô chọn trong hộp xử lý vẫn đang mở.
  const refresh = () => qc.invalidateQueries({ queryKey: ['scd'], predicate: (q) => q.queryKey[1] !== 'teacherAvailability' });

  return (
    <>
      <PageHeader title="Giáo viên vắng của tổ" />
      <Tabs
        items={[
          {
            key: 'pending', label: `Tiết chờ xử lý${pending.data?.length ? ` (${pending.data.length})` : ''}`,
            children: (
              <Card className="table-card">
                <DataTable<PendingSession>
                  rowKey="sessionId" loading={pending.isLoading} dataSource={pending.data ?? []}
                  emptyText="Không có tiết nào của tổ đang chờ xử lý."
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
                    { title: 'Lớp', key: 'class', width: 130, render: (_: unknown, s: PendingSession) => <>{s.className}<span className="cell-sub">{s.campusName}</span></> },
                    { title: 'Môn', dataIndex: 'subjectName', width: 150 },
                    { title: 'Giáo viên nghỉ', dataIndex: 'absentTeacherName', render: (v: string | null, s: PendingSession) => <>{v ?? '—'}{s.absenceReason && <span className="cell-sub">{s.absenceReason}</span>}</> },
                    {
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
                    },
                  ]}
                />
              </Card>
            ),
          },
          {
            key: 'absences', label: 'Đơn nghỉ của tổ',
            children: (
              <Card className="table-card">
                <DataTable<Absence>
                  rowKey="absenceId" loading={absences.isLoading} dataSource={absences.data ?? []}
                  emptyText="Chưa có đơn nghỉ nào được duyệt trong tổ."
                  expandable={{
                    expandRowByClick: true,
                    expandedRowRender: (a) => <AbsenceSessionList queryKey={['scd', 'departmentSessions', a.absenceId]} load={() => scdApi.departmentAbsenceSessions(a.absenceId)} showCampus />,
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
                  ]}
                />
              </Card>
            ),
          },
        ]}
      />
      <ResolveModal department target={resolving} onClose={() => setResolving(null)} onDone={() => { setResolving(null); refresh(); }} />
    </>
  );
}
