import { useQuery } from '@tanstack/react-query';
import { Button, Skeleton } from 'antd';
import dayjs from 'dayjs';
import { ArrowLeft } from 'lucide-react';
import type { ReactNode } from 'react';
import { useLocation, useNavigate, useParams } from 'react-router-dom';
import { getErrorMessage } from '@/app/apiClient';
import { useAuth } from '@/app/AuthProvider';
import { grdApi } from '@/features/grd/api';
import { daysLabel, levelLabel, outcomeLabel, titleLabel } from '@/features/grd/labels';
import { genderText } from '@/features/sch/components/rosterColumns';
import { InlineAlert } from '@/shared/components/InlineAlert';
import { PageHeader } from '@/shared/components/PageHeader';
import { PersonAvatar } from '@/shared/components/PersonAvatar';
import { StatusBadge } from '@/shared/components/StatusBadge';
import { formatDate } from '@/shared/lib/format';
import { enrollmentCloseReasonLabel } from '@/shared/lib/labels';
import { pplApi } from '../api';
import type { StudentDetail, StudentEnrollment, StudentGuardian } from '../types';
import '../components/student-profile.css';

const HOMEROOM_LIST = '/sch/homeroom-students';
const DIRECTORY = '/ppl/students';

const dash = <span className="muted">—</span>;

/** Một dòng thông tin; giá trị trống thì hiện gạch mờ. Số và ngày dùng chữ số đều độ rộng. */
function Fact({ label, value, numeric }: { label: string; value: ReactNode; numeric?: boolean }) {
  return (
    <div className="sp-fact">
      <dt>{label}</dt>
      <dd className={numeric ? 'tabular' : undefined}>{value || dash}</dd>
    </div>
  );
}

function Hero({ s }: { s: StudentDetail }) {
  const studying = s.status === 'Studying';
  const age = s.dateOfBirth ? dayjs().diff(s.dateOfBirth, 'year') : null;
  return (
    <section className={`sp-hero${studying ? '' : ' sp-hero--left'}`}>
      <PersonAvatar name={s.fullName} size={76} muted={!studying} />
      <div className="sp-hero__id">
        <div className="sp-hero__name">
          <h2>{s.fullName}</h2>
          <StatusBadge domain="student" value={s.status} />
        </div>
        <p className="sp-hero__meta">
          <span className="tabular">{s.personCode}</span>
          {age !== null && <span>{age} tuổi</span>}
          {s.gender && <span>{genderText(s.gender)}</span>}
        </p>
      </div>
      <div className="sp-hero__class">
        {s.className ? (
          <>
            <span className="sp-hero__class-label">Đang học lớp</span>
            <b>{s.className}</b>
            <span className="sp-hero__class-campus">{s.campusName}</span>
          </>
        ) : (
          <>
            <span className="sp-hero__class-label">Lớp hiện tại</span>
            <span className="sp-hero__class-none">{studying ? 'Chưa xếp lớp' : `Rời trường ${formatDate(s.leftDate)}`}</span>
          </>
        )}
      </div>
    </section>
  );
}

function GuardianCard({ g }: { g: StudentGuardian | null }) {
  return (
    <section className="sp-card">
      <h3 className="sp-card__title">Phụ huynh</h3>
      {g ? (
        <div className="sp-guardian">
          <PersonAvatar name={g.fullName} size={44} />
          <div className="sp-guardian__text">
            <b>{g.fullName}</b>
            <span>{g.relationship ?? 'Phụ huynh đại diện'}</span>
          </div>
          {g.phoneNumber && <a className="sp-guardian__phone tabular" href={`tel:${g.phoneNumber}`}>{g.phoneNumber}</a>}
          {g.email && <span className="sp-guardian__email">{g.email}</span>}
        </div>
      ) : (
        <p className="sp-empty">Chưa có phụ huynh đại diện.</p>
      )}
    </section>
  );
}

function HistoryCard({ rows }: { rows: StudentEnrollment[] }) {
  return (
    <section className="sp-card">
      <h3 className="sp-card__title">Lịch sử lớp</h3>
      {rows.length === 0 ? (
        <p className="sp-empty">Chưa xếp lớp lần nào.</p>
      ) : (
        <ol className="sp-timeline">
          {rows.map((e) => (
            <li key={e.enrollmentId} className={e.isCurrent ? 'is-current' : undefined}>
              <span className="sp-timeline__year">{e.academicYearName}</span>
              <div className="sp-timeline__body">
                <div className="sp-timeline__class">
                  <b>{e.className}</b>
                  <span>{e.campusName}</span>
                  {e.isCurrent && <span className="sp-timeline__now">Đang học</span>}
                </div>
                <span className="sp-timeline__range tabular">
                  {formatDate(e.startDate)} – {formatDate(e.endDate)}
                  {e.reason && <> · {enrollmentCloseReasonLabel[e.reason] ?? e.reason}</>}
                </span>
              </div>
            </li>
          ))}
        </ol>
      )}
    </section>
  );
}

/** Vai trò có quyền điểm: School Admin và nhân viên hành chính không thấy thẻ Kết quả học tập. */
const GRADE_ROLES = ['Principal', 'VicePrincipal', 'Teacher'];

