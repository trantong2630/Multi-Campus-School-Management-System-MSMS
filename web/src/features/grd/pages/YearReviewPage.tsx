import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { Button, Card, Empty, InputNumber, Modal, Select, Table, Tag } from 'antd';
import { CircleCheck, PenLine, Undo2 } from 'lucide-react';
import { useEffect, useMemo, useState } from 'react';
import { FilterBar } from '@/shared/components/FilterBar';
import { InlineAlert } from '@/shared/components/InlineAlert';
import { PageHeader } from '@/shared/components/PageHeader';
import { message } from '@/shared/lib/antdStatic';
import { confirmAction, showError } from '@/shared/lib/feedback';
import { formatDateTime } from '@/shared/lib/format';
import { grdApi } from '../api';
import { GradeFilter, PickSelect, PupilSearch, gradesOf, matchesPupil, useGradeClasses } from '../components/ClassSelect';
import { PeriodBar } from '../components/PeriodBar';
import '../components/grd.css';
import { daysLabel, levelColor, levelLabel, outcomeColor, outcomeLabel, titleLabel } from '../labels';
import type { LevelCode, RetestSubject, YearResultRow, YearReview } from '../types';
import { usePeriod } from '../usePeriod';

type Bucket = 'all' | 'promoted' | 'retest' | 'summer' | 'retained' | 'incomplete';

const inBucket: Record<Bucket, (r: YearResultRow) => boolean> = {
  all: () => true,
  promoted: (r) => r.outcome === 'Promoted' || r.outcome === 'Graduated',
  retest: (r) => r.needsRetest,
  summer: (r) => r.needsSummerTraining,
  retained: (r) => r.outcome === 'Retained',
  incomplete: (r) => r.incomplete,
};

const LevelTag = ({ level }: { level: LevelCode | null }) => (level ? <Tag color={levelColor[level]}>{levelLabel[level]}</Tag> : <span className="muted">—</span>);

/**
 * Xét duyệt cuối năm (BR-33). Trước khi duyệt hiện kết quả dự kiến tính từ sổ điểm và rèn luyện; Hiệu trưởng duyệt khi mọi em đủ dữ liệu.
 * Sau khi duyệt: giáo viên đã dạy môn trong năm nhập điểm kiểm tra lại môn mình (thấy cả em lớp khác phải kiểm tra lại môn đó), chủ nhiệm
 * đánh giá rèn luyện hè, Hiệu trưởng nhập thay được cả hai rồi duyệt sau hè. Các ô đếm vừa là số liệu vừa là bộ lọc.
 */
