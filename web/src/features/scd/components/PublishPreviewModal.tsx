import { useQuery, useQueryClient } from '@tanstack/react-query';
import { Button, Checkbox, DatePicker, Modal, Skeleton } from 'antd';
import dayjs from 'dayjs';
import type { Dayjs } from 'dayjs';
import { InlineAlert } from '@/shared/components/InlineAlert';
import { message } from '@/shared/lib/antdStatic';
import { Rocket } from 'lucide-react';
import { useEffect, useState } from 'react';
import { Link } from 'react-router-dom';
import { useAuth } from '@/app/AuthProvider';
import { isPathAllowed } from '@/app/menu';
import { DataTable } from '@/shared/components/DataTable';
import { confirmAction, showError } from '@/shared/lib/feedback';
import { formatDate, sessionOfDayLabel, weekdayLabel } from '@/shared/lib/format';
import { scdApi } from '../api';
import type { TeacherConflict } from '../types';
import './scd.css';

interface Props {
  versionId: number | null;
  onClose: () => void;
  /** Gọi sau khi Phát hành thành công, để màn mở hộp thoại này đóng theo. */
  onPublished?: () => void;
}

/**
 * Hộp xác nhận khi Phát hành (BR-14): số tiết xóa và tạo của các lớp trong bản Nháp, cảnh báo tiết Chỉnh tay / tiết bù / tiết Chờ xử lý
 * sẽ bị xóa, lớp vẫn chưa có tiết nào, danh sách xung đột giáo viên. Còn xung đột là chặn Phát hành.
 * Ngày bắt đầu mặc định là hôm nay, chọn được tới hết học kỳ; hôm nay đã có tiết thì hệ thống chặn và nhắc chọn từ ngày mai.
 * Xem trước không lưu gì; lúc phát hành hệ thống tính lại.
 */
