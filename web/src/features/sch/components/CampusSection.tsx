import { useMutation, useQueryClient } from '@tanstack/react-query';
import { Button, Form, Input, Skeleton } from 'antd';
import { message } from '@/shared/lib/antdStatic';
import { MapPin, Pencil, Plus, Power } from 'lucide-react';
import { useState } from 'react';
import type { KeyboardEvent } from 'react';
import { useAuth } from '@/app/AuthProvider';
import { AddressInput } from '@/shared/components/AddressInput';
import { FormModal } from '@/shared/components/FormModal';
import { RowActions } from '@/shared/components/RowActions';
import { StatusBadge } from '@/shared/components/StatusBadge';
import { confirmAction, showError } from '@/shared/lib/feedback';
import { formatNumber as fmt } from '@/shared/lib/format';
import { schApi } from '../api';
import { useCampuses, useCampusStats } from '../hooks/useCatalogs';
import type { Campus, CampusStat } from '../types';
import { CampusDetailDrawer } from './CampusDetailDrawer';
import './school.css';

type CampusRow = Campus & { stat: CampusStat };

interface FormValues {
  code: string;
  name: string;
  address?: string;
  phoneNumber?: string;
}

/**
 * SCH-01: các phân hiệu, đặt ngay dưới thông tin chung trên trang Thông tin trường (trước là trang Phân hiệu riêng).
 * Mỗi phân hiệu là một thẻ (hai thẻ một hàng); bấm thẻ để xem chi tiết. Thống kê chỉ School Admin và Hiệu trưởng đọc được
 * nên trang cha chỉ hiện phần này cho hai vai trò đó.
 */
