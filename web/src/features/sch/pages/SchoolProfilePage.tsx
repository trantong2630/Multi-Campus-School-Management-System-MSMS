import { useMutation, useQueryClient } from '@tanstack/react-query';
import { Button, Card, Form, Input } from 'antd';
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
 * SCH-07 + SCH-01: một trang cho cả trường. Trên là thông tin chung và logo (chỉ xem, School Admin bấm Sửa);
 * dưới là các phân hiệu kèm thống kê. Hiệu phó chỉ thấy phần thông tin chung vì thống kê phân hiệu chỉ mở cho Admin và Hiệu trưởng.
 */
export function SchoolProfilePage() {
  const { user } = useAuth();
  const canWrite = user?.accountType === 'SchoolAdmin';
  const showCampuses = user?.accountType === 'SchoolAdmin' || user?.accountType === 'Principal';
  const qc = useQueryClient();
  const { profile, logoSrc, name, isLoading } = useSchool();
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
      showError({ response: { data: { message: 'Logo tối đa 2 MB. Chọn ảnh nhỏ hơn.' } } }, 'Không tải được logo');
      return;
    }
    upload.mutate(file);
  };

  // Trường chưa có tên (mới cài) thì mở sẵn form để School Admin nhập ngay.
  const isEditing = editing || (canWrite && !isLoading && !profile?.name);

  return (
    <>
      <PageHeader title="Thông tin trường" />
      <div className="school-grid">
        <Card
          title="Thông tin chung" loading={isLoading}
          extra={canWrite && !isEditing && <Button icon={<Pencil size={16} />} onClick={startEdit}>Chỉnh sửa</Button>}
        >
          {isEditing ? (
            <Form<FormValues>
              form={form} layout="vertical" requiredMark={false}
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
              {error && <InlineAlert type="error" title={error} />}
              <div className="school-form__actions">
                <Button type="primary" htmlType="submit" icon={<Save size={16} />} loading={save.isPending}>Lưu</Button>
                {profile?.name && <Button onClick={() => setEditing(false)} disabled={save.isPending}>Đóng</Button>}
              </div>
            </Form>
          ) : (
            <>
              <div className="school-name-box">
                <SchoolLogo size={48} />
                <div>
                  <span className="school-fact__label">Tên trường</span>
                  <strong className="school-name-box__name">{profile?.name ?? 'Chưa cập nhật'}</strong>
                </div>
              </div>
              <dl className="school-facts">
                <div><dt className="school-fact__label">Địa chỉ</dt><dd>{profile?.address ?? notSet}</dd></div>
                <div><dt className="school-fact__label">Số điện thoại</dt><dd className="tabular">{profile?.phoneNumber ?? notSet}</dd></div>
                <div><dt className="school-fact__label">Email</dt><dd>{profile?.email ?? notSet}</dd></div>
                <div>
                  <dt className="school-fact__label">Website</dt>
                  <dd>{profile?.website ? <a href={profile.website} target="_blank" rel="noreferrer">{profile.website}</a> : notSet}</dd>
                </div>
              </dl>
            </>
          )}
        </Card>

        <Card title="Logo">
          <div className="school-logo-row">
          <div className="school-logo-box">
            {logoSrc ? <img src={logoSrc} alt={`Logo ${name}`} /> : <SchoolLogo size={72} />}
          </div>
          <div className="school-logo-side">
            <strong>{logoSrc ? 'Logo chính thức' : 'Chưa có logo'}</strong>
            <span className="muted">PNG hoặc JPG, tối đa 2 MB</span>
          {canWrite && (
            <>
              <div className="school-logo-actions">
                <FileButton accept=".png,.jpg,.jpeg" icon={<ImageUp size={16} />} disabled={!profile?.name} loading={upload.isPending} onFile={pickLogo}>
                  {logoSrc ? 'Thay logo' : 'Tải logo lên'}
                </FileButton>
                {logoSrc && (
                  <Button
                    danger icon={<Trash2 size={16} />}
                    onClick={() => confirmAction({
                      title: 'Gỡ logo trường?', content: 'Trang chủ sẽ dùng biểu tượng mặc định.',
                      okText: 'Gỡ logo', danger: true, onOk: () => remove.mutateAsync().catch(() => undefined),
                    })}
                  >
                    Gỡ
                  </Button>
                )}
              </div>
              {!profile?.name && <p className="muted school-logo-note">Lưu tên trường trước, sau đó mới tải logo.</p>}
            </>
          )}
          </div>
          </div>
        </Card>
      </div>

      {showCampuses && <CampusSection primaryAdd={!isEditing} />}
    </>
  );
}