export function PublishPreviewModal({ versionId, onClose, onPublished }: Props) {
  const qc = useQueryClient();
  const [confirmed, setConfirmed] = useState(false);
  const [publishing, setPublishing] = useState(false);
  const [publishedRef, setPublishedRef] = useState(false);
  const [startDate, setStartDate] = useState<Dayjs | null>(null);
  // Ngày sớm nhất chọn được = ngày bắt đầu mặc định của bản xem trước (hôm nay, hoặc đầu học kỳ nếu học kỳ chưa bắt đầu).
  const [earliest, setEarliest] = useState<string | null>(null);
  const startParam = startDate?.format('YYYY-MM-DD');

  const preview = useQuery({
    queryKey: ['scd', 'preview', versionId, startParam ?? null],
    queryFn: () => scdApi.preview(versionId!, startParam),
    enabled: versionId !== null && !publishedRef,
    gcTime: 0,
    placeholderData: (prev) => prev,
  });
  const p = preview.data;

  // Mở lại cho bản khác thì bật xem trước trở lại.
  useEffect(() => { if (versionId === null) setPublishedRef(false); }, [versionId]);
  useEffect(() => { if (p && startDate === null) setEarliest(p.fromDate); }, [p, startDate]);

  const close = () => { setConfirmed(false); setStartDate(null); setEarliest(null); onClose(); };

  const publish = async () => {
    if (!p) return;
    setPublishing(true);
    try {
      const res = await scdApi.publish(p.versionId, confirmed, startParam);
      // Bản xem trước chỉ dựng được cho bản Nháp; bỏ nó đi trước, kẻo làm mới lại gọi vào bản đã phát hành và báo lỗi.
      setPublishedRef(true);
      qc.removeQueries({ queryKey: ['scd', 'preview'] });
      await qc.invalidateQueries({ queryKey: ['scd'] });
      message.success(`Đã phát hành: xóa ${res.deletedCount} tiết, tạo ${res.createdCount} tiết, thông báo cho ${res.notifiedCount} người.`);
      close();
      onPublished?.();
    } catch (e) {
      showError(e, 'Không phát hành được');
      void preview.refetch();
    } finally {
      setPublishing(false);
    }
  };

  const askPublish = () => {
    if (!p) return;
    confirmAction({
      title: `Phát hành thời khóa biểu ${p.campusName}, ${p.semesterName}?`,
      content: `Sẽ xóa ${p.deleteCount} tiết và tạo ${p.createCount} tiết từ ${formatDate(p.fromDate)} đến ${formatDate(p.toDate)}. Tiết đã qua và tiết đã điểm danh không bị đụng tới.`,
      okText: 'Phát hành',
      onOk: publish,
    });
  };

  const needsConfirm = p?.warnings.needsConfirmation ?? false;
  const { user } = useAuth();
  const canOpenHolidays = !!user && isPathAllowed('/sch/holidays', user);
  const canPublish = !!p && p.canPublish && (!needsConfirm || confirmed);

  return (
    <Modal
      open={versionId !== null}
      title={p ? `Xem trước phát hành — ${p.campusName}, ${p.semesterName}` : 'Xem trước phát hành'}
      width={820}
      onCancel={close}
      mask={{ closable: false }}
      footer={[
        <Button key="close" onClick={close}>Đóng</Button>,
        <Button key="publish" type="primary" icon={<Rocket size={16} />} disabled={!canPublish} loading={publishing} onClick={askPublish}>
          Phát hành
        </Button>,
      ]}
    >
      {preview.isLoading && <Skeleton active paragraph={{ rows: 6 }} />}
      {preview.isError && <InlineAlert type="error" title="Không dựng được bản xem trước. Đóng hộp thoại rồi thử lại." />}
      {p && (
        <>
          <div className="stat-row">
            <div className="stat-tile"><div className="stat-tile__value tabular">{p.deleteCount}</div><div className="stat-tile__label">tiết sẽ xóa</div></div>
            <div className="stat-tile"><div className="stat-tile__value tabular">{p.createCount}</div><div className="stat-tile__label">tiết sẽ tạo</div></div>
            <div className="stat-tile">
              <div className="stat-tile__value tabular" style={{ fontSize: 18 }}>{formatDate(p.fromDate)} – {formatDate(p.toDate)}</div>
              <div className="stat-tile__label">khoảng ngày sinh lại</div>
            </div>
          </div>

          <div style={{ display: 'flex', alignItems: 'center', gap: 12, marginBottom: 16 }}>
            <span>Áp dụng từ ngày</span>
            <DatePicker
              format="DD/MM/YYYY" allowClear={false}
              value={startDate ?? dayjs(p.fromDate)}
              onChange={(d) => { setStartDate(d); setConfirmed(false); }}
              disabledDate={(d) => d.isBefore(dayjs(earliest ?? p.fromDate), 'day') || d.isAfter(dayjs(p.toDate), 'day')}
            />
            <span style={{ color: 'var(--ant-color-text-secondary)' }}>Mặc định là hôm nay (hoặc đầu học kỳ nếu chưa bắt đầu); chọn được tới hết học kỳ.</span>
          </div>

          {p.blockingIssues.map((issue) => <InlineAlert key={issue} type="error" title={issue} />)}

          {/* Chỉ nhắc, không chặn: ngày nghỉ nên khai từ đầu năm để lúc phát hành đã bỏ qua, khỏi phải hủy tiết sau này. */}
          {p.holidayCount === 0 && (
            <InlineAlert
              type="warning"
              title={`Năm học ${p.academicYearName} chưa khai ngày nghỉ nào`}
              description={<>Nên khai các ngày nghỉ theo kế hoạch thời gian năm học trước, để không phải hủy tiết sau này. {canOpenHolidays ? <Link to="/sch/holidays">Đi tới Ngày nghỉ</Link> : 'Báo School Admin khai ở mục Ngày nghỉ.'}</>}
            />
          )}

          {p.conflicts.length > 0 && (
            <div style={{ marginBottom: 16 }}>
              <InlineAlert
                type="error"
                title={`Còn ${p.conflicts.length} xung đột giáo viên — chặn phát hành`}
                description="Giáo viên đang có tiết khác cùng khung giờ, trong chính bản Nháp hoặc ở lớp và phân hiệu khác. Đổi giáo viên khác cho các ô trùng trong bản Nháp rồi xem trước lại."
              />
              <DataTable<TeacherConflict>
                rowKey={(c) => `${c.teacherAbbr}|${c.dayOfWeek}|${c.sessionOfDay}|${c.periodNo}|${c.occupiedClassName}`}
                dataSource={p.conflicts} pagination={{ pageSize: 5 }}
                columns={[
                  { title: 'Giáo viên', key: 't', width: 160, render: (_: unknown, c: TeacherConflict) => <>{c.teacherName} <code className="mono">{c.teacherAbbr}</code></> },
                  { title: 'Khung giờ', key: 'slot', width: 150, render: (_: unknown, c: TeacherConflict) => `${weekdayLabel(c.dayOfWeek)}, ${sessionOfDayLabel(c.sessionOfDay)} tiết ${c.periodNo}` },
                  { title: 'Lớp trong bản Nháp', dataIndex: 'newClassName', width: 130 },
                  { title: 'Đang chiếm chỗ', key: 'occ', render: (_: unknown, c: TeacherConflict) => `${c.occupiedSubject} ${c.occupiedClassName} · ${c.occupiedCampusName}` },
                  { title: 'Số buổi', dataIndex: 'sessionCount', width: 90, align: 'right', className: 'tabular' },
                ]}
              />
            </div>
          )}

          {p.classesWithoutLessons.length > 0 && (
            <InlineAlert
              type="warning"
              title={`${p.classesWithoutLessons.length} lớp vẫn chưa có tiết nào trong học kỳ`}
              description={`${p.classesWithoutLessons.join(', ')}. Không chặn phát hành; kiểm tra xem có quên lớp nào trong file không.`}
            />
          )}

          {needsConfirm && (
            <InlineAlert
              type="warning"
              title="Phát hành sẽ ghi đè và xóa cả tiết đã chỉnh tay"
              description={
                <>
                  <p style={{ margin: '0 0 8px' }}>
                    Sẽ xóa {p.warnings.manualEditedCount} tiết Chỉnh tay, {p.warnings.makeUpCount} tiết bù và {p.warnings.pendingCount} tiết Chờ xử lý.
                  </p>
                  <Checkbox checked={confirmed} onChange={(e) => setConfirmed(e.target.checked)}>
                    Đã hiểu, xác nhận xóa các tiết trên
                  </Checkbox>
                </>
              }
            />
          )}

          <DataTable<{ className: string; deleteCount: number; createCount: number }>
            rowKey="className" dataSource={p.byClass} pagination={{ pageSize: 8 }}
            emptyText="Không có tiết nào thay đổi."
            columns={[
              { title: 'Lớp', dataIndex: 'className' },
              { title: 'Tiết sẽ xóa', dataIndex: 'deleteCount', width: 140, align: 'right', className: 'tabular' },
              { title: 'Tiết sẽ tạo', dataIndex: 'createCount', width: 140, align: 'right', className: 'tabular' },
            ]}
          />
        </>
      )}
    </Modal>
  );
}
