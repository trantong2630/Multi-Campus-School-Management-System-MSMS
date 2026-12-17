import {
  BookOpen, BookUser, CalendarDays, ChartColumn, ClipboardCheck, FileText, GraduationCap, HeartHandshake, House, LayoutDashboard, Mail, Newspaper, Settings2, ShieldCheck, Users,
} from 'lucide-react';
import type { LucideIcon } from 'lucide-react';
import type { AccountType } from '@/shared/lib/labels';
import type { UserInfo } from '@/features/iam/types';

type ScopeRequirement = 'homeroom' | 'department' | 'homeroomOrDepartment' | 'subject' | 'campus';
type NavigationUser = Pick<UserInfo, 'accountType' | 'scope'>;

interface MenuAccess {
  /** Mục không có quyền bị ẩn hẳn, không khóa (Conventions §4.7). */
  roles: AccountType[];
  requires?: Partial<Record<AccountType, ScopeRequirement>>;
  /** Chỉ đưa màn hình đã triển khai lên menu. */
  ready: boolean;
  icon?: LucideIcon;
}

export interface MenuLeaf extends MenuAccess {
  key: string;
  label: string;
  path: string;
}

export interface MenuGroup extends Partial<MenuAccess> {
  key: string;
  label: string;
  icon: LucideIcon;
  /** Cụm trên sider: menu chia thành vài cụm có nhãn nhỏ, thứ tự các nhóm vẫn giữ nguyên. */
  section: MenuSection;
  /** Giữ nguyên nhóm cha dù chỉ còn một mục con (Bảng điều khiển của School Admin). */
  keepGroup?: boolean;
  /** Nhóm một màn hình thì không có cấp 2: dùng `path` thay `children`. */
  path?: string;
  children?: MenuLeaf[];
}

export type MenuSection = 'overview' | 'manage' | 'system';
export const sectionLabel: Record<MenuSection, string> = { overview: 'Tổng quan', manage: 'Quản lý', system: 'Hệ thống' };

const ALL: AccountType[] = ['SchoolAdmin', 'Principal', 'VicePrincipal', 'OfficeStaff', 'Teacher', 'Student', 'Parent'];
const MGMT: AccountType[] = ['SchoolAdmin', 'Principal', 'VicePrincipal'];
const STAFF: AccountType[] = [...MGMT, 'Teacher'];
// Hồ sơ học sinh, phụ huynh: Hiệu trưởng, Hiệu phó, Nhân viên hành chính (School Admin chỉ tạo tài khoản).
const PUPIL_RECORDS: AccountType[] = ['Principal', 'VicePrincipal', 'OfficeStaff'];

