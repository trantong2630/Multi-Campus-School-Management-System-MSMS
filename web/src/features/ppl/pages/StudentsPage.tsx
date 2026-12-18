import { useQuery, useQueryClient } from '@tanstack/react-query';
import { Button, Card, DatePicker, Form, Input, InputNumber, Select } from 'antd';
import { message } from '@/shared/lib/antdStatic';
import type { Dayjs } from 'dayjs';
import dayjs from 'dayjs';
import { FileDown, GraduationCap, LogOut, Pencil, Plus, Upload, UserRoundCog } from 'lucide-react';
import { useState } from 'react';
import { useSearchParams } from 'react-router-dom';
import { useAuth } from '@/app/AuthProvider';
import { schApi } from '@/features/sch/api';
import { GRADE_FILTER_OPTIONS, useCampuses, useCurrentYear, useDefaultCampusId, useYears } from '@/features/sch/hooks/useCatalogs';
import { DataTable } from '@/shared/components/DataTable';
import { FilterBar } from '@/shared/components/FilterBar';
import { FormModal } from '@/shared/components/FormModal';
import { PageHeader } from '@/shared/components/PageHeader';
import { PersonCell } from '@/shared/components/PersonCell';
import { RowActions } from '@/shared/components/RowActions';
import { StatusBadge } from '@/shared/components/StatusBadge';
import { blobErrorMessage, downloadFile } from '@/shared/lib/download';
import { confirmAction, showError } from '@/shared/lib/feedback';
import { formatDate, toDateString } from '@/shared/lib/format';
import { pplApi } from '../api';
import { ChangeGuardianModal } from '../components/ChangeGuardianModal';
import { StudentImportModal } from '../components/StudentImportModal';
import type { Student } from '../types';
import { filterByLabel } from '@/shared/lib/search';

interface FormValues {
  fullName: string;
  dateOfBirth: Dayjs;
  nationalId?: string;
  gender?: string;
  phoneNumber?: string;
  address?: string;
  note?: string;
  /** Khối: lọc ô Lớp; chưa chọn lớp thì là khối học sinh chờ Hiệu phó xếp lớp. */
  gradeLevel?: number;
  /** Chỉ khi thêm mới: có lớp thì ghi danh luôn (năm học hiện hành). */
  classId?: number;
  /** Phân hiệu chờ xếp lớp, bắt buộc khi chưa chọn lớp. */
  pendingCampusId?: number;
  entranceScore?: number;
}

const PAGE_SIZE = 20;
const GENDERS = [{ value: 'Male', label: 'Nam' }, { value: 'Female', label: 'Nữ' }, { value: 'Other', label: 'Khác' }];
const STATUSES = [
  { value: 'Studying', label: 'Đang học' },
  { value: 'Waiting', label: 'Chờ xếp lớp' },
  { value: 'Transferred', label: 'Đã chuyển trường' },
  { value: 'Graduated', label: 'Đã tốt nghiệp' },
];
const dash = <span className="muted">—</span>;

