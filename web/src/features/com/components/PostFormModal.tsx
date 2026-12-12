import { useQueryClient } from '@tanstack/react-query';
import { Form, Input, Radio } from 'antd';
import { ImagePlus, X } from 'lucide-react';
import { useEffect, useState } from 'react';
import { FileButton } from '@/shared/components/FileButton';
import { FormModal } from '@/shared/components/FormModal';
import { InlineAlert } from '@/shared/components/InlineAlert';
import { formatMegabytes } from '@/shared/lib/format';
import { MAX_POST_IMAGES, MAX_POST_IMAGE_BYTES, postVisibilityHint, postVisibilityLabel } from '@/shared/lib/labels';
import { postApi } from '../api';
import type { PostDetail, PostInput, PostVisibility } from '../types';
import { LocalImage, PostImage } from './PostImage';
import './posts.css';

interface Props {
  open: boolean;
  /** null là soạn bài mới. */
  post: PostDetail | null;
  onClose: () => void;
  onSaved: () => void;
}

const VISIBILITIES: PostVisibility[] = ['Internal', 'School'];
const IMAGE_TYPES = ['image/jpeg', 'image/png'];

/** Lý do một file không được nhận, null là nhận được. Sai định dạng báo trước vì giảm dung lượng cũng không dùng được. */
function rejectReason(file: File): string | null {
  if (!IMAGE_TYPES.includes(file.type)) return 'sai định dạng, chỉ nhận JPG hoặc PNG.';
  if (file.size > MAX_POST_IMAGE_BYTES) {
    return `nặng ${formatMegabytes(file.size)}, tối đa ${formatMegabytes(MAX_POST_IMAGE_BYTES)}. Hãy giảm dung lượng hoặc chọn ảnh khác.`;
  }
  return null;
}

/** COM-02: soạn hoặc sửa bài đăng (BR-27). Soạn bài chỉ có trên web. Ảnh: JPG hoặc PNG, tối đa 5 ảnh, mỗi ảnh ≤ 2 MB; ảnh đầu là ảnh bìa. */
export function PostFormModal({ open, post, onClose, onSaved }: Props) {
  const qc = useQueryClient();
  const [form] = Form.useForm<PostInput>();
  const [added, setAdded] = useState<File[]>([]);
  const [removed, setRemoved] = useState<number[]>([]);
  const [rejected, setRejected] = useState<{ name: string; reason: string }[]>([]);

  useEffect(() => {
    if (open) { setAdded([]); setRemoved([]); setRejected([]); }
  }, [open, post?.postId]);

  const kept = (post?.images ?? []).filter((i) => !removed.includes(i.postImageId));
  const total = kept.length + added.length;

  // File không nhận được thì liệt kê ngay dưới mục ảnh, mỗi file một dòng; file hợp lệ vẫn được thêm.
  const pick = (files: File[]) => {
    const room = Math.max(MAX_POST_IMAGES - total, 0);
    const accepted: File[] = [];
    const problems: { name: string; reason: string }[] = [];
    for (const file of files) {
      const reason = rejectReason(file)
        ?? (accepted.length >= room ? `vượt quá ${MAX_POST_IMAGES} ảnh mỗi bài. Gỡ bớt ảnh rồi chọn lại.` : null);
      if (reason) problems.push({ name: file.name, reason });
      else accepted.push(file);
    }
    if (accepted.length > 0) setAdded((prev) => [...prev, ...accepted]);
    setRejected(problems);
  };

  const submit = async (values: PostInput) => {
    if (!post) {
      await postApi.create(values, added);
    } else {
      await postApi.update(post.postId, values);
      for (const id of removed) await postApi.removeImage(post.postId, id);
      if (added.length > 0) await postApi.addImages(post.postId, added);
      void qc.invalidateQueries({ queryKey: ['com', 'post', post.postId] });
    }
    onSaved();
  };

  return (
    <FormModal<PostInput>
      open={open} title={post ? 'Sửa bài đăng' : 'Đăng bài mới'} form={form} width={640}
      okText={post ? 'Lưu' : 'Đăng bài'} onClose={onClose} onSubmit={submit}
      initialValues={post ? { title: post.title, content: post.content, visibility: post.visibility } : { visibility: 'Internal' }}
    >
      <Form.Item label="Tiêu đề" name="title" rules={[{ required: true, whitespace: true, message: 'Nhập tiêu đề bài đăng.' }]}>
        <Input maxLength={200} />
      </Form.Item>
      <Form.Item label="Phạm vi" name="visibility" rules={[{ required: true, message: 'Chọn phạm vi bài đăng.' }]}>
        <Radio.Group>
          {VISIBILITIES.map((v) => (
            <Radio key={v} value={v}>
              <b>{postVisibilityLabel[v]}</b> <span className="muted">— {postVisibilityHint[v]}</span>
            </Radio>
          ))}
        </Radio.Group>
      </Form.Item>
      <Form.Item label="Nội dung" name="content" rules={[{ required: true, whitespace: true, message: 'Nhập nội dung bài đăng.' }]}>
        <Input.TextArea rows={8} maxLength={5000} showCount />
      </Form.Item>
      <Form.Item label={`Ảnh đính kèm (${total}/${MAX_POST_IMAGES})`}>
        <p className="muted post-hint">JPG hoặc PNG · mỗi ảnh tối đa {formatMegabytes(MAX_POST_IMAGE_BYTES)} · tối đa {MAX_POST_IMAGES} ảnh</p>
        <div className="post-thumbs">
          {kept.map((img, i) => (
            <div className="post-thumb" key={img.postImageId}>
              {post && <PostImage postId={post.postId} imageId={img.postImageId} alt={`Ảnh ${i + 1}`} />}
              <button type="button" aria-label="Gỡ ảnh" className="post-thumb__x" onClick={() => { setRemoved((p) => [...p, img.postImageId]); setRejected([]); }}><X size={14} /></button>
            </div>
          ))}
          {added.map((file, i) => (
            <div className="post-thumb" key={`${file.name}-${i}`}>
              <LocalImage file={file} alt={file.name} />
              <button type="button" aria-label="Gỡ ảnh" className="post-thumb__x" onClick={() => { setAdded((p) => p.filter((_, j) => j !== i)); setRejected([]); }}><X size={14} /></button>
            </div>
          ))}
        </div>
        <FileButton forceHideInput accept=".png,.jpg,.jpeg" icon={<ImagePlus size={16} />} disabled={total >= MAX_POST_IMAGES} multiple onFiles={pick}>
          Thêm ảnh
        </FileButton>
        {rejected.length > 0 && (
          <InlineAlert
            type="warning" className="post-rejected" title={`${rejected.length} ảnh chưa được thêm:`}
            description={<ul>{rejected.map((r, i) => <li key={`${r.name}-${i}`}><b>{r.name}</b>: {r.reason}</li>)}</ul>}
          />
        )}
      </Form.Item>
    </FormModal>
  );
}