/** Kết quả học tập từng năm học đã duyệt (TT22): học lực, hạnh kiểm, danh hiệu, kết quả lên lớp. Không có quyền xem thì thẻ ẩn đi. */
function ResultsCard({ studentId }: { studentId: number }) {
  const { user } = useAuth();
  const allowed = GRADE_ROLES.includes(user?.accountType ?? '');
  const results = useQuery({ queryKey: ['grd', 'studentResults', studentId], queryFn: () => grdApi.studentResults(studentId), retry: false, enabled: allowed });
  if (!results.data) return null;
  return (
    <section className="sp-card">
      <h3 className="sp-card__title">Kết quả học tập</h3>
      {results.data.length === 0 ? (
        <p className="sp-empty">Chưa có kết quả năm học nào được duyệt.</p>
      ) : (
        <ol className="sp-timeline">
          {results.data.map((r) => (
            <li key={r.academicYearId}>
              <span className="sp-timeline__year">{r.yearName}</span>
              <div className="sp-timeline__body">
                <div className="sp-timeline__class">
                  <b>{r.className}</b>
                  <span>Học lực {levelLabel[r.academicLevel]} · Hạnh kiểm {levelLabel[r.conduct]}</span>
                </div>
                <span className="sp-timeline__range tabular">
                  {r.title ? `${titleLabel[r.title]} · ` : ''}{r.outcome ? outcomeLabel[r.outcome] : 'Chưa có kết quả'} · Nghỉ {daysLabel(r.absentDays)} ngày
                </span>
              </div>
            </li>
          ))}
        </ol>
      )}
    </section>
  );
}

/**
 * PPL-02 Hồ sơ học sinh (4.3.12), chỉ xem. Mở từ Hồ sơ › Học sinh (School Admin, Hiệu trưởng, Hiệu phó) và từ Danh sách học sinh
 * (giáo viên chủ nhiệm). Backend giới hạn phạm vi; sửa hồ sơ và đổi phụ huynh vẫn làm ở danh bạ.
 */
export function StudentProfilePage() {
  const { id } = useParams();
  const studentId = Number(id);
  const navigate = useNavigate();
  const { pathname } = useLocation();
  const fromHomeroom = pathname.startsWith(HOMEROOM_LIST);

  const detail = useQuery({
    queryKey: ['ppl', 'students', 'detail', studentId],
    queryFn: () => pplApi.students.detail(studentId),
    enabled: Number.isInteger(studentId) && studentId > 0,
  });

  // Quay lại đúng danh sách đã mở; mở thẳng bằng đường dẫn thì về danh sách của vai trò.
  const back = () => ((window.history.state?.idx ?? 0) > 0 ? navigate(-1) : navigate(fromHomeroom ? HOMEROOM_LIST : DIRECTORY));
  const backButton = <Button icon={<ArrowLeft size={16} />} onClick={back}>Quay lại</Button>;

  if (detail.isLoading) return (<><PageHeader title="Hồ sơ học sinh" /><Skeleton active avatar paragraph={{ rows: 8 }} /></>);
  if (detail.error || !detail.data) {
    return (
      <>
        <PageHeader title="Hồ sơ học sinh" extra={backButton} />
        <InlineAlert type="error" title="Không mở được hồ sơ học sinh" description={detail.error ? getErrorMessage(detail.error) : 'Đường dẫn không đúng.'} />
      </>
    );
  }

  const s = detail.data;
  return (
    <>
      <PageHeader
        title="Hồ sơ học sinh"
        extra={(
          <>
            {backButton}
            {fromHomeroom && <Button type="primary" onClick={() => navigate(`/par/weekly-reports?studentId=${s.studentId}`)}>Báo cáo tuần</Button>}
          </>
        )}
      />
      <Hero s={s} />
      {s.note && (
        <aside className="sp-note">
          <span className="sp-note__label">Ghi chú</span>
          <p>{s.note}</p>
        </aside>
      )}
      <div className="sp-grid">
        <div className="sp-col">
          <section className="sp-card">
            <h3 className="sp-card__title">Thông tin cá nhân</h3>
            <dl className="sp-facts">
              <Fact label="Ngày sinh" numeric value={s.dateOfBirth && formatDate(s.dateOfBirth)} />
              <Fact label="Giới tính" value={s.gender && genderText(s.gender)} />
              <Fact label="Số định danh" numeric value={s.nationalId} />
              <Fact label="Số điện thoại" numeric value={s.phoneNumber} />
              <Fact label="Địa chỉ" value={s.address} />
              <Fact label="Ngày nhập học" numeric value={s.admissionDate && formatDate(s.admissionDate)} />
              {s.leftDate && <Fact label="Ngày rời trường" numeric value={formatDate(s.leftDate)} />}
            </dl>
          </section>
          <GuardianCard g={s.guardian} />
        </div>
        <div className="sp-col">
          <HistoryCard rows={s.enrollments} />
          <ResultsCard studentId={s.studentId} />
        </div>
      </div>
    </>
  );
}