// Cấu trúc menu theo Dev_Conventions §4.7.
export const menu: MenuGroup[] = [
  { key: 'home', label: 'Trang chủ', icon: House, section: 'overview', path: '/', roles: ALL, ready: true },
  {
    // Bảng điều khiển: mỗi vai trò một màn tình hình theo phạm vi, gồm cả vận hành lẫn bài tập về nhà.
    key: 'dashboard', label: 'Bảng điều khiển', icon: LayoutDashboard, section: 'overview', keepGroup: true,
    children: [
      { key: 'dash-school', label: 'Tình hình toàn trường', path: '/dashboard/school', roles: ['Principal'], ready: true },
      { key: 'dash-campus', label: 'Tình hình phân hiệu', path: '/dashboard/campus', roles: ['VicePrincipal'], requires: { VicePrincipal: 'campus' }, ready: true },
      { key: 'dash-dept', label: 'Tình hình tổ chuyên môn', path: '/dashboard/department', roles: ['Teacher'], requires: { Teacher: 'department' }, ready: true },
      { key: 'dash-class', label: 'Tình hình lớp chủ nhiệm', path: '/dashboard/homeroom', roles: ['Teacher'], requires: { Teacher: 'homeroom' }, ready: true },
      { key: 'dash-system', label: 'Thống kê hệ thống', path: '/dashboard/system', roles: ['SchoolAdmin'], ready: true },
    ],
  },
  {
    // Cán bộ thấy cả Đăng tin lẫn Bảng tin; học sinh, phụ huynh chỉ còn Bảng tin nên nhóm tự thu về một mục (xem visibleMenu).
    key: 'com', label: 'Bảng tin', icon: Newspaper, section: 'overview',
    children: [
      { key: 'com-manage', label: 'Đăng tin', path: '/com/posts', roles: ['Principal', 'VicePrincipal', 'Teacher'], ready: true },
      { key: 'com-feed', label: 'Bảng tin', path: '/com/feed', roles: ALL, ready: true },
    ],
  },
  // Báo cáo tuần: chuyên cần, bài tập, điểm và phân tích của một học sinh trong tuần; cụm Tổng quan, ngay dưới Bảng tin.
  {
    key: 'par-report', label: 'Báo cáo tuần', icon: ChartColumn, section: 'overview', path: '/par/weekly-reports',
    roles: ['Teacher', 'Student', 'Parent'], requires: { Teacher: 'homeroom' }, ready: true,
  },
  // Danh sách học sinh lớp chủ nhiệm, chỉ xem. SA, HT, HP xem lớp ở màn Xếp lớp.
  {
    key: 'homeroom-students', label: 'Danh sách học sinh', icon: BookUser, section: 'manage', path: '/sch/homeroom-students',
    roles: ['Teacher'], requires: { Teacher: 'homeroom' }, ready: true,
  },
  {
    key: 'sch', label: 'Cơ cấu nhà trường', icon: Settings2, section: 'manage',
    children: [
      // Màn cấu trúc kèm thống kê: School Admin sửa, Hiệu trưởng chỉ xem. Thông tin trường gồm cả các phân hiệu;
      // Hiệu phó thấy mọi phân hiệu, số liệu và chi tiết chỉ có ở phân hiệu mình phụ trách.
      { key: 'sch-school', label: 'Thông tin trường', path: '/sch/school', roles: ['SchoolAdmin', 'Principal', 'VicePrincipal'], requires: { VicePrincipal: 'campus' }, ready: true },
      { key: 'sch-subject', label: 'Tổ chuyên môn & Môn học', path: '/sch/subjects', roles: ['SchoolAdmin', 'Principal', 'VicePrincipal'], requires: { VicePrincipal: 'campus' }, ready: true },
      { key: 'sch-year', label: 'Năm học & Học kỳ', path: '/sch/years', roles: ['SchoolAdmin', 'Principal', 'VicePrincipal'], requires: { VicePrincipal: 'campus' }, ready: true },
      { key: 'sch-holiday', label: 'Ngày nghỉ', path: '/sch/holidays', roles: ['SchoolAdmin'], ready: true },
      { key: 'sch-slot', label: 'Khung giờ tiết', path: '/sch/period-slots', roles: ['SchoolAdmin'], ready: true },
      // Hiệu phó chỉ thấy lớp của phân hiệu mình phụ trách.
      { key: 'sch-class', label: 'Lớp', path: '/sch/classes', roles: ['SchoolAdmin', 'Principal', 'VicePrincipal'], requires: { VicePrincipal: 'campus' }, ready: true },
      // Hiệu phó xếp lớp cho học sinh chờ của phân hiệu mình; Hiệu trưởng, Nhân viên hành chính chỉ xem.
      { key: 'sch-placement', label: 'Xếp lớp', path: '/sch/class-placement', roles: ['Principal', 'VicePrincipal', 'OfficeStaff'], requires: { VicePrincipal: 'campus' }, ready: true },
      // Kết chuyển cả lớp theo kết quả năm học đã duyệt: Nhân viên hành chính làm.
      { key: 'sch-rollover', label: 'Kết chuyển năm học', path: '/sch/rollover', roles: ['OfficeStaff'], ready: true },
    ],
  },
  {
    key: 'ppl', label: 'Hồ sơ', icon: Users, section: 'manage',
    children: [
      { key: 'ppl-staff', label: 'Cán bộ', path: '/ppl/staff', roles: MGMT, requires: { VicePrincipal: 'campus' }, ready: true },
      { key: 'ppl-student', label: 'Học sinh', path: '/ppl/students', roles: PUPIL_RECORDS, requires: { VicePrincipal: 'campus' }, ready: true },
      { key: 'ppl-parent', label: 'Phụ huynh', path: '/ppl/parents', roles: PUPIL_RECORDS, requires: { VicePrincipal: 'campus' }, ready: true },
      { key: 'ppl-resp', label: 'Trách nhiệm', path: '/ppl/responsibilities', roles: ['Principal'], ready: true },
    ],
  },
  {
    key: 'scd', label: 'Thời khóa biểu', icon: CalendarDays, section: 'manage',
    children: [
      { key: 'scd-timetable', label: 'Thời khóa biểu', path: '/scd/timetable', roles: ['Principal', 'VicePrincipal'], requires: { VicePrincipal: 'campus' }, ready: true },
      { key: 'scd-schedule', label: 'Lịch dạy', path: '/scd/schedule', roles: ['Principal', 'VicePrincipal', 'Teacher'], requires: { VicePrincipal: 'campus' }, ready: true },
      { key: 'scd-responsibility', label: 'Tải giảng dạy', path: '/scd/responsibilities', roles: ['Principal', 'VicePrincipal'], requires: { VicePrincipal: 'campus' }, ready: true },
      { key: 'scd-my-class', label: 'Lịch học', path: '/scd/my-class', roles: ['Student', 'Parent'], ready: true },
      // Đơn nghỉ: giáo viên gửi, Hiệu trưởng duyệt, tổ trưởng xếp người dạy thay (tổ chưa có tổ trưởng thì hiệu phó xử lý trên lưới Điều chỉnh của Lịch dạy).
      { key: 'scd-my-leave', label: 'Đơn nghỉ của tôi', path: '/scd/my-leave', roles: ['Teacher'], ready: true },
      { key: 'scd-absence', label: 'Giáo viên vắng', path: '/scd/absences', roles: ['Principal'], ready: true },
      { key: 'scd-dept-absence', label: 'Giáo viên vắng của tổ', path: '/scd/department-absences', roles: ['Teacher'], requires: { Teacher: 'department' }, ready: true },
    ],
  },
  {
    // Điểm & đánh giá (TT22): giáo viên bộ môn nhập đủ điểm sổ mình dạy; chủ nhiệm xếp rèn luyện; Hiệu trưởng đặt hạn và duyệt cuối năm.
    // School Admin và nhân viên hành chính không có quyền điểm. Học sinh, phụ huynh chỉ có Kết quả học tập của em (nhóm một mục nên thành mục cấp 1).
    key: 'grd', label: 'Điểm & đánh giá', icon: GraduationCap, section: 'manage',
    children: [
      { key: 'grd-window', label: 'Thời hạn nhập điểm', path: '/grd/grade-windows', roles: ['Principal', 'VicePrincipal'], requires: { VicePrincipal: 'campus' }, ready: true },
      { key: 'grd-book', label: 'Sổ điểm', path: '/grd/gradebook', roles: ['Principal', 'VicePrincipal', 'Teacher'], requires: { VicePrincipal: 'campus' }, ready: true },
      { key: 'grd-conduct', label: 'Rèn luyện', path: '/grd/conduct', roles: ['Principal', 'VicePrincipal', 'Teacher'], requires: { Teacher: 'homeroom', VicePrincipal: 'campus' }, ready: true },
      { key: 'grd-results', label: 'Kết quả học tập', path: '/grd/results', roles: ['Principal', 'VicePrincipal', 'Teacher'], requires: { Teacher: 'homeroom', VicePrincipal: 'campus' }, ready: true },
      { key: 'grd-review', label: 'Xét duyệt cuối năm', path: '/grd/year-review', roles: ['Principal', 'VicePrincipal', 'Teacher'], requires: { VicePrincipal: 'campus' }, ready: true },
      { key: 'grd-mine', label: 'Kết quả học tập', path: '/grd/my-results', roles: ['Student', 'Parent'], ready: true },
    ],
  },
  { key: 'att', label: 'Điểm danh', icon: ClipboardCheck, section: 'manage', path: '/att', roles: [...STAFF, 'Student', 'Parent'], requires: { VicePrincipal: 'campus' }, ready: true },
  {
    key: 'lrn', label: 'Bài tập về nhà', icon: BookOpen, section: 'manage',
    children: [
      { key: 'lrn-bank', label: 'Kho câu hỏi', path: '/lrn/questions', roles: ['Teacher'], ready: true },
      { key: 'lrn-assign', label: 'Soạn đề', path: '/lrn/assign', roles: ['Teacher'], requires: { Teacher: 'subject' }, ready: true },
      { key: 'lrn-assigned', label: 'Bài tập đã giao', path: '/lrn/assigned', roles: ['Teacher'], ready: true },
      { key: 'lrn-todo', label: 'Bài tập được giao', path: '/lrn/todo', roles: ['Student'], ready: true },
      { key: 'lrn-done', label: 'Danh sách bài tập', path: '/lrn/done', roles: ['Student'], ready: true },
      { key: 'lrn-children', label: 'Bài tập của con', path: '/lrn/children', roles: ['Parent'], ready: true },
    ],
  },
  {
    key: 'par', label: 'Phụ huynh', icon: HeartHandshake, section: 'manage',
    children: [
      { key: 'par-leave', label: 'Đơn xin nghỉ', path: '/par/leave-requests', roles: ['Teacher', 'Parent'], requires: { Teacher: 'homeroom' }, ready: true, icon: FileText },
      { key: 'par-inbox', label: 'Hộp thư', path: '/par/inbox', roles: ['Teacher', 'Parent'], ready: true, icon: Mail },
    ],
  },
  {
    key: 'adm', label: 'Quản trị', icon: ShieldCheck, section: 'system',
    children: [
      { key: 'adm-account', label: 'Tài khoản', path: '/adm/accounts', roles: ['SchoolAdmin'], ready: true },
      { key: 'adm-audit', label: 'Nhật ký', path: '/adm/audit-log', roles: ['SchoolAdmin'], ready: true },
    ],
  },
];

