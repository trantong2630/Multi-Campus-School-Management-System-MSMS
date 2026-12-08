import dayjs from 'dayjs';
import { useState } from 'react';
import { Count, Meter, Panel, Seg } from './BoardKit';
import { fmt } from './dashboardFormat';
import type { DepartmentStudy, GradeBoard, GradeBookRow, HomeroomStudy, LevelGroup, LevelRow, SummerTasks, TeacherBooksRow, ViceTasks, YearStage } from '../types';
import './study.css';

/** Khu Học tập của các màn Tình hình (Hiệu trưởng, hiệu phó, tổ trưởng, chủ nhiệm) và dải cuối năm. */

const LEVELS = [
  { key: 'good', label: 'Tốt', tone: 'good' },
  { key: 'fair', label: 'Khá', tone: 'soft' },
  { key: 'pass', label: 'Đạt', tone: 'warn' },
  { key: 'fail', label: 'Chưa đạt', tone: 'low' },
  { key: 'pending', label: 'Chưa đủ dữ liệu', tone: 'none' },
] as const;

/** Nhãn mốc điểm trung bình môn (màn tổ, sau hạn nhập). */
const BANDS = { good: 'Từ 8,0', fair: '6,5 – dưới 8', pass: '5,0 – dưới 6,5', fail: 'Dưới 5,0', pending: 'Chưa đủ điểm' } as const;

/** Số dòng tối đa của danh sách nhập chậm. */
const SLOWEST = 6;

const daysLeft = (until: string) => dayjs(until).startOf('day').diff(dayjs().startOf('day'), 'day');

type Entry = { semesterName: string; entryUntil: string; closed: boolean; filled: number; required: number };

/** Phần trăm ô điểm đã nhập của học kỳ. */
export const filledRate = (s: Entry) => (s.required ? Math.round((s.filled * 1000) / s.required) / 10 : null);

/** Sắp hết hạn nhập (14 ngày trở xuống) hoặc đã hết hạn: lúc báo số sổ, số môn chưa đủ trên thẻ. */
export const entryUrgent = (s: Entry) => s.closed || daysLeft(s.entryUntil) <= 14;

/** Dòng chân thẻ Nhập điểm: hạn nhập và số ngày còn lại, hoặc sổ đã khóa. */
export function entryFoot(s: Entry) {
  if (s.closed) return `${s.semesterName} đã hết hạn nhập`;
  const left = daysLeft(s.entryUntil);
  return `hạn ${dayjs(s.entryUntil).format('DD/MM')} · còn ${fmt(left)} ngày`;
}

/** Dải cuối năm: duyệt kết quả năm → xét hè → kết chuyển; bước đang làm tô đậm, bước xong có dấu tích. */
export function StageStrip({ stage, go }: { stage: YearStage; go: (path: string) => (() => void) | undefined }) {
  const approved = !!stage.approvedAt;
  const summerDone = !!stage.summerApprovedAt || (approved && stage.undecided === 0);
  const steps = [
    {
      key: 'approve', done: approved, path: '/grd/year-review',
      text: approved ? `Đã duyệt kết quả năm ${dayjs(stage.approvedAt).format('DD/MM')}` : 'Chờ duyệt kết quả năm',
    },
    {
      key: 'summer', done: summerDone, path: '/grd/year-review',
      text: summerDone ? 'Đã xong xét hè'
        : stage.summerMissing ? `Xét hè: còn ${fmt(stage.summerMissing)} em chưa nhập đủ` : `Xét hè: ${fmt(stage.undecided)} em chờ duyệt`,
    },
    { key: 'roll', done: false, path: '/sch/rollover', text: `Kết chuyển: ${fmt(stage.rolledClasses)}/${fmt(stage.classCount)} lớp` },
  ];
  const current = steps.findIndex((s) => !s.done);
  return (
    <section className="ld-stage" aria-label={`Cuối năm học ${stage.yearName}`}>
      <span className="ld-stage__year">Năm học {stage.yearName}</span>
      <ol>
        {steps.map((s, i) => {
          const onClick = i === current ? go(s.path) : undefined;
          const cls = s.done ? 'is-done' : i === current ? 'is-now' : '';
          const inner = <><i aria-hidden>{s.done ? '✓' : i + 1}</i>{s.text}</>;
          return <li key={s.key} className={cls}>{onClick ? <button type="button" onClick={onClick}>{inner}<em aria-hidden>›</em></button> : <span>{inner}</span>}</li>;
        })}
      </ol>
    </section>
  );
}

