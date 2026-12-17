import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { Button, Card, Empty, Input, Table, Tag } from 'antd';
import { Save, Undo2, Wand2 } from 'lucide-react';
import { useEffect, useState } from 'react';
import { FilterBar } from '@/shared/components/FilterBar';
import { InlineAlert } from '@/shared/components/InlineAlert';
import { PageHeader } from '@/shared/components/PageHeader';
import { message } from '@/shared/lib/antdStatic';
import { showError } from '@/shared/lib/feedback';
import { formatDate } from '@/shared/lib/format';
import { grdApi } from '../api';
import { ClassFacts, ClassSelect, GradeFilter, PupilSearch, classFacts, matchesPupil, useGradeClasses } from '../components/ClassSelect';
import { PeriodBar, TermSwitch } from '../components/PeriodBar';
import '../components/grd.css';
import { daysLabel, levelColor, levelLabel, lockLabel } from '../labels';
import type { ConductRow, LevelCode } from '../types';
import { usePeriod } from '../usePeriod';

const LEVELS: LevelCode[] = ['Good', 'Fair', 'Pass', 'Fail'];
const SHORT: Record<LevelCode, string> = { Good: 'T', Fair: 'K', Pass: 'Đ', Fail: 'CĐ' };

interface Draft { level: LevelCode | null; comment: string }

/**
 * Rèn luyện (BR-32): giáo viên chủ nhiệm xếp mức rèn luyện học kỳ I, học kỳ II và cả năm kèm nhận xét cho lớp mình; Hiệu trưởng, hiệu phó xem.
 * Mở theo thời hạn nhập điểm của học kỳ (cả năm theo học kỳ II), khóa hẳn khi năm học đã duyệt. Mức bấm một chạm; điền nhanh cho em chưa xếp.
 */
