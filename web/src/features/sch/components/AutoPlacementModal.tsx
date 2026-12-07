import { useQueryClient } from '@tanstack/react-query';
import { Button, Checkbox, Modal, Select, Table, Tag } from 'antd';
import dayjs from 'dayjs';
import { Wand2 } from 'lucide-react';
import { useMemo, useState } from 'react';
import { getErrorMessage } from '@/app/apiClient';
import { InlineAlert } from '@/shared/components/InlineAlert';
import { message } from '@/shared/lib/antdStatic';
import { formatDate, toDateString } from '@/shared/lib/format';
import { schApi } from '../api';
import type { PlacementClass, SchoolClass } from '../types';

interface Props {
  yearId: number;
  yearStart: string;
  campusId: number;
  grade: number;
  waiting: number;
  classes: SchoolClass[];
  onClose: () => void;
}

/**
 * Chia tự động học sinh chờ xếp lớp (BR-09): chọn các lớp của khối, xem trước đề xuất cân sĩ số, nam nữ và điểm khảo sát, chỉnh tay rồi xác nhận.
 * Chưa lưu gì cho tới khi bấm Xác nhận; có em lỗi là không xếp em nào.
 */
export function AutoPlacementModal({ yearId, yearStart, campusId, grade, waiting, classes, onClose }: Props) {
  const qc = useQueryClient();
  const [chosen, setChosen] = useState<number[]>(classes.map((c) => c.classId));
  const [plan, setPlan] = useState<PlacementClass[] | null>(null);
  const [assign, setAssign] = useState<Record<number, number>>({});
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const start = dayjs(yearStart).isAfter(dayjs(), 'day') ? dayjs(yearStart) : dayjs();

  const preview = async () => {
    setBusy(true);
    setError(null);
    try {
      const res = await schApi.enrollments.autoPlan({ yearId, campusId, gradeLevel: grade, classIds: chosen });
      setPlan(res);
      setAssign(Object.fromEntries(res.flatMap((c) => c.added.map((p) => [p.studentId, c.classId]))));
    } catch (e) { setError(getErrorMessage(e)); }
    finally { setBusy(false); }
  };

  const pupils = useMemo(() => (plan ?? []).flatMap((c) => c.added), [plan]);
  const countOf = (c: PlacementClass) => pupils.filter((p) => assign[p.studentId] === c.classId);

  const apply = async () => {
    setBusy(true);
    setError(null);
    try {
      const n = await schApi.enrollments.applyPlan({ items: Object.entries(assign).map(([s, c]) => ({ studentId: Number(s), classId: c })), startDate: toDateString(start) });
      await qc.invalidateQueries({ queryKey: ['sch'] });
      message.success(`Đã xếp lớp cho ${n} học sinh.`);
      onClose();
    } catch (e) { setError(getErrorMessage(e)); }
    finally { setBusy(false); }
  };

  return (
    <Modal
      open width={760} title={`Chia tự động học sinh khối ${grade} chờ xếp lớp`} onCancel={onClose} mask={{ closable: false }} destroyOnHidden
      footer={(
        <>
          <Button onClick={onClose}>Đóng</Button>
          {plan
            ? <><Button onClick={() => setPlan(null)}>Chọn lại lớp</Button><Button type="primary" loading={busy} onClick={apply}>Xác nhận xếp {pupils.length} học sinh</Button></>
            : <Button type="primary" icon={<Wand2 size={16} />} loading={busy} disabled={chosen.length === 0} onClick={preview}>Xem trước</Button>}
        </>
      )}
    >
      {!plan ? (
        <>
          <p className="muted">
            Có {waiting} học sinh chờ xếp lớp khối {grade}. Chọn các lớp sẽ nhận học sinh; hệ thống chia cho sĩ số đều, nam nữ cân và điểm khảo sát đầu vào đều giữa các lớp.
          </p>
          <Checkbox.Group value={chosen} onChange={(v) => setChosen(v as number[])} className="placement-classpick"
            options={classes.map((c) => ({ value: c.classId, label: `${c.name} (đang có ${c.studentCount})` }))} />
          {classes.length === 0 && <InlineAlert type="warning" title={`Chưa có lớp khối ${grade} đang hoạt động ở phân hiệu này. Tạo lớp ở màn Lớp trước.`} />}
        </>
      ) : (
        <>
          <p className="muted">Xếp từ {formatDate(start.format('YYYY-MM-DD'))}. Xem lại, đổi lớp cho từng em nếu cần rồi xác nhận.</p>
          <Table<PlacementClass>
            rowKey="classId" size="small" pagination={false} dataSource={plan}
            expandable={{
              defaultExpandAllRows: false,
              expandedRowRender: (c) => (
                <Table
                  rowKey="studentId" size="small" pagination={false} showHeader={false} dataSource={countOf(c)}
                  columns={[
                    { render: (_, p) => <>{p.fullName} <span className="muted">{p.personCode}</span></> },
                    { width: 80, render: (_, p) => p.gender === 'Male' ? 'Nam' : p.gender === 'Female' ? 'Nữ' : '—' },
                    { width: 80, render: (_, p) => p.entranceScore ?? '—' },
                    {
                      width: 140,
                      render: (_, p) => <Select size="small" style={{ width: 120 }} value={assign[p.studentId]} onChange={(v) => setAssign((a) => ({ ...a, [p.studentId]: v }))}
                        options={plan.map((x) => ({ value: x.classId, label: x.className }))} />,
                    },
                  ]}
                />
              ),
            }}
            columns={[
              { title: 'Lớp', dataIndex: 'className', render: (v: string) => <strong>{v}</strong> },
              { title: 'Đang có', dataIndex: 'existing', width: 90, align: 'center' },
              { title: 'Thêm vào', width: 100, align: 'center', render: (_, c) => <Tag color="green">+{countOf(c).length}</Tag> },
              { title: 'Sau khi xếp', width: 110, align: 'center', render: (_, c) => c.existing + countOf(c).length },
              {
                title: 'Nam / Nữ', width: 110, align: 'center',
                render: (_, c) => {
                  const add = countOf(c);
                  const male = c.male - c.added.filter((p) => p.gender === 'Male').length + add.filter((p) => p.gender === 'Male').length;
                  const female = c.female - c.added.filter((p) => p.gender === 'Female').length + add.filter((p) => p.gender === 'Female').length;
                  return `${male} / ${female}`;
                },
              },
            ]}
          />
        </>
      )}
      {error && <InlineAlert type="error" title={error} />}
    </Modal>
  );
}
