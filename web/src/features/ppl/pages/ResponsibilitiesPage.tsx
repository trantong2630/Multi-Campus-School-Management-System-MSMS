import { useQuery, useQueryClient } from '@tanstack/react-query';
import { Badge, Button, Card, DatePicker, Drawer, Form, Input, Select, Switch, Tabs } from 'antd';
import type { Dayjs } from 'dayjs';
import dayjs from 'dayjs';
import { CalendarX2, CircleOff, History, Plus, Search, UserPlus, UserRoundCog } from 'lucide-react';
import { useEffect, useState } from 'react';
import { useAuth } from '@/app/AuthProvider';
import { useCurrentYear, useYears } from '@/features/sch/hooks/useCatalogs';
import { DataTable } from '@/shared/components/DataTable';
import { FilterBar } from '@/shared/components/FilterBar';
import { FormModal } from '@/shared/components/FormModal';
import { InlineAlert } from '@/shared/components/InlineAlert';
import { PageHeader } from '@/shared/components/PageHeader';
import { PersonCell } from '@/shared/components/PersonCell';
import { RowActions } from '@/shared/components/RowActions';
import { StatusBadge } from '@/shared/components/StatusBadge';
import { message } from '@/shared/lib/antdStatic';
import { confirmAction, showError } from '@/shared/lib/feedback';
import { formatDate, formatDateTime, toDateString } from '@/shared/lib/format';
import { pplApi } from '../api';
import { HandoverPopover, hasHandover } from '../components/HandoverPopover';
import type { ResponsibilityHistoryRow, ResponsibilityKind, ResponsibilityRow } from '../types';
import { filterByLabel, matchesText } from '@/shared/lib/search';

/** Bỏ dấu và hoa thường để tìm "hung" ra "Hùng", "dang" ra "Đặng". */

/** Giờ trong ngày, chỉ hiện khi sự kiện xảy ra đúng ngày đó (nhận ngay, mất quyền ngay). */
const timeOn = (at: string | null | undefined, date: string | null | undefined) =>
  at && date && dayjs(at).isSame(dayjs(date), 'day') ? ` lúc ${dayjs(at).format('HH:mm')}` : '';

/**
 * Hệ quả khi kết thúc trách nhiệm mà chưa có người nhận, hiện trong hộp thoại Kết thúc. Phân hiệu bị chặn cứng ở backend khi còn lớp hoạt động
 * (BR-09); tổ trưởng và chủ nhiệm chỉ nhắc, vì thiếu người không làm hệ thống ngừng chạy (BR-16, BR-19).
 */
const END_EFFECT: Record<ResponsibilityKind, string> = {
  campus: 'Phân hiệu còn lớp hoạt động thì không kết thúc được khi chưa có người nhận: dùng Thay người để giao cho Hiệu phó khác. Kết thúc vào ngày sau để bàn giao có hẹn.',
  department: 'Tổ sẽ không còn tổ trưởng. Từ lúc này không ai khai báo giáo viên vắng của tổ; Hiệu phó xử lý riêng các tiết Chờ xử lý.',
  homeroom: 'Lớp sẽ chưa có chủ nhiệm. Đơn xin nghỉ của lớp nằm chờ cho tới khi có chủ nhiệm mới được gán, nên nhớ gán người mới.',
};

interface AssignValues { targetId?: number; staffId: number; startDate: Dayjs }
interface EndValues { endDate: Dayjs }

interface KindMeta {
  key: ResponsibilityKind; label: string; target: string; holder: string; verb: string; accountType: string; accountLabel: string;
  /** Cảnh báo khi đích chưa có người: "N <đích> <lacks>: ..." và hệ quả cho người dùng. */
  lacks: string;
  effect: string;
}

