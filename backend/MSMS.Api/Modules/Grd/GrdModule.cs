using MSMS.Api.Modules.Grd.Services;

namespace MSMS.Api.Modules.Grd;

public static class GrdModule
{
    public static IServiceCollection AddGrdModule(this IServiceCollection s) =>
        s.AddScoped<GradeData>()
            .AddScoped<GradeAccess>()
            .AddScoped<GradebookService>()
            .AddScoped<ClassSummaryService>()
            .AddScoped<YearResultService>()
            .AddScoped<GradeExcelService>();
}
