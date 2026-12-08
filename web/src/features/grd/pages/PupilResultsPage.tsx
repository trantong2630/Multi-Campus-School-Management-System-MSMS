import { useQuery } from '@tanstack/react-query';
import { Card, Empty, Select, Table, Tag } from 'antd';
import { useEffect, useState } from 'react';
import type { ReactNode } from 'react';
import { useAuth } from '@/app/AuthProvider';
import { parApi } from '@/features/par/api';
import { FilterBar } from '@/shared/components/FilterBar';
import { InlineAlert } from '@/shared/components/InlineAlert';
import { PageHeader } from '@/shared/components/PageHeader';
import { grdApi } from '../api';
import { TermSwitch } from '../components/PeriodBar';
import '../components/grd.css';
import { daysLabel, levelLabel, outcomeLabel, termLabel, titleLabel } from '../labels';
import type { LevelCode, PupilMark, PupilReport, PupilSubject, PupilYearSubject } from '../types';

/**
 * GRD-05 Kết quả học tập của em (BR-35): học sinh xem của mình, phụ huynh chọn con. Một phiếu theo kỳ: đầu phiếu là ba con dấu Học tập,
 * Rèn luyện, Ngày nghỉ (học kỳ chưa khóa hoặc năm chưa duyệt thì dấu để trống "Chưa chốt"), lời nhận xét của chủ nhiệm, rồi bảng điểm từng môn.
 * Cả năm thêm danh hiệu và quyết định lên lớp sau khi Hiệu trưởng duyệt.
 */
export function PupilResultsPage() {
  const { user } = useAuth();
  const isParent = user?.accountType === 'Parent';
  const [childId, setChildId] = useState<number>();
  const [yearId, setYearId] = useState<number>();
  const [pickedTerm, setTerm] = useState<number>();

  const children = useQuery({ queryKey: ['par', 'leave', 'my-children'], queryFn: () => parApi.leave.getMyChildren(), enabled: isParent });
  useEffect(() => {
    if (isParent && childId === undefined && children.data?.length) setChildId(children.data[0].studentId);
  }, [isParent, childId, children.data]);

  const ready = !isParent || childId !== undefined;
  const report = useQuery({
    queryKey: ['grd', 'pupil-report', isParent ? childId : 'me', yearId ?? 'current'],
    queryFn: () => grdApi.pupilReport({ studentId: isParent ? childId : undefined, yearId }),
    enabled: ready,
  });
  const r = report.data;
  const term = pickedTerm ?? (r ? defaultTerm(r) : 1);

  const pickChild = (id: number) => { setChildId(id); setYearId(undefined); setTerm(undefined); };
  const pickYear = (id: number) => { setYearId(id); setTerm(undefined); };

  return (
    <>
      <PageHeader title={isParent ? 'Kết quả học tập của con' : 'Kết quả học tập'} />
      <FilterBar>
        {isParent && (children.data?.length ?? 0) > 1 && (
          <Select
            style={{ minWidth: 240 }} value={childId} onChange={pickChild} aria-label="Con"
            options={children.data!.map((c) => ({ value: c.studentId, label: c.className ? `${c.fullName} — ${c.className}` : c.fullName }))}
          />
        )}
        {r && r.years.length > 1 && (
          <Select
            style={{ minWidth: 150 }} value={r.academicYearId} onChange={pickYear} aria-label="Năm học"
            options={r.years.map((y) => ({ value: y.academicYearId, label: `Năm học ${y.name}` }))}
          />
        )}
        {r && r.terms.length > 0 && <TermSwitch value={term} onChange={setTerm} withYear />}
      </FilterBar>

      {isParent && children.isSuccess && children.data.length === 0 && <InlineAlert type="info" title="Chưa có học sinh nào liên kết với tài khoản." />}
      {r && r.terms.length === 0 && <Card><Empty description="Chưa có kết quả học tập." /></Card>}
      {r && r.terms.length > 0 && (term === 3 ? <YearSheet r={r} /> : <TermSheet r={r} term={term} />)}
    </>
  );
}

