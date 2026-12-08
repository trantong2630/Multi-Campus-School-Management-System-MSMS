import type { LevelCode } from './types';

/** Mức đánh giá theo Thông tư 22: học tập và rèn luyện cùng bốn mức. */
export const levelLabel: Record<LevelCode, string> = { Good: 'Tốt', Fair: 'Khá', Pass: 'Đạt', Fail: 'Chưa đạt' };
export const levelOptions = (Object.keys(levelLabel) as LevelCode[]).map((value) => ({ value, label: levelLabel[value] }));

export const titleLabel = { Outstanding: 'Học sinh Xuất sắc', Excellent: 'Học sinh Giỏi' } as const;

export const outcomeLabel = { Promoted: 'Lên lớp', Retained: 'Ở lại lớp', Graduated: 'Hoàn thành chương trình' } as const;
export const outcomeColor = { Promoted: 'green', Retained: 'red', Graduated: 'blue' } as const;

/** Số ngày nghỉ, nửa ngày ghi 0,5. */
export const daysLabel = (days: number) => days.toLocaleString('vi-VN', { maximumFractionDigits: 1 });

export const termLabel = (term: number) => (term === 3 ? 'Cả năm' : `Học kỳ ${term === 1 ? 'I' : 'II'}`);

export const lockLabel = {
  Open: 'Đang mở nhập điểm',
  Unlocked: 'Hiệu trưởng đã mở lại',
  NotYet: 'Chưa tới hạn nhập',
  Expired: 'Đã hết hạn nhập',
  YearApproved: 'Năm học đã duyệt',
} as const;

export const levelColor: Record<LevelCode, string> = { Good: 'green', Fair: 'blue', Pass: 'default', Fail: 'red' };
