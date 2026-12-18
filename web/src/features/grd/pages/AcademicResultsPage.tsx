import { useQuery } from '@tanstack/react-query';
import { Button, Card, Empty, Table, Tag } from 'antd';
import { FileDown } from 'lucide-react';
import { useState } from 'react';
import { useNavigate } from 'react-router-dom';
import { FilterBar } from '@/shared/components/FilterBar';
import { PageHeader } from '@/shared/components/PageHeader';
import { message } from '@/shared/lib/antdStatic';
import { blobErrorMessage, downloadFile } from '@/shared/lib/download';
import { grdApi } from '../api';
import { ClassFacts, ClassSelect, GradeFilter, PupilSearch, classFacts, matchesPupil, useGradeClasses } from '../components/ClassSelect';
import { PeriodBar, TermSwitch } from '../components/PeriodBar';
import '../components/grd.css';
import { daysLabel, levelColor, levelLabel, titleLabel } from '../labels';
import type { ClassOption, LevelCode, SummaryRow, SummarySubject } from '../types';
import { usePeriod } from '../usePeriod';

const LEVELS: LevelCode[] = ['Good', 'Fair', 'Pass', 'Fail'];
const LevelTag = ({ level }: { level: LevelCode | null }) => (level ? <Tag color={levelColor[level]}>{levelLabel[level]}</Tag> : <span className="muted">—</span>);

/**
 * Kết quả học tập (BR-32): theo học kỳ I, II hoặc cả năm của một lớp, tính thẳng từ sổ điểm và rèn luyện; chỉ xem và xuất Excel.
 * Tiêu đề ghi lớp đang xem; thẻ trên cùng nhận dạng lớp (kỳ, phân hiệu, chủ nhiệm, sĩ số) kèm thanh phân bố mức học tập.
 * Bấm tên môn ở tiêu đề cột để mở sổ điểm môn đó (học kỳ I, II).
 */
