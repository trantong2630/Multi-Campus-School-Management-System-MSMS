import { useQuery } from '@tanstack/react-query';
import { Button, Card, Select, Steps } from 'antd';
import { FileDown, FileUp } from 'lucide-react';
import { useMemo, useState } from 'react';
import { getErrorMessage } from '@/app/apiClient';
import { schApi } from '@/features/sch/api';
import { FileButton } from '@/shared/components/FileButton';
import { FilterBar } from '@/shared/components/FilterBar';
import { ImportErrorPanel } from '@/shared/components/ImportErrorPanel';
import { InlineAlert } from '@/shared/components/InlineAlert';
import { PageHeader } from '@/shared/components/PageHeader';
import { message } from '@/shared/lib/antdStatic';
import { blobErrorMessage, downloadFile } from '@/shared/lib/download';
import { formatDate } from '@/shared/lib/format';
import { grdApi } from '../api';
import { PeriodBar } from '../components/PeriodBar';
import type { FinalScoreImportResult } from '../types';
import { usePeriod } from '../usePeriod';

/**
 * Nhập điểm cuối kỳ (BR-30): nhân viên hành chính nhận bài thi đã chấm, tải file mẫu của một khối × một môn, điền điểm rồi tải lên.
 * Có một dòng sai là không ghi gì (như mọi import). Môn nhận xét do giáo viên nhập trong sổ điểm nên không có trong màn này.
 */
export function FinalScoresPage() {
  const period = usePeriod();
  const [grade, setGrade] = useState<number>();
  const [subjectId, setSubjectId] = useState<number>();
  const [uploading, setUploading] = useState(false);
  const [result, setResult] = useState<FinalScoreImportResult | null>(null);
  const [error, setError] = useState<string | null>(null);

  const subjects = useQuery({ queryKey: ['sch', 'subjects'], queryFn: () => schApi.subjects.list() });
  const scored = useMemo(() => (subjects.data ?? []).filter((s) => s.isActive && s.assessmentType === 'Score'), [subjects.data]);
  const semester = period.semester;
  const ready = !!semester && !!grade && !!subjectId;

  const template = async () => {
    try { await downloadFile('/grd/final-scores/template', { semesterId: semester!.semesterId, gradeLevel: grade, subjectId }); }
    catch (e) { message.error(await blobErrorMessage(e) ?? 'Không tải được file mẫu.'); }
  };

  const upload = async (file: File) => {
    setUploading(true);
    setResult(null);
    setError(null);
    try {
      const res = await grdApi.importFinal(file);
      setResult(res);
      if (res.accepted) message.success(`Đã ghi điểm cuối kỳ cho ${res.updated} học sinh.`);
    } catch (e) {
      setError(getErrorMessage(e));
    } finally {
      setUploading(false);
    }
  };

  return (
    <>
      <PageHeader title="Nhập điểm cuối kỳ" />
      <FilterBar>
        <PeriodBar period={period} />
        <Select placeholder="Khối" style={{ width: 110 }} value={grade} onChange={setGrade} options={[6, 7, 8, 9].map((g) => ({ value: g, label: `Khối ${g}` }))} />
        <Select
          showSearch placeholder="Môn học" style={{ minWidth: 220 }} value={subjectId} onChange={setSubjectId} optionFilterProp="label" loading={subjects.isLoading}
          options={scored.map((s) => ({ value: s.subjectId, label: s.name }))}
        />
      </FilterBar>
      {semester && (
        <p className="muted">
          Hạn nhập điểm {semester.name}: {formatDate(semester.gradeEntryFrom ?? semester.startDate)} – {formatDate(semester.gradeEntryUntil ?? semester.endDate)}
          {' '}(đặt ở màn Năm học & Học kỳ).
        </p>
      )}
      <Card>
        <Steps
          direction="vertical" size="small" current={result?.accepted ? 2 : ready ? 1 : 0}
          items={[
            { title: 'Chọn học kỳ, khối và môn', description: 'Mỗi file là một khối và một môn; mọi lớp của khối nằm cùng file.' },
            {
              title: 'Tải file mẫu, điền điểm cuối kỳ',
              description: (
                <Button icon={<FileDown size={16} />} disabled={!ready} onClick={template}>Tải file mẫu</Button>
              ),
            },
            {
              title: 'Tải file đã điền lên',
              description: (
                <FileButton type="primary" icon={<FileUp size={16} />} loading={uploading} disabled={!ready} onFile={upload}>Tải lên</FileButton>
              ),
            },
          ]}
        />
      </Card>
      {error && <InlineAlert type="error" title={error} />}
      {result?.accepted && (
        <InlineAlert type="success" title={`Đã ghi ${result.updated} điểm cuối kỳ${result.cleared ? `, xóa ${result.cleared} ô để trống` : ''}.`} />
      )}
      {result && !result.accepted && (
        <ImportErrorPanel
          totalErrors={result.totalErrors}
          errors={result.errors.map((e) => ({ location: `Dòng ${e.row}`, column: e.personCode, value: e.fullName, reason: e.message }))}
        />
      )}
    </>
  );
}