/** PPL-02: danh bạ học sinh (4.3.12–4.3.16). Nhân viên hành chính, Hiệu trưởng và Hiệu phó (phân hiệu mình) tạo, sửa, import; quản trị trường chỉ xem. Học sinh chưa có lớp chờ Hiệu phó xếp lớp. Bấm tên mở Hồ sơ học sinh. */
export function StudentsPage() {
  const { user } = useAuth();
  const canWrite = ['OfficeStaff', 'Principal', 'VicePrincipal'].includes(user?.accountType ?? '');
  const qc = useQueryClient();
  const campuses = useCampuses();
  const years = useYears();
  const { current } = useCurrentYear();

  const [search, setSearch] = useState('');
  // Bộ lọc mở sẵn năm hiện hành, phân hiệu chính, Khối 6 để không phải tải học sinh của mọi năm.
  // undefined = chưa đụng tới (dùng mặc định), null = người dùng đã xóa ô lọc.
  const [yearPick, setYearPick] = useState<number | null>();
  // ?campusId=… khi mở từ bảng phân hiệu ở trang Thông tin trường; khi đó bỏ lọc khối để thấy cả phân hiệu.
  const [searchParams] = useSearchParams();
  const linkedCampus = Number(searchParams.get('campusId')) || undefined;
  const [campusPick, setCampusPick] = useState<number | null | undefined>(linkedCampus);
  const [gradeLevel, setGradeLevel] = useState<number | undefined>(linkedCampus ? undefined : 6);
  const [classId, setClassId] = useState<number | undefined>();
  const [status, setStatus] = useState<string | undefined>();
  const [page, setPage] = useState(1);

  const defaultCampusId = useDefaultCampusId(user?.accountType === 'VicePrincipal' ? user.scope?.ledCampusIds : null);
  const yearId = yearPick === undefined ? current?.academicYearId : yearPick ?? undefined;
  const campusId = campusPick === undefined ? defaultCampusId : campusPick ?? undefined;
  // Xóa ô năm học thì lọc theo lớp đang học hôm nay; danh sách lớp để chọn vẫn lấy năm hiện hành.
  const classYearId = yearId ?? current?.academicYearId;
  const classes = useQuery({
    queryKey: ['sch', 'classes', { campusId, yearId: classYearId }],
    queryFn: () => schApi.classes.list({ campusId, yearId: classYearId }),
    enabled: classYearId !== undefined,
  });
  const classOptions = classes.data?.filter((c) => gradeLevel === undefined || c.gradeLevel === gradeLevel);
  // Chờ có năm hiện hành và phân hiệu mặc định rồi mới tải, tránh tải hai lần.
  const defaultsReady = (yearPick !== undefined || !years.isLoading) && (campusPick !== undefined || !campuses.isLoading);

  const filters = { search: search || undefined, yearId, campusId, classId, gradeLevel, status };
  const students = useQuery({
    queryKey: ['ppl', 'students', filters, page],
    queryFn: () => pplApi.students.list({ ...filters, page, pageSize: PAGE_SIZE }),
    placeholderData: (prev) => prev,
    enabled: defaultsReady,
  });

  const [form] = Form.useForm<FormValues>();
  const [editing, setEditing] = useState<Student | 'new' | null>(null);
  const [importOpen, setImportOpen] = useState(false);
  const [guardianOf, setGuardianOf] = useState<Student | null>(null);
  const [selected, setSelected] = useState<number[]>([]);

  // 4.3.19–4.3.20: cùng một thao tác cho một hoặc nhiều học sinh; lỗi thì không em nào bị đổi.
  const leave = (reason: 'SchoolTransfer' | 'Graduated') => {
    const graduating = reason === 'Graduated';
    confirmAction({
      title: `${graduating ? 'Cho tốt nghiệp' : 'Chuyển trường cho'} ${selected.length} học sinh?`,
      content: 'Hệ thống cho học sinh rời lớp đang học (nếu có), đổi trạng thái hồ sơ và khóa tài khoản học sinh trong cùng thao tác. '
        + (graduating ? 'Chỉ áp dụng cho học sinh khối cuối cấp.' : 'Không hoàn tác từ màn hình này.'),
      okText: graduating ? 'Tốt nghiệp' : 'Chuyển trường', danger: !graduating,
      onOk: async () => {
        try {
          await pplApi.students.leave(selected, reason);
          setSelected([]);
          await refresh();
          message.success(graduating ? 'Đã cho tốt nghiệp.' : 'Đã chuyển trường.');
        } catch (e) { showError(e); }
      },
    });
  };

  const refresh = () => qc.invalidateQueries({ queryKey: ['ppl', 'students'] });
  const reset = () => setPage(1);

  // Lớp để chọn khi thêm học sinh: lớp đang hoạt động của năm học hiện hành, mọi phân hiệu; lọc theo khối đã chọn trong form.
  const formGrade = Form.useWatch('gradeLevel', form);
  const formClass = Form.useWatch('classId', form);
  // Học sinh chưa có lớp (thêm mới không chọn lớp, hoặc đang chờ xếp lớp) phải có khối và phân hiệu chờ xếp lớp.
  const isWaiting = editing === 'new' ? formClass === undefined : !!editing && editing.pendingGradeLevel !== null;
  const currentClasses = useQuery({
    queryKey: ['sch', 'classes', { yearId: current?.academicYearId }],
    queryFn: () => schApi.classes.list({ yearId: current?.academicYearId }),
    enabled: editing === 'new' && current !== undefined,
  });
  const formClassOptions = (currentClasses.data ?? [])
    .filter((c) => c.isActive && (formGrade === undefined || c.gradeLevel === formGrade))
    .sort((a, b) => a.gradeLevel - b.gradeLevel || a.campusName.localeCompare(b.campusName) || a.name.localeCompare(b.name))
    .map((c) => ({ value: c.classId, label: `${c.name} · ${c.campusName} · ${c.studentCount} HS` }));

  const save = async (v: FormValues) => {
    const { gradeLevel, classId, pendingCampusId, ...rest } = v;
    const body = {
      ...rest, dateOfBirth: toDateString(v.dateOfBirth),
      pendingGradeLevel: isWaiting ? gradeLevel : undefined, pendingCampusId: isWaiting ? pendingCampusId : undefined,
    };
    if (editing === 'new') await pplApi.students.create({ ...body, classId });
    else if (editing) await pplApi.students.update(editing.studentId, body);
    await refresh();
    // Sĩ số lớp và thống kê phân hiệu đổi theo khi vừa xếp lớp.
    if (classId) void qc.invalidateQueries({ queryKey: ['sch'] });
    message.success(editing === 'new' && classId ? 'Đã thêm học sinh và xếp vào lớp.' : 'Đã lưu hồ sơ học sinh.');
  };

  const template = async () => {
    try { await downloadFile('/ppl/students/import-template', { yearId, campusId }); }
    catch (e) { message.error(await blobErrorMessage(e) ?? 'Không tải được file mẫu.'); }
  };

  return (
    <>
      <PageHeader
        title="Học sinh"
        extra={canWrite && (
          <>
            <Button icon={<FileDown size={16} />} onClick={template}>Tải file mẫu</Button>
            <Button icon={<Upload size={16} />} onClick={() => setImportOpen(true)}>Nhập từ Excel</Button>
            <Button type="primary" icon={<Plus size={16} />} onClick={() => setEditing('new')}>Thêm học sinh</Button>
          </>
        )}
      />
      <FilterBar>
        <Input.Search
          allowClear placeholder="Tên hoặc mã hồ sơ" enterButton="Tìm kiếm"
          onSearch={(v) => { setSearch(v); reset(); }}
        />
        <Select allowClear placeholder="Mọi năm học" value={yearId} onChange={(v) => { setYearPick(v ?? null); setClassId(undefined); reset(); }}
          options={years.data?.map((y) => ({ value: y.academicYearId, label: y.name }))} />
        <Select allowClear placeholder="Mọi phân hiệu" value={campusId} onChange={(v) => { setCampusPick(v ?? null); setClassId(undefined); reset(); }}
          options={campuses.data?.map((c) => ({ value: c.campusId, label: c.name }))} />
        <Select allowClear placeholder="Mọi khối" value={gradeLevel} onChange={(v) => { setGradeLevel(v); setClassId(undefined); reset(); }}
          options={GRADE_FILTER_OPTIONS} />
        {status !== 'Waiting' && (
          <Select allowClear showSearch filterOption={filterByLabel} placeholder="Lớp" value={classId} onChange={(v) => { setClassId(v); reset(); }}
            disabled={classYearId === undefined}
            options={classOptions?.map((c) => ({ value: c.classId, label: `${c.name} · ${c.campusName}` }))} />
        )}
        <Select allowClear placeholder="Trạng thái" value={status}
          onChange={(v) => { setStatus(v); if (v === 'Waiting') setClassId(undefined); reset(); }} options={STATUSES} />
      </FilterBar>

      <Card className="table-card">
        <DataTable<Student>
          rowKey="studentId" loading={students.isLoading || !defaultsReady} dataSource={students.data?.items}
          emptyText="Không có học sinh nào khớp bộ lọc."
          pagination={{ current: page, pageSize: PAGE_SIZE, total: students.data?.total, onChange: setPage }}
          rowSelection={canWrite ? {
            selectedRowKeys: selected,
            onChange: (keys) => setSelected(keys as number[]),
            getCheckboxProps: (s) => ({ disabled: s.status !== 'Studying' }),
          } : undefined}
          columns={[
            { title: 'Mã hồ sơ', dataIndex: 'personCode', width: 110, className: 'tabular' },
            { title: 'Họ và tên', dataIndex: 'fullName', width: 210, render: (v: string, s: Student) => <PersonCell name={v} muted={s.status !== 'Studying'} to={`/ppl/students/${s.studentId}`} /> },
            { title: 'Ngày sinh', dataIndex: 'dateOfBirth', width: 104, className: 'tabular', render: (v: string | null) => formatDate(v) },
            { title: 'Giới tính', dataIndex: 'gender', width: 90, render: (v: string | null) => GENDERS.find((g) => g.value === v)?.label ?? '—' },
            { title: 'Số định danh', dataIndex: 'nationalId', width: 120, className: 'tabular' },
            {
              title: 'Lớp', dataIndex: 'className', width: 130,
              render: (v: string | null, s: Student) => v ?? (s.pendingGradeLevel ? <span className="text-warn">Chờ xếp lớp {s.pendingGradeLevel}</span>
                // Có phân hiệu mà không có lớp: đã rời lớp trong năm này và chưa được xếp lại.
                : s.campusId && s.status === 'Studying' ? <span className="text-warn">Chưa xếp lớp</span> : dash),
            },
            { title: 'Phân hiệu', key: 'campus', width: 120, render: (_: unknown, s: Student) => s.campusName ?? s.pendingCampusName ?? dash },
            { title: 'Điểm khảo sát', dataIndex: 'entranceScore', width: 110, align: 'right', className: 'tabular', render: (v: number | null) => v ?? dash },
            {
              title: 'Phụ huynh đại diện', key: 'guardian', width: 170,
              render: (_: unknown, s: Student) => s.guardianName
                ? <div className="stack-cell"><span>{s.guardianName}</span><span className="muted tabular">{s.guardianPhone}</span></div>
                : dash,
            },
            { title: 'Trạng thái', dataIndex: 'status', width: 140, render: (v: string) => <StatusBadge domain="student" value={v} /> },
            ...(canWrite ? [{
              title: 'Thao tác', key: 'actions', width: 80, align: 'center' as const, fixed: 'right' as const,
              render: (_: unknown, s: Student) => (
                <RowActions actions={[
                  { key: 'edit', label: 'Sửa', icon: <Pencil size={16} />, onClick: () => setEditing(s) },
                  { key: 'guardian', label: 'Đổi phụ huynh đại diện', icon: <UserRoundCog size={16} />, onClick: () => setGuardianOf(s) },
                ]} />
              ),
            }] : []),
          ]}
        />
      </Card>

      {selected.length > 0 && (
        <div className="floating-bar">
          <span>Đã chọn <strong>{selected.length}</strong> học sinh đang học</span>
          <Button onClick={() => setSelected([])}>Bỏ chọn</Button>
          <Button danger icon={<LogOut size={16} />} onClick={() => leave('SchoolTransfer')}>Chuyển trường</Button>
          <Button type="primary" icon={<GraduationCap size={16} />} onClick={() => leave('Graduated')}>Tốt nghiệp</Button>
        </div>
      )}

      <FormModal<FormValues>
        open={editing !== null} title={editing === 'new' ? 'Thêm học sinh' : 'Sửa hồ sơ học sinh'} width={640} variant="drawer"
        form={form} onClose={() => setEditing(null)} onSubmit={save}
        initialValues={editing && editing !== 'new'
          ? {
            ...editing, nationalId: editing.nationalId, dateOfBirth: editing.dateOfBirth ? dayjs(editing.dateOfBirth) : undefined,
            gender: editing.gender ?? undefined, phoneNumber: editing.phoneNumber ?? undefined, address: editing.address ?? undefined,
            note: editing.note ?? undefined, gradeLevel: editing.pendingGradeLevel ?? undefined,
            pendingCampusId: editing.pendingCampusId ?? undefined, entranceScore: editing.entranceScore ?? undefined,
          } as Partial<FormValues>
          : { gradeLevel }}
      >
        <div className="form-grid">
          <Form.Item label="Họ và tên" name="fullName" rules={[{ required: true, whitespace: true, message: 'Nhập họ và tên đầy đủ.' }]}>
            <Input maxLength={150} />
          </Form.Item>
          <Form.Item label="Ngày sinh" name="dateOfBirth" rules={[{ required: true, message: 'Chọn ngày sinh.' }]}>
            <DatePicker
              format="DD/MM/YYYY" style={{ width: '100%' }} defaultPickerValue={dayjs().subtract(12, 'year')}
              // Học sinh từ 5 đến 25 tuổi tính đến hôm nay (server kiểm lại).
              disabledDate={(d) => d.isAfter(dayjs().subtract(5, 'year'), 'day') || !d.isAfter(dayjs().subtract(26, 'year'), 'day')}
            />
          </Form.Item>
          <Form.Item label="Số định danh cá nhân" name="nationalId"
            rules={editing === 'new' ? [{ required: true, message: 'Nhập số định danh cá nhân.' }, { pattern: /^\d{12}$/, message: 'Số định danh gồm đúng 12 chữ số.' }] : []}>
            <Input maxLength={12} inputMode="numeric" disabled={editing !== 'new'} />
          </Form.Item>
          <Form.Item label="Giới tính" name="gender"><Select allowClear options={GENDERS} /></Form.Item>
          <Form.Item label="Số điện thoại" name="phoneNumber" rules={[{ pattern: /^0[35789]\d{8}$/, message: 'Số điện thoại di động phải gồm đúng 10 chữ số, đầu số 03, 05, 07, 08 hoặc 09.' }]}><Input maxLength={10} inputMode="tel" /></Form.Item>
          <Form.Item label="Địa chỉ" name="address"><Input maxLength={255} /></Form.Item>
          <Form.Item label="Ghi chú" name="note"><Input.TextArea rows={3} maxLength={255} /></Form.Item>
          <Form.Item label="Điểm khảo sát đầu vào" name="entranceScore" extra="Không bắt buộc; Hiệu phó tham khảo khi chia lớp.">
            <InputNumber min={0} max={30} step={0.25} precision={2} style={{ width: '100%' }} />
          </Form.Item>
          {(editing === 'new' || isWaiting) && (
            <Form.Item
              label="Khối" name="gradeLevel"
              rules={isWaiting ? [{ required: true, message: 'Chọn khối của học sinh.' }] : []}
            >
              <Select allowClear={editing === 'new'} placeholder={editing === 'new' ? 'Mọi khối' : 'Chọn khối'} options={GRADE_FILTER_OPTIONS} onChange={() => form.setFieldValue('classId', undefined)} />
            </Form.Item>
          )}
          {isWaiting && (
            <Form.Item label="Phân hiệu chờ xếp lớp" name="pendingCampusId" rules={[{ required: true, message: 'Chọn phân hiệu để Hiệu phó xếp lớp.' }]}>
              <Select options={campuses.data?.map((c) => ({ value: c.campusId, label: c.name }))} />
            </Form.Item>
          )}
          {editing === 'new' && (
            <>
              <Form.Item label={`Lớp${current ? ` (năm học ${current.name})` : ''}`} name="classId">
                <Select
                  allowClear showSearch filterOption={filterByLabel} placeholder="Để trống: chờ Hiệu phó xếp lớp"
                  loading={currentClasses.isLoading} options={formClassOptions}
                  notFoundContent={formGrade ? `Chưa có lớp khối ${formGrade} trong năm học này.` : 'Chưa có lớp nào trong năm học này.'}
                />
              </Form.Item>
            </>
          )}
        </div>
      </FormModal>

      <ChangeGuardianModal student={guardianOf} onClose={() => setGuardianOf(null)} />
      <StudentImportModal open={importOpen} onClose={() => setImportOpen(false)} yearId={yearId} campusId={campusId} />
    </>
  );
}