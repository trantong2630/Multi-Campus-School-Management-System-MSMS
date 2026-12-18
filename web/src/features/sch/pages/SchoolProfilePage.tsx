import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { Button, Form, Input, Skeleton } from 'antd';
import { AddressInput } from '@/shared/components/AddressInput';
import { InlineAlert } from '@/shared/components/InlineAlert';
import { ImageUp, Pencil, Save, Trash2 } from 'lucide-react';
import { useState } from 'react';
import { getErrorMessage } from '@/app/apiClient';
import { useAuth } from '@/app/AuthProvider';
import { FileButton } from '@/shared/components/FileButton';
import { PageHeader } from '@/shared/components/PageHeader';
import { message } from '@/shared/lib/antdStatic';
import { confirmAction, showError } from '@/shared/lib/feedback';
import { formatMegabytes } from '@/shared/lib/format';
import { schApi } from '../api';
import { CampusSection } from '../components/CampusSection';
import { SchoolLogo } from '../components/SchoolLogo';
import { useSchool } from '../hooks/useSchool';
import '../components/school.css';

interface FormValues {
  name: string;
  address?: string;
  phoneNumber?: string;
  email?: string;
  website?: string;
}

const MAX_LOGO_BYTES = 2 * 1024 * 1024;
const notSet = <span className="muted">Chưa cập nhật</span>;

/**
 * SCH-07 + SCH-01: một trang cho cả trường, gói trong một khối. Đầu khối là logo, tên và liên hệ của trường
 * (School Admin bấm Chỉnh sửa để sửa thông tin, nút đổi hoặc gỡ logo hiện dưới ảnh lúc đó); dưới là các phân hiệu, bấm một phân hiệu để mở chi tiết tại chỗ.
 * Hiệu trưởng xem đủ; Hiệu phó thấy mọi phân hiệu nhưng chỉ có số liệu của phân hiệu mình phụ trách.
 */