export function CampusSection({ primaryAdd = true }: { primaryAdd?: boolean }) {
  const { user } = useAuth();
  const canWrite = user?.accountType === 'SchoolAdmin';
  const qc = useQueryClient();
  const campuses = useCampuses();
  const stats = useCampusStats();
  const [form] = Form.useForm<FormValues>();
  const [editing, setEditing] = useState<Campus | 'new' | null>(null);
  const [viewingId, setViewingId] = useState<number | null>(null);

  const statOf = new Map((stats.data ?? []).map((s) => [s.campusId, s]));
  const data: CampusRow[] | undefined = campuses.data && stats.data
    ? campuses.data.filter((c) => statOf.has(c.campusId)).map((c) => ({ ...c, stat: statOf.get(c.campusId)! }))
    : undefined;
  // Lấy lại từ data để ngăn chi tiết cập nhật ngay khi vừa sửa xong.
  const viewing = data?.find((c) => c.campusId === viewingId) ?? null;

  const refresh = () => Promise.all([
    qc.invalidateQueries({ queryKey: ['sch', 'campuses'] }),
    qc.invalidateQueries({ queryKey: ['sch', 'stats', 'campuses'] }),
  ]);
  const toggle = useMutation({
    mutationFn: (c: Campus) => schApi.campuses.setActive(c.campusId, !c.isActive),
    onSuccess: () => { void refresh(); message.success('Đã cập nhật trạng thái phân hiệu.'); },
    onError: (e) => showError(e),
  });

  const save = async (values: FormValues) => {
    if (editing === 'new') await schApi.campuses.create(values);
    else if (editing) await schApi.campuses.update(editing.campusId, values);
    await refresh();
    message.success('Đã lưu phân hiệu.');
  };

  const askToggle = (c: CampusRow) => c.isActive
    ? confirmAction({
      title: `Ngừng hoạt động ${c.name}?`,
      content: c.activeClassCount > 0
        ? `Phân hiệu còn ${c.activeClassCount} lớp đang hoạt động nên hệ thống sẽ từ chối. Ngừng các lớp đó trước.`
        : 'Phân hiệu sẽ không còn xuất hiện trong các ô chọn. Dữ liệu cũ được giữ nguyên.',
      okText: 'Ngừng hoạt động', danger: true, onOk: () => toggle.mutateAsync(c).catch(() => undefined),
    })
    : toggle.mutate(c);

  const open = (c: CampusRow) => setViewingId(c.campusId);
  const onKey = (e: KeyboardEvent, c: CampusRow) => { if (e.key === 'Enter' || e.key === ' ') { e.preventDefault(); open(c); } };

  return (
    <>
      {/* Nút thêm là nút chính duy nhất của trang (Design_Web §8.1); khi trang cha đang mở form sửa thì nhường cho nút Lưu. */}
      <div className="school-section__head">
        <h2 className="school-section__title">
          Danh sách phân hiệu
          {data && <span className="school-section__count tabular">{data.length}</span>}
        </h2>
        {canWrite && <Button type={primaryAdd ? 'primary' : 'default'} icon={<Plus size={16} />} onClick={() => setEditing('new')}>Thêm phân hiệu</Button>}
      </div>

      {!data ? (
        <Skeleton active title={false} paragraph={{ rows: 4 }} />
      ) : data.length === 0 ? (
        <p className="muted">Chưa có phân hiệu nào.</p>
      ) : (
        <div className="campus-cards">
          {data.map((c) => (
            <article
              key={c.campusId} className={`campus-card${c.isActive ? '' : ' campus-card--inactive'}`}
              role="button" tabIndex={0} aria-label={`Xem chi tiết ${c.name}`}
              onClick={() => open(c)} onKeyDown={(e) => onKey(e, c)}
            >
              <header className="campus-card__head">
                <span className="campus-card__code tabular">{c.code}</span>
                <div className="campus-card__title">
                  <strong>{c.name}</strong>
                  <span className={c.stat.leaders.length || !c.isActive ? 'muted' : 'text-warn'}>
                    {c.stat.leaders.length ? `Hiệu phó: ${c.stat.leaders.join(', ')}` : 'Chưa có hiệu phó phụ trách'}
                  </span>
                </div>
                {c.phoneNumber && <span className="campus-card__phone tabular">{c.phoneNumber}</span>}
              </header>

              <p className="campus-card__address">
                <MapPin size={16} aria-hidden />
                {c.address ?? <span className="muted">Chưa cập nhật địa chỉ</span>}
              </p>

              <div className="campus-card__numbers">
                <div><b className="tabular">{fmt(c.stat.classCount)}</b><span>Lớp</span></div>
                <div><b className="tabular">{fmt(c.stat.studentCount)}</b><span>Học sinh</span></div>
                <div><b className="tabular">{fmt(c.stat.staffCount)}</b><span>Cán bộ</span></div>
              </div>

              <footer className="campus-card__foot">
                <StatusBadge domain="catalog" value={c.isActive ? 'Active' : 'Inactive'} />
                {canWrite && (
                  // Bấm nút thao tác không mở ngăn chi tiết của thẻ.
                  <div onClick={(e) => e.stopPropagation()} onKeyDown={(e) => e.stopPropagation()}>
                    <RowActions actions={[
                      { key: 'edit', label: 'Sửa', icon: <Pencil size={16} />, onClick: () => setEditing(c) },
                      {
                        key: 'toggle', label: c.isActive ? 'Ngừng hoạt động' : 'Kích hoạt lại', icon: <Power size={16} />,
                        danger: c.isActive, onClick: () => askToggle(c),
                      },
                    ]} />
                  </div>
                )}
              </footer>
            </article>
          ))}
        </div>
      )}

      <CampusDetailDrawer campus={viewing} canWrite={canWrite} onClose={() => setViewingId(null)} onEdit={(c) => setEditing(c)} />

      <FormModal<FormValues>
        variant="drawer" width={640}
        open={editing !== null}
        title={editing === 'new' ? 'Thêm phân hiệu' : 'Sửa phân hiệu'}
        form={form}
        onClose={() => setEditing(null)}
        onSubmit={save}
        initialValues={editing && editing !== 'new' ? editing : undefined}
      >
        <div className="form-grid">
          <Form.Item label="Mã phân hiệu" name="code" rules={[{ required: true, whitespace: true, message: 'Nhập mã phân hiệu, ví dụ PH1.' }]}>
            <Input maxLength={20} />
          </Form.Item>
          <Form.Item label="Tên phân hiệu" name="name" rules={[{ required: true, whitespace: true, message: 'Nhập tên phân hiệu.' }]}>
            <Input maxLength={150} />
          </Form.Item>
          <Form.Item label="Địa chỉ" name="address" style={{ gridColumn: '1 / -1' }} rules={[{ max: 255, message: 'Địa chỉ tối đa 255 ký tự. Rút gọn số nhà, đường.' }]}>
            <AddressInput />
          </Form.Item>
          <Form.Item label="Số điện thoại" name="phoneNumber" rules={[{ pattern: /^0[35789]\d{8}$/, message: 'Số điện thoại di động phải gồm đúng 10 chữ số, đầu số 03, 05, 07, 08 hoặc 09.' }]}><Input maxLength={10} inputMode="tel" /></Form.Item>
        </div>
      </FormModal>
    </>
  );
}
