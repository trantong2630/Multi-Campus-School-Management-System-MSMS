import { useQuery } from '@tanstack/react-query';
import { Button, Card, Segmented, Select } from 'antd';
import { Check, Pencil } from 'lucide-react';
import { InlineAlert } from '@/shared/components/InlineAlert';
import dayjs from 'dayjs';
import type { Dayjs } from 'dayjs';
import { Fragment, useState } from 'react';
import { useAuth } from '@/app/AuthProvider';
import { DataTable } from '@/shared/components/DataTable';
import { FilterBar } from '@/shared/components/FilterBar';
import { PageHeader } from '@/shared/components/PageHeader';
import { formatTime, sessionOfDayLabel, toDateString } from '@/shared/lib/format';
import { scdApi } from '../api';
import { subjectColorStyle } from '../subjectColor';
import type { DaySchedule, MySession, SessionCell } from '../types';
import { AdjustView } from '../components/AdjustView';
import { useScdCampus } from '../useScdCampus';
import { DayNav, DayTitle, WeekFrame, WeekNav } from '../components/WeekFrame';
import '../components/scd.css';
import { filterByLabel } from '@/shared/lib/search';

/** Lịch dạy là tiết thực tế theo ngày, có điều chỉnh tay — nguồn sự thật của thời khóa biểu hiện hành (BR-14). */
export function SchedulePage() {
  const { user } = useAuth();
  return user?.accountType === 'Teacher' ? <MySchedule /> : <CampusSchedule />;
}

type ViewMode = 'day' | 'class' | 'teacher';

/** Hiệu trưởng và hiệu phó: xem cả phân hiệu theo ngày, hoặc xem tuần của một lớp / một giáo viên. */
function CampusSchedule() {
  const { user } = useAuth();
  const isVice = user?.accountType === 'VicePrincipal';
  const { campuses, effective: effectiveCampus, select: campusSelect, head: campusHead } = useScdCampus();
  const [mode, setMode] = useState<ViewMode>('day');
  // Điều chỉnh (SCD-02) là chế độ sửa của lưới tuần theo lớp, chỉ Hiệu phó có: bật bằng nút ở cuối hàng, chọn lại tab xem thì thoát.
  const [adjusting, setAdjusting] = useState(false);
  // Tiết chờ hiệu phó xếp giáo viên (tổ chưa có tổ trưởng, tiết trống do khóa tài khoản): nhắc ngay khi mở màn, kể cả khi đến từ thông báo.
  const vicePending = useQuery({
    queryKey: ['scd', 'pending', effectiveCampus, 'vice'],
    queryFn: () => scdApi.pending(effectiveCampus!, {}),
    enabled: isVice && effectiveCampus !== undefined,
  });
  const viceWaiting = (vicePending.data ?? []).filter((s) => !s.awaitingHead).length;

  const modeSwitch = (
    <Segmented
      value={mode} onChange={(v) => { setMode(v as ViewMode); setAdjusting(false); }}
      options={[{ value: 'day', label: 'Theo ngày' }, { value: 'class', label: 'Theo lớp' }, { value: 'teacher', label: 'Theo giáo viên' }]}
    />
  );
  const lead = <>{modeSwitch}{campusSelect}</>;
  const tail = isVice && (
    <Button
      className="tt-adjust-toggle" type={adjusting ? 'primary' : 'default'}
      icon={adjusting ? <Check size={16} /> : <Pencil size={16} />}
      onClick={() => { setAdjusting(!adjusting); if (!adjusting) setMode('class'); }}
    >
      {adjusting ? 'Xong' : 'Điều chỉnh'}
    </Button>
  );

  return (
    <>
      <PageHeader
        title="Lịch dạy"
      />
      {campusHead}
      {campuses.isSuccess && campuses.data.length === 0 && (
        <InlineAlert type="warning" title="Chưa có phân hiệu nào để xem" description="Hiệu phó cần được gán phụ trách phân hiệu ở Hồ sơ → Trách nhiệm." />
      )}
      {!adjusting && viceWaiting > 0 && (
        <InlineAlert
          type="warning" title={`Còn ${viceWaiting} tiết chờ bạn xếp giáo viên`}
          action={<Button size="small" onClick={() => { setAdjusting(true); setMode('class'); }}>Điều chỉnh</Button>}
        />
      )}
      {effectiveCampus !== undefined && (adjusting
        ? <AdjustView key={effectiveCampus} campusId={effectiveCampus} lead={lead} tail={tail} />
        : mode === 'day'
          ? <CampusDayView campusId={effectiveCampus} lead={lead} tail={tail} />
          : <EntityWeekView key={`${mode}-${effectiveCampus}`} mode={mode} campusId={effectiveCampus} lead={lead} tail={tail} />)}
    </>
  );
}

