import { useQuery, useQueryClient } from '@tanstack/react-query';
import { Button, Input, Segmented, Select, Skeleton, Switch, Tag } from 'antd';
import dayjs from 'dayjs';
import { Check, RotateCcw, Wand2 } from 'lucide-react';
import { useEffect, useMemo, useState } from 'react';
import { getErrorMessage } from '@/app/apiClient';
import { DataTable } from '@/shared/components/DataTable';
import { InlineAlert } from '@/shared/components/InlineAlert';
import { PersonCell } from '@/shared/components/PersonCell';
import { message } from '@/shared/lib/antdStatic';
import { formatDate, formatNumber as fmt, toDateString } from '@/shared/lib/format';
import { schApi } from '../api';
import type { PlacementBoardClass, PlacementPupil } from '../types';

interface Props {
  yearId: number;
  /** Ngày bắt đầu năm học: xếp lớp có hiệu lực từ ngày này (hoặc từ hôm nay nếu năm học đã bắt đầu). */
  yearStart: string;
  campusId: number;
  /** Số em chờ xếp lớp theo khối tại phân hiệu đang xem, để chọn khối và hiện số trên nút chọn. */
  waitingByGrade: Map<number, number>;
}

const GRADES = [6, 7, 8, 9];
const UNPLACED = 0;   // mã "lớp" của các em chưa xếp
const PAGE_SIZE = 50;

const avg = (sum: number, n: number) => (n === 0 ? null : Math.round((sum / n) * 10) / 10);
const genderText = (g: string | null) => (g === 'Male' ? 'Nam' : g === 'Female' ? 'Nữ' : '—');
/** Bỏ dấu, chữ thường: "kien" tìm ra "Kiên". */
const fold = (s: string) => s.normalize('NFD').replace(/[̀-ͯ]/g, '').replace(/[đĐ]/g, 'd').toLowerCase();

/**
 * SCH-05, tab Chia lớp đầu năm, dùng được cho hàng nghìn học sinh: thẻ tóm tắt mỗi lớp (sĩ số, nam nữ, điểm khảo sát trung bình sau khi xếp,
 * bấm để lọc) và bảng học sinh chờ xếp lớp có tìm kiếm, sắp theo điểm, chia trang. Hiệu phó bấm Chia tự động (tùy chọn chia đều học lực,
 * cân bằng nam nữ) rồi chỉnh từng em bằng ô Lớp trên dòng, hoặc chọn nhiều em rồi chuyển một lượt. Chưa lưu gì cho tới khi Xác nhận;
 * một em lỗi thì không xếp em nào.
 */
