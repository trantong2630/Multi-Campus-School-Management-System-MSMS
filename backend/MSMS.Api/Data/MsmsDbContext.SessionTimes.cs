using Microsoft.EntityFrameworkCore;
using MSMS.Api.Data.Entities;

namespace MSMS.Api.Data;

/// <summary>
/// Tiết học giữ giờ của riêng nó. Chỗ nào tạo tiết (hoặc đổi khung của tiết) mà không ghi giờ thì lấy giờ của khung lúc lưu,
/// để mọi đường tạo tiết đều có giờ mà không phải nhớ chép tay.
/// </summary>
public partial class MsmsDbContext
{
    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        FillSessionTimes();
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        FillSessionTimes();
        return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }

    private void FillSessionTimes()
    {
        foreach (var entry in ChangeTracker.Entries<TeachingSession>().ToList())
        {
            var s = entry.Entity;
            var missing = entry.State == EntityState.Added && s.StartTime == default && s.EndTime == default;
            var moved = entry.State == EntityState.Modified && entry.Property(x => x.PeriodSlotId).IsModified;
            if (!missing && !moved) continue;
            var slot = s.PeriodSlot is { } loaded && loaded.PeriodSlotId == s.PeriodSlotId ? loaded : PeriodSlot.Find(s.PeriodSlotId);
            if (slot is null) continue;
            s.StartTime = slot.StartTime;
            s.EndTime = slot.EndTime;
        }
    }
}
