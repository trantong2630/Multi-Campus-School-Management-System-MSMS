export type AccountType = 'SchoolAdmin' | 'Principal' | 'VicePrincipal' | 'OfficeStaff' | 'Teacher' | 'Student' | 'Parent';

export const accountTypeLabel: Record<AccountType, string> = {
  SchoolAdmin: 'Quản trị hệ thống',
  Principal: 'Hiệu trưởng',
  VicePrincipal: 'Hiệu phó',
  OfficeStaff: 'Nhân viên hành chính',
  Teacher: 'Giáo viên',
  Student: 'Học sinh',
  Parent: 'Phụ huynh',
};