export function YearReviewPage() {
  const qc = useQueryClient();
  const period = usePeriod();
  const yearId = period.year?.academicYearId;
  const [bucket, setBucket] = useState<Bucket>('all');
  const [classId, setClassId] = useState<number>();
  const [grade, setGrade] = useState<number>();
  const [campus, setCampus] = useState<string>();
  const [search, setSearch] = useState('');
  const [retest, setRetest] = useState<YearResultRow | null>(null);
  // Khối và phân hiệu của từng lớp lấy từ danh sách lớp của năm học (dòng kết quả chỉ mang tên lớp).
  const classList = useGradeClasses(yearId).all;
  const gradeOf = useMemo(() => new Map(classList.map((c) => [c.classId, c.gradeLevel])), [classList]);
  const campusOf = useMemo(() => new Map(classList.map((c) => [c.classId, c.campusName])), [classList]);

  const key = ['grd', 'review', yearId];
  const review = useQuery({ queryKey: key, queryFn: () => grdApi.review(yearId!), enabled: !!yearId });
  const st = review.data?.status;
  const all = review.data?.rows ?? [];
  useEffect(() => { setBucket('all'); setClassId(undefined); setGrade(undefined); setCampus(undefined); }, [yearId]);

  // Ô phân hiệu chỉ hiện khi bảng có học sinh từ hai phân hiệu (Hiệu trưởng); khối và lớp để chọn theo phân hiệu đang lọc.
  const campuses = useMemo(() => [...new Set(all.flatMap((r) => (campusOf.has(r.classId) ? [campusOf.get(r.classId)!] : [])))].sort((a, b) => a.localeCompare(b, 'vi')), [all, campusOf]);
  const inCampus = useMemo(() => all.filter((r) => campus === undefined || campusOf.get(r.classId) === campus), [all, campus, campusOf]);
  const inGrade = (id: number) => grade === undefined || gradeOf.get(id) === grade;
  const grades = useMemo(() => gradesOf(inCampus.flatMap((r) => (gradeOf.has(r.classId) ? [{ gradeLevel: gradeOf.get(r.classId)! }] : []))), [inCampus, gradeOf]);
  const classOptions = useMemo(
    () => [...new Map(inCampus.filter((r) => grade === undefined || gradeOf.get(r.classId) === grade).map((r) => [r.classId, r.className])).entries()]
      .map(([value, label]) => ({ value, label })),
    [inCampus, grade, gradeOf],
  );
  const pickGrade = (g: number | undefined) => { setGrade(g); if (classId && g !== undefined && gradeOf.get(classId) !== g) setClassId(undefined); };
  const pickCampus = (c: string | undefined) => {
    setCampus(c);
    if (c === undefined) return;
    if (classId && campusOf.get(classId) !== c) setClassId(undefined);
    if (grade !== undefined && !all.some((r) => campusOf.get(r.classId) === c && gradeOf.get(r.classId) === grade)) setGrade(undefined);
  };
  const rows = inCampus.filter((r) => inBucket[bucket](r) && inGrade(r.classId) && (!classId || r.classId === classId) && matchesPupil(r, search));

  const apply = (fresh: YearReview) => {
    qc.setQueryData(key, fresh);
    void qc.invalidateQueries({ queryKey: ['grd', 'gradebook'] });
    void qc.invalidateQueries({ queryKey: ['grd', 'conduct'] });
  };
  const act = (title: string, content: string, run: (id: number) => Promise<YearReview>, done: string, danger = false) => confirmAction({
    title, content, okText: title, danger,
    onOk: async () => { try { apply(await run(yearId!)); message.success(done); } catch (e) { showError(e, `Không thực hiện được: ${title.toLowerCase()}`); } },
  });

  const summerConduct = useMutation({
    mutationFn: (v: { studentId: number; passed: boolean | null }) => grdApi.saveSummerConduct(yearId!, v),
    onSuccess: () => { void qc.invalidateQueries({ queryKey: key }); },
    onError: (e) => showError(e, 'Không lưu được rèn luyện hè'),
  });

  const approved = !!st?.resultsApprovedAt;
  const summerDone = !!st?.summerApprovedAt;
  const columns = [
    { title: 'Họ và tên', fixed: 'left' as const, width: 220, render: (_: unknown, r: YearResultRow) => <><strong>{r.fullName}</strong><div className="muted">{r.personCode} · {r.className}</div></> },
    { title: 'Học tập', width: 96, align: 'center' as const, render: (_: unknown, r: YearResultRow) => <LevelTag level={r.retestAcademicLevel ?? r.academicLevel} /> },
    { title: 'Rèn luyện', width: 96, align: 'center' as const, render: (_: unknown, r: YearResultRow) => <LevelTag level={r.conduct} /> },
    { title: 'Nghỉ (ngày)', dataIndex: 'absentDays', width: 92, align: 'center' as const, render: daysLabel },
    { title: 'Danh hiệu', width: 150, render: (_: unknown, r: YearResultRow) => r.title ? <Tag color={r.title === 'Outstanding' ? 'gold' : 'cyan'}>{titleLabel[r.title]}</Tag> : <span className="muted">—</span> },
    {
      title: 'Kiểm tra lại', width: 150, align: 'center' as const,
      render: (_: unknown, r: YearResultRow) => {
        if (!r.needsRetest) return <span className="muted">—</span>;
        if (r.retestSubjects.some((x) => x.canEdit)) return <Button size="small" icon={<PenLine size={14} />} onClick={() => setRetest(r)}>{r.retestSubjects.some((x) => x.value !== null || x.passed !== null) ? 'Sửa điểm' : 'Nhập điểm'}</Button>;
        if (r.retestAcademicLevel) return <LevelTag level={r.retestAcademicLevel} />;
        return <span>{r.retestSubjects.map((x) => x.subjectName).join(', ')}</span>;
      },
    },
    {
      title: 'Rèn luyện hè', width: 150, align: 'center' as const,
      render: (_: unknown, r: YearResultRow) => !r.needsSummerTraining ? <span className="muted">—</span>
        : r.canEditSummerConduct
          ? <Select size="small" allowClear placeholder="Chưa đánh giá" style={{ width: 130 }}
              value={r.summerPassed === null ? undefined : r.summerPassed ? 'yes' : 'no'} options={[{ value: 'yes', label: 'Đạt' }, { value: 'no', label: 'Chưa đạt' }]}
              onChange={(v) => summerConduct.mutate({ studentId: r.studentId, passed: v === undefined ? null : v === 'yes' })} />
          : r.summerPassed === null ? <span className="muted">Chưa đánh giá</span> : <Tag color={r.summerPassed ? 'green' : 'red'}>{r.summerPassed ? 'Đạt' : 'Chưa đạt'}</Tag>,
    },
    {
      title: approved ? 'Kết quả' : 'Dự kiến', width: 160, align: 'center' as const,
      render: (_: unknown, r: YearResultRow) => r.incomplete ? <Tag color="red">Chưa đủ dữ liệu</Tag>
        : r.outcome ? <Tag color={outcomeColor[r.outcome]}>{outcomeLabel[r.outcome]}</Tag> : <Tag color="orange">Chờ xét hè</Tag>,
    },
  ];

  const tiles: { key: Bucket; label: string; value: number; show: boolean }[] = st ? [
    { key: 'promoted', label: st.graduated ? 'Lên lớp · hoàn thành' : 'Lên lớp', value: st.promoted + st.graduated, show: true },
    { key: 'retest', label: 'Kiểm tra lại', value: st.needsRetest, show: true },
    { key: 'summer', label: 'Rèn luyện hè', value: st.needsSummer, show: true },
    { key: 'retained', label: 'Ở lại lớp', value: st.retained, show: true },
    { key: 'incomplete', label: 'Chưa đủ dữ liệu', value: st.incomplete, show: !approved },
  ] : [];

  return (
    <>
      <PageHeader
        title="Xét duyệt cuối năm"
        extra={st && (
          <>
            {st.canApprove && <Button type="primary" icon={<CircleCheck size={16} />} onClick={() => act('Duyệt kết quả năm học', `Chụp kết quả năm học ${st.yearName} của ${st.students} học sinh. Sau khi duyệt, sổ điểm và rèn luyện khóa hẳn.`, grdApi.approveYear, 'Đã duyệt kết quả năm học.')}>Duyệt kết quả năm</Button>}
            {st.canApproveSummer && <Button type="primary" icon={<CircleCheck size={16} />} onClick={() => act('Duyệt sau hè', 'Em chưa đạt kiểm tra lại hoặc rèn luyện hè sẽ ở lại lớp. Duyệt xong là đủ kết quả để kết chuyển.', grdApi.approveSummer, 'Đã duyệt kết quả sau hè.')}>Duyệt sau hè</Button>}
            {st.canCancel && <Button icon={<Undo2 size={16} />} onClick={() => act('Hủy duyệt', 'Xóa kết quả đã chụp và điểm kiểm tra lại; sổ điểm, rèn luyện mở lại theo thời hạn nhập.', grdApi.cancelYear, 'Đã hủy duyệt.', true)}>Hủy duyệt</Button>}
          </>
        )}
      />
      <FilterBar>
        <PeriodBar period={period} withSemester={false} />
        {campuses.length > 1 && (
          <Select allowClear placeholder="Tất cả phân hiệu" aria-label="Phân hiệu" style={{ width: 200 }} value={campus} onChange={pickCampus}
            options={campuses.map((c) => ({ value: c, label: c }))} />
        )}
        <GradeFilter grades={grades} value={grade} onChange={pickGrade} />
        {(classOptions.length > 1 || (grade !== undefined && classOptions.length > 0)) && (
          <PickSelect label="Lớp" placeholder="Tất cả lớp" allowClear items={classOptions} value={classId} onChange={setClassId} />
        )}
        <PupilSearch value={search} onChange={setSearch} />
      </FilterBar>

      {st && (
        <>
          <div className="grd-stage">
            <span className={`grd-state ${summerDone || approved ? 'grd-state--Open' : 'grd-state--NotYet'}`}>
              {summerDone ? 'Đã duyệt sau hè' : approved ? 'Đã duyệt kết quả năm' : 'Dự kiến'}
            </span>
            {approved && <span>{formatDateTime(summerDone ? st.summerApprovedAt! : st.resultsApprovedAt!)} · {summerDone ? st.summerApprovedByName : st.resultsApprovedByName}</span>}
          </div>
          <div className="grd-outcomes">
            {tiles.filter((t) => t.show).map((t) => (
              <button key={t.key} type="button" className={`grd-outcome grd-outcome--${t.key}${bucket === t.key ? ' is-on' : ''}`}
                aria-pressed={bucket === t.key} onClick={() => setBucket(bucket === t.key ? 'all' : t.key)}>
                <span className="grd-outcome__label">{t.label}</span>
                <span className="grd-outcome__value">{t.value}</span>
              </button>
            ))}
          </div>
          {!approved && st.incomplete > 0 && (
            <InlineAlert type="warning" title={`Còn ${st.incomplete} học sinh chưa đủ điểm hoặc rèn luyện cả năm: ${st.incompleteClasses.slice(0, 8).join(', ')}${st.incompleteClasses.length > 8 ? '…' : ''}`} />
          )}
          {all.length === 0
            ? <Card><Empty description="Chưa có học sinh nào để xét trong năm học này." /></Card>
            : (
              <Card className="table-card">
                <Table<YearResultRow> rowKey="studentId" size="small" loading={review.isFetching} columns={columns} dataSource={rows}
                  pagination={{ pageSize: 30, hideOnSinglePage: true, showSizeChanger: false }} scroll={{ x: 'max-content' }} />
              </Card>
            )}
        </>
      )}
      <RetestModal row={retest} yearId={yearId} onClose={() => setRetest(null)} onSaved={() => { setRetest(null); void qc.invalidateQueries({ queryKey: key }); }} />
    </>
  );
}