export function ConductPage() {
  const qc = useQueryClient();
  const period = usePeriod();
  const yearId = period.year?.academicYearId;
  const classes = useGradeClasses(yearId);
  const current = classes.current;
  const [pickedTerm, setTerm] = useState<number>();
  const term = pickedTerm ?? period.semester?.semesterNo ?? 1;
  const [search, setSearch] = useState('');
  const [drafts, setDrafts] = useState<Record<number, Draft>>({});

  const key = ['grd', 'conduct', current?.classId, term];
  const sheet = useQuery({ queryKey: key, queryFn: () => grdApi.conduct(current!.classId, term), enabled: !!current });
  const s = sheet.data;
  useEffect(() => { setDrafts({}); }, [current?.classId, term]);

  const save = useMutation({
    mutationFn: () => grdApi.saveConduct(current!.classId, {
      term, items: Object.entries(drafts).map(([id, d]) => ({ studentId: Number(id), level: d.level, comment: d.comment.trim() || null })),
    }),
    onSuccess: (fresh) => {
      qc.setQueryData(key, fresh);
      setDrafts({});
      void qc.invalidateQueries({ queryKey: ['grd', 'summary'] });
      void qc.invalidateQueries({ queryKey: ['grd', 'review'] });
      message.success('Đã lưu rèn luyện.');
    },
    onError: (e) => showError(e, 'Không lưu được rèn luyện'),
  });

  const draftOf = (r: ConductRow): Draft => drafts[r.studentId] ?? { level: r.level, comment: r.comment ?? '' };
  const patch = (r: ConductRow, change: Partial<Draft>) => setDrafts((d) => {
    const next = { ...draftOf(r), ...change };
    const copy = { ...d };
    if (next.level === r.level && next.comment === (r.comment ?? '')) delete copy[r.studentId];
    else copy[r.studentId] = next;
    return copy;
  });
  const fillEmpty = (pick: (r: ConductRow) => LevelCode | null) => {
    for (const r of s?.rows ?? []) if (!draftOf(r).level && pick(r)) patch(r, { level: pick(r) });
  };

  const editing = !!s?.canEdit;
  const dirty = Object.keys(drafts).length;
  const unrated = (s?.rows ?? []).filter((r) => !draftOf(r).level).length;

  const levelTag = (l: LevelCode | null) => (l ? <Tag color={levelColor[l]}>{levelLabel[l]}</Tag> : <span className="muted">—</span>);
  const columns = [
    { title: 'STT', width: 56, render: (_: unknown, r: ConductRow) => (s?.rows ?? []).indexOf(r) + 1 },
    { title: 'Họ và tên', fixed: 'left' as const, width: 210, render: (_: unknown, r: ConductRow) => <><strong>{r.fullName}</strong><div className="muted">{r.personCode}</div></> },
    ...(term === 3 ? [
      { title: 'HK I', width: 90, align: 'center' as const, render: (_: unknown, r: ConductRow) => levelTag(r.term1Level) },
      { title: 'HK II', width: 90, align: 'center' as const, render: (_: unknown, r: ConductRow) => levelTag(r.term2Level) },
    ] : []),
    {
      title: term === 3 ? 'Cả năm' : 'Mức rèn luyện', width: editing ? 210 : 120, align: 'center' as const,
      render: (_: unknown, r: ConductRow) => {
        if (!editing) return levelTag(r.level);
        const d = draftOf(r);
        const changed = !!drafts[r.studentId] && drafts[r.studentId].level !== r.level;
        return (
          <span className="grd-levels" role="radiogroup" aria-label={`Mức rèn luyện của ${r.fullName}`}>
            {LEVELS.map((l) => (
              <button key={l} type="button" role="radio" aria-checked={d.level === l} title={levelLabel[l]}
                className={`grd-level grd-level--${l}${d.level === l ? ' is-on' : ''}${changed && d.level === l ? ' is-dirty' : ''}`}
                onClick={() => patch(r, { level: d.level === l ? null : l })}>
                {SHORT[l]}
              </button>
            ))}
          </span>
        );
      },
    },
    {
      title: 'Nhận xét', width: 280,
      render: (_: unknown, r: ConductRow) => editing
        ? <Input size="small" maxLength={255} value={draftOf(r).comment} onChange={(e) => patch(r, { comment: e.target.value })} />
        : r.comment ?? <span className="muted">—</span>,
    },
    { title: 'Nghỉ (ngày)', dataIndex: 'absentDays', width: 96, align: 'center' as const, render: daysLabel },
  ];

  return (
    <>
      <PageHeader
        title={current ? `Rèn luyện · Lớp ${current.className}` : 'Rèn luyện'}
        extra={editing && (
          <>
            {dirty > 0 && <Button icon={<Undo2 size={16} />} onClick={() => setDrafts({})}>Bỏ thay đổi</Button>}
            <Button type="primary" icon={<Save size={16} />} disabled={!dirty} loading={save.isPending} onClick={() => save.mutate()}>
              {dirty ? `Lưu ${dirty} học sinh` : 'Lưu'}
            </Button>
          </>
        )}
      />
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
          <div className="grd-panel">
            <div className="grd-panel__row">
              <ClassFacts term={term} {...classFacts(current!)} />
              <div className="grd-meta" style={{ marginBottom: 0 }}>
                <span className={`grd-state grd-state--${s.lockState}`}>{lockLabel[s.lockState]}</span>
                <span className="grd-meta__range">{formatDate(s.entryFrom)} – {formatDate(s.entryUntil)}</span>
              </div>
            </div>
            <div className="grd-panel__row">
              <span className="grd-progress">Đã xếp <strong>{s.rows.length - unrated}</strong>/{s.rows.length}</span>
              {editing && unrated > 0 && (
                term === 3
                  ? <Button icon={<Wand2 size={16} />} onClick={() => fillEmpty((r) => r.term2Level)}>Lấy theo HK II cho em chưa xếp</Button>
                  : <Button icon={<Wand2 size={16} />} onClick={() => fillEmpty(() => 'Good')}>Xếp Tốt cho em chưa xếp</Button>
              )}
            </div>
          </div>
          {s.lockMessage && <InlineAlert type="info" title={s.lockMessage} />}
          <Card className="table-card">
            <Table<ConductRow> rowKey="studentId" size="small" pagination={false} loading={sheet.isFetching} columns={columns} dataSource={s.rows.filter((r) => matchesPupil(r, search))} scroll={{ x: 'max-content' }} />
          </Card>
        </>
      )}
    </>
  );
}
