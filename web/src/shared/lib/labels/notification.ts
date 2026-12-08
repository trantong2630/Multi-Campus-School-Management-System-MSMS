// Danh sách đóng loại thông báo (BR-26). Khóa là NotificationType lưu trong DB.
export const notificationTypeLabel: Record<string, string> = {
  TimetablePublished: 'Thời khóa biểu',
  SessionPending: 'Tiết chờ xử lý',
  ScheduleChanged: 'Thay đổi lịch',
  AssignmentAssigned: 'Bài tập mới',
  MessageReceived: 'Tin nhắn',
  GradeDeadlineSoon: 'Hạn nhập điểm',
  TermResultsReady: 'Kết quả học kỳ',
  YearResultsReady: 'Kết quả năm học',
  RetestEntryNeeded: 'Điểm kiểm tra lại',
  SummerResultsReady: 'Kết quả xét hè',
};

export const notificationTitle = 'Thông báo';
export const notificationEmpty = 'Chưa có thông báo nào';
export const notificationMarkAll = 'Đánh dấu tất cả đã đọc';
export const notificationLoadMore = 'Xem thêm';
export const notificationOpenErrorTitle = 'Không mở được thông báo';