export function PlacementBoard({ yearId, yearStart, campusId, waitingByGrade }: Props) {
  const qc = useQueryClient();
  const [grade, setGrade] = useState(GRADES.find((g) => (waitingByGrade.get(g) ?? 0) > 0) ?? 6);
  const board = useQuery({
    queryKey: ['sch', 'placement-board', yearId, campusId, grade],
    queryFn: () => schApi.enrollments.placementBoard(yearId, campusId, grade),
  });

  const [assign, setAssign] = useState<Record<number, number>>({});
  const [chosen, setChosen] = useState<number[]>([]);
  const [balanceScore, setBalanceScore] = useState(true);
  const [balanceGender, setBalanceGender] = useState(true);
  const [filter, setFilter] = useState<number | 'all'>('all');
  const [search, setSearch] = useState('');
  const [page, setPage] = useState(1);
  const [selected, setSelected] = useState<number[]>([]);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);

  // Đổi khối hoặc tải lại bảng thì bỏ bản nháp, mặc định chọn mọi lớp để chia.
  useEffect(() => {
    setAssign({});
    setSelected([]);
    setFilter('all');
    setPage(1);
    setError(null);
    setChosen(board.data?.classes.map((c) => c.classId) ?? []);
  }, [board.data]);

  const start = dayjs(yearStart).isAfter(dayjs(), 'day') ? dayjs(yearStart) : dayjs();
  const waiting = useMemo(() => board.data?.waiting ?? [], [board.data]);
  const classes = useMemo(() => board.data?.classes ?? [], [board.data]);
  const classOf = (p: PlacementPupil) => assign[p.studentId] ?? UNPLACED;
  const placedCount = waiting.filter((p) => assign[p.studentId]).length;

  const rows = useMemo(() => {
    const q = fold(search.trim());
    return waiting.filter((p) => (filter === 'all' || (assign[p.studentId] ?? UNPLACED) === filter)
      && (q === '' || fold(p.fullName).includes(q) || p.personCode.toLowerCase().includes(q)));
  }, [waiting, assign, filter, search]);

  const move = (ids: number[], classId: number) => {
    setAssign((a) => {
      const next = { ...a };
      for (const id of ids) { if (classId === UNPLACED) delete next[id]; else next[id] = classId; }
      return next;
    });
  };

  const auto = async () => {
    setBusy(true);
    setError(null);
    try {
      const plan = await schApi.enrollments.autoPlan({ yearId, campusId, gradeLevel: grade, classIds: chosen, balanceScore, balanceGender });
      setAssign(Object.fromEntries(plan.flatMap((c) => c.added.map((p) => [p.studentId, c.classId]))));
      setSelected([]);
    } catch (e) { setError(getErrorMessage(e)); }
    finally { setBusy(false); }
  };

  const apply = async () => {
    setBusy(true);
    setError(null);
    try {
      const n = await schApi.enrollments.applyPlan({
        items: waiting.filter((p) => assign[p.studentId]).map((p) => ({ studentId: p.studentId, classId: assign[p.studentId] })),
        startDate: toDateString(start),
      });
      await qc.invalidateQueries({ queryKey: ['sch'] });
      message.success(`Đã xếp lớp cho ${n} học sinh khối ${grade}.`);
    } catch (e) { setError(getErrorMessage(e)); }
    finally { setBusy(false); }
  };

  const total = waiting.length;
  const male = waiting.filter((p) => p.gender === 'Male').length;
  const scored = waiting.filter((p) => p.entranceScore !== null);
  const waitingAvg = avg(scored.reduce((s, p) => s + (p.entranceScore ?? 0), 0), scored.length);
  const classOptions = [{ value: UNPLACED, label: 'Chưa xếp' }, ...classes.map((c) => ({ value: c.classId, label: c.className }))];
  const pickFilter = (f: number | 'all') => { setFilter((cur) => (cur === f ? 'all' : f)); setPage(1); };

  return (
    <div className="pboard">
      <div className="pboard__bar">
        <Segmented
          value={grade} onChange={(v) => setGrade(v as number)}
          options={GRADES.map((g) => {
            const n = waitingByGrade.get(g) ?? 0;
            return { value: g, label: <span>Khối {g}{n > 0 && <b className="pboard__badge">{fmt(n)}</b>}</span> };
          })}
        />
        <span className="pboard__summary">
          <b className="tabular">{fmt(total)}</b> em chờ xếp lớp
          {total > 0 && <> · Nam {fmt(male)} / Nữ {fmt(total - male)}{waitingAvg !== null && <> · Điểm TB {fmt(waitingAvg)}</>}</>}
        </span>
      </div>

      {board.isLoading ? <Skeleton active paragraph={{ rows: 6 }} /> : board.error ? (
        <InlineAlert type="error" title={getErrorMessage(board.error)} />
      ) : classes.length === 0 ? (
        <InlineAlert type="warning" title={`Chưa có lớp khối ${grade} đang hoạt động ở phân hiệu này. Tạo lớp ở màn Lớp trước rồi quay lại chia lớp.`} />
      ) : total === 0 ? (
        <InlineAlert type="success" title={`Không còn em nào chờ xếp lớp khối ${grade}. Xem và chỉnh từng lớp ở tab Danh sách lớp.`} />
      ) : (
        <>
          <div className="pboard__auto">
            {/* Lớp nhận là các viên bấm bật/tắt; tiêu chí là công tắc, để hai nhóm không lẫn vào nhau. */}
            <div className="pboard__group" role="group" aria-label="Lớp nhận học sinh">
              <span className="pboard__label">Lớp nhận</span>
              {classes.map((c) => {
                const on = chosen.includes(c.classId);
                return (
                  <button
                    key={c.classId} type="button" aria-pressed={on} className={`pboard__chip${on ? ' is-on' : ''}`}
                    onClick={() => setChosen((x) => (on ? x.filter((id) => id !== c.classId) : [...x, c.classId]))}
                  >
                    {on && <Check size={13} />}{c.className}
                  </button>
                );
              })}
            </div>
            <span className="pboard__sep" />
            <div className="pboard__group" role="group" aria-label="Tiêu chí chia tự động">
              <span className="pboard__label">Tiêu chí</span>
              <label className={`pboard__switch${balanceScore ? ' is-on' : ''}`}>Chia đều học lực <Switch size="small" checked={balanceScore} onChange={setBalanceScore} /></label>
              <label className={`pboard__switch${balanceGender ? ' is-on' : ''}`}>Cân bằng nam nữ <Switch size="small" checked={balanceGender} onChange={setBalanceGender} /></label>
            </div>
            <Button icon={<Wand2 size={16} />} loading={busy} disabled={chosen.length === 0} onClick={auto}>Chia tự động</Button>
          </div>

          <div className="pboard__cards" role="group" aria-label="Lọc bảng theo lớp">
            <button
              type="button" aria-pressed={filter === UNPLACED} className={`pboard__card is-waiting${filter === UNPLACED ? ' is-active' : ''}`}
              onClick={() => pickFilter(UNPLACED)}
            >
              <span className="pboard__card-name">Chưa xếp</span>
              <span className="pboard__card-big tabular">{fmt(total - placedCount)}</span>
              <span className="pboard__card-sub">trên {fmt(total)} em chờ</span>
            </button>
            {classes.map((c) => (
              <ClassCard
                key={c.classId} cls={c} added={waiting.filter((p) => assign[p.studentId] === c.classId)}
                active={filter === c.classId} onClick={() => pickFilter(c.classId)}
              />
            ))}
          </div>

          <div className="pboard__tools">
            <Input.Search allowClear placeholder="Tìm tên hoặc mã học sinh" style={{ width: 280 }} onSearch={(v) => { setSearch(v); setPage(1); }} />
            <span className="muted">
              {filter === 'all' ? 'Tất cả học sinh chờ' : filter === UNPLACED ? 'Đang lọc: chưa xếp' : `Đang lọc: xếp vào ${classes.find((c) => c.classId === filter)?.className}`}
              {filter !== 'all' && <Button type="link" size="small" onClick={() => pickFilter('all')}>Bỏ lọc</Button>}
            </span>
            {selected.length > 0 && (
              <span className="pboard__bulk">
                Đã chọn <b className="tabular">{fmt(selected.length)}</b> em, chuyển vào
                <Select<number>
                  size="small" placeholder="Chọn lớp" style={{ width: 140 }} value={null} options={classOptions}
                  onChange={(v) => { move(selected, v); setSelected([]); }}
                />
                <Button size="small" type="link" onClick={() => setSelected([])}>Bỏ chọn</Button>
              </span>
            )}
          </div>

          <DataTable<PlacementPupil>
            rowKey="studentId" dataSource={rows} emptyText="Không có học sinh nào khớp bộ lọc."
            pagination={{ current: page, pageSize: PAGE_SIZE, onChange: setPage }}
            rowSelection={{ selectedRowKeys: selected, onChange: (keys) => setSelected(keys as number[]), preserveSelectedRowKeys: true }}
            columns={[
              {
                title: 'Học sinh', dataIndex: 'fullName',
                render: (v: string, p) => (
                  <div className="stack-cell">
                    <PersonCell name={v} />
                    <span className="muted tabular">{p.personCode}{p.retained && <Tag color="red" style={{ marginInlineStart: 8 }}>Ở lại lớp</Tag>}</span>
                  </div>
                ),
              },
              { title: 'Giới tính', dataIndex: 'gender', width: 100, render: (v: string | null) => genderText(v) },
              {
                title: 'Điểm khảo sát', dataIndex: 'entranceScore', width: 130, align: 'right', className: 'tabular',
                sorter: (a, b) => (a.entranceScore ?? -1) - (b.entranceScore ?? -1), render: (v: number | null) => v ?? '—',
              },
              {
                title: 'Lớp', key: 'class', width: 170,
                render: (_: unknown, p) => (
                  <Select<number>
                    size="small" style={{ width: 140 }} value={classOf(p)} options={classOptions} onChange={(v) => move([p.studentId], v)}
                    className={classOf(p) === UNPLACED ? 'pboard__unplaced' : undefined}
                  />
                ),
              },
            ]}
          />

          {error && <InlineAlert type="error" title={error} />}
          <div className="pboard__footer">
            <span className="muted">
              Đã xếp <b className="tabular">{fmt(placedCount)}</b>/<span className="tabular">{fmt(total)}</span> em · hiệu lực từ {formatDate(toDateString(start))}
            </span>
            <Button icon={<RotateCcw size={16} />} disabled={placedCount === 0 || busy} onClick={() => setAssign({})}>Làm lại</Button>
            <Button type="primary" loading={busy} disabled={placedCount === 0} onClick={apply}>
              Xác nhận xếp lớp {placedCount > 0 ? `${fmt(placedCount)} em` : ''}
            </Button>
          </div>
        </>
      )}
    </div>
  );
}

/** Thẻ một lớp: sĩ số sau khi xếp (kèm số em mới), nam nữ và điểm khảo sát trung bình; bấm để lọc bảng theo lớp. */
function ClassCard({ cls, added, active, onClick }: { cls: PlacementBoardClass; added: PlacementPupil[]; active: boolean; onClick: () => void }) {
  const addedScored = added.filter((p) => p.entranceScore !== null);
  const mean = avg(cls.scoreSum + addedScored.reduce((s, p) => s + (p.entranceScore ?? 0), 0), cls.scored + addedScored.length);
  const male = cls.male + added.filter((p) => p.gender === 'Male').length;
  const female = cls.female + added.filter((p) => p.gender === 'Female').length;
  return (
    <button type="button" aria-pressed={active} className={`pboard__card${active ? ' is-active' : ''}`} onClick={onClick}>
      <span className="pboard__card-name">{cls.className}</span>
      <span className="pboard__card-big tabular">
        {fmt(cls.existing + added.length)}{added.length > 0 && <small className="pboard__plus">+{fmt(added.length)}</small>}
      </span>
      <span className="pboard__card-sub tabular">{male} nam · {female} nữ{mean !== null && <> · TB {fmt(mean)}</>}</span>
    </button>
  );
}
