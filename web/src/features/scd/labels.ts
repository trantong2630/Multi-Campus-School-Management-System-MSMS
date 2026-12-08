import type { PeriodSlot } from '@/features/sch/types';
import { formatTime, sessionOfDayLabel } from '@/shared/lib/format';

export const slotLabel = (p: PeriodSlot) => `${sessionOfDayLabel(p.sessionOfDay)} tiết ${p.periodNo} (${formatTime(p.startTime)}–${formatTime(p.endTime)})`;
