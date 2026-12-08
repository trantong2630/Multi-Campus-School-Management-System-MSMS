import { Tag } from 'antd';
import type { Absence } from '../types';

/** Trạng thái đơn nghỉ; đơn đã duyệt hiện thêm tiến độ xử lý tiết. */
export function LeaveStatusTag({ a }: { a: Absence }) {
  switch (a.status) {
    case 'Requested': return <Tag color="blue">Chờ duyệt</Tag>;
    case 'Rejected': return <Tag color="red">Bị từ chối</Tag>;
    case 'Withdrawn': return <Tag>Đã rút</Tag>;
    default:
      if (a.isPast) return <Tag>Đã qua</Tag>;
      return a.pendingCount > 0 ? <Tag color="gold">Còn {a.pendingCount} tiết chờ xử lý</Tag> : <Tag color="green">Đã duyệt</Tag>;
  }
}
