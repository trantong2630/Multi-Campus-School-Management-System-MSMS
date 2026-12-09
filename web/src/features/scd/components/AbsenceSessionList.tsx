import { useQuery } from '@tanstack/react-query';
import { Tag } from 'antd';
import { DataTable } from '@/shared/components/DataTable';
import { formatDate, formatTime, sessionOfDayLabel, weekdayOfDate } from '@/shared/lib/format';
import type { AbsenceSession } from '../types';

/**
 * SCD-03: các tiết của một đơn nghỉ theo tình trạng hiện tại — còn chờ, có người dạy, đã hủy hoặc bỏ lỡ.
 * Dùng cho mọi đơn, kể cả đã duyệt hay đã qua, nên dòng đơn luôn mở ra xem được. Tải khi dòng được mở.
 */
export function AbsenceSessionList({ queryKey, load, showCampus, waitingHint, preview }: {
  queryKey: readonly unknown[];
  load: () => Promise<AbsenceSession[]>;
  /** Tổ trưởng xem mọi phân hiệu nên cần cột Phân hiệu; hiệu phó chỉ xem phân hiệu mình. */
  showCampus?: boolean;
  /** Chữ hiện cho tiết còn chờ xử lý, ví dụ ai là người xử lý. */
  waitingHint?: string;
  /** Đơn chờ duyệt: danh sách là các tiết sẽ bị ảnh hưởng nếu duyệt, chưa tiết nào đổi trạng thái. */
  preview?: boolean;
}) {
  const sessions = useQuery({ queryKey, queryFn: load });
  return (
    <DataTable<AbsenceSession>
      rowKey="sessionId" loading={sessions.isLoading} dataSource={sessions.data ?? []} pagination={false} sticky={false} size="small"
      // Bảng lồng trong dòng mở rộng: giữ scroll max-content của DataTable thì bảng con bị kéo rộng hàng nghìn pixel.
      scroll={undefined}
      emptyText={preview
        ? 'Không có tiết nào bị ảnh hưởng nếu duyệt đơn này.'
        : 'Không còn tiết nào của khai báo này (thời khóa biểu có thể đã được phát hành lại).'}
      columns={[
        {
          title: 'Ngày', dataIndex: 'date', width: 150, className: 'tabular',
          render: (v: string) => <>{weekdayOfDate(v)}<span className="cell-sub cell-sub--date">{formatDate(v)}</span></>,
        },
        {
          title: 'Tiết', key: 'slot', width: 170,
          render: (_: unknown, s: AbsenceSession) => (
            <>{sessionOfDayLabel(s.sessionOfDay)} · Tiết {s.periodNo}<span className="cell-sub">{formatTime(s.startTime)}–{formatTime(s.endTime)}</span></>
          ),
        },
        { title: 'Lớp', dataIndex: 'className', width: 90 },
        { title: 'Môn', dataIndex: 'subjectName', width: 140 },
        ...(showCampus ? [{ title: 'Phân hiệu', dataIndex: 'campusName', width: 150 }] : []),
        {
          title: 'Tình trạng', key: 'state',
          render: (_: unknown, s: AbsenceSession) => preview
            ? <Tag color="blue">Sẽ chờ xếp người dạy nếu duyệt</Tag>
            : <SessionState s={s} waitingHint={waitingHint} />,
        },
      ]}
    />
  );
}

function SessionState({ s, waitingHint }: { s: AbsenceSession; waitingHint?: string }) {
  if (s.status === 'Cancelled') return <Tag color="red">Đã hủy</Tag>;
  if (s.status === 'Scheduled') return <Tag color="green">Giáo viên dạy: {s.teacherName}</Tag>;
  if (s.ended) return <Tag color="orange">Bỏ lỡ, không ai xử lý</Tag>;
  return (
    <>
      <Tag color="gold">Chờ xử lý</Tag>
      {waitingHint && <span className="muted">{waitingHint}</span>}
    </>
  );
}
