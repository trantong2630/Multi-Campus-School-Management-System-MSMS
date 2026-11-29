using Microsoft.EntityFrameworkCore;
using MSMS.Api.Common.Errors;
using MSMS.Api.Data;

namespace MSMS.Api.Common.Rules;

/// <summary>
/// Email cán bộ dùng để nhận mã OTP của tài khoản nên mỗi cán bộ một email riêng, không phân biệt hoa thường.
/// Chỉ so giữa cán bộ với nhau: email của phụ huynh không tính. Dùng chung cho sửa hồ sơ cá nhân và sửa hồ sơ cán bộ
/// (import cán bộ tự kiểm cả file nên có thông báo riêng, kèm mã hồ sơ).
/// </summary>
public static class StaffEmailRules
{
    public const string TakenMessage = "Email này đã được cán bộ khác dùng. Mỗi cán bộ dùng một email riêng.";

    /// <param name="exceptPersonId">Hồ sơ đang được sửa, để không tính trùng với chính mình.</param>
    public static async Task EnsureUniqueAsync(MsmsDbContext db, string? email, int? exceptPersonId)
    {
        if (string.IsNullOrWhiteSpace(email)) return;
        var lower = email.ToLowerInvariant();
        if (await db.Person.AsNoTracking().AnyAsync(p =>
                p.PersonType == "Staff" && p.PersonId != exceptPersonId && p.Email != null && p.Email.ToLower() == lower))
            throw ApiException.BadRequest(TakenMessage);
    }
}