function canAccess(item: Pick<MenuGroup, 'roles' | 'requires' | 'ready'>, user: NavigationUser): boolean {
  if (!item.ready || !item.roles?.includes(user.accountType)) return false;
  switch (item.requires?.[user.accountType]) {
    case 'homeroom': return !!user.scope?.homeroomClassIds.length;
    case 'department': return !!user.scope?.headDepartmentIds.length;
    case 'homeroomOrDepartment': return !!user.scope?.homeroomClassIds.length || !!user.scope?.headDepartmentIds.length;
    case 'subject': return !!user.scope?.subjectResponsibilities.length;
    case 'campus': return !!user.scope?.ledCampusIds.length;
    default: return true;
  }
}

/** Sidebar, tìm nhanh và chặn URL dùng cùng quyền và trách nhiệm đang hiệu lực từ /auth/me. */
export function visibleMenu(user: NavigationUser): MenuGroup[] {
  const result: MenuGroup[] = [];
  for (const g of menu) {
    if (g.children) {
      const children = g.children.filter((c) => canAccess(c, user));
      if (user.accountType === 'Parent' && g.key === 'par') {
        // Đối với Phụ huynh: phẳng hóa các mục con của nhóm 'par' ra menu cấp 1 (ngang hàng với Lịch học, không cần nhóm cha "Phụ huynh").
        for (const c of children) {
          result.push({
            key: c.key,
            label: c.label,
            icon: c.icon ?? g.icon,
            section: g.section,
            path: c.path,
            roles: c.roles,
            ready: c.ready,
            requires: c.requires,
          });
        }
      } else if (children.length === 1 && !g.keepGroup) {
        // Nhóm chỉ còn một màn hình thì không có cấp 2 (Conventions §4.7): dùng thẳng tên và đường dẫn của màn hình đó.
        result.push({
          ...g,
          label: children[0].label,
          path: children[0].path,
          icon: children[0].icon ?? g.icon,
          children: undefined,
        });
      } else if (children.length) {
        result.push({ ...g, children });
      }
    } else if (canAccess(g, user)) {
      result.push(g);
    }
  }
  return result;
}

