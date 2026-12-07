import { useQuery, useQueryClient } from '@tanstack/react-query';
import { Button, Card } from 'antd';
import { Plus, Undo2 } from 'lucide-react';
import { useState } from 'react';
import { schApi } from '@/features/sch/api';
import { DataTable } from '@/shared/components/DataTable';
import { PageHeader } from '@/shared/components/PageHeader';
import { message } from '@/shared/lib/antdStatic';
import { confirmAction, showError } from '@/shared/lib/feedback';
import { formatDate } from '@/shared/lib/format';
import { scdApi } from '../api';
import { AbsenceSessionList } from '../components/AbsenceSessionList';
import { SubmitLeaveModal } from '../components/AbsenceModals';
import { LeaveStatusTag } from '../components/LeaveStatusTag';
import { absenceScopeLabel } from '../labels';
import type { Absence } from '../types';

/**
 * SCD-03 cho giáo viên: gửi đơn nghỉ và theo dõi. Hiệu trưởng duyệt; đơn đã duyệt thì tổ trưởng xếp người dạy thay cho các tiết (BR-16).
 * Đơn còn chờ duyệt thì rút được.
 */
export function MyLeavePage() {
  const qc = useQueryClient();
  const [open, setOpen] = useState(false);
  const list = useQuery({ queryKey: ['scd', 'myAbsences'], queryFn: scdApi.myAbsences });
  const slots = useQuery({ queryKey: ['sch', 'slots'], queryFn: schApi.periodSlots.list });
  const refresh = () => qc.invalidateQueries({ queryKey: ['scd'] });

  const withdraw = (a: Absence) => confirmAction({
    title: 'Rút đơn nghỉ này?',
    content: `Đơn ${formatDate(a.fromDate)}${a.fromDate === a.toDate ? '' : ` – ${formatDate(a.toDate)}`} sẽ bị hủy, lịch dạy không đổi.`,
    okText: 'Rút đơn',
    onOk: async () => {
      try {
        await scdApi.withdrawLeave(a.absenceId);
        message.success('Đã rút đơn.');
        refresh();
      } catch (e) {
        showError(e, 'Không rút được đơn');
      }
    },
  });

  return (
    <>
      <PageHeader title="Đơn nghỉ của tôi" extra={<Button type="primary" icon={<Plus size={16} />} onClick={() => setOpen(true)}>Gửi đơn nghỉ</Button>} />
      <Card className="table-card">
        <DataTable<Absence>
          rowKey="absenceId" loading={list.isLoading} dataSource={list.data ?? []}
          emptyText="Bạn chưa gửi đơn nghỉ nào."
          expandable={{
            expandRowByClick: true,
            rowExpandable: (a) => a.status === 'Approved',
            expandedRowRender: (a) => <AbsenceSessionList queryKey={['scd', 'requestSessions', a.absenceId]} load={() => scdApi.requestSessions(a.absenceId)} showCampus />,
          }}
          columns={[
            {
              title: 'Khoảng ngày', key: 'range', width: 190, className: 'tabular',
              render: (_: unknown, a: Absence) => a.fromDate === a.toDate ? formatDate(a.fromDate) : `${formatDate(a.fromDate)} – ${formatDate(a.toDate)}`,
            },
            { title: 'Phạm vi', key: 'scope', render: (_: unknown, a: Absence) => absenceScopeLabel(a.slotIds, slots.data) },
            { title: 'Lý do', dataIndex: 'reason', render: (v: string | null) => v ?? <span className="muted">—</span> },
            {
              title: 'Trạng thái', key: 'state', width: 220,
              render: (_: unknown, a: Absence) => (
                <>
                  <LeaveStatusTag a={a} />
                  {a.status === 'Rejected' && a.rejectReason && <span className="cell-sub">{a.rejectReason}</span>}
                </>
              ),
            },
            {
              title: 'Thao tác', key: 'actions', width: 90, align: 'center' as const,
              render: (_: unknown, a: Absence) => a.canWithdraw ? (
                <div className="row-actions" onClick={(e) => e.stopPropagation()}>
                  <Button type="text" className="icon-btn" aria-label="Rút đơn" title="Rút đơn" icon={<Undo2 size={16} />} onClick={() => withdraw(a)} />
                </div>
              ) : null,
            },
          ]}
        />
      </Card>
      <SubmitLeaveModal open={open} onClose={() => setOpen(false)} onDone={() => setOpen(false)} />
    </>
  );
}
