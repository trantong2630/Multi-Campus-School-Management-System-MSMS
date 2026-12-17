import { useQuery } from '@tanstack/react-query';
import { Select, Skeleton } from 'antd';
import { useState } from 'react';
import { useNavigate } from 'react-router-dom';
import { useAuth } from '@/app/AuthProvider';
import { isPathAllowed } from '@/app/menu';
import { scdApi } from '@/features/scd/api';
import { admApi } from '../api';
import { AiAssistant } from './AiAssistant';
import { aiPrompts } from './aiPrompts';
import { Count, Delta, MeterList, Panel, Section, Seg, Tile } from './BoardKit';
import { ATTENDANCE_ALERT, pct } from './dashboardFormat';
import { CountTile, MixPanel, RateTile, TrendPanel } from './leadership';
import { AtRiskPanel, byGrade, entryFoot, entryUrgent, filledRate, LevelPanel, SlowBooksPanel, StageStrip, ViceChips } from './study';
import './board.css';

const ALL = 0;

/**
 * Tình hình toàn trường (Hiệu trưởng) và Tình hình phân hiệu (hiệu phó): cùng một khung.
 * Bốn thẻ (chuyên cần kèm vắng không phép, tiết bị ảnh hưởng, nhập điểm, bài tập về nhà), dải cuối năm khi tới mùa,
 * nhóm Chuyên cần và nhóm Học tập; hiệu phó có thêm hai ô việc của mình. Phân tích sâu để MSMS AI.
 */
