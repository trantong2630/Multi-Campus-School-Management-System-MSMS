import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { Button, Card, Form, Input, Modal, Select } from 'antd';
import { message } from '@/shared/lib/antdStatic';
import { Plus, Trash2 } from 'lucide-react';
import { useEffect, useState } from 'react';
import type { CSSProperties } from 'react';
import { schApi } from '@/features/sch/api';
import { DataTable } from '@/shared/components/DataTable';
import { FormModal } from '@/shared/components/FormModal';
import { emptyLeaveScope, LeaveScopeFields, leaveScopePayload, type LeaveScopeValue } from '@/shared/components/LeaveScopeFields';
import { PageHeader } from '@/shared/components/PageHeader';
import { RowActions } from '@/shared/components/RowActions';
import { StatusBadge } from '@/shared/components/StatusBadge';
import { confirmAction, showError } from '@/shared/lib/feedback';
import { formatDate, formatDateTime } from '@/shared/lib/format';
import { parApi } from '../api';
import type { LeaveRequestItem } from '../types';

interface SubmitLeaveValues {
  studentId: number;
  scope: LeaveScopeValue;
  reason: string;
}

const ellipsisStyle: CSSProperties = { overflow: 'hidden', textOverflow: 'ellipsis', whiteSpace: 'nowrap' };

const PAGE_SIZE = 10;

/**
 * PAR-01: phụ huynh xem và gửi đơn xin nghỉ cho con. Phạm vi nghỉ dùng chung với đơn nghỉ của giáo viên: cả ngày trong một khoảng ngày, hoặc
 * buổi sáng / buổi chiều / chọn tiết trong một ngày. Rút được đơn đang chờ duyệt.
 */