export function AcademicResultsPage() {
  const navigate = useNavigate();
  const period = usePeriod();
  const yearId = period.year?.academicYearId;
  const classes = useGradeClasses(yearId);
  const current = classes.current;
  const [pickedTerm, setTerm] = useState<number>();
  const term = pickedTerm ?? period.semester?.semesterNo ?? 1;
  const [search, setSearch] = useState('');

  const summary = useQuery({ queryKey: ['grd', 'summary', current?.classId, term], queryFn: () => grdApi.summary(current!.classId, term), enabled: !!current });
  const s = summary.data;
  const semesterId = term === 3 ? undefined : period.year?.semesters.find((x) => x.semesterNo === term)?.semesterId;

  const exportExcel = async () => {
    try { await downloadFile(`/grd/years/${yearId}/export`, { term }); }
    catch (e) { message.error(await blobErrorMessage(e) ?? 'Không xuất được file.'); }
  };

  const subjectTitle = (sub: SummarySubject) => semesterId
    ? <button type="button" className="grd-subject-link" title={`Mở sổ điểm ${sub.name}`}
        onClick={() => navigate(`/grd/gradebook?classId=${current!.classId}&subjectId=${sub.subjectId}&semesterId=${semesterId}`)}>{sub.abbreviation}</button>
    : <span title={sub.name}>{sub.abbreviation}</span>;

  const columns = [
    { title: 'STT', width: 56, render: (_: unknown, r: SummaryRow) => (s?.rows ?? []).indexOf(r) + 1 },
    { title: 'Họ và tên', fixed: 'left' as const, width: 210, render: (_: unknown, r: SummaryRow) => <><strong>{r.fullName}</strong><div className="muted">{r.personCode}</div></> },
    ...(s?.subjects ?? []).map((sub) => ({
      title: subjectTitle(sub), width: 72, align: 'center' as const,
      render: (_: unknown, r: SummaryRow) => {
        const c = r.subjects.find((x) => x.subjectId === sub.subjectId);
        if (!c) return '—';
        if (sub.assessmentType === 'Comment') return c.passed === null ? '—' : <Tag color={c.passed ? 'green' : 'red'}>{c.passed ? 'Đ' : 'CĐ'}</Tag>;
        return c.average === null ? '—' : <span className={c.average < 5 ? 'grd-low' : undefined}>{c.average.toFixed(1)}</span>;
      },
    })),
    { title: 'Học tập', width: 96, align: 'center' as const, fixed: 'right' as const, render: (_: unknown, r: SummaryRow) => <LevelTag level={r.academicLevel} /> },
    { title: 'Rèn luyện', width: 96, align: 'center' as const, render: (_: unknown, r: SummaryRow) => <LevelTag level={r.conduct} /> },
    { title: 'Nghỉ (ngày)', dataIndex: 'absentDays', width: 92, align: 'center' as const, render: daysLabel },
    ...(term === 3 ? [{
      title: 'Danh hiệu', width: 150,
      render: (_: unknown, r: SummaryRow) => r.title ? <Tag color={r.title === 'Outstanding' ? 'gold' : 'cyan'}>{titleLabel[r.title]}</Tag> : <span className="muted">—</span>,
    }] : []),
  ];

  return (
    <>
      <PageHeader title={current ? `Kết quả học tập · Lớp ${current.className}` : 'Kết quả học tập'} extra={yearId && <Button icon={<FileDown size={16} />} onClick={exportExcel}>Xuất Excel</Button>} />
      <FilterBar>
        <PeriodBar period={period} withSemester={false} />
        <TermSwitch value={term} onChange={setTerm} withYear />
        <GradeFilter grades={classes.grades} value={classes.grade} onChange={classes.setGrade} />
        <ClassSelect classes={classes} />
        <PupilSearch value={search} onChange={setSearch} />
      </FilterBar>

      {!current && !classes.loading && <Card><Empty description="Chưa có lớp nào trong năm học này." /></Card>}
      {s && (
        <>
          <Spread cls={current!} term={term} rows={s.rows} />
          <Card className="table-card">
            <Table<SummaryRow> rowKey="studentId" size="small" pagination={false} loading={summary.isFetching} columns={columns} dataSource={s.rows.filter((r) => matchesPupil(r, search))} scroll={{ x: 'max-content' }} />
          </Card>
        </>
      )}
    </>
  );
}

/** Thẻ lớp: hàng nhận dạng (cả năm kèm số danh hiệu bên phải), thanh phân bố mức học tập theo số học sinh, chú thích số ngay dưới. */
function Spread({ cls, term, rows }: { cls: ClassOption; term: number; rows: SummaryRow[] }) {
  const count = (l: LevelCode) => rows.filter((r) => r.academicLevel === l).length;
  const none = rows.filter((r) => !r.academicLevel).length;
  const parts = [...LEVELS.map((l) => ({ key: l, label: levelLabel[l], n: count(l) })), { key: 'None', label: 'Chưa đủ điểm', n: none }];
  return (
    <div className="grd-panel">
      <div className="grd-panel__row">
        <ClassFacts term={term} {...classFacts(cls)} />
        {term === 3 && (
          <span className="grd-spread__titles">
            <span>Xuất sắc <strong>{rows.filter((r) => r.title === 'Outstanding').length}</strong></span>
            <span>Giỏi <strong>{rows.filter((r) => r.title === 'Excellent').length}</strong></span>
          </span>
        )}
      </div>
      {rows.length > 0 && (
        <>
          <div className="grd-spread__bar" role="img" aria-label={parts.map((p) => `${p.label} ${p.n}`).join(', ')}>
            {parts.filter((p) => p.n > 0).map((p) => (
              <div key={p.key} className={`grd-spread__seg grd-spread__seg--${p.key}`} style={{ width: `${(100 * p.n) / rows.length}%` }} />
            ))}
          </div>
          <div className="grd-spread__legend">
            {parts.filter((p) => p.key !== 'None' || p.n > 0).map((p) => (
              <span key={p.key} className="grd-spread__item">
                <span className={`grd-dot grd-spread__seg--${p.key}`} />
                {p.label} <strong>{p.n}</strong>
              </span>
            ))}
          </div>
        </>
      )}
    </div>
  );
}