function CampusDayView({ campusId, lead, tail }: { campusId: number; lead: React.ReactNode; tail?: React.ReactNode }) {
  const [date, setDate] = useState<Dayjs>(dayjs());
  const day = useQuery({
    queryKey: ['scd', 'day', campusId, toDateString(date)],
    queryFn: () => scdApi.day(campusId, toDateString(date)),
  });

  return (
    <>
      <FilterBar>
        {lead}
        <DayNav date={date} onChange={setDate} />
        {tail}
      </FilterBar>
      {day.data?.isHoliday && (
        day.data.holidaySessionOfDay ? (
          <InlineAlert
            type="info" title={`Nghỉ buổi ${sessionOfDayLabel(day.data.holidaySessionOfDay).toLowerCase()}: ${day.data.holidayReason}`}
            description={`Buổi ${sessionOfDayLabel(day.data.holidaySessionOfDay).toLowerCase()} không có tiết dạy; buổi còn lại học bình thường.`}
          />
        ) : (
          <InlineAlert type="info" title={`Ngày nghỉ: ${day.data.holidayReason}`} description="Ngày nghỉ không có tiết dạy." />
        )
      )}
      <Card className="table-card">
        {day.isLoading ? <DataTable<object> rowKey="x" loading dataSource={[]} columns={[]} /> : day.data && <><DayTitle date={date} /><DayGrid day={day.data} /></>}
      </Card>
    </>
  );
}

function DayGrid({ day }: { day: DaySchedule }) {
  if (day.classes.length === 0) {
    return <DataTable<object> rowKey="x" dataSource={[]} columns={[]} emptyText="Phân hiệu chưa có lớp nào trong năm học của ngày này." />;
  }
  const empty = day.rows.every((r) => r.cells.every((c) => c === null));
  return (
    <>
      {empty && !day.isHoliday && (
        <InlineAlert type="info" title="Ngày này chưa có tiết nào" description="Chủ nhật, ngày chưa phát hành thời khóa biểu hoặc ngày đã qua trước lần phát hành." />
      )}
      <div className="tt-scroll">
        <table className="tt-grid tt-week">
          <thead>
            <tr>
              <th className="tt-sticky tt-col-session" style={{ left: 0 }}>Buổi</th>
              <th className="tt-sticky" style={{ left: 64, minWidth: 110 }}>Tiết</th>
              {day.classes.map((c) => <th key={c.classId} className="tt-class">{c.name}</th>)}
            </tr>
          </thead>
          <tbody>
            {day.rows.map((row, i) => {
              const newSession = i > 0 && day.rows[i - 1].sessionOfDay !== row.sessionOfDay;
              const firstOfSession = i === 0 || newSession;
              return (
                <Fragment key={row.periodSlotId}>
                  {newSession && <tr className="tt-band"><td colSpan={2 + day.classes.length} /></tr>}
                  <tr>
                    {firstOfSession && (
                      <td className="tt-sticky tt-col-session" style={{ left: 0 }} rowSpan={day.rows.filter((r) => r.sessionOfDay === row.sessionOfDay).length}>
                        {sessionOfDayLabel(row.sessionOfDay)}
                      </td>
                    )}
                    <td className="tt-sticky tabular" style={{ left: 64, minWidth: 110 }}>
                      {row.periodNo}
                      <span className="tt-time">{formatTime(row.startTime)}–{formatTime(row.endTime)}</span>
                    </td>
                    {row.cells.map((cell, ci) => <SessionTd key={day.classes[ci].classId} cell={cell} />)}
                  </tr>
                </Fragment>
              );
            })}
          </tbody>
        </table>
      </div>
    </>
  );
}

