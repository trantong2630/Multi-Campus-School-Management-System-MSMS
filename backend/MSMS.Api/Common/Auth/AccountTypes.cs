namespace MSMS.Api.Common.Auth;

public static class AccountTypes
{
    public const string SchoolAdmin = "SchoolAdmin";
    public const string Principal = "Principal";
    public const string VicePrincipal = "VicePrincipal";
    /// <summary>Nhân viên hành chính: tiếp nhận hồ sơ học sinh, phụ huynh, kết chuyển năm học; làm cho toàn trường, không đọc điểm và đánh giá.</summary>
    public const string OfficeStaff = "OfficeStaff";
    public const string Teacher = "Teacher";
    public const string Student = "Student";
    public const string Parent = "Parent";
}

public static class AccountStatuses
{
    public const string PendingPasswordChange = "PendingPasswordChange";
    public const string Active = "Active";
    public const string Locked = "Locked";
}
