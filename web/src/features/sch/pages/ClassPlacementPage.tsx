import { useQuery } from '@tanstack/react-query';
import { Badge, Button, Card, Select, Switch, Tabs } from 'antd';
import { useState } from 'react';
import type { ReactNode } from 'react';
import { useAuth } from '@/app/AuthProvider';
import { FilterBar } from '@/shared/components/FilterBar';
import { InlineAlert } from '@/shared/components/InlineAlert';
import { PageHeader } from '@/shared/components/PageHeader';
import { formatNumber as fmt } from '@/shared/lib/format';
import { schApi } from '../api';
import { ClassRosterPanel } from '../components/ClassRosterPanel';
import { PlacementBoard } from '../components/PlacementBoard';
import { useCampuses, useCurrentYear, useYears } from '../hooks/useCatalogs';
import '../components/school.css';
import type { SchoolClass } from '../types';

type Tab = 'board' | 'classes';

/**
 * SCH-05: màn Xếp lớp, hai tab theo thời điểm dùng.
 * - Chia lớp đầu năm (chỉ hiệu phó): bảng mỗi lớp một cột, chia tự động hoặc kéo thả học sinh chờ xếp lớp rồi xác nhận.
 * - Danh sách lớp: cột trái là lớp của năm học nhóm theo khối, bấm một lớp thì cột phải hiện học sinh của lớp để xếp bổ sung, chuyển lớp, cho rời lớp.
 * Chia lớp đầu năm chỉ hiệu phó làm cho phân hiệu mình phụ trách. Danh sách lớp (xếp bổ sung, chuyển lớp, cho rời lớp) thì hiệu phó làm cho
 * phân hiệu mình, Hiệu trưởng và Nhân viên hành chính làm cho toàn trường.
 */
export function ClassPlacementPage() {
  const { user } = useAuth();
  const canWrite = user?.accountType === 'VicePrincipal';
  const canManageRoster = canWrite || user?.accountType === 'Principal' || user?.accountType === 'OfficeStaff';
  const years = useYears();
  const { current } = useCurrentYear();
  const campuses = useCampuses();
  const [yearId, setYearId] = useState<number | undefined>();
  const [campusId, setCampusId] = useState<number | undefined>();
  const [tab, setTab] = useState<Tab>('board');

  const effectiveYear = yearId ?? current?.academicYearId;
  const year = years.data?.find((y) => y.academicYearId === effectiveYear);

  // Hiệu phó chỉ nhận lớp của phân hiệu mình phụ trách nên ô lọc chỉ có các phân hiệu đó.
  const ledCampusIds = user?.accountType === 'VicePrincipal' ? user.scope?.ledCampusIds ?? [] : null;
  const campusOptions = (campuses.data ?? [])
    .filter((c) => !ledCampusIds || ledCampusIds.includes(c.campusId))
    .map((c) => ({ value: c.campusId, label: c.name }));
  const boardCampusId = campusId ?? ledCampusIds?.[0];

  // Số học sinh chờ xếp lớp trong phạm vi hiệu phó: tổng cho tab và dòng nhắc, theo khối của phân hiệu đang chia cho nút chọn khối.
  const waitingQuery = useQuery({
    queryKey: ['sch', 'waiting-counts', effectiveYear],
    queryFn: () => schApi.enrollments.waitingCounts(effectiveYear!),
    enabled: canWrite && effectiveYear !== undefined,
  });
  const waitingAll = new Map<number, number>();
  const waitingByGrade = new Map<number, number>();
  for (const w of waitingQuery.data ?? []) {
    waitingAll.set(w.gradeLevel, (waitingAll.get(w.gradeLevel) ?? 0) + w.count);
    if (w.campusId === boardCampusId) waitingByGrade.set(w.gradeLevel, w.count);
  }
  const waitingTotal = [...waitingAll.values()].reduce((a, b) => a + b, 0);

  const filters = (
    <FilterBar>
      <Select
        placeholder="Năm học" value={effectiveYear} onChange={setYearId}
        options={years.data?.map((y) => ({ value: y.academicYearId, label: `Năm học ${y.name}` }))}
      />
      {/* Hiệu phó phụ trách một phân hiệu thì không có gì để lọc. */}
      {(!ledCampusIds || ledCampusIds.length > 1) && (
        <Select
          allowClear={!canWrite} placeholder="Tất cả phân hiệu" value={canWrite ? boardCampusId : campusId}
          onChange={setCampusId} options={campusOptions}
        />
      )}
    </FilterBar>
  );

  const classList = (
    <ClassList
      yearId={effectiveYear} campusId={campusId} canWrite={canManageRoster}
      waitingNotice={canWrite && waitingTotal > 0 && (
        <InlineAlert
          type="info"
          title={`Còn ${waitingTotal} em chờ xếp lớp (${[...waitingAll.entries()].sort(([a], [b]) => a - b).map(([g, n]) => `khối ${g}: ${n}`).join(', ')}).`}
          action={<Button size="small" onClick={() => setTab('board')}>Chia lớp</Button>}
        />
      )}
    />
  );

  return (
    <>
      <PageHeader title="Xếp lớp" />
      {filters}
      {!canWrite ? classList : (
        <Tabs
          activeKey={tab} onChange={(k) => setTab(k as Tab)}
          items={[
            {
              key: 'board',
              label: <span>Chia lớp đầu năm{waitingTotal > 0 && <Badge count={waitingTotal} color="#C26A0A" size="small" style={{ marginLeft: 8 }} />}</span>,
              children: year && boardCampusId !== undefined && waitingQuery.isSuccess
                ? <PlacementBoard key={`${year.academicYearId}-${boardCampusId}`} yearId={year.academicYearId} yearStart={year.startDate} campusId={boardCampusId} waitingByGrade={waitingByGrade} />
                : <Card loading />,
            },
            { key: 'classes', label: 'Danh sách lớp', children: classList },
          ]}
        />
      )}
    </>
  );
}