/** Mở đúng kỳ đang có tin mới nhất: năm đã duyệt thì Cả năm, không thì học kỳ cuối cùng đã có điểm. */
function defaultTerm(r: PupilReport): number {
  if (r.year.approved) return 3;
  const marked = r.terms.filter((t) => t.subjects.some((s) => s.average !== null || s.passed !== null || s.regular.some(Boolean) || s.midterm || s.final));
  return marked.at(-1)?.term ?? r.terms[0]?.term ?? 1;
}

function TermSheet({ r, term }: { r: PupilReport; term: number }) {
  const t = r.terms.find((x) => x.term === term);
  if (!t) return <Card><Empty description={`Năm học ${r.yearName} chưa có ${termLabel(term).toLowerCase()}.`} /></Card>;
  const regularCount = Math.max(1, ...t.subjects.map((s) => s.regular.length));

  const columns = [
    { title: 'Môn', dataIndex: 'name', width: 200, render: (name: string) => <strong>{name}</strong> },
    {
      title: 'Thường xuyên', width: 60 * regularCount + 24,
      render: (_: unknown, s: PupilSubject) => <span className="pr-marks">{s.regular.map((m, i) => <Mark key={i} m={m} />)}</span>,
    },
    { title: 'Giữa kỳ', width: 84, align: 'center' as const, render: (_: unknown, s: PupilSubject) => <Mark m={s.midterm} /> },
    { title: 'Cuối kỳ', width: 84, align: 'center' as const, render: (_: unknown, s: PupilSubject) => <Mark m={s.final} /> },
    {
      title: 'Trung bình môn', width: 120, align: 'center' as const,
      render: (_: unknown, s: PupilSubject) => <Result type={s.assessmentType} average={s.average} passed={s.passed} strong />,
    },
  ];

  return (
    <>
      <Head r={r} term={term}>
        <Stamp label="Học tập" level={t.academicLevel} pending={!t.closed} />
        <Stamp label="Rèn luyện" level={t.conduct} pending={!t.closed} />
        <Days days={t.absentDays} />
      </Head>
      {t.closed && t.conductComment && <Comment text={t.conductComment} />}
      <Card className="table-card">
        <Table<PupilSubject> rowKey="subjectId" size="middle" pagination={false} columns={columns} dataSource={t.subjects}
          locale={{ emptyText: 'Chưa có môn nào trong học kỳ này.' }} scroll={{ x: 'max-content' }} />
      </Card>
    </>
  );
}

function YearSheet({ r }: { r: PupilReport }) {
  const y = r.year;
  const retest = y.subjects.some((s) => s.needsRetest);
  const columns = [
    { title: 'Môn', dataIndex: 'name', width: 200, render: (name: string) => <strong>{name}</strong> },
    { title: 'Học kỳ I', width: 96, align: 'center' as const, render: (_: unknown, s: PupilYearSubject) => <Result type={s.assessmentType} average={s.first} passed={s.firstPassed} /> },
    { title: 'Học kỳ II', width: 96, align: 'center' as const, render: (_: unknown, s: PupilYearSubject) => <Result type={s.assessmentType} average={s.second} passed={s.secondPassed} /> },
    { title: 'Cả năm', width: 96, align: 'center' as const, render: (_: unknown, s: PupilYearSubject) => <Result type={s.assessmentType} average={s.average} passed={s.passed} strong /> },
    ...(retest ? [{
      title: 'Kiểm tra lại', width: 110, align: 'center' as const,
      render: (_: unknown, s: PupilYearSubject) => s.needsRetest
        ? <Result type={s.assessmentType} average={s.retestValue} passed={s.retestPassed} strong />
        : null,
    }] : []),
  ];

  return (
    <>
      <Head r={r} term={3} verdict={<Verdict r={r} />}>
        <Stamp label="Học tập" level={y.academicLevel} pending={!y.approved} after={y.retestAcademicLevel} />
        <Stamp label="Rèn luyện" level={y.conduct} pending={!y.approved} />
        <Days days={y.absentDays} />
      </Head>
      {y.approved && y.conductComment && <Comment text={y.conductComment} />}
      <Card className="table-card">
        <Table<PupilYearSubject> rowKey="subjectId" size="middle" pagination={false} columns={columns} dataSource={y.subjects}
          locale={{ emptyText: 'Chưa có môn nào trong năm học này.' }} scroll={{ x: 'max-content' }} />
      </Card>
    </>
  );
}