const KINDS: KindMeta[] = [
  {
    key: 'campus', label: 'Phụ trách phân hiệu', target: 'Phân hiệu', holder: 'Hiệu phó phụ trách', verb: 'Phụ trách', accountType: 'VicePrincipal', accountLabel: 'Hiệu phó',
    lacks: 'chưa có Hiệu phó phụ trách', effect: 'Chưa có Hiệu phó theo dõi các phân hiệu này cho tới khi có người được gán.',
  },
  {
    key: 'department', label: 'Tổ trưởng', target: 'Tổ chuyên môn', holder: 'Tổ trưởng', verb: 'Làm tổ trưởng', accountType: 'Teacher', accountLabel: 'Giáo viên',
    lacks: 'chưa có tổ trưởng', effect: 'Chưa có tổ trưởng theo dõi tiến độ bài tập về nhà của các tổ này cho tới khi có người được gán.',
  },
  {
    key: 'homeroom', label: 'Chủ nhiệm', target: 'Lớp', holder: 'Chủ nhiệm', verb: 'Chủ nhiệm', accountType: 'Teacher', accountLabel: 'Giáo viên',
    lacks: 'chưa có chủ nhiệm', effect: 'Đơn xin nghỉ của các lớp này nằm chờ tới khi có chủ nhiệm được gán.',
  },
];

type RespStatus = 'Assigned' | 'Upcoming' | 'Unassigned' | 'Ended';
const statusOf = (r: ResponsibilityRow): RespStatus =>
  r.staffId ? 'Assigned' : r.nextStaffName ? 'Upcoming' : r.endedStaffName ? 'Ended' : 'Unassigned';
const STATUS_OPTIONS: { value: RespStatus; label: string }[] = [
  { value: 'Assigned', label: 'Đã phân công' },
  { value: 'Upcoming', label: 'Sắp hiệu lực' },
  { value: 'Unassigned', label: 'Chưa phân công' },
  { value: 'Ended', label: 'Đã kết thúc' },
];
const dash = <span className="muted">—</span>;

/** Trạng thái một dòng trong lịch bàn giao: đã kết thúc từ hôm nay trở về trước thì quyền đã mất (BR-09). */
function handoverStatus(r: ResponsibilityHistoryRow): 'Current' | 'Upcoming' | 'Ended' {
  const today = dayjs().startOf('day');
  if (dayjs(r.startDate).isAfter(today)) return 'Upcoming';
  if (r.endDate && !dayjs(r.endDate).isAfter(today)) return 'Ended';
  return 'Current';
}

function useResponsibilities(kind: ResponsibilityKind, yearId?: number) {
  return useQuery({
    queryKey: ['ppl', 'resp', kind, kind === 'homeroom' ? yearId : null],
    queryFn: () => pplApi.responsibilities.list(kind, yearId),
    enabled: kind !== 'homeroom' || yearId !== undefined,
  });
}

/** PPL-04: trách nhiệm có khoảng hiệu lực. Chỉ Principal gán (spec 2.2). */
export function ResponsibilitiesPage() {
  const { user } = useAuth();
  const canWrite = user?.accountType === 'Principal';
  const { current } = useCurrentYear();
  const [kind, setKind] = useState<ResponsibilityKind>('campus');
  const [yearId, setYearId] = useState<number | undefined>();
  const effectiveYear = yearId ?? current?.academicYearId;

  const campus = useResponsibilities('campus');
  const department = useResponsibilities('department');
  const homeroom = useResponsibilities('homeroom', effectiveYear);
  const byKind = { campus, department, homeroom };

  return (
    <>
      <PageHeader
        title="Trách nhiệm"
      />
      <Tabs
        activeKey={kind}
        onChange={(k) => setKind(k as ResponsibilityKind)}
        items={KINDS.map((k) => {
          // Số đích chưa có người đảm nhiệm (và chưa có ai được hẹn): cần xử lý.
          const missing = byKind[k.key].data?.filter((r) => !r.staffId && !r.nextStaffName).length ?? 0;
          return {
            key: k.key,
            label: <span>{k.label}{missing > 0 && <Badge count={missing} color="#C26A0A" size="small" style={{ marginLeft: 8 }} />}</span>,
            children: (
              <KindTable
                kind={k.key} rows={byKind[k.key].data} loading={byKind[k.key].isLoading} canWrite={canWrite}
                yearId={effectiveYear} onYear={setYearId}
              />
            ),
          };
        })}
      />
    </>
  );
}

