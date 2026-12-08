import { useQuery } from '@tanstack/react-query';
import { Skeleton } from 'antd';
import { useNavigate, useSearchParams } from 'react-router-dom';
import { useAuth } from '@/app/AuthProvider';
import { isPathAllowed } from '@/app/menu';
import { admApi } from '../api';
import { Count, Panel, Section, Seg, Tile } from '../components/BoardKit';
import { ATTENDANCE_ALERT, pct } from '../components/dashboardFormat';
import { MixPanel, RateTile, TrendPanel } from '../components/leadership';
import { byName, ClassBooksPanel, entryFoot, entryUrgent, filledRate, LevelPanel, RiskPupilsPanel, SummerChip } from '../components/study';
import '../components/board.css';

/**
 * Tình hình lớp chủ nhiệm: bốn thẻ số (sĩ số kèm đơn chờ duyệt, chuyên cần so với khối, điểm lớp, bài tập về nhà), dải việc hè khi tới mùa,
 * nhóm Chuyên cần (lớp so với khối, cơ cấu điểm danh) và nhóm Học tập (môn chưa đủ điểm, em cần chú ý; qua hạn nhập thì kết quả học kỳ).
 */
export function HomeroomPage() {
  const { user } = useAuth();
  const navigate = useNavigate();
  const [params, setParams] = useSearchParams();
  const classId = params.get('classId') ? Number(params.get('classId')) : undefined;
  const q = useQuery({ queryKey: ['adm', 'homeroom', classId], queryFn: () => admApi.homeroom(classId) });
  const d = q.data;
  const go = (path: string) => (user && isPathAllowed(path, user) ? () => navigate(path) : undefined);

  if (q.isLoading || !d) return <Skeleton active paragraph={{ rows: 10 }} />;

  const leave = go('/par/leave-requests');
  const books = go('/grd/gradebook');
  const study = d.study;

  return (
    <div className="bd">
      <header className="bd-head">
        <h1>Tình hình lớp {d.className}</h1>
        {d.classes.length > 1 && (
          <div className="bd-head__tools">
            <Seg label="Chọn lớp" value={d.classId} onChange={(v) => setParams({ classId: String(v) })}
              options={d.classes.map((c) => ({ value: c.id, label: `Lớp ${c.name}` }))} />
          </div>
        )}
      </header>

      {d.summer && <SummerChip summer={d.summer} go={go} />}

      <div className="bd-tiles">
        <Tile hue="mint" label="Sĩ số hôm nay" unit={d.presentToday === null ? ' học sinh' : undefined}
          value={d.presentToday === null ? <Count value={d.studentCount} /> : <><Count value={d.presentToday} /><small>/{d.studentCount}</small></>}
          foot={d.todaySessions === 0 ? 'hôm nay lớp không có tiết' : d.presentToday === null ? 'chưa tiết nào được điểm danh' : 'học sinh có mặt'}
          alert={d.pendingLeave ? { text: `${d.pendingLeave} đơn nghỉ chờ duyệt`, onClick: leave } : null} />
        <RateTile hue="sky" label={d.gradeRate === null ? 'Chuyên cần' : `Chuyên cần · khối ${pct(d.gradeRate)}`} k={d.attendance} higherIsBetter empty="chưa có điểm danh"
          alert={d.streakStudents ? { text: `${d.streakStudents} học sinh vắng liền`, onClick: go('/sch/homeroom-students') } : null} />
        <Tile hue="sun" label="Điểm lớp" onClick={books}
          value={study ? <Count value={filledRate(study)} digits={1} /> : '—'} unit={study ? '%' : undefined}
          foot={study ? entryFoot(study) : 'chưa vào học kỳ'}
          alert={study && study.incomplete.length > 0 && entryUrgent(study) ? { text: `${study.incomplete.length} môn chưa đủ điểm`, onClick: books } : null} />
        <RateTile hue="aqua" label="Bài tập về nhà" k={d.submission} higherIsBetter empty="chưa có bài hết hạn"
          alert={d.assignments.lowCount ? { text: `${d.assignments.lowCount} bài nộp dưới 50%` } : null} />
      </div>

      <Section title="Chuyên cần" />
      <div className="bd-row bd-row--21">
        <TrendPanel title="Chuyên cần 8 tuần" meta="lớp so với trung bình khối" weekStarts={d.weekStarts} weekNo={d.weekNo} values={d.attendance.weeks}
          name={`Lớp ${d.className}`} base={{ name: `Khối ${d.gradeLevel}`, values: d.gradeWeeks }} threshold={ATTENDANCE_ALERT} />
        <MixPanel mix={d.mix} />
      </div>

      <Section title="Học tập" />
      {!study ? <Panel title="Học tập"><p className="bd-empty">Năm học hiện hành chưa vào học kỳ nào.</p></Panel> : (
        <div className="bd-row bd-row--21">
          {study.closed
            ? <LevelPanel title={`Kết quả ${study.semesterName.toLowerCase()}`} meta={`lớp ${d.className}`} rows={byName(study.results)} />
            : <ClassBooksPanel study={study} onOpen={books} onConduct={go('/grd/conduct')} />}
          <RiskPupilsPanel study={study} />
        </div>
      )}
    </div>
  );
}
