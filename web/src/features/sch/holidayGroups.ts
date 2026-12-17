import dayjs from 'dayjs';
import type { Holiday } from './types';

/** Một đợt nghỉ: các ngày nghỉ liền nhau, cùng phạm vi, cùng buổi và cùng lý do. */
export interface HolidayGroup {
  key: string;
  campusId: number | null;
  campusName: string | null;
  reason: string | null;
  /** null = nghỉ cả ngày; Morning / Afternoon = nghỉ một buổi. Một đợt chỉ gồm các ngày cùng buổi. */
  sessionOfDay: string | null;
  from: string;
  to: string;
  days: Holiday[];
}

/** Lý do để so khớp: bỏ khoảng trắng thừa, không phân biệt hoa thường ("Tết Dương lịch" = "Tết Dương Lịch"). */
const reasonKey = (h: { reason: string | null }) => (h.reason ?? '').trim().replace(/\s+/g, ' ').toLocaleLowerCase('vi');

/** Hai ngày liền nhau nếu cách một ngày, hoặc chỉ cách nhau Chủ nhật (Chủ nhật không bao giờ được khai). */
function isNext(prev: string, next: string): boolean {
  let d = dayjs(prev).add(1, 'day');
  while (d.day() === 0) d = d.add(1, 'day');
  return d.isSame(next, 'day');
}

/**
 * Gộp ngày nghỉ thành đợt để danh sách gọn: "Nghỉ Tết · 05/02–11/02 · 6 ngày" thay cho 6 dòng.
 * Mỗi ngày vẫn là một dòng Holiday ở server; việc gộp chỉ để hiển thị và xóa cả đợt.
 */
export function groupHolidays(holidays: Holiday[]): HolidayGroup[] {
  const sorted = [...holidays].sort((a, b) =>
    (a.campusId ?? 0) - (b.campusId ?? 0)
    || (a.sessionOfDay ?? '').localeCompare(b.sessionOfDay ?? '')
    || reasonKey(a).localeCompare(reasonKey(b))
    || a.holidayDate.localeCompare(b.holidayDate));

  const groups: HolidayGroup[] = [];
  for (const h of sorted) {
    const last = groups.at(-1);
    const sameRun = last && last.campusId === h.campusId && last.sessionOfDay === (h.sessionOfDay ?? null) && reasonKey(last) === reasonKey(h) && isNext(last.to, h.holidayDate);
    if (sameRun) {
      last.days.push(h);
      last.to = h.holidayDate;
    } else {
      groups.push({
        key: `g${h.holidayId}`, campusId: h.campusId, campusName: h.campusName, reason: h.reason, sessionOfDay: h.sessionOfDay ?? null,
        from: h.holidayDate, to: h.holidayDate, days: [h],
      });
    }
  }
  return groups.sort((a, b) => a.from.localeCompare(b.from) || (a.campusId ?? 0) - (b.campusId ?? 0));
}