/** Việc riêng của hiệu phó: học sinh chờ xếp lớp và tiết chờ mình xử lý. */
export function ViceChips({ vice, go }: { vice: ViceTasks; go: (path: string) => (() => void) | undefined }) {
  const items = [
    { key: 'wait', n: vice.waiting, text: 'em chờ xếp lớp', sub: vice.retained ? `${fmt(vice.retained)} em ở lại lớp` : null, path: '/sch/class-placement' },
    { key: 'pend', n: vice.pendingSessions, text: 'tiết chờ bạn xử lý', sub: null, path: '/scd/schedule' },
  ];
  return (
    <ul className="ld-chips">
      {items.map((it) => {
        const onClick = go(it.path);
        const inner = <><b className="tabular"><Count value={it.n} /></b><span>{it.text}{it.sub && <small>{it.sub}</small>}</span>{onClick && <em aria-hidden>›</em>}</>;
        return <li key={it.key} className={it.n ? 'is-on' : ''}>{onClick ? <button type="button" onClick={onClick}>{inner}</button> : <div>{inner}</div>}</li>;
      })}
    </ul>
  );
}

/** Sổ điểm nhập chậm nhất: lớp · môn, giáo viên, phần trăm ô đã nhập. */
export function SlowBooksPanel({ study, onOpen }: { study: GradeBoard; onOpen?: () => void }) {
  const left = study.bookCount - study.completeBooks;
  return (
    <Panel title="Sổ điểm nhập chậm" meta={`${fmt(left)}/${fmt(study.bookCount)} sổ chưa đủ`}>
      {study.slowest.length === 0 ? <p className="bd-calm"><i aria-hidden>✓</i>Mọi sổ điểm {study.semesterName.toLowerCase()} đã nhập đủ.</p> : (
        <ul className="ld-books">
          {study.slowest.map((b) => {
            const inner = (
              <>
                <span className="ld-books__what"><strong>{b.className} · {b.subjectName}</strong><small>{b.teachers ?? '—'}</small></span>
                <Meter value={b.rate} tone={b.rate < 50 ? 'low' : 'warn'} height={8} />
                <b className="tabular">{b.rate.toLocaleString('vi-VN')}%</b>
              </>
            );
            return <li key={`${b.classId}-${b.subjectName}`}>{onOpen ? <button type="button" onClick={onOpen}>{inner}</button> : <div>{inner}</div>}</li>;
          })}
        </ul>
      )}
    </Panel>
  );
}

/** Em cần chú ý giữa học kỳ: có môn điểm trung bình các bài đã chấm dưới 5,0 hoặc môn nhận xét có lần Chưa đạt. */
export function AtRiskPanel({ study }: { study: GradeBoard }) {
  return (
    <Panel title="Cần chú ý" meta={study.semesterName} className="ld-top">
      <div className="ld-risk">
        <b className={`tabular${study.atRiskTotal ? ' bd-text--low' : ''}`}><Count value={study.atRiskTotal} /></b>
        <span>em có môn điểm trung bình đang dưới 5,0</span>
      </div>
      {study.atRisk.length > 0 && (
        <ul className="ld-risk__grades">
          {study.atRisk.map((g) => <li key={g.gradeLevel}>Khối {g.gradeLevel}<b className="tabular">{fmt(g.count)}</b></li>)}
        </ul>
      )}
    </Panel>
  );
}

type Bars = Pick<LevelRow, 'good' | 'fair' | 'pass' | 'fail' | 'pending'> & { key: string; label: string };

export const byGrade = (rows: LevelRow[]): Bars[] => rows.map((r) => ({ ...r, key: String(r.gradeLevel), label: `Khối ${r.gradeLevel}` }));
export const byName = (rows: LevelGroup[]): Bars[] => rows.map((r) => ({ ...r, key: r.name, label: r.name }));