/**
 * Nhập điểm kiểm tra lại các môn chưa đạt cả năm của một học sinh; điểm kiểm tra lại thay kết quả cả năm của môn đó khi duyệt sau hè.
 * Môn không thuộc quyền người nhập chỉ hiện điểm đã có; chỉ gửi các môn được nhập.
 */
function RetestModal({ row, yearId, onClose, onSaved }: { row: YearResultRow | null; yearId?: number; onClose: () => void; onSaved: () => void }) {
  const [values, setValues] = useState<Record<number, { value: number | null; passed: boolean | null }>>({});
  useEffect(() => {
    setValues(Object.fromEntries((row?.retestSubjects ?? []).map((s) => [s.subjectId, { value: s.value, passed: s.passed }])));
  }, [row]);
  const save = useMutation({
    mutationFn: () => grdApi.saveRetest(yearId!, { studentId: row!.studentId, items: (row?.retestSubjects ?? []).filter((s) => s.canEdit).map((s) => ({ subjectId: s.subjectId, ...values[s.subjectId] })) }),
    onSuccess: () => { message.success('Đã lưu điểm kiểm tra lại.'); onSaved(); },
    onError: (e) => showError(e, 'Không lưu được điểm kiểm tra lại'),
  });
  const set = (s: RetestSubject, patch: Partial<{ value: number | null; passed: boolean | null }>) =>
    setValues((v) => ({ ...v, [s.subjectId]: { ...v[s.subjectId], ...patch } }));
  return (
    <Modal open={!!row} title={row ? `Kiểm tra lại · ${row.fullName} (${row.className})` : ''} onCancel={onClose} okText="Lưu" cancelText="Đóng" confirmLoading={save.isPending} onOk={() => save.mutate()} destroyOnClose centered>
      <Table<RetestSubject> rowKey="subjectId" size="small" pagination={false} dataSource={row?.retestSubjects ?? []} columns={[
        { title: 'Môn', dataIndex: 'subjectName' },
        { title: 'Cả năm', width: 90, align: 'center', render: (_, s) => s.assessmentType === 'Comment' ? 'Chưa đạt' : s.yearAverage?.toFixed(1) ?? '—' },
        {
          title: 'Kiểm tra lại', width: 130, align: 'center',
          render: (_, s) => !s.canEdit ? <RetestValue s={s} />
            : s.assessmentType === 'Comment'
            ? <Select size="small" allowClear placeholder="—" style={{ width: 110 }} value={values[s.subjectId]?.passed == null ? undefined : values[s.subjectId].passed ? 'yes' : 'no'}
                options={[{ value: 'yes', label: 'Đạt' }, { value: 'no', label: 'Chưa đạt' }]} onChange={(v) => set(s, { passed: v === undefined ? null : v === 'yes' })} />
            : <InputNumber size="small" min={0} max={10} step={0.1} precision={1} controls={false} style={{ width: 80 }} value={values[s.subjectId]?.value ?? null} onChange={(v) => set(s, { value: v === null ? null : Number(v) })} />,
        },
      ]} />
    </Modal>
  );
}

function RetestValue({ s }: { s: RetestSubject }) {
  if (s.assessmentType === 'Comment') return s.passed === null ? <span className="muted">—</span> : <Tag color={s.passed ? 'green' : 'red'}>{s.passed ? 'Đạt' : 'Chưa đạt'}</Tag>;
  return s.value === null ? <span className="muted">—</span> : <span className={s.value < 5 ? 'grd-low' : undefined}>{s.value.toFixed(1)}</span>;
}