function SessionTd({ cell }: { cell: SessionCell | null }) {
  if (!cell) return <td className="tt-cell tt-cell--empty" />;
  const state = cell.status === 'Cancelled' ? 'tt-chip--cancelled' : cell.status === 'Pending' ? 'tt-chip--pending' : '';
  return (
    <td className="tt-cell" title={`${cell.subjectName} — ${cell.teacherName ?? 'Chờ phân công giáo viên'}`}>
      <div className={`tt-chip ${state}`} style={subjectColorStyle(cell.subjectId)}>
        <div className="tt-subject">{cell.subjectAbbr}</div>
        <div className="tt-teacher">{cell.teacherAbbr ?? 'Chờ GV'}</div>
      </div>
    </td>
  );
}

const STATUS_NOTE: Record<MySession['status'], string | null> = { Scheduled: null, Pending: 'Chờ xử lý', Cancelled: 'Đã hủy' };

type WeekSession = MySession & { teacherName?: string | null };

/** Lưới tuần dùng chung. `detail` quyết định dòng phụ của mỗi ô. */
function WeekGrid({ monday, sessions, loading, detail }: {
  monday: Dayjs; sessions: WeekSession[] | undefined; loading: boolean; detail: (s: WeekSession) => string;
}) {
  return (
    <WeekFrame
      monday={monday} loading={loading} usedSlotIds={new Set(sessions?.map((s) => s.periodSlotId))}
      renderCell={(slot, d) => (
        <WeekTd
          detail={detail}
          sessions={(sessions ?? []).filter((s) => s.periodSlotId === slot.periodSlotId && s.date === toDateString(d))}
        />
      )}
    />
  );
}

type TeacherView = 'mine' | 'department';

/** Lịch dạy của giáo viên đang đăng nhập; tổ trưởng xem thêm lịch tuần của giáo viên trong tổ, chỉ đọc. */
function MySchedule() {
  const { user } = useAuth();
  const isHead = !!user?.scope?.headDepartmentIds.length;
  const [view, setView] = useState<TeacherView>('mine');
  const [teacherId, setTeacherId] = useState<number | undefined>();
  const [monday, setMonday] = useState<Dayjs>(() => dayjs().startOf('week'));
  const from = toDateString(monday);
  const to = toDateString(monday.add(5, 'day'));
  const department = isHead && view === 'department';

  const mine = useQuery({ queryKey: ['scd', 'mine', from, to], queryFn: () => scdApi.mine(from, to), enabled: !department });
  const teachers = useQuery({
    queryKey: ['scd', 'departmentTeachers'], queryFn: scdApi.departmentTeachers, enabled: department,
    select: (list) => list.filter((t) => t.teacherId !== user?.personId)
      .map((t) => ({ value: t.teacherId, label: t.abbr ? `${t.name} (${t.abbr})` : t.name })),
  });
  const colleague = useQuery({
    queryKey: ['scd', 'departmentTeacherWeek', teacherId, from, to],
    queryFn: () => scdApi.departmentTeacherWeek(teacherId!, from, to),
    enabled: department && teacherId !== undefined,
  });
  const sessions = department ? colleague : mine;

  return (
    <>
      <PageHeader title={isHead ? 'Lịch dạy' : 'Lịch dạy của tôi'} />
      {department && teacherId === undefined ? (
        <InlineAlert type="info" title="Chọn một giáo viên trong tổ để xem lịch" description="Lịch hiện theo tuần, Thứ 2 đến Thứ 7, gồm tiết ở mọi phân hiệu." />
      ) : sessions.isSuccess && sessions.data.length === 0 && (
        <InlineAlert
          type="info" title="Tuần này không có tiết dạy nào"
          description={department ? 'Tuần nghỉ, tuần chưa phát hành thời khóa biểu hoặc thầy cô chưa được phân công dạy.' : 'Tuần nghỉ, tuần chưa phát hành thời khóa biểu hoặc bạn chưa được phân công dạy.'}
        />
      )}
      <FilterBar>
        {isHead && (
          <Segmented
            value={view} onChange={(v) => setView(v as TeacherView)}
            options={[{ value: 'mine', label: 'Của tôi' }, { value: 'department', label: 'Giáo viên trong tổ' }]}
          />
        )}
        {department && (
          <Select
            showSearch filterOption={filterByLabel} style={{ minWidth: 220 }} value={teacherId} onChange={setTeacherId}
            placeholder="Chọn giáo viên" loading={teachers.isLoading} options={teachers.data}
          />
        )}
        <WeekNav monday={monday} onChange={setMonday} />
      </FilterBar>
      {!(department && teacherId === undefined) && (
        <Card className="table-card">
          <WeekGrid monday={monday} sessions={sessions.data} loading={sessions.isLoading} detail={(s) => `${s.className} · ${s.campusName}`} />
        </Card>
      )}
    </>
  );
}