// Trang không nằm trong sidebar (góc phải header) vẫn cần breadcrumb.
/** Đường dẫn cũ đã gộp vào trang khác: được mở nếu được mở trang mới, rồi route tự chuyển hướng. */
const legacyPaths: Record<string, string> = {
  '/sch/campuses': '/sch/school',
};

const extraCrumbs: Record<string, string[]> = {
  '/profile': ['Tài khoản', 'Hồ sơ cá nhân'],
  '/change-password': ['Tài khoản', 'Đổi mật khẩu'],
};

export function resolveCrumbs(pathname: string, type?: AccountType): string[] {
  if (extraCrumbs[pathname]) return extraCrumbs[pathname];
  for (const g of menu) {
    if (g.path === pathname) return [g.label];
    const leaf = g.children?.find((c) => c.path === pathname);
    if (leaf) {
      if (type === 'Parent' && g.key === 'par') {
        return [leaf.label];
      }
      return [g.label, leaf.label];
    }
  }
  // Trang con của một mục menu (vd. chi tiết bài tập) lấy breadcrumb của mục cha.
  for (const g of menu) {
    if (g.path && g.path !== '/' && pathname.startsWith(g.path + '/')) return [g.label];
    const leaf = g.children?.find((c) => pathname.startsWith(c.path + '/'));
    if (leaf) return [g.label, leaf.label];
  }
  return [];
}

/** Mục bị ẩn không được mở bằng URL; hồ sơ cá nhân và đổi mật khẩu vẫn dành cho mọi người. */
export function isPathAllowed(pathname: string, user: NavigationUser): boolean {
  pathname = pathname.replace(/\/+$/, '') || '/';
  if (extraCrumbs[pathname] || pathname === '/dashboard') return true;
  if (legacyPaths[pathname]) return isPathAllowed(legacyPaths[pathname], user);
  for (const g of menu) {
    if (g.path && (pathname === g.path || (g.path !== '/' && pathname.startsWith(g.path + '/')))) return canAccess(g, user);
    const leaf = g.children?.find((c) => pathname === c.path || pathname.startsWith(c.path + '/'));
    if (leaf) return canAccess(leaf, user);
  }
  return false;
}