export function SchoolProfilePage() {
  const { user } = useAuth();
  const canWrite = user?.accountType === 'SchoolAdmin';
  const qc = useQueryClient();
  const { profile, logoSrc, name, isLoading } = useSchool();
  const principal = useQuery({ queryKey: ['school', 'principal'], queryFn: schApi.school.principal });
  const [form] = Form.useForm<FormValues>();
  const [editing, setEditing] = useState(false);
  const [error, setError] = useState<string | null>(null);

  const refresh = () => qc.invalidateQueries({ queryKey: ['school'] });

  const startEdit = () => {
    form.setFieldsValue({
      name: profile?.name ?? undefined, address: profile?.address ?? undefined, phoneNumber: profile?.phoneNumber ?? undefined,
      email: profile?.email ?? undefined, website: profile?.website ?? undefined,
    });
    setError(null);
    setEditing(true);
  };

  const save = useMutation({
    mutationFn: (v: FormValues) => schApi.school.update(v),
    onSuccess: () => { void refresh(); setEditing(false); message.success('Đã lưu thông tin trường.'); },
    onError: (e) => setError(getErrorMessage(e)),
  });
  const upload = useMutation({
    mutationFn: (file: File) => schApi.school.uploadLogo(file),
    onSuccess: () => { void refresh(); message.success('Đã cập nhật logo.'); },
    onError: (e) => showError(e, 'Không tải được logo'),
  });
  const remove = useMutation({
    mutationFn: () => schApi.school.removeLogo(),
    onSuccess: () => { void refresh(); message.success('Đã gỡ logo.'); },
    onError: (e) => showError(e),
  });

  const pickLogo = (file: File) => {
    if (file.size > MAX_LOGO_BYTES) {
      showError(`Logo nặng ${formatMegabytes(file.size)}, tối đa ${formatMegabytes(MAX_LOGO_BYTES)}. Chọn ảnh khác.`, 'Không tải được logo');
      return;
    }
    upload.mutate(file);
  };

  // Trường chưa có tên (mới cài) thì mở sẵn form để School Admin nhập ngay.
  const isEditing = editing || (canWrite && !isLoading && !profile?.name);

  return (
    <>
      <PageHeader title="Thông tin trường" />
      {/* Một khối liền: đầu khối là nhận diện trường (logo, tên, liên hệ), dưới là các phân hiệu. */}
      <section className="school-block">
        {isLoading ? <Skeleton active avatar={{ size: 172, shape: 'square' }} paragraph={{ rows: 2 }} /> : (
          <div className="school-hero">
            <div className="school-hero__logo">
              <div className="school-hero__logo-frame">
                {logoSrc ? <img src={logoSrc} alt={`Logo ${name}`} /> : <SchoolLogo size={96} />}
              </div>
              {/* Đổi, gỡ logo là việc chỉnh sửa nên chỉ hiện khi đang sửa; lúc xem cột trái chỉ có logo, cao bằng khối chữ. */}
              {isEditing && profile?.name && (
                <div className="school-hero__logo-actions">
                  <FileButton accept=".png,.jpg,.jpeg" size="small" icon={<ImageUp size={14} />} loading={upload.isPending} onFile={pickLogo}>
                    {logoSrc ? 'Đổi logo' : 'Tải logo'}
                  </FileButton>
                  {logoSrc && (
                    <Button
                      size="small" danger icon={<Trash2 size={14} />}
                      onClick={() => confirmAction({
                        title: 'Gỡ logo trường?', content: 'Trang chủ sẽ dùng biểu tượng mặc định.',
                        okText: 'Gỡ logo', danger: true, onOk: () => remove.mutateAsync().catch(() => undefined),
                      })}
                    >
                      Gỡ logo
                    </Button>
                  )}
                </div>
              )}
            </div>

            {isEditing ? (
              <Form<FormValues>
                className="school-hero__form" form={form} layout="vertical" requiredMark={false}
                onFinish={(v) => { setError(null); save.mutate(v); }}
                onValuesChange={() => setError(null)}
              >
                <Form.Item label="Tên trường" name="name" rules={[{ required: true, whitespace: true, message: 'Nhập tên trường.' }]}>
                  <Input maxLength={200} />
                </Form.Item>
                <Form.Item label="Địa chỉ" name="address" rules={[{ max: 255, message: 'Địa chỉ tối đa 255 ký tự. Rút gọn số nhà, đường.' }]}>
                  <AddressInput />
                </Form.Item>
                <div className="form-grid">
                  <Form.Item label="Số điện thoại" name="phoneNumber" rules={[{ pattern: /^0[35789]\d{8}$/, message: 'Số điện thoại di động phải gồm đúng 10 chữ số, đầu số 03, 05, 07, 08 hoặc 09.' }]}><Input maxLength={10} inputMode="tel" /></Form.Item>
                  <Form.Item label="Email" name="email" rules={[{ type: 'email', message: 'Email chưa đúng định dạng.' }]}>
                    <Input maxLength={150} />
                  </Form.Item>
                </div>
                <Form.Item
                  label="Website" name="website"
                  rules={[{ pattern: /^https?:\/\/.+/i, message: 'Website phải bắt đầu bằng http:// hoặc https://.' }]}
                >
                  <Input maxLength={200} placeholder="https://" />
                </Form.Item>
                {!profile?.name && <p className="muted">Lưu tên trường trước, sau đó mới tải logo.</p>}
                {error && <InlineAlert type="error" title={error} />}
                <div className="school-form__actions">
                  <Button type="primary" htmlType="submit" icon={<Save size={16} />} loading={save.isPending}>Lưu</Button>
                  {profile?.name && <Button onClick={() => setEditing(false)} disabled={save.isPending}>Đóng</Button>}
                </div>
              </Form>
            ) : (
              <div className="school-hero__body">
                <div className="school-hero__title">
                  <h2>{profile?.name ?? 'Chưa cập nhật tên trường'}</h2>
                  {canWrite && <Button icon={<Pencil size={16} />} onClick={startEdit}>Sửa</Button>}
                </div>
                {/* Lưới 3 cột: Hiệu trưởng, Số điện thoại, Email / Địa chỉ (chiếm 2 cột), Website. Hiệu trưởng lấy từ tài khoản Principal chưa khóa. */}
                <dl className="school-hero__facts">
                  <div><dt>Hiệu trưởng</dt><dd>{principal.data?.fullName ?? (principal.isLoading ? '…' : <span className="muted">Chưa có</span>)}</dd></div>
                  <div><dt>Số điện thoại</dt><dd className="tabular">{profile?.phoneNumber ?? notSet}</dd></div>
                  <div><dt>Email</dt><dd>{profile?.email ?? notSet}</dd></div>
                  <div className="school-hero__fact--wide"><dt>Địa chỉ</dt><dd>{profile?.address ?? notSet}</dd></div>
                  <div>
                    <dt>Website</dt>
                    <dd>{profile?.website ? <a href={profile.website} target="_blank" rel="noreferrer">{profile.website}</a> : notSet}</dd>
                  </div>
                </dl>
              </div>
            )}
          </div>
        )}

        <CampusSection primaryAdd={!isEditing} />
      </section>
    </>
  );
}