export function LeadershipBoard({ scope }: { scope: 'school' | 'campus' }) {
  const { user } = useAuth();
  const navigate = useNavigate();
  const campuses = useQuery({ queryKey: ['scd', 'campuses'], queryFn: scdApi.campuses });
  const [campusId, setCampusId] = useState<number>(ALL);
  const [grade, setGrade] = useState<number>(ALL);
  const [groupBy, setGroupBy] = useState<'campus' | 'grade'>('campus');
  const q = useQuery({
    queryKey: ['adm', 'dashboard', campusId || undefined, grade || undefined],
    queryFn: () => admApi.dashboard(campusId || undefined, grade || undefined),
    placeholderData: (prev) => prev,
  });
  const d = q.data;
  const list = campuses.data ?? [];
  const go = (path: string) => (user && isPathAllowed(path, user) ? () => navigate(path) : undefined);

  if (!d) return <Skeleton active paragraph={{ rows: 10 }} />;

  const al = d.alerts;
  const school = scope === 'school';
  const campusName = list.find((c) => c.campusId === campusId)?.name ?? (!school && list.length === 1 ? list[0].name : null);
  const title = school ? 'Tình hình toàn trường' : `Tình hình ${campusName ?? 'phân hiệu'}`;
  // Hiệu trưởng theo dõi tiết chờ ở màn Giáo viên vắng; hiệu phó xử lý trên lưới Điều chỉnh của Lịch dạy.
  const sessions = go(school ? '/scd/absences' : '/scd/schedule');
  const byCampus = d.campuses.length > 1 && groupBy === 'campus';
  const study = d.study;
  const left = study ? study.bookCount - study.completeBooks : 0;
  const books = go('/grd/gradebook');

  return (
    <div className="bd bd--ai">
      <header className="bd-head">
        <h1>{title}</h1>
        <div className="bd-head__tools">
          {list.length > 1 && (
            <Select value={campusId} onChange={setCampusId} style={{ width: 220 }} aria-label="Chọn phân hiệu" popupMatchSelectWidth={false}
              options={[{ value: ALL, label: school ? 'Cả trường' : 'Mọi phân hiệu phụ trách' }, ...list.map((c) => ({ value: c.campusId, label: c.name }))]} />
          )}
          {d.gradeOptions.length > 1 && (
            <Select value={grade} onChange={setGrade} style={{ width: 120 }} aria-label="Chọn khối"
              options={[{ value: ALL, label: 'Mọi khối' }, ...d.gradeOptions.map((g) => ({ value: g, label: `Khối ${g}` }))]} />
          )}
        </div>
      </header>

      {d.stage && <StageStrip stage={d.stage} go={go} />}

      <div className="bd-tiles">
        <Tile hue="sky" label="Chuyên cần" trend={d.attendance.weeks} unit={d.attendance.value === null ? undefined : '%'} onClick={go('/att')}
          value={d.attendance.value === null ? '—' : <Count value={d.attendance.value} digits={1} />}
          foot={d.attendance.value === null ? 'chưa có điểm danh' : (
            <><Delta value={d.attendance.value} previous={d.attendance.previous} higherIsBetter /><span className="ld-sub">vắng không phép {pct(d.unexcused.value)}</span></>
          )}
          alert={al.streakStudents ? { text: `${al.streakStudents} học sinh vắng liền`, onClick: go('/att') } : null} />
        <CountTile hue="lilac" label="Tiết bị ảnh hưởng" k={d.affected} unit=" tiết" onClick={sessions}
          alert={al.uncoveredSessions ? { text: `${al.uncoveredSessions} tiết chưa có người dạy`, onClick: sessions } : null} />
        <Tile hue="sun" label="Nhập điểm" onClick={books}
          value={study ? <Count value={filledRate(study)} digits={1} /> : '—'} unit={study ? '%' : undefined}
          foot={study ? entryFoot(study) : 'chưa vào học kỳ'}
          alert={study && left > 0 && entryUrgent(study) ? { text: `${left} sổ chưa đủ điểm`, onClick: books } : null} />
        <RateTile hue="aqua" label="Bài tập về nhà" k={d.submission} higherIsBetter empty="chưa có bài hết hạn"
          alert={d.assignments.lowCount ? { text: `${d.assignments.lowCount} bài nộp dưới 50%` } : null} />
      </div>

      <Section title="Chuyên cần" />
      <div className="bd-row bd-row--21">
        <TrendPanel title="Chuyên cần 8 tuần" weekStarts={d.weekStarts} weekNo={d.weekNo} values={d.attendance.weeks}
          name={campusName ?? (school ? 'Toàn trường' : 'Phân hiệu')} threshold={ATTENDANCE_ALERT} />
        <MixPanel mix={d.mix} />
      </div>
      <Panel title={byCampus ? 'Chuyên cần theo phân hiệu' : 'Chuyên cần theo khối'}
        meta={d.campuses.length > 1
          ? <Seg label="Xem theo" value={groupBy} onChange={setGroupBy} options={[{ value: 'campus', label: 'Phân hiệu' }, { value: 'grade', label: 'Khối' }]} />
          : '4 tuần'}>
        {(byCampus ? d.campuses : d.grades).length === 0 ? <p className="bd-empty">Chưa có khối nào có học sinh.</p> : (
          <div className="ld-rates">
            <MeterList threshold={ATTENDANCE_ALERT}
              items={(byCampus ? d.campuses : d.grades).map((r) => ({ key: String(r.id), label: r.name, value: r.rate }))} />
          </div>
        )}
      </Panel>

      <Section title="Học tập" />
      {d.vice && <ViceChips vice={d.vice} go={go} />}
      {!study ? <Panel title="Học tập"><p className="bd-empty">Năm học hiện hành chưa vào học kỳ nào.</p></Panel> : study.closed ? (
        <div className="bd-row bd-row--2">
          <LevelPanel title={`Học lực ${study.semesterName.toLowerCase()}`} meta="theo khối" rows={byGrade(study.academic)} />
          <LevelPanel title={`Rèn luyện ${study.semesterName.toLowerCase()}`} meta="theo khối" rows={byGrade(study.conduct)} />
        </div>
      ) : (
        <div className="bd-row bd-row--21">
          <SlowBooksPanel study={study} onOpen={books} />
          <AtRiskPanel study={study} />
        </div>
      )}

      <AiAssistant {...aiPrompts(scope)} />
    </div>
  );
}
