using Microsoft.AspNetCore.Authorization;

namespace MSMS.Api.Common.Auth;

/// <summary>Tầng 1 của kiểm quyền: loại tài khoản có được gọi chức năng không. Tầng 2 (đối tượng nằm trong phạm vi) do service kiểm.</summary>
public static class Policies
{
    public const string SchoolAdmin = nameof(SchoolAdmin);
    public const string Management = nameof(Management);   // SchoolAdmin, Principal, VicePrincipal
    public const string Principal = nameof(Principal);     // duyệt đơn nghỉ của giáo viên, duyệt kết quả năm, mở lại sổ điểm
    public const string PrincipalOrTeacher = nameof(PrincipalOrTeacher);   // xem các tiết của một đơn nghỉ: Hiệu trưởng hoặc chính giáo viên
    public const string OfficeStaff = nameof(OfficeStaff); // nhân viên hành chính: kết chuyển năm học (không đọc điểm và đánh giá)
    public const string PupilRecordManager = nameof(PupilRecordManager);   // ghi hồ sơ học sinh, phụ huynh: OfficeStaff, Principal, VicePrincipal (theo phân hiệu)
    public const string PupilRecordReader = nameof(PupilRecordReader);     // đọc danh bạ học sinh, phụ huynh: OfficeStaff, Principal, VicePrincipal (School Admin tạo tài khoản qua danh bạ của IAM)
    public const string ClassPlacementManager = nameof(ClassPlacementManager);   // chia lớp đầu năm (bảng chia lớp, chia tự động, xác nhận): VicePrincipal của phân hiệu
    public const string ClassRosterManager = nameof(ClassRosterManager);         // danh sách lớp: xếp bổ sung, chuyển lớp, cho rời lớp: Principal, VicePrincipal (phân hiệu mình), OfficeStaff
    public const string GradeReader = nameof(GradeReader); // sổ điểm, rèn luyện, kết quả học tập, xét duyệt cuối năm: Principal, VicePrincipal, Teacher (service giới hạn phạm vi); Admin và NVHC không có quyền điểm
    public const string GradeWindowManager = nameof(GradeWindowManager);   // hạn nhập điểm của học kỳ, mở lại hoặc đóng sổ điểm: Principal
    public const string GradeWindowReader = nameof(GradeWindowReader);     // xem màn Thời hạn nhập điểm: Principal, VicePrincipal
    public const string Staff = nameof(Staff);             // mọi cán bộ (kể cả nhân viên hành chính)
    public const string TimetableManager = nameof(TimetableManager);   // ghi thời khóa biểu: VicePrincipal (SchoolAdmin không làm thời khóa biểu)
    public const string TimetableReader = nameof(TimetableReader);     // đọc thời khóa biểu và lịch dạy theo phân hiệu: Principal, VicePrincipal
    public const string ResponsibilityManager = nameof(ResponsibilityManager);   // gán trách nhiệm: Principal
    public const string SchoolStructureReader = nameof(SchoolStructureReader);   // xem thống kê lớp toàn trường của Cơ cấu nhà trường: SchoolAdmin, Principal
    public const string DashboardReader = nameof(DashboardReader);     // Dashboard: Principal (toàn trường hoặc lọc phân hiệu), VicePrincipal (phân hiệu mình)
    public const string CampusReader = nameof(CampusReader);           // đọc dữ liệu và thống kê phân hiệu: SchoolAdmin, Principal, VicePrincipal (số liệu của HP theo phạm vi), OfficeStaff
    public const string Teacher = nameof(Teacher);
    public const string StaffOrFamily = nameof(StaffOrFamily);   // cán bộ, học sinh, phụ huynh: đọc dữ liệu cấu hình dùng chung (khung giờ tiết)
    public const string Student = nameof(Student);
    public const string Parent = nameof(Parent);
    public const string StudentOrParent = nameof(StudentOrParent);   // xem điểm và phân tích đã công bố (LRN-03, LRN-04), kết quả học tập của em (GRD-05)
    public const string ReportViewer = nameof(ReportViewer);   // báo cáo tuần: Teacher (service giới hạn ở chủ nhiệm), Student, Parent; SchoolAdmin không xem
    public const string ConversationParticipant = nameof(ConversationParticipant); // hộp thư chỉ dành cho Teacher và Parent
    public const string AttendanceWriter = nameof(AttendanceWriter);   // ghi điểm danh: Teacher (tiết mình, trong ngày), SchoolAdmin (nhập bù, sửa) — BR-17
    public const string PostAuthor = nameof(PostAuthor);   // đăng, sửa, ẩn, xóa bài bảng tin (COM-02): Principal, VicePrincipal, Teacher; School Admin chỉ đọc


