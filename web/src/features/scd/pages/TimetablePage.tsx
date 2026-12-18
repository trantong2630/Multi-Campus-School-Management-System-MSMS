import { useQuery, useQueryClient } from '@tanstack/react-query';
import { Button, Card, Checkbox, Form, Modal, Radio, Select } from 'antd';
import { InlineAlert } from '@/shared/components/InlineAlert';
import { FormModal } from '@/shared/components/FormModal';
import { message } from '@/shared/lib/antdStatic';
import { Eye, FileDown, FileUp, Pencil, Plus, Rocket, Trash2 } from 'lucide-react';
import { useEffect, useState } from 'react';
import { getErrorMessage } from '@/app/apiClient';
import { useCurrentYear, useYears } from '@/features/sch/hooks/useCatalogs';
import { DataTable } from '@/shared/components/DataTable';
import { FileButton } from '@/shared/components/FileButton';
import { FilterBar } from '@/shared/components/FilterBar';
import { ImportErrorPanel } from '@/shared/components/ImportErrorPanel';
import { PageHeader } from '@/shared/components/PageHeader';
import { RowActions } from '@/shared/components/RowActions';
import { StatusBadge } from '@/shared/components/StatusBadge';
import { blobErrorMessage, downloadFile } from '@/shared/lib/download';
import { confirmAction, showError } from '@/shared/lib/feedback';
import { formatDateTime } from '@/shared/lib/format';
import dayjs from 'dayjs';
import { scdApi } from '../api';
import { DraftEditorModal } from '../components/DraftEditorModal';
import { PublishPreviewModal } from '../components/PublishPreviewModal';
import { TimetableGrid } from '../components/TimetableGrid';
import type { TimetableImportResult, TimetableVersion } from '../types';
import { useAuth } from '@/app/AuthProvider';
import { useScdCampus } from '../useScdCampus';

