import { useQuery } from '@tanstack/react-query';
import { Button, Drawer, Skeleton, Tooltip } from 'antd';
import { BriefcaseBusiness, MapPin, Pencil, School, Users } from 'lucide-react';
import { useNavigate } from 'react-router-dom';
import { StatCard } from '@/shared/components/StatCard';
import { StatusBadge } from '@/shared/components/StatusBadge';
import { formatNumber as fmt } from '@/shared/lib/format';
import { schApi } from '../api';
import { GRADE_LEVELS, useCurrentYear } from '../hooks/useCatalogs';
import type { Campus, CampusStat } from '../types';
import './school.css';

interface Props {
  campus: (Campus & { stat: CampusStat }) | null;
  canWrite: boolean;
  onClose: () => void;
  onEdit: (campus: Campus) => void;
}

const notSet = <span className="muted">Chưa cập nhật</span>;

/**
 * Xem nhanh một phân hiệu: thẻ thông tin (mã, trạng thái, hiệu phó, điện thoại, địa chỉ), ba ô số liệu và các lớp theo khối
 * của năm học hiện hành. Bấm ô Lớp hoặc Học sinh để mở trang tương ứng đã lọc theo phân hiệu.
 */
export function CampusDetailDrawer({ campus, canWrite, onClose, onEdit }: Props) {
  const navigate = useNavigate();
  const { current } = useCurrentYear();
  const yearId = current?.academicYearId;
  const classes = useQuery({
    queryKey: ['sch', 'classes', { campusId: campus?.campusId, yearId }],
    queryFn: () => schApi.classes.list({ campusId: campus!.campusId, yearId }),
    enabled: !!campus && yearId !== undefined,
  });

  const byGrade = GRADE_LEVELS.map((g) => {
    const of = (classes.data ?? []).filter((c) => c.isActive && c.gradeLevel === g).sort((a, b) => a.name.localeCompare(b.name));
    return { grade: g, classes: of, students: of.reduce((n, c) => n + c.studentCount, 0) };
  }).filter((g) => g.classes.length > 0);

  return (
    <Drawer
      open={!!campus} onClose={onClose} size={640} destroyOnHidden className="campus-detail"
      title={campus?.name}
      extra={campus && canWrite && <Button icon={<Pencil size={16} />} onClick={() => onEdit(campus)}>Chỉnh sửa</Button>}
    >
      {campus && (
        <>
          <section className="campus-detail__card">
            <div className="campus-detail__card-head">
              <span className="campus-card__code campus-card__code--sm tabular">{campus.code}</span>
              <StatusBadge domain="catalog" value={campus.isActive ? 'Active' : 'Inactive'} />
            </div>
            <dl className="school-facts campus-detail__facts">
              <div>
                <dt className="school-fact__label">Hiệu phó phụ trách</dt>
                <dd>{campus.stat.leaders.length ? campus.stat.leaders.join(', ') : <span className="text-warn">Chưa có hiệu phó phụ trách</span>}</dd>
              </div>
              <div>
                <dt className="school-fact__label">Số điện thoại</dt>
                <dd className="tabular campus-detail__phone">{campus.phoneNumber ?? notSet}</dd>
              </div>
              <div className="campus-detail__wide">
                <dt className="school-fact__label">Địa chỉ</dt>
                <dd className="campus-card__address"><MapPin size={16} aria-hidden />{campus.address ?? notSet}</dd>
              </div>
            </dl>
          </section>

          <div className="campus-detail__stats">
            <StatCard label="Lớp học" icon={School} tone="green" value={fmt(campus.stat.classCount)}
              onClick={() => navigate(`/sch/classes?campusId=${campus.campusId}`)} />
            <StatCard label="Học sinh" icon={Users} tone="sky" value={fmt(campus.stat.studentCount)}
              onClick={() => navigate(`/ppl/students?campusId=${campus.campusId}`)} />
            <StatCard label="Cán bộ" icon={BriefcaseBusiness} tone="violet" value={fmt(campus.stat.staffCount)} />
          </div>

          <section className="campus-detail__card">
            <div className="campus-detail__card-head">
              <h3 className="campus-detail__title">Lớp theo khối</h3>
              {current && <span className="campus-detail__year tabular">Năm học {current.name}</span>}
            </div>
            {classes.isLoading ? <Skeleton active title={false} paragraph={{ rows: 3 }} /> : byGrade.length === 0 ? (
              <p className="muted">Phân hiệu chưa có lớp nào trong năm học này.</p>
            ) : (
              <ul className="campus-detail__grades">
                {byGrade.map((g) => (
                  <li key={g.grade} className="campus-detail__grade">
                    <span className="campus-detail__grade-no tabular">{g.grade}</span>
                    <div className="campus-detail__grade-body">
                      <span className="school-fact__label">Khối {g.grade} · {g.classes.length} lớp</span>
                      <div className="campus-detail__classes">
                        {g.classes.map((c) => (
                          <Tooltip key={c.classId} title={`${c.studentCount} học sinh · ${c.homeroomName ? `Chủ nhiệm: ${c.homeroomName}` : 'Chưa có chủ nhiệm'}`}>
                            <b>{c.name}</b>
                          </Tooltip>
                        ))}
                      </div>
                    </div>
                    <div className="campus-detail__grade-count">
                      <b className="tabular">{fmt(g.students)}</b>
                      <span>học sinh</span>
                    </div>
                  </li>
                ))}
              </ul>
            )}
          </section>
        </>
      )}
    </Drawer>
  );
}