    public static void Register(AuthorizationOptions o)
    {
        // Các chức năng dùng chung ghi rõ Authorize; đường công khai ghi rõ AllowAnonymous.
        o.DefaultPolicy = new AuthorizationPolicyBuilder().RequireAuthenticatedUser()
            .RequireClaim(CurrentUser.TypeClaim, AccountTypes.SchoolAdmin, AccountTypes.Principal,
                AccountTypes.VicePrincipal, AccountTypes.OfficeStaff, AccountTypes.Teacher, AccountTypes.Student, AccountTypes.Parent).Build();
        // Quên khai báo quyết định phân quyền thì từ chối, không tự cấp chức năng cho mọi vai trò.
        o.FallbackPolicy = new AuthorizationPolicyBuilder().RequireAuthenticatedUser()
            .RequireAssertion(_ => false).Build();
        o.AddPolicy(SchoolAdmin, p => p.RequireAuthenticatedUser().RequireClaim(CurrentUser.TypeClaim, AccountTypes.SchoolAdmin));
        o.AddPolicy(Management, p => p.RequireAuthenticatedUser().RequireClaim(CurrentUser.TypeClaim,
            AccountTypes.SchoolAdmin, AccountTypes.Principal, AccountTypes.VicePrincipal));
        o.AddPolicy(Principal, p => p.RequireAuthenticatedUser().RequireClaim(CurrentUser.TypeClaim, AccountTypes.Principal));
        o.AddPolicy(PrincipalOrTeacher, p => p.RequireAuthenticatedUser().RequireClaim(CurrentUser.TypeClaim, AccountTypes.Principal, AccountTypes.Teacher));
        o.AddPolicy(OfficeStaff, p => p.RequireAuthenticatedUser().RequireClaim(CurrentUser.TypeClaim, AccountTypes.OfficeStaff));
        o.AddPolicy(PupilRecordManager, p => p.RequireAuthenticatedUser().RequireClaim(CurrentUser.TypeClaim,
            AccountTypes.OfficeStaff, AccountTypes.Principal, AccountTypes.VicePrincipal));
        o.AddPolicy(PupilRecordReader, p => p.RequireAuthenticatedUser().RequireClaim(CurrentUser.TypeClaim,
            AccountTypes.OfficeStaff, AccountTypes.Principal, AccountTypes.VicePrincipal));
        o.AddPolicy(ClassPlacementManager, p => p.RequireAuthenticatedUser().RequireClaim(CurrentUser.TypeClaim, AccountTypes.VicePrincipal));
        o.AddPolicy(ClassRosterManager, p => p.RequireAuthenticatedUser().RequireClaim(CurrentUser.TypeClaim,
            AccountTypes.Principal, AccountTypes.VicePrincipal, AccountTypes.OfficeStaff));
        o.AddPolicy(GradeReader, p => p.RequireAuthenticatedUser().RequireClaim(CurrentUser.TypeClaim,
            AccountTypes.Principal, AccountTypes.VicePrincipal, AccountTypes.Teacher));
        o.AddPolicy(GradeWindowManager, p => p.RequireAuthenticatedUser().RequireClaim(CurrentUser.TypeClaim,
            AccountTypes.Principal));
        o.AddPolicy(GradeWindowReader, p => p.RequireAuthenticatedUser().RequireClaim(CurrentUser.TypeClaim,
            AccountTypes.Principal, AccountTypes.VicePrincipal));
        o.AddPolicy(TimetableManager, p => p.RequireAuthenticatedUser().RequireClaim(CurrentUser.TypeClaim, AccountTypes.VicePrincipal));
        o.AddPolicy(TimetableReader, p => p.RequireAuthenticatedUser().RequireClaim(CurrentUser.TypeClaim,
            AccountTypes.Principal, AccountTypes.VicePrincipal));
        o.AddPolicy(ResponsibilityManager, p => p.RequireAuthenticatedUser().RequireClaim(CurrentUser.TypeClaim, AccountTypes.Principal));
        o.AddPolicy(SchoolStructureReader, p => p.RequireAuthenticatedUser().RequireClaim(CurrentUser.TypeClaim,
            AccountTypes.SchoolAdmin, AccountTypes.Principal));
        o.AddPolicy(CampusReader, p => p.RequireAuthenticatedUser().RequireClaim(CurrentUser.TypeClaim,
            AccountTypes.SchoolAdmin, AccountTypes.Principal, AccountTypes.VicePrincipal, AccountTypes.OfficeStaff));
        o.AddPolicy(DashboardReader, p => p.RequireAuthenticatedUser().RequireClaim(CurrentUser.TypeClaim,
            AccountTypes.Principal, AccountTypes.VicePrincipal));
        o.AddPolicy(Staff, p => p.RequireAuthenticatedUser().RequireClaim(CurrentUser.TypeClaim,
            AccountTypes.SchoolAdmin, AccountTypes.Principal, AccountTypes.VicePrincipal, AccountTypes.OfficeStaff, AccountTypes.Teacher));
        o.AddPolicy(StaffOrFamily, p => p.RequireAuthenticatedUser().RequireClaim(CurrentUser.TypeClaim,
            AccountTypes.SchoolAdmin, AccountTypes.Principal, AccountTypes.VicePrincipal, AccountTypes.OfficeStaff, AccountTypes.Teacher, AccountTypes.Student, AccountTypes.Parent));
        o.AddPolicy(Teacher, p => p.RequireAuthenticatedUser().RequireClaim(CurrentUser.TypeClaim, AccountTypes.Teacher));
        o.AddPolicy(Student, p => p.RequireAuthenticatedUser().RequireClaim(CurrentUser.TypeClaim, AccountTypes.Student));
        o.AddPolicy(Parent, p => p.RequireAuthenticatedUser().RequireClaim(CurrentUser.TypeClaim, AccountTypes.Parent));
        o.AddPolicy(StudentOrParent, p => p.RequireAuthenticatedUser().RequireClaim(CurrentUser.TypeClaim, AccountTypes.Student, AccountTypes.Parent));
        o.AddPolicy(ReportViewer, p => p.RequireAuthenticatedUser().RequireClaim(CurrentUser.TypeClaim,
            AccountTypes.Teacher, AccountTypes.Student, AccountTypes.Parent));
        o.AddPolicy(ConversationParticipant, p => p.RequireAuthenticatedUser().RequireClaim(CurrentUser.TypeClaim, AccountTypes.Teacher, AccountTypes.Parent));
        o.AddPolicy(AttendanceWriter, p => p.RequireAuthenticatedUser().RequireClaim(CurrentUser.TypeClaim, AccountTypes.Teacher, AccountTypes.SchoolAdmin));
        o.AddPolicy(PostAuthor, p => p.RequireAuthenticatedUser().RequireClaim(CurrentUser.TypeClaim,
            AccountTypes.Principal, AccountTypes.VicePrincipal, AccountTypes.Teacher));
    }
}
