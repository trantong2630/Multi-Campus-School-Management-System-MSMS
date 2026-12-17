using Microsoft.Extensions.Options;

namespace MSMS.Api.Modules.Grd.Services;

/// <summary>Cấu hình GRD (mục "Grd" trong appsettings).</summary>
public sealed class GrdOptions
{
    /// <summary>Bật tác vụ nền gửi thông báo theo lịch của luồng điểm. Bộ test tắt để dữ liệu test cũ không sinh thông báo.</summary>
    public bool NotificationJobEnabled { get; set; } = true;

    /// <summary>Bao nhiêu phút quét một lần.</summary>
    public int NotificationSweepMinutes { get; set; } = 60;
}

/// <summary>
/// Định kỳ gửi hai loại thông báo theo lịch của luồng điểm (BR-26): nhắc giáo viên sắp hết hạn nhập điểm khi sổ còn thiếu, báo học sinh và
/// phụ huynh khi học kỳ vừa hết hạn. Mỗi người chỉ nhận một lần cho mỗi học kỳ nên quét dày hay nhiều tiến trình cùng chạy vẫn không gửi trùng
/// (hai tiến trình cùng lúc hiếm khi xảy ra và cùng lắm gửi hai lần).
/// </summary>
public sealed class GradeNotificationJob(IServiceScopeFactory scopes, IOptions<GrdOptions> options, ILogger<GradeNotificationJob> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!options.Value.NotificationJobEnabled) return;
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(Math.Max(1, options.Value.NotificationSweepMinutes)));
        try
        {
            do await RunOnceAsync();
            while (await timer.WaitForNextTickAsync(stoppingToken));
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Server đang tắt.
        }
    }

    /// <summary>Một lượt quét. Lỗi chỉ ghi log để lượt sau chạy tiếp, không làm dừng job.</summary>
    public async Task RunOnceAsync()
    {
        try
        {
            using var scope = scopes.CreateScope();
            await scope.ServiceProvider.GetRequiredService<GradeNotifier>().SweepAsync();
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Lượt gửi thông báo điểm bị lỗi; sẽ thử lại ở lượt sau");
        }
    }
}
