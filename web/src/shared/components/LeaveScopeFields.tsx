import { DatePicker, Form, Segmented } from 'antd';
import dayjs from 'dayjs';
import type { Dayjs } from 'dayjs';
import { toDateString } from '@/shared/lib/format';
import './shared.css';

/** Khung giờ tối thiểu để chọn tiết nghỉ (danh sách khung giờ của trường). */
export interface LeaveSlotOption { periodSlotId: number; sessionOfDay: string; periodNo: number; isActive: boolean }

export type LeaveKind = 'AllDay' | 'Morning' | 'Afternoon' | 'Periods';

/** Phạm vi đang chọn trên form: cả ngày dùng khoảng ngày, còn lại dùng một ngày. */
export interface LeaveScopeValue { kind: LeaveKind; range: [Dayjs, Dayjs] | null; day: Dayjs | null; slotIds: number[] }

export const emptyLeaveScope: LeaveScopeValue = { kind: 'AllDay', range: null, day: null, slotIds: [] };

const KINDS: { value: LeaveKind; label: string }[] = [
  { value: 'AllDay', label: 'Cả ngày' },
  { value: 'Morning', label: 'Buổi sáng' },
  { value: 'Afternoon', label: 'Buổi chiều' },
  { value: 'Periods', label: 'Chọn tiết' },
];

const SESSIONS = [{ key: 'Morning', label: 'Sáng' }, { key: 'Afternoon', label: 'Chiều' }];

const activeSlots = (slots: LeaveSlotOption[]) => slots.filter((s) => s.isActive).sort((a, b) => a.periodNo - b.periodNo);

/**
 * Phần gửi lên API, dùng chung cho đơn xin nghỉ của học sinh và đơn nghỉ của giáo viên: cả ngày thì khoảng ngày và không có tiết; buổi sáng /
 * chiều là mọi tiết đang dùng của buổi đó trong một ngày; chọn tiết là các tiết đã chọn trong một ngày. Null khi chưa chọn đủ.
 */
export function leaveScopePayload(v: LeaveScopeValue, slots: LeaveSlotOption[]): { fromDate: string; toDate: string; slotIds?: number[] } | null {
  if (v.kind === 'AllDay') return v.range ? { fromDate: toDateString(v.range[0]), toDate: toDateString(v.range[1]) } : null;
  if (!v.day) return null;
  const ids = v.kind === 'Periods' ? v.slotIds : activeSlots(slots).filter((s) => s.sessionOfDay === v.kind).map((s) => s.periodSlotId);
  if (ids.length === 0) return null;
  const day = toDateString(v.day);
  return { fromDate: day, toDate: day, slotIds: ids };
}

/**
 * Chọn phạm vi nghỉ, dùng chung cho phụ huynh và giáo viên: Cả ngày · Buổi sáng · Buổi chiều · Chọn tiết. Cả ngày chọn khoảng ngày; buổi và tiết
 * chỉ trong một ngày. Tiết là các nút bấm, xếp hai hàng Sáng / Chiều.
 */
export function LeaveScopeFields({ value = emptyLeaveScope, onChange, slots, fromTomorrow }: {
  value?: LeaveScopeValue; onChange?: (v: LeaveScopeValue) => void; slots: LeaveSlotOption[];
  /** Đơn của giáo viên chỉ chọn từ ngày mai; đơn của phụ huynh chọn được hôm nay. */
  fromTomorrow?: boolean;
}) {
  const set = (patch: Partial<LeaveScopeValue>) => onChange?.({ ...value, ...patch });
  const past = (d: Dayjs) => d.isBefore(dayjs().add(fromTomorrow ? 1 : 0, 'day'), 'day');
  const active = activeSlots(slots);
  const toggle = (id: number) => set({ slotIds: value.slotIds.includes(id) ? value.slotIds.filter((x) => x !== id) : [...value.slotIds, id] });

  return (
    <>
      <Form.Item label="Kiểu nghỉ">
        <Segmented<LeaveKind>
          block value={value.kind} options={KINDS}
          onChange={(kind) => set({ kind, day: value.day ?? value.range?.[0] ?? null, range: value.range ?? (value.day ? [value.day, value.day] : null) })}
        />
      </Form.Item>
      {value.kind === 'AllDay' ? (
        <Form.Item label="Từ ngày – đến ngày">
          <DatePicker.RangePicker
            format="DD/MM/YYYY" style={{ width: '100%' }} value={value.range} disabledDate={past}
            onChange={(r) => set({ range: r && r[0] && r[1] ? [r[0], r[1]] : null })}
          />
        </Form.Item>
      ) : (
        <Form.Item label="Ngày">
          <DatePicker format="DD/MM/YYYY" style={{ width: '100%' }} value={value.day} disabledDate={past} onChange={(d) => set({ day: d })} />
        </Form.Item>
      )}
      {value.kind === 'Periods' && (
        <Form.Item label="Các tiết nghỉ">
          <div className="leave-slots">
            {SESSIONS.map((session) => (
              <div key={session.key} className="leave-slots__row">
                <span className="leave-slots__session">{session.label}</span>
                {active.filter((s) => s.sessionOfDay === session.key).map((s) => {
                  const on = value.slotIds.includes(s.periodSlotId);
                  return (
                    <button key={s.periodSlotId} type="button" aria-pressed={on} className={`leave-slot${on ? ' is-on' : ''}`} onClick={() => toggle(s.periodSlotId)}>
                      Tiết {s.periodNo}
                    </button>
                  );
                })}
              </div>
            ))}
          </div>
        </Form.Item>
      )}
    </>
  );
}
