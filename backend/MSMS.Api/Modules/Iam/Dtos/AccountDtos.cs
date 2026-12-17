namespace MSMS.Api.Modules.Iam.Dtos;

public record AccountDto(
    int AccountId, int PersonId, string PersonCode, string FullName, string PersonType, string Username,
    string AccountType, string Status, DateTime? LastLoginAt, string? CampusName);

public record CreateAccountRequest(int PersonId, string AccountType);
/// <summary>
/// Một dòng danh bạ để chọn người tạo tài khoản. CampusName: phân hiệu chính của cán bộ, phân hiệu của lớp hiện tại với học sinh.
/// ClassName: lớp hiện tại của học sinh, hoặc các lớp hiện tại của các con với phụ huynh ("6A1, 8A1"); trống là chưa xếp lớp.
/// </summary>
public record AccountDirectoryItem(int PersonId, string PersonCode, string FullName, string PersonType,
    string? CampusName, bool HasAccount, bool IsActive, string? ClassName);
public record BulkCreateAccountsRequest(IReadOnlyList<int> PersonIds, string? AccountType);
public record ChangeAccountTypeRequest(string AccountType);

/// <summary>Mật khẩu tạm chỉ hiện một lần trong kết quả tạo; không lưu dạng thô ở đâu cả (BR-04).</summary>
public record TempPasswordItem(int PersonId, string PersonCode, string FullName, string Username, string AccountType, string TempPassword);
public record SkippedAccount(int PersonId, string FullName, string Reason);
public record BulkCreateResult(IReadOnlyList<TempPasswordItem> Created, IReadOnlyList<SkippedAccount> Skipped);
public record TempPasswordSheetRequest(IReadOnlyList<TempPasswordItem> Items);
public record ResetPasswordResult(string Username, string TempPassword);

public record CampusSessionCount(string Campus, int Count);
public record DutyImpact(string Kind, string TargetName);
public record LockImpact(int SessionCount, IReadOnlyList<CampusSessionCount> Campuses, IReadOnlyList<DutyImpact> Duties, IReadOnlyList<string> UpcomingDuties);