/** SCD-01: tải mẫu → sửa → tải lên → sửa bản Nháp trên lưới → Phát hành. Mỗi phiên bản là hồ sơ của một lần import, đọc lại được như lịch sử. */
export function TimetablePage() {
  const qc = useQueryClient();
  // Hiệu trưởng chỉ xem (UC32); import, sửa nháp và phát hành là việc của Hiệu phó.
  const canManage = useAuth().user?.accountType === 'VicePrincipal';
  const { campuses, effective: effectiveCampus, select: campusSelect, head: campusHead } = useScdCampus();
  const years = useYears();
  const { current } = useCurrentYear();

  const [yearId, setYearId] = useState<number | undefined>();
  const [semesterId, setSemesterId] = useState<number | undefined>();

  const effectiveYearId = yearId ?? current?.academicYearId;
  const year = years.data?.find((y) => y.academicYearId === effectiveYearId);
  const defaultSemester = year?.semesters.find((s) => dayjs().isAfter(dayjs(s.startDate).subtract(1, 'day')) && dayjs().isBefore(dayjs(s.endDate).add(1, 'day')))
    ?? year?.semesters[0];
  const effectiveSemester = year?.semesters.some((s) => s.semesterId === semesterId) ? semesterId : defaultSemester?.semesterId;

  useEffect(() => { setSemesterId(undefined); }, [yearId]);

  const ready = effectiveCampus !== undefined && effectiveSemester !== undefined;
  const versions = useQuery({
    queryKey: ['scd', 'versions', effectiveCampus, effectiveSemester],
    queryFn: () => scdApi.versions(effectiveCampus!, effectiveSemester!),
    enabled: ready,
  });

  const [uploading, setUploading] = useState(false);
  const [rejected, setRejected] = useState<TimetableImportResult | null>(null);
  const [gridOf, setGridOf] = useState<TimetableVersion | null>(null);
  const [previewId, setPreviewId] = useState<number | null>(null);
  const [draftOf, setDraftOf] = useState<TimetableVersion | null>(null);
  const [creating, setCreating] = useState(false);
  const [createForm] = Form.useForm<{ classIds: number[]; source: 'blank' | 'published' }>();
  const draftClasses = useQuery({
    queryKey: ['scd', 'draftClasses', effectiveCampus, effectiveSemester],
    queryFn: () => scdApi.draftClasses(effectiveCampus!, effectiveSemester!),
    enabled: creating && ready,
  });
  const allClassIds = draftClasses.data?.map((c) => c.classId) ?? [];
  const pickedCount = (Form.useWatch('classIds', createForm) ?? []).length;

  // Tạo bản Nháp thủ công (không qua file) rồi mở ngay lưới sửa bản Nháp để xếp tiết.
  const createDraft = async (v: { classIds: number[]; source: 'blank' | 'published' }) => {
    const res = await scdApi.createDraft({
      campusId: effectiveCampus!, semesterId: effectiveSemester!, classIds: v.classIds, copyPublished: v.source === 'published',
    });
    await qc.invalidateQueries({ queryKey: ['scd', 'versions'] });
    message.success(`Đã tạo bản Nháp #${res.versionId}${res.entryCount > 0 ? ` (${res.entryCount} ô chép từ thời khóa biểu đang chạy)` : ''}. Xếp tiết trên lưới rồi Phát hành.`);
    const created = await scdApi.versions(effectiveCampus!, effectiveSemester!);
    setDraftOf(created.find((x) => x.versionId === res.versionId) ?? null);
  };
  const grid =useQuery({ queryKey: ['scd', 'grid', gridOf?.versionId], queryFn: () => scdApi.versionGrid(gridOf!.versionId), enabled: gridOf !== null });

  const template = async () => {
    try {
      await downloadFile('/scd/timetable/template', { campusId: effectiveCampus, semesterId: effectiveSemester });
    } catch (e) {
      showError(await blobErrorMessage(e) ?? getErrorMessage(e), 'Không tải được file mẫu');
    }
  };

  const upload = async (file: File) => {
    setUploading(true);
    setRejected(null);
    try {
      const res = await scdApi.import(file);
      if (res.accepted) {
        await qc.invalidateQueries({ queryKey: ['scd', 'versions'] });
        message.success(`File hợp lệ, đã lưu thành phiên bản Nháp (${res.entryCount} ô). Sửa trên lưới rồi Phát hành.`);
        const created = await scdApi.versions(effectiveCampus!, effectiveSemester!);
        setDraftOf(created.find((v) => v.versionId === res.versionId) ?? null);
      } else {
        setRejected(res);
      }
    } catch (e) {
      showError(e, 'Không tải lên được');
    } finally {
      setUploading(false);
    }
  };

  const removeDraft = (v: TimetableVersion) => confirmAction({
    title: `Xóa bản Nháp #${v.versionId}?`,
    content: `${v.entryCount} ô của bản Nháp này sẽ bị xóa hẳn, không khôi phục được. Lịch dạy đang chạy không bị ảnh hưởng.`,
    okText: 'Xóa bản Nháp',
    danger: true,
    onOk: async () => {
      try {
        await scdApi.deleteDraft(v.versionId);
        await qc.invalidateQueries({ queryKey: ['scd', 'versions'] });
        message.success(`Đã xóa bản Nháp #${v.versionId}.`);
      } catch (e) {
        showError(e, 'Không xóa được bản Nháp');
      }
    },
  });

  const noCampus = campuses.isSuccess && campuses.data.length === 0;

  return (
    <>
      <PageHeader
        title="Thời khóa biểu"
        extra={canManage && (
          <>
            <Button icon={<Plus size={16} />} disabled={!ready} onClick={() => setCreating(true)}>Tạo thủ công</Button>
            <Button icon={<FileDown size={16} />} disabled={!ready} onClick={template}>Tải file mẫu</Button>
            <FileButton type="primary" icon={<FileUp size={16} />} disabled={!ready} loading={uploading} onFile={upload}>Nhập từ Excel</FileButton>
          </>
        )}
      />
      {campusHead}

      {noCampus && canManage && (
        <InlineAlert
          type="warning" title="Chưa có phân hiệu nào để thao tác"
          description="Hiệu phó cần được hiệu trưởng gán phụ trách phân hiệu ở Hồ sơ → Trách nhiệm trước khi nhập thời khóa biểu từ Excel."
        />
      )}

      <FilterBar>
        {campusSelect}
        <Select
          placeholder="Năm học" value={effectiveYearId} onChange={setYearId}
          options={years.data?.map((y) => ({ value: y.academicYearId, label: `Năm học ${y.name}` }))}
        />
        <Select
          placeholder="Học kỳ" value={effectiveSemester} onChange={setSemesterId}
          notFoundContent="Năm học này chưa khai học kỳ"
          options={year?.semesters.map((s) => ({ value: s.semesterId, label: s.name }))}
        />
      </FilterBar>

      {rejected && (
        <Card style={{ marginBottom: 16 }}>
          <ImportErrorPanel errors={rejected.errors} totalErrors={rejected.totalErrors} />
        </Card>
      )}

      <Card className="table-card">
        <DataTable<TimetableVersion>
          rowKey="versionId" loading={versions.isLoading || campuses.isLoading || years.isLoading} dataSource={ready ? versions.data : []}
          emptyText={ready ? 'Chưa có phiên bản nào. Tải file mẫu, điền rồi tải lên, hoặc bấm Tạo thủ công để xếp tiết ngay trên lưới.' : 'Chọn phân hiệu và học kỳ để xem các phiên bản.'}
          columns={[
            { title: 'Phiên bản', dataIndex: 'versionId', width: 90, className: 'tabular', render: (v: number) => `#${v}` },
            { title: 'Trạng thái', dataIndex: 'status', width: 140, align: 'center', render: (v: string) => <StatusBadge domain="timetableVersion" value={v} /> },
            { title: 'File', dataIndex: 'sourceFileName', render: (v: string | null) => v ?? <span className="muted">Tạo thủ công</span> },
            { title: 'Số ô', dataIndex: 'entryCount', width: 80, align: 'right', className: 'tabular' },
            { title: 'Nhập lúc', dataIndex: 'importedAt', width: 150, className: 'tabular', render: (v: string) => formatDateTime(v) },
            { title: 'Người nhập', dataIndex: 'importedByName', width: 150, render: (v: string | null) => v ?? '—' },
            { title: 'Phát hành lúc', dataIndex: 'publishedAt', width: 150, className: 'tabular', render: (v: string | null) => formatDateTime(v) },
            { title: 'Xóa / tạo', key: 'counts', width: 110, align: 'right', className: 'tabular', render: (_: unknown, v: TimetableVersion) => v.status === 'Published' ? `${v.deletedSessionCount} / ${v.createdSessionCount}` : '—' },
            {
              title: 'Thao tác', key: 'actions', width: 140, align: 'center', fixed: 'right',
              render: (_: unknown, v: TimetableVersion) => (
                <RowActions actions={[
                  { key: 'grid', label: 'Xem lưới', icon: <Eye size={16} />, hidden: v.status === 'Draft', onClick: () => setGridOf(v) },
                  { key: 'edit', label: 'Sửa bản Nháp', icon: <Pencil size={16} />, hidden: v.status !== 'Draft' || !canManage, onClick: () => setDraftOf(v) },
                  { key: 'publish', label: 'Xem trước và phát hành', icon: <Rocket size={16} />, hidden: v.status !== 'Draft' || !canManage, onClick: () => setPreviewId(v.versionId) },
                  { key: 'delete', label: 'Xóa bản Nháp', icon: <Trash2 size={16} />, danger: true, hidden: v.status !== 'Draft' || !canManage, onClick: () => removeDraft(v) },
                ]} />
              ),
            },
          ]}
        />
      </Card>

      <PublishPreviewModal versionId={previewId} onClose={() => setPreviewId(null)} />
      <DraftEditorModal version={draftOf} onClose={() => setDraftOf(null)} />

      <FormModal
        open={creating} form={createForm} onClose={() => setCreating(false)} onSubmit={createDraft} width={560}
        title="Tạo thời khóa biểu thủ công" okText="Tạo bản Nháp"
        initialValues={{ classIds: [], source: 'published' }}
      >
        <p className="muted" style={{ marginTop: 0 }}>
          Tạo bản Nháp không cần file Excel, rồi xếp tiết trên lưới (thêm tiết, kéo thả, đổi giáo viên). Lớp được chọn sẽ bị ghi đè khi Phát hành; lớp không chọn giữ nguyên lịch.
        </p>
        <Form.Item label="Lớp" required>
          {allClassIds.length > 0 && (
            <div style={{ marginBottom: 8 }}>
              <Checkbox
                checked={pickedCount === allClassIds.length}
                indeterminate={pickedCount > 0 && pickedCount < allClassIds.length}
                onChange={(e) => createForm.setFieldValue('classIds', e.target.checked ? allClassIds : [])}
              >
                Chọn tất cả ({allClassIds.length} lớp)
              </Checkbox>
            </div>
          )}
          <Form.Item noStyle name="classIds" rules={[{ required: true, type: 'array', min: 1, message: 'Chọn ít nhất một lớp' }]}>
            <Checkbox.Group options={draftClasses.data?.map((c) => ({ value: c.classId, label: c.name })) ?? []} />
          </Form.Item>
        </Form.Item>
        {draftClasses.isSuccess && draftClasses.data.length === 0 && (
          <InlineAlert type="warning" title="Phân hiệu chưa có lớp nào đang hoạt động trong năm học này." />
        )}
        <Form.Item name="source" label="Bắt đầu từ">
          <Radio.Group options={[
            { value: 'published', label: 'Thời khóa biểu đang chạy của các lớp (sửa vài tiết)' },
            { value: 'blank', label: 'Lưới trống (xếp từ đầu)' },
          ]} />
        </Form.Item>
      </FormModal>

      <Modal
        open={gridOf !== null} width={1100} onCancel={() => setGridOf(null)} mask={{ closable: false }}
        title={gridOf ? `Phiên bản #${gridOf.versionId} — ${gridOf.campusName}, ${gridOf.semesterName}` : ''}
        footer={<Button onClick={() => setGridOf(null)}>Đóng</Button>}
      >
        {grid.isLoading && <DataTable<object> rowKey="x" loading dataSource={[]} columns={[]} />}
        {grid.data && <TimetableGrid grid={grid.data} />}
      </Modal>
    </>
  );
}
