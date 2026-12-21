namespace MSMS.Api.Modules.Iam.Dtos;

/// <summary>
/// IAM-04: hồ sơ cá nhân của người dùng đang đăng nhập (4.1.27, 4.1.30).
/// AvatarVersion đổi mỗi lần hồ sơ cập nhật, giao diện gắn vào đường dẫn ảnh để không dùng ảnh cũ trong cache.
/// </summary>
public record OwnProfileDto(
    int PersonId,
    string PersonCode,
    string PersonType,
    string FullName,
    string? DateOfBirth,
    string? Gender,
    // Số định danh chỉ xem; nhà trường sửa ở hồ sơ cán bộ, học sinh, phụ huynh (PPL)
    string? NationalId,
    string? PhoneNumber,
    string? Email,
    string? Address,
    bool HasAvatar,
    long? AvatarVersion,
    // Tài khoản (4.1.30)
    int AccountId,
    string Username,
    string AccountType,
    string Status,
    DateTime? LastLoginAt,
    // Trách nhiệm đang hiệu lực tại ngày hiện tại (4.1.27, BR-09)
    IReadOnlyList<ResponsibilityDto> ActiveResponsibilities,
    // Phụ huynh không tự sửa số điện thoại vì đó là khóa nhận diện (BR-10)
    bool CanEditPhone,
    // Bằng cấp cao nhất và chuyên môn của cán bộ, chỉ xem (School Admin quản lý ở PPL); học sinh, phụ huynh để trống.
    // Specialization là tên các môn chuyên môn ngăn bằng dấu phẩy, ví dụ "Tin học, Toán".
    string? Qualification = null,
    string? Specialization = null,
    string? GraduatedFrom = null,
    short? GraduationYear = null
);

/// <summary>Một trách nhiệm đang hiệu lực: loại (VD: Chủ nhiệm), đối tượng (VD: 8A1) và ngày bắt đầu.</summary>
public record ResponsibilityDto(string Kind, string TargetName, string StartDate);

/// <summary>
/// Các trường cá nhân được phép tự sửa (4.1.28). Email dùng để nhận OTP, không có luồng xác nhận riêng (BR-04).
/// Bỏ trống một trường là xóa giá trị của trường đó.
/// </summary>
public record UpdateProfileRequest(
    string? PhoneNumber,
    string? Email,
    string? Address
);