/** Phân bố mức (học tập, rèn luyện hoặc mốc điểm) của học kỳ: mỗi nhóm một thanh chồng. */
export function LevelPanel({ title, meta, rows, names }: { title: string; meta: string; rows: Bars[]; names?: Record<(typeof LEVELS)[number]['key'], string> }) {
  const label = (l: (typeof LEVELS)[number]) => names?.[l.key] ?? l.label;
  return (
    <Panel title={title} meta={meta}>
      {rows.length === 0 ? <p className="bd-empty">Chưa có học sinh.</p> : (
        <>
          <ul className="ld-levels">
            {rows.map((r) => {
              const total = LEVELS.reduce((s, l) => s + r[l.key], 0) || 1;
              return (
                <li key={r.key}>
                  <span>{r.label}</span>
                  <span className="ld-levels__bar" role="img"
                    aria-label={LEVELS.filter((l) => r[l.key]).map((l) => `${label(l)} ${r[l.key]}`).join(', ')}>
                    {LEVELS.filter((l) => r[l.key] > 0).map((l) => (
                      <i key={l.key} className={`bd-tone--${l.tone}`} style={{ flexGrow: r[l.key] / total }} title={`${label(l)}: ${r[l.key]}`} />
                    ))}
                  </span>
                  <b className="tabular">{fmt(total)}</b>
                </li>
              );
            })}
          </ul>
          <ul className="bd-legend ld-levels__legend">
            {LEVELS.filter((l) => rows.some((r) => r[l.key] > 0)).map((l) => (
              <li key={l.key}><i className={`bd-dot bd-tone--${l.tone}`} />{label(l)} <b className="tabular">{fmt(rows.reduce((s, r) => s + r[l.key], 0))}</b></li>
            ))}
          </ul>
        </>
      )}
    </Panel>
  );
}

/** Dòng tiến độ một sổ hoặc một giáo viên: tên, dòng phụ, thanh và phần trăm. */
function BookLine({ title, sub, rate, onOpen }: { title: string; sub: string; rate: number; onOpen?: () => void }) {
  const inner = (
    <>
      <span className="ld-books__what"><strong>{title}</strong><small>{sub}</small></span>
      <Meter value={rate} tone={rate < 50 ? 'low' : rate < 100 ? 'warn' : 'good'} height={8} />
      <b className="tabular">{rate.toLocaleString('vi-VN')}%</b>
    </>
  );
  return <li>{onOpen ? <button type="button" onClick={onOpen}>{inner}</button> : <div>{inner}</div>}</li>;
}

/** Lớp chủ nhiệm: các môn chưa đủ điểm (chậm nhất trước) và số em chưa xếp rèn luyện. */
export function ClassBooksPanel({ study, onOpen, onConduct }: { study: HomeroomStudy; onOpen?: () => void; onConduct?: () => void }) {
  return (
    <Panel title="Môn chưa đủ điểm" meta={`${fmt(study.incomplete.length)}/${fmt(study.subjectCount)} môn`}>
      {study.incomplete.length === 0 ? <p className="bd-calm"><i aria-hidden>✓</i>Mọi môn đã nhập đủ điểm.</p> : (
        <ul className="ld-books">
          {study.incomplete.map((b: GradeBookRow) => <BookLine key={b.subjectName} title={b.subjectName} sub={b.teachers ?? '—'} rate={b.rate} onOpen={onOpen} />)}
        </ul>
      )}
      {study.conductMissing > 0 && (
        onConduct
          ? <button type="button" className="ld-more" onClick={onConduct}>Rèn luyện: {fmt(study.conductMissing)} em chưa xếp<em aria-hidden>›</em></button>
          : <p className="ld-more">Rèn luyện: {fmt(study.conductMissing)} em chưa xếp</p>
      )}
    </Panel>
  );
}

const mark = (a: number | null) => (a === null ? 'Chưa đạt' : a.toLocaleString('vi-VN', { minimumFractionDigits: 1, maximumFractionDigits: 1 }));

/** Lớp chủ nhiệm: em cần chú ý, có tên và môn (điểm trung bình các bài đã chấm, hoặc Chưa đạt). */
export function RiskPupilsPanel({ study }: { study: HomeroomStudy }) {
  return (
    <Panel title="Em cần chú ý" meta={study.atRisk.length ? `${fmt(study.atRisk.length)} em` : study.semesterName} className="ld-top">
      {study.atRisk.length === 0 ? <p className="bd-calm"><i aria-hidden>✓</i>Chưa em nào có môn dưới 5,0.</p> : (
        <ul className="ld-pupils">
          {study.atRisk.map((p) => (
            <li key={p.studentId}>
              <strong>{p.name}</strong>
              <span>{p.marks.map((m) => <em key={m.subjectName}>{m.subjectName} <b className="tabular">{mark(m.average)}</b></em>)}</span>
            </li>
          ))}
        </ul>
      )}
    </Panel>
  );
}

