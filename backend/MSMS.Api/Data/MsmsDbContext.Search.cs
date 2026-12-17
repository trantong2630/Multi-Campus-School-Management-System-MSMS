using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Query.SqlExpressions;
using MSMS.Api.Common.Text;

namespace MSMS.Api.Data;

public partial class MsmsDbContext
{
    /// <summary>Dịch <see cref="SearchCollation.Fold"/> thành <c>COLLATE Vietnamese_CI_AI</c> để ô tìm kiếm không phân biệt dấu.</summary>
    partial void OnModelCreatingPartial(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDbFunction(typeof(SearchCollation).GetMethod(nameof(SearchCollation.Fold))!)
            .HasTranslation(args => new CollateExpression(args[0], SearchCollation.AccentInsensitive));
    }
}
