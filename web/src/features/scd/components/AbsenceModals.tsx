import { useQuery, useQueryClient } from '@tanstack/react-query';
import { Form, Input, Modal } from 'antd';
import { useState } from 'react';
import { schApi } from '@/features/sch/api';
import { FormModal } from '@/shared/components/FormModal';
import { InlineAlert } from '@/shared/components/InlineAlert';
import { emptyLeaveScope, LeaveScopeFields, leaveScopePayload, type LeaveScopeValue } from '@/shared/components/LeaveScopeFields';
import { getErrorMessage } from '@/app/apiClient';
import { message } from '@/shared/lib/antdStatic';
import { scdApi } from '../api';
import type { ResolveAction } from '../types';
import { TeacherSelect } from './TeacherSelect';
import './scd.css';

/** Hai thẻ chọn cách xử lý tiết Chờ xử lý; dùng được trực tiếp trong Form.Item. */
function ResolveChoice({ value, onChange }: { value?: ResolveAction; onChange?: (v: ResolveAction) => void }) {
  const opts: { value: ResolveAction; title: string; hint: string; danger?: boolean }[] = [
    { value: 'Substitute', title: 'Chọn giáo viên dạy thay', hint: 'Tiết vẫn diễn ra với giáo viên khác' },
    { value: 'Cancel', title: 'Hủy tiết', hint: 'Lớp nghỉ tiết này, không điểm danh', danger: true },
  ];
  return (
    <div className="rs-choice" role="radiogroup">
      {opts.map((o) => (
        <button
          key={o.value} type="button" role="radio" aria-checked={value === o.value}
          className={`rs-choice__opt${o.danger ? ' rs-choice__opt--danger' : ''}${value === o.value ? ' rs-choice__opt--on' : ''}`}
          onClick={() => onChange?.(o.value)}
        >
          <span className="rs-choice__title">{o.title}</span>
          <span className="rs-choice__hint">{o.hint}</span>
        </button>
      ))}
    </div>
  );
}

// ---------------------------------------------------------------- Giáo viên gửi đơn nghỉ
/**
 * Giáo viên gửi đơn nghỉ (BR-16), cùng khung chọn với đơn xin nghỉ của học sinh: cả ngày trong một khoảng ngày, hoặc buổi sáng / buổi chiều /
 * chọn tiết trong một ngày. Lý do bắt buộc. Đơn chờ Hiệu trưởng duyệt; sau khi duyệt, các tiết bị ảnh hưởng chuyển sang Chờ xử lý để tổ trưởng
 * xếp người dạy thay.
 */
export function SubmitLeaveModal({ open, onClose, onDone }: { open: boolean; onClose: () => void; onDone: () => void }) {
  const qc = useQueryClient();
  const [scope, setScope] = useState<LeaveScopeValue>(emptyLeaveScope);
  const [reason, setReason] = useState('');
  const [submitting, setSubmitting] = useState(false);
  const [error, setError] = useState<string | null>(null);

  const slots = useQuery({ queryKey: ['sch', 'slots'], queryFn: schApi.periodSlots.list, enabled: open });
  const payload = leaveScopePayload(scope, slots.data ?? []);
  const ready = reason.trim().length > 0 && payload !== null;

  const reset = () => { setScope(emptyLeaveScope); setReason(''); setError(null); };
  const close = () => { reset(); onClose(); };

  const submit = async () => {
    if (!ready) return;
    setSubmitting(true);
    setError(null);
    try {
      await scdApi.submitLeave({ ...payload, reason: reason.trim() });
      message.success('Đã gửi đơn nghỉ, chờ Hiệu trưởng duyệt.');
      await qc.invalidateQueries({ queryKey: ['scd'] });
      reset();
      onDone();
    } catch (e) {
      setError(getErrorMessage(e));
    } finally {
      setSubmitting(false);
    }
  };

  return (
    <Modal
      open={open} width={560} onCancel={close} mask={{ closable: false }} title="Gửi đơn nghỉ"
      okText="Gửi đơn" cancelText="Đóng" onOk={submit} confirmLoading={submitting} okButtonProps={{ disabled: !ready }}
    >
      <Form layout="vertical" requiredMark={false} onValuesChange={() => setError(null)}>
        <LeaveScopeFields value={scope} onChange={(v) => { setScope(v); setError(null); }} slots={slots.data ?? []} fromTomorrow />
        <Form.Item label="Lý do" required>
          <Input.TextArea rows={3} maxLength={255} showCount value={reason} onChange={(e) => setReason(e.target.value)} />
        </Form.Item>
      </Form>
      {error && <InlineAlert type="error" title={error} />}
    </Modal>
  );
}