/** Đầu phiếu: tên, lớp, năm học bên trái; các con dấu bên phải; cả năm thêm dải quyết định ở dưới. */
function Head({ r, term, verdict, children }: { r: PupilReport; term: number; verdict?: ReactNode; children: ReactNode }) {
  return (
    <section className="pr-head">
      <div className="pr-head__main">
        <div className="pr-head__who">
          <div className="pr-head__name">{r.fullName}</div>
          <div className="grd-facts">
            <span className="grd-fact grd-fact--term">{termLabel(term)}</span>
            {r.className && <span className="grd-fact">Lớp <strong>{r.className}</strong></span>}
            <span className="grd-fact">Năm học <strong>{r.yearName}</strong></span>
          </div>
        </div>
        <div className="pr-stamps">{children}</div>
      </div>
      {verdict}
    </section>
  );
}

function Stamp({ label, level, pending, after }: { label: string; level: LevelCode | null; pending: boolean; after?: LevelCode | null }) {
  const shown = pending ? null : level;
  return (
    <div className="pr-stamp">
      <span className={`pr-stamp__seal ${shown ? `pr-stamp__seal--${shown}` : 'is-empty'}`}>{shown ? levelLabel[shown] : 'Chưa chốt'}</span>
      <span className="pr-stamp__label">{label}</span>
      {after && <span className="pr-stamp__after">Sau kiểm tra lại: {levelLabel[after]}</span>}
    </div>
  );
}

function Days({ days }: { days: number }) {
  return (
    <div className="pr-stamp">
      <span className="pr-stamp__seal pr-stamp__seal--days">{daysLabel(days)}</span>
      <span className="pr-stamp__label">Ngày nghỉ</span>
    </div>
  );
}

/** Cả năm sau khi duyệt: danh hiệu và quyết định; còn xét hè thì ghi rõ em đang chờ việc gì. */
function Verdict({ r }: { r: PupilReport }) {
  const y = r.year;
  if (!y.approved) return null;
  const waiting = [y.needsRetest && 'Kiểm tra lại', y.needsSummerTraining && 'Rèn luyện hè'].filter(Boolean) as string[];
  return (
    <div className="pr-verdict">
      {y.outcome
        ? <span className={`pr-verdict__outcome pr-verdict__outcome--${y.outcome}`}>{outcomeLabel[y.outcome]}</span>
        : <span className="pr-verdict__outcome pr-verdict__outcome--wait">Chờ xét hè</span>}
      {waiting.map((w) => <Tag key={w} color="orange">{w}</Tag>)}
      {y.needsSummerTraining && y.summerPassed !== null && <Tag color={y.summerPassed ? 'green' : 'red'}>Rèn luyện hè {y.summerPassed ? 'Đạt' : 'Chưa đạt'}</Tag>}
      {y.title && <span className={`pr-verdict__title pr-verdict__title--${y.title}`}>{titleLabel[y.title]}</span>}
    </div>
  );
}

function Comment({ text }: { text: string }) {
  return (
    <figure className="pr-comment">
      <blockquote>{text}</blockquote>
      <figcaption>Giáo viên chủ nhiệm</figcaption>
    </figure>
  );
}

function Mark({ m }: { m: PupilMark | null }) {
  if (!m || (m.value === null && m.passed === null)) return <span className="pr-mark is-empty">—</span>;
  if (m.value !== null) return <span className={`pr-mark${m.value < 5 ? ' is-low' : ''}`}>{m.value.toFixed(1)}</span>;
  return <span className={`pr-mark${m.passed ? '' : ' is-low'}`}>{m.passed ? 'Đ' : 'CĐ'}</span>;
}

function Result({ type, average, passed, strong }: { type: string; average: number | null; passed: boolean | null; strong?: boolean }) {
  const cls = strong ? 'pr-avg' : undefined;
  if (type === 'Comment') return passed === null ? <span className="muted">—</span> : <Tag color={passed ? 'green' : 'red'}>{passed ? 'Đạt' : 'Chưa đạt'}</Tag>;
  if (average === null) return <span className="muted">—</span>;
  return <span className={[cls, average < 5 ? 'grd-low' : undefined].filter(Boolean).join(' ') || undefined}>{average.toFixed(1)}</span>;
}
