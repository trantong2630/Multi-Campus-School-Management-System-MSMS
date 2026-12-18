import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { Button, Form, Input, Skeleton, Tooltip } from 'antd';
import { ChevronDown, Pencil, Plus } from 'lucide-react';
import { useState } from 'react';
import { useAuth } from '@/app/AuthProvider';
import { AddressInput } from '@/shared/components/AddressInput';
import { FormModal } from '@/shared/components/FormModal';
import { message } from '@/shared/lib/antdStatic';
import { confirmAction, showError } from '@/shared/lib/feedback';
import { formatNumber as fmt } from '@/shared/lib/format';
import { schApi } from '../api';
import { GRADE_LEVELS, useCampuses, useCampusStats, useCurrentYear } from '../hooks/useCatalogs';
import type { Campus, CampusStat } from '../types';
import './school.css';

type CampusRow = Campus & { stat: CampusStat };

interface FormValues {
  code: string;
  name: string;
  address?: string;
  phoneNumber?: string;
}

/** Số liệu chỉ có khi phân hiệu nằm trong phạm vi người xem (Hiệu phó: phân hiệu mình phụ trách). */
const hasNumbers = (s: CampusStat) => s.classCount !== null;

/**
 * SCH-01: phần Phân hiệu nằm trong khối Thông tin trường (xếp theo mã, mã không hiện). Mỗi phân hiệu là một thẻ: tên, hàng thông tin (hiệu phó, điện thoại, địa chỉ)
 * và số liệu. Bấm thẻ để mở ngay bên dưới các lớp theo khối của năm học hiện hành.
 * School Admin thêm, sửa, ngừng hoạt động; Hiệu trưởng chỉ xem; Hiệu phó thấy mọi phân hiệu nhưng số liệu và lớp chỉ có ở phân hiệu mình phụ trách.
 */
export function CampusSection({ primaryAdd = true }: { primaryAdd?: boolean }) {
  const { user } = useAuth();
  const canWrite = user?.accountType === 'SchoolAdmin';
  const qc = useQueryClient();
  const campuses = useCampuses();
  const stats = useCampusStats();
  const [form] = Form.useForm<FormValues>();
  const [editing, setEditing] = useState<Campus | 'new' | null>(null);
  const [openId, setOpenId] = useState<number | null>(null);

  const statOf = new Map((stats.data ?? []).map((s) => [s.campusId, s]));
  const data: CampusRow[] | undefined = campuses.data && stats.data
    ? campuses.data.filter((c) => statOf.has(c.campusId)).map((c) => ({ ...c, stat: statOf.get(c.campusId)! }))
    : undefined;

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

  return (
    <div className="campus-list">
      <h3 className="campus-list__title">Phân hiệu</h3>

      {!data ? (
        <Skeleton active title={false} paragraph={{ rows: 3 }} />
      ) : (
        <ul className="campus-list__rows">
          {data.length === 0 && <li className="campus-row campus-row--empty muted">Chưa có phân hiệu nào.</li>}
          {data.map((c) => {
            const open = openId === c.campusId;
            const expandable = hasNumbers(c.stat);
            const notSet = <span className="muted">Chưa cập nhật</span>;
            const summary = (
              <>
                <span className="campus-row__main">
                  <span className="campus-row__name">
                    {c.name}
                    {!c.isActive && <span className="campus-row__off">Ngừng hoạt động</span>}
                  </span>
                  <span className="campus-row__facts">
                    <span>
                      <span className="campus-row__label">Hiệu phó</span>
                      {c.stat.leaders.length
                        ? <b>{c.stat.leaders.join(', ')}</b>
                        : <b className={c.isActive ? 'text-warn' : 'muted'}>Chưa có người phụ trách</b>}
                    </span>
                    <span>
                      <span className="campus-row__label">Số điện thoại</span>
                      <b className="tabular">{c.phoneNumber ?? notSet}</b>
                    </span>
                    <span className="campus-row__fact--wide">
                      <span className="campus-row__label">Địa chỉ</span>
                      <b>{c.address ?? notSet}</b>
                    </span>
                  </span>
                </span>
                {expandable && (
                  <span className="campus-row__numbers">
                    <span><b className="tabular">{fmt(c.stat.classCount!)}</b>lớp</span>
                    <span><b className="tabular">{fmt(c.stat.studentCount!)}</b>học sinh</span>
                    <span><b className="tabular">{fmt(c.stat.staffCount!)}</b>cán bộ</span>
                  </span>
                )}
                {expandable && <ChevronDown size={18} className="campus-row__chevron" aria-hidden />}
              </>
            );
            return (
              <li key={c.campusId} className={`campus-row${open ? ' is-open' : ''}${c.isActive ? '' : ' is-off'}`}>
                {expandable ? (
                  <button
                    type="button" className="campus-row__summary" aria-expanded={open}
                    onClick={() => setOpenId(open ? null : c.campusId)}
                  >
                    {summary}
                  </button>
                ) : (
                  <div className="campus-row__summary">{summary}</div>
                )}
                {open && (
                  <CampusDetail
                    campus={c} canWrite={canWrite}
                    onEdit={() => setEditing(c)} onToggle={() => askToggle(c)}
                  />
                )}
              </li>
            );
          })}
          {canWrite && (
            // Nút thêm là nút chính duy nhất của trang (Design_Web §8.1); khi trang cha đang mở form sửa thì nhường cho nút Lưu.
            <li className="campus-row campus-row--add">
              <Button type={primaryAdd ? 'primary' : 'default'} icon={<Plus size={16} />} onClick={() => setEditing('new')}>
                Thêm phân hiệu
              </Button>
            </li>
          )}
        </ul>
      )}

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
    </div>
  );
}

