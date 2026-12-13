import { Tag } from 'antd';

/** Độ khớp chuyên môn của giáo viên với môn: đúng chuyên môn, chưa khai chuyên môn, trái chuyên môn. */
export type Fit = 'match' | 'unknown' | 'off';

export function fitOf(subjectIds: number[] | null | undefined, subjectId: number | undefined): Fit | undefined {
  if (subjectId === undefined) return undefined;
  if (!subjectIds || subjectIds.length === 0) return 'unknown';
  return subjectIds.includes(subjectId) ? 'match' : 'off';
}

const RANK: Record<Fit, number> = { match: 0, unknown: 1, off: 2 };

/** Đúng chuyên môn lên trước, trái chuyên môn xuống cuối; giữ nguyên thứ tự trong cùng nhóm. */
export function byFit<T>(items: T[], fit: (item: T) => Fit | undefined): T[] {
  return items.map((item, i) => ({ item, i, r: RANK[fit(item) ?? 'unknown'] }))
    .sort((a, b) => a.r - b.r || a.i - b.i).map((x) => x.item);
}

/** Nhãn cạnh tên giáo viên khi chọn người cho một môn. Chưa khai chuyên môn thì không gắn nhãn. */
export function FitTag({ fit }: { fit: Fit | undefined }) {
  if (fit === 'match') return <Tag color="green">Đúng chuyên môn</Tag>;
  if (fit === 'off') return <Tag color="orange">Trái chuyên môn</Tag>;
  return null;
}

/** Một dòng trong ô chọn giáo viên: tên bên trái, nhãn chuyên môn bên phải. */
export function TeacherOptionLine({ label, fit }: { label: React.ReactNode; fit: Fit | undefined }) {
  return (
    <span className="tt-fit-line">
      <span className="tt-fit-line__name">{label}</span>
      <FitTag fit={fit} />
    </span>
  );
}