interface ClassListProps {
  yearId: number | undefined;
  campusId: number | undefined;
  canWrite: boolean;
  waitingNotice: ReactNode;
}

/** Tab Danh sách lớp: lớp nhóm theo khối bên trái, học sinh của lớp đang chọn bên phải. */
function ClassList({ yearId, campusId, canWrite, waitingNotice }: ClassListProps) {
  const [includeInactive, setIncludeInactive] = useState(false);
  const [classId, setClassId] = useState<number | undefined>();
  const classes = useQuery({
    queryKey: ['sch', 'classes', yearId, campusId, includeInactive],
    queryFn: () => schApi.classes.list({ yearId, campusId, includeInactive }),
    enabled: yearId !== undefined,
  });
  const cls = classes.data?.find((c) => c.classId === classId);
  // Chỉ ghi phân hiệu dưới tên lớp khi danh sách có lớp của nhiều phân hiệu.
  const manyCampuses = new Set(classes.data?.map((c) => c.campusId)).size > 1;

  const byGrade = new Map<number, SchoolClass[]>();
  for (const c of classes.data ?? []) byGrade.set(c.gradeLevel, [...(byGrade.get(c.gradeLevel) ?? []), c]);
  const groups = [...byGrade.entries()].sort(([a], [b]) => a - b);

  return (
    <>
      {waitingNotice}
      <div className="placement">
        <Card className="placement-side" loading={classes.isLoading}>
          <label className="inline-switch placement-side__switch">
            <Switch size="small" checked={includeInactive} onChange={setIncludeInactive} /> Hiện cả lớp ngừng hoạt động
          </label>
          {groups.length === 0 && <p className="muted">Chưa có lớp nào trong phạm vi đã chọn.</p>}
          {groups.map(([grade, items]) => (
            <section key={grade} className="placement-group">
              <h3 className="placement-group__title">
                <span>Khối {grade}</span>
                <span className="tabular">{fmt(items.reduce((n, c) => n + c.studentCount, 0))} học sinh</span>
              </h3>
              {items.map((c) => (
                <button
                  key={c.classId} type="button" aria-pressed={c.classId === classId}
                  className={`placement-item${c.classId === classId ? ' is-active' : ''}${c.isActive ? '' : ' is-muted'}`}
                  onClick={() => setClassId(c.classId)}
                >
                  <span>
                    <span className="placement-item__name">{c.name}</span>
                    <span className="placement-item__sub">
                      {c.homeroomName ?? 'Chưa có chủ nhiệm'}{c.isActive ? '' : ' · Ngừng hoạt động'}
                      {manyCampuses && ` · ${c.campusName}`}
                    </span>
                  </span>
                  <span className="placement-item__count">{fmt(c.studentCount)}</span>
                </button>
              ))}
            </section>
          ))}
        </Card>
        <Card className="table-card">
          {cls ? (
            <>
              <h3 className="placement-title">Lớp {cls.name}{manyCampuses && ` · ${cls.campusName}`} · Năm học {cls.academicYearName}</h3>
              <ClassRosterPanel key={cls.classId} cls={cls} canWrite={canWrite} />
            </>
          ) : (
            <div className="empty-state"><p className="empty-state__title">Chọn một lớp ở bên trái để xem danh sách học sinh.</p></div>
          )}
        </Card>
      </div>
    </>
  );
}