/** Phần mở ra dưới một phân hiệu trong phạm vi người xem: lớp theo khối của năm học hiện hành và thao tác của School Admin. */
function CampusDetail({ campus, canWrite, onEdit, onToggle }: {
  campus: CampusRow; canWrite: boolean; onEdit: () => void; onToggle: () => void;
}) {
  const { current } = useCurrentYear();
  const yearId = current?.academicYearId;
  const classes = useQuery({
    queryKey: ['sch', 'classes', { campusId: campus.campusId, yearId }],
    queryFn: () => schApi.classes.list({ campusId: campus.campusId, yearId }),
    enabled: yearId !== undefined,
  });

  const byGrade = GRADE_LEVELS.map((g) => {
    const of = (classes.data ?? []).filter((c) => c.isActive && c.gradeLevel === g).sort((a, b) => a.name.localeCompare(b.name));
    return { grade: g, classes: of, students: of.reduce((n, c) => n + c.studentCount, 0) };
  }).filter((g) => g.classes.length > 0);

  return (
    <div className="campus-detail">
      <div className="campus-detail__head">
        <h4>Lớp theo khối</h4>
        {current && <span className="tabular">Năm học {current.name}</span>}
      </div>
      {classes.isLoading ? <Skeleton active title={false} paragraph={{ rows: 2 }} /> : byGrade.length === 0 ? (
        <p className="muted campus-detail__empty">Phân hiệu chưa có lớp nào trong năm học này.</p>
      ) : (
        <ul className="campus-detail__grades">
          {byGrade.map((g) => (
            <li key={g.grade}>
              <span className="campus-detail__grade tabular">Khối {g.grade}</span>
              <span className="campus-detail__classes">
                {g.classes.map((c) => (
                  <Tooltip key={c.classId} title={`${c.studentCount} học sinh · ${c.homeroomName ? `Chủ nhiệm: ${c.homeroomName}` : 'Chưa có chủ nhiệm'}`}>
                    <span className="campus-detail__class">{c.name}</span>
                  </Tooltip>
                ))}
              </span>
              <span className="campus-detail__students tabular">{fmt(g.students)} học sinh</span>
            </li>
          ))}
        </ul>
      )}
      {canWrite && (
        <div className="campus-detail__foot">
          <Button size="small" icon={<Pencil size={14} />} onClick={onEdit}>Sửa</Button>
          <Button size="small" danger={campus.isActive} onClick={onToggle}>
            {campus.isActive ? 'Ngừng hoạt động' : 'Kích hoạt lại'}
          </Button>
        </div>
      )}
    </div>
  );
}