/** Lịch tuần của một lớp hoặc một giáo viên trong phân hiệu đang chọn. */
function EntityWeekView({ mode, campusId, lead, tail }: { mode: 'class' | 'teacher'; campusId: number; lead: React.ReactNode; tail?: React.ReactNode }) {
  const isClass = mode === 'class';
  const [monday, setMonday] = useState<Dayjs>(() => dayjs().startOf('week'));
  const [entityId, setEntityId] = useState<number | undefined>();
  const from = toDateString(monday);
  const to = toDateString(monday.add(5, 'day'));

  const options = useQuery({
    queryKey: ['scd', isClass ? 'classes' : 'teachers', campusId],
    queryFn: async () => isClass
      ? (await scdApi.classes(campusId)).map((c) => ({ value: c.classId, label: c.name }))
      : (await scdApi.teachers(campusId)).map((t) => ({ value: t.teacherId, label: t.abbr ? `${t.name} (${t.abbr})` : t.name })),
  });
  const sessions = useQuery({
    queryKey: ['scd', 'by', mode, entityId, from, to],
    queryFn: () => (isClass ? scdApi.byClass(entityId!, from, to) : scdApi.byTeacher(entityId!, from, to)),
    enabled: entityId !== undefined,
  });

  return (
    <>
      {entityId !== undefined && sessions.isSuccess && sessions.data.length === 0 && (
        <InlineAlert type="info" title="Tuần này không có tiết nào" description="Tuần nghỉ hoặc tuần chưa phát hành thời khóa biểu." />
      )}
      <FilterBar>
        {lead}
        <Select
          showSearch filterOption={filterByLabel} style={{ minWidth: 220 }} value={entityId} onChange={setEntityId}
          placeholder={isClass ? 'Chọn lớp' : 'Chọn giáo viên'} loading={options.isLoading} options={options.data}
        />
        <WeekNav monday={monday} onChange={setMonday} />
        {tail}
      </FilterBar>
      {entityId === undefined ? (
        <InlineAlert type="info" title={isClass ? 'Chọn một lớp để xem lịch' : 'Chọn một giáo viên để xem lịch'} description="Lịch hiện theo tuần, Thứ 2 đến Thứ 7." />
      ) : (
        <>
          <Card className="table-card">
            <WeekGrid
              monday={monday} sessions={sessions.data} loading={sessions.isLoading}
              detail={(s) => (isClass ? s.teacherName ?? 'Chờ GV' : `${s.className} · ${s.campusName}`)}
            />
          </Card>
        </>
      )}
    </>
  );
}

function WeekTd({ sessions, detail }: { sessions: WeekSession[]; detail: (s: WeekSession) => string }) {
  if (sessions.length === 0) return <td className="tt-cell tt-cell--empty" />;
  // Một khung có thể có tiết Đã hủy kèm tiết bù hoặc dạy thay: tiết còn hiệu lực đứng trước.
  const ordered = [...sessions].sort((a, b) => (a.status === 'Cancelled' ? 1 : 0) - (b.status === 'Cancelled' ? 1 : 0));
  return (
    <td className="tt-cell">
      <div className="tt-stack">
        {ordered.map((s) => {
          const state = s.status === 'Cancelled' ? 'tt-chip--cancelled' : s.status === 'Pending' ? 'tt-chip--pending' : '';
          const note = STATUS_NOTE[s.status];
          return (
            <div key={s.sessionId} className={`tt-chip ${state}`} style={subjectColorStyle(s.subjectId)} title={`${s.subjectName} — ${s.className} — ${s.campusName}`}>
              <div className="tt-subject">{s.subjectName}</div>
              <div className="tt-teacher">{detail(s)}{note && ` · ${note}`}</div>
            </div>
          );
        })}
      </div>
    </td>
  );
}
