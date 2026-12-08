using MSMS.Api.Modules.Grd.Services;

namespace MSMS.Api.Modules.Grd;

public static class GrdModule
{
    public static IServiceCollection AddGrdModule(this IServiceCollection s, IConfiguration config) =>
        s.Configure<GrdOptions>(config.GetSection("Grd"))
            .AddHostedService<GradeNotificationJob>()
            .AddScoped<GradeData>()
            .AddScoped<GradeAccess>()
            .AddScoped<GradebookService>()
            .AddScoped<GradeWindowService>()
            .AddScoped<ClassSummaryService>()
            .AddScoped<YearResultService>()
            .AddScoped<GradeExcelService>()
            .AddScoped<PupilReportService>()
            .AddScoped<GradeNotifier>();
}
