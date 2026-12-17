import { useInfiniteQuery, useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { ConfigProvider, Input, Select } from 'antd';
import { FILTER_THEME } from '@/shared/components/FilterBar';
import { Check, ChevronDown, Eye, EyeOff, ListChecks, Lock, Pencil, Plus, Sparkles, Trash2 } from 'lucide-react';
import { useMemo, useState } from 'react';
import { message, modal } from '@/shared/lib/antdStatic';
import { confirmAction, showError } from '@/shared/lib/feedback';
import { lrnApi } from '../api';
import { AiComposer } from '../components/AiComposer';
import { AiEmpty } from '../components/parts';
import { subjectVars } from '../components/tone';
import { DifficultyTag } from '../components/DifficultyTag';
import { QuestionEditor } from '../components/QuestionEditor';
import { QuestionPreview } from '../components/QuestionPreview';
import { useDebounced, useMySubjects, useSubjects } from '../hooks';
import { DIFFICULTIES, GRADE_OPTIONS } from '../labels';
import type { Difficulty, QuestionDetail, QuestionItem, QuestionQuery } from '../types';
import '../components/lrn.css';
import { filterByLabel } from '@/shared/lib/search';

type Tab = 'all' | 'mine' | 'draft' | 'hidden';
const PAGE = 15;

/**
 * Kho câu hỏi (LRN-01, BR-20): dùng chung toàn trường, chỉ người tạo sửa; câu đã nằm trong bài tập chỉ còn ẩn khỏi kho.
 * Bên trái là quầy soạn của MSMS AI, bên phải là danh sách; nháp AI nằm riêng ở tab Nháp cho tới khi giáo viên duyệt.
 */
export function QuestionBankPage() {
  const qc = useQueryClient();
  const subjects = useSubjects();
  const mySubjects = useMySubjects();
  const [tab, setTab] = useState<Tab>('all');
  const [subjectId, setSubjectId] = useState<number | undefined>();
  const [gradeLevel, setGradeLevel] = useState<number | undefined>();
  const [difficulty, setDifficulty] = useState<Difficulty | 'None' | undefined>();
  const [search, setSearch] = useState('');
  const dSearch = useDebounced(search);
  const [open, setOpen] = useState<number | null>(null);
  const [formOpen, setFormOpen] = useState(false);
  const [editing, setEditing] = useState<QuestionDetail | null>(null);
  // Các nháp đang tick để duyệt một lượt.
  const [selected, setSelected] = useState<number[]>([]);

  const base: QuestionQuery = { subjectId, gradeLevel, difficulty, topic: dSearch || undefined, mine: tab !== 'all', includeHidden: tab === 'hidden' || undefined, status: tab === 'draft' ? 'Draft' : tab === 'all' ? 'Ready' : undefined };
  const list = useInfiniteQuery({
    queryKey: ['lrn', 'questions', 'list', base],
    initialPageParam: 1,
    queryFn: ({ pageParam }) => lrnApi.questions.list({ ...base, page: pageParam, pageSize: PAGE }),
    getNextPageParam: (last, pages) => (pages.flatMap((p) => p.items).length < last.total ? pages.length + 1 : undefined),
  });
  const items = useMemo(() => list.data?.pages.flatMap((p) => p.items) ?? [], [list.data]);
  const total = list.data?.pages[0]?.total ?? 0;

  const draftCount = useQuery({ queryKey: ['lrn', 'questions', 'draft-count'], queryFn: () => lrnApi.questions.list({ mine: true, status: 'Draft', pageSize: 1 }) });

  // `goneId`: câu hỏi vừa bị xóa. Phần chi tiết của nó có thể đang mở, làm mới sẽ gọi lại và bị báo lỗi vì câu đã không còn.
  const refresh = (goneId?: number) => qc.invalidateQueries({
    queryKey: ['lrn', 'questions'],
    predicate: (q) => !(goneId !== undefined && q.queryKey[2] === 'detail' && q.queryKey[3] === goneId),
  });
  const confirmDraft = useMutation({
    mutationFn: (id: number) => lrnApi.questions.confirm(id),
    onSuccess: () => { void refresh(); message.success('Đã duyệt: câu hỏi đã vào kho, dùng được cho bài tập.'); },
    onError: (e) => showError(e),
  });
  const confirmMany = useMutation({
    mutationFn: (ids?: number[]) => lrnApi.questions.confirmMany(ids),
    onSuccess: (r) => {
      setSelected([]);
      void refresh();
      if (r.failed.length === 0) { message.success(`Đã duyệt ${r.confirmed} câu: các câu đã vào kho, dùng được cho bài tập.`); return; }
      modal.error({
        title: `Đã duyệt ${r.confirmed} câu, ${r.failed.length} câu chưa duyệt được`, okText: 'Đóng', centered: true,
        content: (
          <ul style={{ margin: 0, paddingLeft: 18 }}>
            {r.failed.map((f) => <li key={f.questionId}>{items.find((q) => q.questionId === f.questionId)?.content.slice(0, 60) ?? `Câu #${f.questionId}`}: {f.reason}</li>)}
          </ul>
        ),
      });
    },
    onError: (e) => showError(e),
  });
  const hide = useMutation({
    mutationFn: (id: number) => lrnApi.questions.hide(id),
    onSuccess: () => { void refresh(); message.success('Đã ẩn câu hỏi khỏi kho. Các bài tập cũ không bị ảnh hưởng.'); },
    onError: (e) => showError(e),
  });
  const unhide = useMutation({
    mutationFn: (id: number) => lrnApi.questions.unhide(id),
    onSuccess: () => { void refresh(); message.success('Đã bỏ ẩn: câu hỏi trở lại kho chung.'); },
    onError: (e) => showError(e),
  });
  const classify = useMutation({
    mutationFn: (v: { id: number; difficulty: Difficulty }) => lrnApi.questions.setDifficulty(v.id, v.difficulty),
    onSuccess: () => { void refresh(); message.success('Đã phân loại độ khó. Câu này dùng được cho bài tập.'); },
    onError: (e) => showError(e),
  });
  const removeDraft = useMutation({
    mutationFn: (id: number) => lrnApi.questions.removeDraft(id),
    onSuccess: (_, id) => { setOpen(null); void refresh(id); message.success('Đã xóa câu nháp.'); },
    onError: (e) => showError(e),
  });

  const edit = async (id: number) => {
    try { setEditing(await lrnApi.questions.get(id)); setFormOpen(true); } catch (e) { showError(e); }
  };

  const drafts = draftCount.data?.total ?? 0;
  const tabs: { key: Tab; label: string }[] = [
    { key: 'all', label: 'Kho chung' }, { key: 'mine', label: 'Của tôi' }, { key: 'draft', label: drafts > 0 ? `Nháp · ${drafts}` : 'Nháp' }, { key: 'hidden', label: 'Đã ẩn' },
  ];

  return (
    <div className="bank">
      <aside className="bank__studio">
        <AiComposer subjects={mySubjects} defaultSubjectId={mySubjects.some((s) => s.subjectId === subjectId) ? subjectId : undefined} onDone={() => setTab('draft')} />
      </aside>

      <section className="bank__main">
        <header className="bank__head">
          <h1>Kho câu hỏi</h1>
          <button type="button" className="linkbtn" onClick={() => { setEditing(null); setFormOpen(true); }}><Plus size={16} />Soạn tay</button>
        </header>

        <div className="bank__tabs" role="tablist">
          {tabs.map((t) => (
            <button key={t.key} type="button" role="tab" aria-selected={tab === t.key} className={tab === t.key ? 'is-on' : ''} onClick={() => setTab(t.key)}>{t.label}</button>
          ))}
          <ConfigProvider theme={FILTER_THEME}><span className="bank__filters">
            <Input.Search allowClear placeholder="Tìm theo chủ đề" value={search} onChange={(e) => setSearch(e.target.value)} style={{ width: 200 }} />
            <Select allowClear placeholder="Môn" value={subjectId} onChange={setSubjectId} style={{ width: 130 }} showSearch filterOption={filterByLabel}
              options={subjects.active.map((s) => ({ value: s.subjectId, label: s.name }))} />
            <Select allowClear placeholder="Khối" value={gradeLevel} onChange={setGradeLevel} style={{ width: 92 }} options={GRADE_OPTIONS} />
            <Select allowClear placeholder="Độ khó" value={difficulty} onChange={setDifficulty} style={{ width: 130 }}
              options={[...DIFFICULTIES.map((d) => ({ value: d.value, label: d.label })), { value: 'None' as const, label: 'Chưa phân loại' }]} />
          </span></ConfigProvider>
        </div>

        {tab === 'draft' && items.length > 0 && (
          <div className="bulk">
            <label className="bulk__all">
              <input type="checkbox" checked={items.length > 0 && selected.length === items.length} onChange={(e) => setSelected(e.target.checked ? items.map((q) => q.questionId) : [])} />
              {selected.length > 0 ? `Đã chọn ${selected.length} câu` : 'Chọn tất cả'}
            </label>
            <button type="button" className="bulk__ok" disabled={selected.length === 0 || confirmMany.isPending} onClick={() => confirmMany.mutate(selected)}>
              <Check size={16} />Duyệt {selected.length > 0 ? `${selected.length} câu đã chọn` : 'các câu đã chọn'}
            </button>
          </div>
        )}

        {list.isLoading ? <div className="bank__empty">Đang tải…</div> : items.length === 0 ? (
          <AiEmpty
            title={tab === 'draft' ? 'Chưa có câu nháp nào' : tab === 'hidden' ? 'Chưa ẩn câu nào' : 'Chưa có câu hỏi nào'}
            hint={tab === 'draft' ? 'Nhờ MSMS AI soạn ở khung bên trái, các câu mới sẽ nằm ở đây chờ thầy cô duyệt.' : 'Thử bỏ bớt bộ lọc, hoặc nhờ MSMS AI soạn câu mới.'}
          />
        ) : (
          <ul className="qlist">
            {items.map((q: QuestionItem) => {
              const expanded = open === q.questionId;
              return (
                <li key={q.questionId} className={`qrow${expanded ? ' is-open' : ''}${q.status === 'Draft' ? ' is-draft' : ''}`} style={subjectVars(q.subjectId)}>
                  <span className="qrow__ear">
                    {q.status === 'Draft' && q.isMine && (
                      <input type="checkbox" className="qrow__pick" aria-label="Chọn để duyệt cùng lúc" checked={selected.includes(q.questionId)}
                        onChange={(e) => setSelected((cur) => (e.target.checked ? [...cur, q.questionId] : cur.filter((x) => x !== q.questionId)))} />
                    )}
                    <b className="qrow__subject">{q.subjectName}</b>
                    {q.gradeLevel && <span className="qrow__grade">Khối {q.gradeLevel}</span>}
                    {q.topic && <span className="qrow__topic" title={q.topic}>{q.topic}</span>}
                  </span>
                  <div className="qrow__card">
                  <button type="button" className="qrow__main" onClick={() => setOpen(expanded ? null : q.questionId)} aria-expanded={expanded}>
                    <span className="qrow__text">{q.content}</span>
                    <span className="qrow__chips">
                      <DifficultyTag value={q.difficulty} short />
                      {!q.isMine && <span className="qrow__by">{q.createdByName}</span>}
                      {q.isMultiple && <span className="chip chip--warn"><ListChecks size={12} />Chọn nhiều</span>}
                      {q.isAiGenerated && <span className="chip chip--ai"><Sparkles size={12} />AI soạn</span>}
                      {q.isLocked && <span className="chip chip--used" title="Câu đã nằm trong bài tập, không sửa được, chỉ có thể ẩn"><Lock size={12} />Đã giao</span>}
                    </span>
                    <ChevronDown size={18} className="qrow__chev" />
                  </button>
                  {q.isMine && (
                    <span className="qrow__acts">
                      {q.difficulty === null && (
                        <ConfigProvider theme={FILTER_THEME}>
                          <Select size="small" placeholder="Chọn độ khó" style={{ width: 118 }} aria-label="Phân loại độ khó" loading={classify.isPending}
                            options={DIFFICULTIES.map((d) => ({ value: d.value, label: d.label }))} onChange={(v: Difficulty) => classify.mutate({ id: q.questionId, difficulty: v })} />
                        </ConfigProvider>
                      )}
                      {q.status === 'Draft' && (
                        <button type="button" className="act act--ok" onClick={() => confirmDraft.mutate(q.questionId)}><Check size={15} />Duyệt</button>
                      )}
                      {!q.isLocked && <button type="button" className="act" aria-label="Sửa câu hỏi" onClick={() => void edit(q.questionId)}><Pencil size={15} /></button>}
                      {q.isHidden && (
                        <button type="button" className="act" onClick={() => unhide.mutate(q.questionId)}><Eye size={15} />Bỏ ẩn</button>
                      )}
                      {q.status === 'Ready' && !q.isHidden && (
                        <button
                          type="button" className="act" aria-label="Ẩn khỏi kho"
                          onClick={() => confirmAction({
                            title: 'Ẩn câu hỏi khỏi kho?',
                            content: 'Giáo viên khác không còn thấy câu này để đưa vào bài mới. Các bài đã có câu này không bị ảnh hưởng. Muốn dùng lại thì vào tab Đã ẩn và bấm Bỏ ẩn.',
                            okText: 'Ẩn khỏi kho', onOk: () => hide.mutateAsync(q.questionId).catch(() => undefined),
                          })}
                        ><EyeOff size={15} /></button>
                      )}
                      {q.status === 'Draft' && (
                        <button
                          type="button" className="act act--danger" aria-label="Xóa câu nháp"
                          onClick={() => confirmAction({
                            title: 'Xóa câu nháp?', content: 'Câu nháp sẽ bị xóa hẳn, không khôi phục được.', okText: 'Xóa', danger: true,
                            onOk: () => removeDraft.mutateAsync(q.questionId).catch(() => undefined),
                          })}
                        ><Trash2 size={15} /></button>
                      )}
                    </span>
                  )}
                  {expanded && <QuestionPreview id={q.questionId} />}
                  </div>
                </li>
              );
            })}
          </ul>
        )}

        {items.length > 0 && (
          <footer className="bank__more">
            <span>Đang hiện {items.length}/{total} câu</span>
            {list.hasNextPage && <button type="button" className="linkbtn" disabled={list.isFetchingNextPage} onClick={() => void list.fetchNextPage()}>Xem thêm</button>}
          </footer>
        )}
      </section>

      <QuestionEditor open={formOpen} editing={editing} subjects={mySubjects} defaultSubjectId={mySubjects.some((s) => s.subjectId === subjectId) ? subjectId : undefined} onClose={() => setFormOpen(false)} />
    </div>
  );
}