/** Lớp chủ nhiệm: việc hè của năm học vừa qua. */
export function SummerChip({ summer, go }: { summer: SummerTasks; go: (path: string) => (() => void) | undefined }) {
  const onClick = go('/grd/year-review');
  const parts = [summer.retest && `${fmt(summer.retest)} em kiểm tra lại`, summer.summer && `${fmt(summer.summer)} em rèn luyện hè`].filter(Boolean).join(' · ');
  const inner = (
    <>
      <span className="ld-stage__year">Hè {summer.yearName}</span>
      <span>{parts}</span>
      {summer.summerMissing > 0 && <b>{fmt(summer.summerMissing)} em rèn luyện hè chưa đánh giá</b>}
      {onClick && <em aria-hidden>›</em>}
    </>
  );
  return onClick ? <button type="button" className="ld-summer" onClick={onClick}>{inner}</button> : <div className="ld-summer">{inner}</div>;
}

/** Tổ chuyên môn: tiến độ nhập điểm theo giáo viên, sáu người nhập chậm nhất. */
export function TeacherBooksPanel({ study, onOpen }: { study: DepartmentStudy; onOpen?: () => void }) {
  const shown = study.teachers.slice(0, SLOWEST);
  const rest = study.teachers.length - shown.length;
  return (
    <Panel title="Nhập điểm theo giáo viên" meta={`${fmt(study.bookCount - study.completeBooks)}/${fmt(study.bookCount)} sổ chưa đủ`}>
      {study.teachers.length === 0 ? <p className="bd-empty">Chưa có thời khóa biểu đã phát hành cho các môn của tổ.</p> : (
        <ul className="ld-books">
          {shown.map((t: TeacherBooksRow) => (
            <BookLine key={t.staffId} title={t.name} rate={t.rate} onOpen={t.incomplete ? onOpen : undefined}
              sub={t.incomplete ? `${fmt(t.incomplete)}/${fmt(t.books)} sổ chưa đủ` : `đủ cả ${fmt(t.books)} sổ`} />
          ))}
        </ul>
      )}
      {rest > 0 && <p className="ld-more ld-more--quiet">và {fmt(rest)} thầy cô khác</p>}
    </Panel>
  );
}

/** Tổ chuyên môn: phần trăm học sinh cần chú ý theo lớp ở một môn (chọn môn khi tổ có nhiều môn). */
export function SubjectRiskPanel({ study }: { study: DepartmentStudy }) {
  const [picked, setPicked] = useState<number | null>(null);
  const subject = study.subjects.find((s) => s.subjectId === picked) ?? study.subjects[0];
  if (!subject) return <Panel title="Cần chú ý theo lớp"><p className="bd-empty">Chưa có sổ điểm.</p></Panel>;
  const rows = subject.classes.filter((c) => c.rate !== null);
  return (
    <Panel title={subject.comment ? 'Chưa đạt theo lớp' : 'Dưới 5,0 theo lớp'} className="ld-top"
      meta={study.subjects.length > 1
        ? <Seg label="Môn" value={subject.subjectId} onChange={setPicked} options={study.subjects.map((s) => ({ value: s.subjectId, label: s.subjectName }))} />
        : subject.subjectName}>
      {rows.length === 0 ? <p className="bd-empty">Chưa lớp nào có điểm {subject.subjectName}.</p> : (
        <ul className="ld-share">
          {rows.map((c) => (
            <li key={c.id}>
              <span>{c.name}</span>
              <Meter value={c.rate} tone={c.rate ? 'low' : 'good'} height={8} />
              <b className="tabular">{c.rate!.toLocaleString('vi-VN')}%</b>
            </li>
          ))}
        </ul>
      )}
    </Panel>
  );
}

/** Tổ chuyên môn sau hạn nhập: phân bố điểm trung bình môn học kỳ theo mốc. */
export function BandPanel({ study }: { study: DepartmentStudy }) {
  if (study.bands.length === 0) return <Panel title="Điểm trung bình môn"><p className="bd-empty">Môn của tổ đánh giá bằng nhận xét.</p></Panel>;
  return <LevelPanel title={`Điểm trung bình môn ${study.semesterName.toLowerCase()}`} meta="theo môn" rows={byName(study.bands)} names={BANDS} />;
}