interface KindTableProps {
  kind: ResponsibilityKind;
  rows: ResponsibilityRow[] | undefined;
  loading: boolean;
  canWrite: boolean;
  yearId: number | undefined;
  onYear: (id: number | undefined) => void;
}

function KindTable({ kind, rows, loading, canWrite, yearId, onYear }: KindTableProps) {
  const meta = KINDS.find((k) => k.key === kind)!;
  const qc = useQueryClient();
  const years = useYears();
  const staff = useQuery({
    queryKey: ['ppl', 'staff-options', meta.accountType],
    queryFn: () => pplApi.staff.list({ accountType: meta.accountType, pageSize: 200 }),
  });

  const [search, setSearch] = useState('');
  const [status, setStatus] = useState<RespStatus | 'All'>('All');
  const [onlyMissing, setOnlyMissing] = useState(false);

  const [assignForm] = Form.useForm<AssignValues>();
  const [endForm] = Form.useForm<EndValues>();
  const [assigning, setAssigning] = useState<ResponsibilityRow | 'new' | null>(null);
  const [picked, setPicked] = useState<number | undefined>();
  const [ending, setEnding] = useState<ResponsibilityRow | null>(null);
  // Chủ nhiệm không kéo quá ngày cuối năm học của lớp.
  const lastEndDate = kind === 'homeroom' ? years.data?.find((y) => y.academicYearId === yearId)?.endDate : undefined;
  const [history, setHistory] = useState<ResponsibilityRow | null>(null);
  const historyData = useQuery({
    queryKey: ['ppl', 'resp-history', kind, history?.targetId],
    queryFn: () => pplApi.responsibilities.history(kind, history!.targetId),
    enabled: history !== null,
  });
  useEffect(() => { if (assigning === 'new') setPicked(undefined); }, [assigning]);

  const refresh = () => qc.invalidateQueries({ queryKey: ['ppl', 'resp'] });
  const target = assigning === 'new' ? rows?.find((r) => r.targetId === picked) : assigning;

  const assign = async (v: AssignValues) => {
    const targetId = assigning === 'new' ? v.targetId! : assigning!.targetId;
    await pplApi.responsibilities.assign({ kind, targetId, staffId: v.staffId, startDate: toDateString(v.startDate) });
    await refresh();
    message.success(target?.staffId ? 'Đã thay người đảm nhiệm.' : 'Đã gán trách nhiệm.');
  };
  const end = async (v: EndValues) => {
    await pplApi.responsibilities.end({ kind, recordId: ending!.recordId!, endDate: toDateString(v.endDate) });
    await refresh();
    message.success('Đã kết thúc trách nhiệm.');
  };
  const cancelUpcoming = (r: ResponsibilityRow) => confirmAction({
    title: 'Hủy lịch hẹn?',
    content: `${r.nextStaffName} sẽ không nhận ${meta.label.toLowerCase()} ${r.targetName} từ ${formatDate(r.nextStartDate)} nữa. Lịch hẹn chưa bắt đầu nên hủy không ảnh hưởng gì đã diễn ra.`,
    okText: 'Hủy lịch hẹn',
    danger: true,
    onOk: async () => {
      try {
        await pplApi.responsibilities.cancel({ kind, recordId: r.nextRecordId! });
        await refresh();
        message.success('Đã hủy lịch hẹn.');
      } catch (e) {
        showError(e, 'Không hủy được lịch hẹn');
      }
    },
  });

  // Đích chưa có người đảm nhiệm và chưa có ai được hẹn (4.3.34 cho lớp; tương tự cho phân hiệu và tổ chuyên môn).
  const missing = rows?.filter((r) => !r.staffId && !r.nextStaffName) ?? [];

  const term = search.trim();
  const shown = (rows ?? []).filter((r) =>
    (!onlyMissing || (!r.staffId && !r.nextStaffName))
    && (status === 'All' || statusOf(r) === status)
    && (!term || [r.targetName, r.targetCode, r.targetGroup, r.staffName, r.staffCode, r.nextStaffName, r.endedStaffName]
      .some((x) => matchesText(x, term))));

  // Mỗi Hiệu phó một phân hiệu, mỗi giáo viên một tổ trưởng, mỗi giáo viên một lớp chủ nhiệm (cùng năm học): làm mờ người đang giữ đích khác (server vẫn kiểm lại, kể cả người được hẹn).
  // Gồm cả người đã được xếp cho đích khác nhưng chưa tới ngày hiệu lực: đã phân công thì không chọn thêm.
  const ledCampus = new Map<number, string>();
  if (kind === 'campus' || kind === 'homeroom' || kind === 'department') {
    const act = kind === 'campus' ? 'phụ trách' : kind === 'department' ? 'làm tổ trưởng' : 'chủ nhiệm';
    rows?.forEach((r) => {
      if (r.targetId === target?.targetId) return;
      if (r.staffId) ledCampus.set(r.staffId, `đang ${act} ${r.targetName}`);
      if (r.nextStaffId && !ledCampus.has(r.nextStaffId)) ledCampus.set(r.nextStaffId, `đã được xếp ${act} ${r.targetName} từ ${formatDate(r.nextStartDate)}`);
    });
  }

  return (
    <>
      <FilterBar>
        <Input
          allowClear prefix={<Search size={14} />} value={search} onChange={(e) => setSearch(e.target.value)}
          placeholder={`Tìm ${meta.target.toLowerCase()}, mã hoặc người phụ trách`}
        />
        <Select value={status} onChange={setStatus} options={[{ value: 'All', label: 'Tất cả trạng thái' }, ...STATUS_OPTIONS]} />
        {kind === 'homeroom' && (
          <Select
            placeholder="Năm học" value={yearId} onChange={onYear}
            options={years.data?.map((y) => ({ value: y.academicYearId, label: y.name }))}
          />
        )}
        <div style={{ marginLeft: 'auto', display: 'flex', gap: 8 }}>
          {canWrite && <Button type="primary" icon={<Plus size={16} />} onClick={() => setAssigning('new')}>Phân công</Button>}
        </div>
      </FilterBar>

      {missing.length > 0 && (
        <InlineAlert
          type="warning"
          title={`${missing.length} ${meta.target.toLowerCase()} ${meta.lacks}: ${missing.slice(0, 5).map((r) => r.targetName).join(', ')}${missing.length > 5 ? '…' : ''}`}
          description={meta.effect}
          action={<span>Chỉ hiện {meta.target.toLowerCase()} {meta.lacks} <Switch size="small" checked={onlyMissing} onChange={setOnlyMissing} /></span>}
        />
      )}

      <Card className="table-card">
        <DataTable<ResponsibilityRow>
          rowKey="targetId" loading={loading} dataSource={shown}
          emptyText={rows?.length ? 'Không có kết quả khớp bộ lọc.' : kind === 'homeroom' ? 'Chưa có lớp nào trong năm học này.' : `Chưa có ${meta.target.toLowerCase()} nào.`}
          columns={[
            ...(kind === 'campus' ? [{ title: 'Mã', dataIndex: 'targetCode', width: 110, className: 'tabular', render: (v: string | null) => v ?? dash }] : []),
            { title: meta.target, dataIndex: 'targetName', width: 200, render: (v: string) => <strong>{v}</strong> },
            ...(kind === 'homeroom' ? [{ title: 'Phân hiệu', dataIndex: 'targetGroup', width: 150 }] : []),
            {
              title: meta.holder, key: 'holder', width: 260,
              render: (_: unknown, r: ResponsibilityRow) => {
                if (r.staffId) {
                  return (
                    <div className="stack-cell">
                      <PersonCell name={r.staffName!} sub={r.staffCode ?? undefined} />
                      {r.nextStaffName && <span className="muted">Sắp nhận: {r.nextStaffName} từ {formatDate(r.nextStartDate)}</span>}
                    </div>
                  );
                }
                if (r.nextStaffName) return <PersonCell name={r.nextStaffName} sub={`Từ ${formatDate(r.nextStartDate)}`} />;
                if (r.endedStaffName) return <PersonCell name={r.endedStaffName} sub="Đã kết thúc" muted />;
                return <span className="muted">Chưa phân công</span>;
              },
            },
            {
              title: 'Thời gian hiệu lực', key: 'period', width: 210,
              render: (_: unknown, r: ResponsibilityRow) => {
                const range = r.staffId
                  ? `${formatDate(r.startDate)} – ${r.endDate ? formatDate(r.endDate) : 'hiện tại'}`
                  : r.nextStaffName ? `Từ ${formatDate(r.nextStartDate)}`
                    : r.endedStaffName ? `Đến ${formatDate(r.endedDate)}` : null;
                if (!range) return dash;
                // Chỉ khi đích sắp đổi người mới có "Xem lịch bàn giao"; lịch sử đầy đủ mở từ cột Thao tác hoặc "Xem chi tiết".
                return (
                  <div className="stack-cell">
                    <span className="tabular">{range}</span>
                    {hasHandover(r) && <HandoverPopover row={r} verb={meta.verb} onDetail={() => setHistory(r)} />}
                  </div>
                );
              },
            },
            { title: 'Trạng thái', key: 'status', width: 150, render: (_: unknown, r: ResponsibilityRow) => <StatusBadge domain="responsibility" value={statusOf(r)} /> },
            {
              title: 'Thao tác', key: 'actions', width: 140, align: 'center', fixed: 'right',
              render: (_: unknown, r: ResponsibilityRow) => (
                <RowActions actions={[
                  {
                    key: 'assign', label: r.staffId ? 'Thay người' : 'Gán người đảm nhiệm', hidden: !canWrite,
                    icon: r.staffId ? <UserRoundCog size={16} /> : <UserPlus size={16} />,
                    onClick: () => setAssigning(r),
                  },
                  { key: 'end', label: 'Kết thúc trách nhiệm', icon: <CircleOff size={16} />, danger: true, hidden: !canWrite || !r.staffId, onClick: () => setEnding(r) },
                  { key: 'cancel', label: 'Hủy lịch hẹn', icon: <CalendarX2 size={16} />, danger: true, hidden: !canWrite || !r.nextRecordId, onClick: () => cancelUpcoming(r) },
                  { key: 'history', label: 'Lịch sử', icon: <History size={16} />, onClick: () => setHistory(r) },

                ]} />
              ),
            },
          ]}
        />
      </Card>

      <FormModal<AssignValues>
        variant="drawer" width={640}
        open={assigning !== null}
        title={assigning === 'new'
          ? `Phân công ${meta.holder.toLowerCase()}`
          : assigning?.staffId ? `Thay ${meta.holder.toLowerCase()} — ${assigning.targetName}` : `Gán ${meta.holder.toLowerCase()} — ${assigning?.targetName ?? ''}`}
        form={assignForm} onClose={() => setAssigning(null)} onSubmit={assign}
        initialValues={{ startDate: dayjs() }}
      >
        <div className="form-grid">
          {assigning === 'new' && (
            <Form.Item label={meta.target} name="targetId" style={{ gridColumn: '1 / -1' }} rules={[{ required: true, message: `Chọn ${meta.target.toLowerCase()}.` }]}>
              <Select
                showSearch filterOption={filterByLabel} placeholder={`Chọn ${meta.target.toLowerCase()}`} onChange={setPicked}
                options={rows?.map((r) => ({ value: r.targetId, label: r.targetGroup ? `${r.targetName} · ${r.targetGroup}` : r.targetName }))}
              />
            </Form.Item>
          )}
          {target?.staffId && (
            <InlineAlert
              type="info" style={{ gridColumn: '1 / -1' }}
              title={`Hiện do ${target.staffName} đảm nhiệm từ ${formatDate(target.startDate)}${timeOn(target.startedAt, target.startDate)}.`}
              description="Người mới nhận ngay hôm nay, người cũ kết thúc trách nhiệm hôm nay (ghi cả giờ); dữ liệu đã phát sinh không bị đụng tới."
            />
          )}
          <Form.Item
            label={`Cán bộ (tài khoản loại ${meta.accountLabel})`} name="staffId"
            rules={[{ required: true, message: `Chọn cán bộ có tài khoản loại ${meta.accountLabel}.` }]}
          >
            <Select
              showSearch placeholder="Chọn cán bộ"
              filterOption={filterByLabel}
              options={staff.data?.items.filter((s) => s.isActive && s.staffId !== target?.staffId)
                .map((s) => ({
                  value: s.staffId,
                  label: ledCampus.has(s.staffId)
                    ? `${s.fullName} (${s.personCode}) — ${ledCampus.get(s.staffId)}`
                    : `${s.fullName} (${s.personCode})`,
                  disabled: ledCampus.has(s.staffId),
                }))}
            />
          </Form.Item>
          <Form.Item
            label="Ngày hiệu lực" name="startDate"
            rules={[{ required: true, message: 'Chọn ngày bắt đầu hiệu lực.' }]}
          >
            <DatePicker format="DD/MM/YYYY" style={{ width: '100%' }} disabledDate={(d) => d.isBefore(dayjs(), 'day') || (!!target?.staffId && d.isAfter(dayjs(), 'day'))} />
          </Form.Item>
        </div>
      </FormModal>

      <FormModal<EndValues>
        open={ending !== null} title={`Kết thúc trách nhiệm — ${ending?.targetName ?? ''}`}
        form={endForm} onClose={() => setEnding(null)} onSubmit={end} okText="Kết thúc"
        initialValues={{ endDate: dayjs() }}
      >
        <InlineAlert
          type="warning"
          title={`${ending?.staffName ?? ''} sẽ mất quyền tương ứng từ ngày kết thúc.`}
          description={`Chọn hôm nay hoặc một ngày sau đó. Loại tài khoản không đổi. ${END_EFFECT[kind]}`}
        />
        <Form.Item label="Ngày kết thúc" name="endDate" rules={[{ required: true, message: 'Chọn ngày kết thúc.' }]}>
          <DatePicker
            format="DD/MM/YYYY" style={{ width: '100%' }}
            disabledDate={(d) => d.isBefore(dayjs(), 'day') || (!!ending?.nextStartDate && d.isAfter(dayjs(ending.nextStartDate), 'day')) || (!!lastEndDate && d.isAfter(dayjs(lastEndDate), 'day') && d.isAfter(dayjs(), 'day'))}
          />
        </Form.Item>
      </FormModal>

      <Drawer open={history !== null} onClose={() => setHistory(null)} size={560} title={`Lịch sử — ${history?.targetName ?? ''}`} closable>
        <DataTable<ResponsibilityHistoryRow>
          rowKey="recordId" loading={historyData.isLoading} dataSource={historyData.data} pagination={false}
          emptyText="Chưa có ai từng đảm nhiệm."
          columns={[
            { title: 'Người đảm nhiệm', dataIndex: 'staffName' },
            {
              title: 'Từ ngày', dataIndex: 'startDate', width: 120, className: 'tabular',
              render: (v: string, r: ResponsibilityHistoryRow) => <>{formatDate(v)}<div className="muted">{timeOn(r.assignedAt, v).trim()}</div></>,
            },
            {
              title: 'Đến ngày', dataIndex: 'endDate', width: 120, className: 'tabular',
              render: (v: string | null, r: ResponsibilityHistoryRow) => (v ? <>{formatDate(v)}{r.endedAt && <div className="muted">kết thúc trách nhiệm {formatDateTime(r.endedAt)}</div>}</> : 'Hiện tại'),
            },
            { title: 'Trạng thái', key: 'status', width: 150, render: (_: unknown, r: ResponsibilityHistoryRow) => <StatusBadge domain="handover" value={handoverStatus(r)} /> },
          ]}
        />
      </Drawer>
    </>
  );
}