export function ParentLeavePage() {
  const qc = useQueryClient();
  const [form] = Form.useForm<SubmitLeaveValues>();
  const [selectedStudentId, setSelectedStudentId] = useState<number | undefined>();
  const [modalOpen, setModalOpen] = useState(false);
  const [detail, setDetail] = useState<LeaveRequestItem | null>(null);

  // Get list of parent's children
  const { data: children = [], isLoading: childrenLoading } = useQuery({
    queryKey: ['par', 'leave', 'my-children'],
    queryFn: () => parApi.leave.getMyChildren(),
  });

  // Set default selected student (first child)
  useEffect(() => {
    if (children.length > 0 && !selectedStudentId) {
      setSelectedStudentId(children[0].studentId);
    }
  }, [children, selectedStudentId]);

  // Get leave requests for selected child (phân trang phía server)
  const [page, setPage] = useState(1);
  const { data: leavePage, isLoading: leavesLoading } = useQuery({
    queryKey: ['par', 'leave', 'student', selectedStudentId, page],
    queryFn: () => parApi.leave.getMyChildLeaves(selectedStudentId!, { page, pageSize: PAGE_SIZE }),
    enabled: !!selectedStudentId,
    placeholderData: (prev) => prev,
  });

  const slots = useQuery({ queryKey: ['sch', 'slots'], queryFn: schApi.periodSlots.list, enabled: modalOpen });

  const handleSubmit = async (values: SubmitLeaveValues) => {
    const scope = leaveScopePayload(values.scope, slots.data ?? [])!;
    await parApi.leave.submitLeaveRequest({ studentId: values.studentId, ...scope, reason: values.reason.trim() });

    setPage(1);
    void qc.invalidateQueries({ queryKey: ['par', 'leave', 'student', selectedStudentId] });
    message.success('Gửi đơn xin nghỉ thành công.');
  };

  // Withdraw leave request mutation
  const withdrawLeave = useMutation({
    mutationFn: (id: number) => parApi.leave.withdrawLeaveRequest(id),
    onSuccess: () => {
      void qc.invalidateQueries({ queryKey: ['par', 'leave', 'student', selectedStudentId] });
      message.success('Đã rút đơn xin nghỉ.');
    },
    onError: (e) => showError(e),
  });

  const handleWithdraw = (id: number) => {
    confirmAction({
      title: 'Rút đơn xin nghỉ?',
      content: 'Bạn chắc chắn muốn rút đơn này? Trạng thái sẽ chuyển về Đã rút.',
      okText: 'Rút đơn',
      onOk: () => withdrawLeave.mutateAsync(id),
    });
  };

  const openModal = () => {
    form.resetFields();
    setModalOpen(true);
  };

  const closeModal = () => {
    setModalOpen(false);
  };

  return (
    <>
      <PageHeader
        title="Đơn xin nghỉ học"
        extra={
          <div style={{ display: 'flex', gap: 8, alignItems: 'center' }}>
            <Select
              style={{ width: 250 }}
              value={selectedStudentId}
              placeholder={childrenLoading ? 'Đang tải học sinh...' : 'Chọn học sinh'}
              onChange={(id) => { setSelectedStudentId(id); setPage(1); }}
              options={children.map((c) => ({
                value: c.studentId,
                label: `${c.fullName}${c.className ? ` - ${c.className}` : ''}`,
              }))}
              loading={childrenLoading}
            />
            <Button
              type="primary"
              icon={<Plus size={16} />}
              disabled={!selectedStudentId || childrenLoading}
              onClick={openModal}
            >
              Gửi đơn xin nghỉ
            </Button>
          </div>
        }
      />

      <Card>
        <DataTable<LeaveRequestItem>
          rowKey="leaveRequestId"
          tableLayout="fixed"
          scroll={{ x: 1010 }}
          loading={leavesLoading}
          dataSource={leavePage?.items}
          pagination={{ current: page, pageSize: PAGE_SIZE, total: leavePage?.total, onChange: setPage }}
          emptyText={
            children.length === 0
              ? 'Tài khoản chưa được liên kết với học sinh nào.'
              : 'Học sinh chưa có đơn xin nghỉ nào.'
          }
          columns={[
            {
              title: 'Từ ngày',
              key: 'fromDate',
              width: 120,
              render: (_: unknown, record: LeaveRequestItem) => formatDate(record.fromDate),
            },
            {
              title: 'Đến ngày',
              key: 'toDate',
              width: 120,
              render: (_: unknown, record: LeaveRequestItem) => formatDate(record.toDate),
            },
            {
              title: 'Phạm vi',
              key: 'scope',
              width: 180,
              render: (_: unknown, record: LeaveRequestItem) => record.scopeLabel,
            },
            {
              title: 'Lý do',
              key: 'reason',
              width: 180,
              render: (_: unknown, record: LeaveRequestItem) => (
                <Button
                  type="link"
                  size="small"
                  onClick={() => setDetail(record)}
                  style={{ padding: 0, height: 'auto', maxWidth: '100%', textAlign: 'left' }}
                >
                  <span style={{ ...ellipsisStyle, display: 'block' }}>{record.reason || 'Xem chi tiết'}</span>
                </Button>
              ),
            },
            {
              title: 'Ngày gửi',
              key: 'createdAt',
              width: 160,
              render: (_: unknown, record: LeaveRequestItem) => formatDateTime(record.createdAt),
            },
            {
              title: 'Trạng thái',
              key: 'status',
              width: 140,
              render: (_: unknown, record: LeaveRequestItem) => (
                <div>
                  <StatusBadge domain="leave" value={record.status} />
                  {record.decidedByPersonName && (
                    <div style={{ fontSize: 11, color: 'var(--text-secondary, #888)', marginTop: 2 }}>
                      {record.decidedByPersonName}
                    </div>
                  )}
                </div>
              ),
            },
            {
              title: 'Thao tác',
              key: 'actions',
              width: 110,
              fixed: 'right',
              align: 'center',
              render: (_: unknown, record: LeaveRequestItem) =>
                record.status === 'Pending' ? (
                  <RowActions
                    actions={[
                      {
                        key: 'withdraw',
                        label: 'Rút đơn',
                        icon: <Trash2 size={16} />,
                        danger: false,
                        onClick: () => handleWithdraw(record.leaveRequestId),
                      },
                    ]}
                  />
                ) : null,
            },
          ]}
        />
      </Card>

      <FormModal<SubmitLeaveValues>
        open={modalOpen}
        title="Gửi đơn xin nghỉ học"
        form={form}
        width={640}
        variant="drawer"
        onClose={closeModal}
        onSubmit={handleSubmit}
        okText="Gửi đơn"
        initialValues={{ studentId: selectedStudentId, scope: emptyLeaveScope }}
      >
        <Form.Item
          label="Học sinh"
          name="studentId"
          rules={[{ required: true, message: 'Chọn học sinh.' }]}
        >
          <Select
            options={children.map((c) => ({
              value: c.studentId,
              label: `${c.fullName}${c.className ? ` - ${c.className}` : ''}`,
            }))}
            disabled
          />
        </Form.Item>

        <Form.Item
          name="scope"
          rules={[{
            validator: (_, v: LeaveScopeValue) => (leaveScopePayload(v, slots.data ?? [])
              ? Promise.resolve()
              : Promise.reject(new Error(v.kind === 'AllDay' ? 'Chọn ngày bắt đầu và ngày kết thúc.' : v.kind === 'Periods' ? 'Chọn ngày và ít nhất một tiết.' : 'Chọn ngày nghỉ.'))),
          }]}
        >
          <LeaveScopeFields slots={slots.data ?? []} />
        </Form.Item>

        <Form.Item
          label="Lý do"
          name="reason"
          rules={[{ required: true, whitespace: true, message: 'Nhập lý do xin nghỉ' }]}
        >
          <Input.TextArea
            rows={3}
            maxLength={500}
            placeholder="Nhập lý do xin nghỉ..."
            showCount
          />
        </Form.Item>
      </FormModal>

      <Modal
        open={!!detail}
        title="Chi tiết đơn xin nghỉ"
        onCancel={() => setDetail(null)}
        footer={<Button onClick={() => setDetail(null)}>Đóng</Button>}
      >
        {detail && (
          <div style={{ display: 'grid', gridTemplateColumns: '120px 1fr', rowGap: 8 }}>
            <span>Thời gian</span>
            <span>{formatDate(detail.fromDate)} – {formatDate(detail.toDate)}</span>
            <span>Phạm vi</span>
            <span>{detail.scopeLabel}</span>
            <span>Lý do</span>
            <span style={{ whiteSpace: 'pre-wrap', wordBreak: 'break-word' }}>{detail.reason || '—'}</span>
            <span>Trạng thái</span>
            <span><StatusBadge domain="leave" value={detail.status} /></span>
            {detail.decisionNote && (
              <>
                <span>Phản hồi GV</span>
                <span style={{ whiteSpace: 'pre-wrap', wordBreak: 'break-word' }}>{detail.decisionNote}</span>
              </>
            )}
            <span>Ngày gửi</span>
            <span>{formatDateTime(detail.createdAt)}</span>
          </div>
        )}
      </Modal>
    </>
  );
}
