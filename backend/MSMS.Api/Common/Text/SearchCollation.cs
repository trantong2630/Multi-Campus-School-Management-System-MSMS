namespace MSMS.Api.Common.Text;

/// <summary>
/// Tìm kiếm không phân biệt dấu và hoa thường: gõ "kien" khớp "Kiên". DB mặc định Vietnamese_CI_AS (phân biệt dấu, đúng cho sắp xếp
/// và ràng buộc duy nhất), nên chỉ ô tìm kiếm đổi sang Vietnamese_CI_AI.
/// Cách dùng: <c>SearchCollation.Fold(x.FullName)!.Contains(SearchCollation.Fold(term)!)</c>, với từ khóa gấp sẵn ở C# trước khi đưa vào truy vấn.
/// </summary>
public static class SearchCollation
{
    public const string AccentInsensitive = "Vietnamese_CI_AI";

    /// <summary>
    /// Trên SQL Server, gọi trong truy vấn được dịch thành <c>cột COLLATE Vietnamese_CI_AI</c> (đăng ký ở MsmsDbContext.Search.cs);
    /// ngoài SQL Server (gọi trực tiếp, hoặc provider InMemory của test) thì bỏ dấu và đưa về chữ thường bằng C#.
    /// </summary>
    public static string? Fold(string? value) =>
        value is null ? null : TextNormalizer.RemoveDiacritics(value).Replace('đ', 'd').Replace('Đ', 'D').ToLowerInvariant();
}