// ---------------------------------------------------------------- Xử lý tiết Chờ xử lý
/** Thông tin tối thiểu của một tiết Chờ xử lý, đủ cho cả lưới Điều chỉnh lẫn danh sách tiết chờ. */
export interface ResolveTarget {
  sessionId: number;
  subjectId: number;
  title: string;
  /** Dòng mô tả: ngày, khung giờ, nguyên nhân. */
  summary: string;
}

interface ResolveValues {
  action: ResolveAction;
  teacherId?: number;
}

/**
 * Hai lựa chọn cho một tiết Chờ xử lý (BR-16): chọn giáo viên dạy thay từ gợi ý giáo viên rảnh, hoặc hủy.
 * Tiết đã qua ngày bị khóa nên không xử lý nữa. Muốn bù thì thêm tiết bù vào ô trống sau khi hủy.
 */
export function ResolveModal({ target, onClose, onDone, department }: {
  target: ResolveTarget | null;
  onClose: () => void;
  onDone: () => void;
  /** Tổ trưởng xử lý tiết của tổ mình: gợi ý và xử lý theo tổ thay vì phân hiệu của hiệu phó. */
  department?: boolean;
}) {
  const [form] = Form.useForm<ResolveValues>();
  const action = Form.useWatch('action', form) as ResolveAction | undefined;

  const submit = async (v: ResolveValues) => {
    const body = { action: v.action, teacherId: v.action === 'Substitute' ? v.teacherId : undefined };
    const res = department ? await scdApi.resolveDepartmentPending(target!.sessionId, body) : await scdApi.resolvePending(target!.sessionId, body);
    message.success(`Đã xử lý tiết, thông báo cho ${res.notifiedCount} người.`);
    onDone();
  };

  return (
    <FormModal
      open={target !== null} form={form} onClose={onClose} onSubmit={submit} width={560} okText="Xác nhận"
      title={target ? `Xử lý tiết ${target.title}` : ''}
      initialValues={{ action: 'Substitute' }}
    >
      {target && <p className="muted" style={{ marginTop: 0 }}>{target.summary}</p>}
      <Form.Item name="action" label="Cách xử lý" rules={[{ required: true }]}>
        <ResolveChoice />
      </Form.Item>
      {action === 'Substitute' && target && (
        <Form.Item name="teacherId" label="Giáo viên dạy thay" rules={[{ required: true, message: 'Chọn giáo viên' }]}>
          <TeacherSelect suggestForSessionId={target.sessionId} asDepartmentHead={department} subjectId={target.subjectId} />
        </Form.Item>
      )}
      {action === 'Cancel' && (
        <InlineAlert type="info" title="Tiết chuyển sang Đã hủy: không dạy, không điểm danh, không tính chuyên cần. Giáo viên và học sinh của lớp được thông báo." />
      )}
    </FormModal>
  );
}


// ---------------------------------------------------------------- Hiệu trưởng từ chối đơn
/** Hiệu trưởng từ chối đơn nghỉ kèm lý do để giáo viên biết (BR-16). Lịch dạy không đổi. */
export function RejectLeaveModal({ target, onClose, onDone }: {
  target: { absenceId: number; title: string } | null;
  onClose: () => void;
  onDone: () => void;
}) {
  const [form] = Form.useForm<{ reason: string }>();

  const submit = async (v: { reason: string }) => {
    await scdApi.rejectLeave(target!.absenceId, v.reason.trim());
    message.success('Đã từ chối đơn nghỉ.');
    onDone();
  };

  return (
    <FormModal
      open={target !== null} form={form} onClose={onClose} onSubmit={submit} width={520} okText="Từ chối"
      title={target ? `Từ chối đơn nghỉ của ${target.title}` : ''}
    >
      <Form.Item name="reason" label="Lý do từ chối" rules={[{ required: true, whitespace: true, message: 'Nhập lý do để giáo viên biết' }, { max: 300 }]}>
        <Input.TextArea rows={4} maxLength={300} showCount />
      </Form.Item>
    </FormModal>
  );
}
