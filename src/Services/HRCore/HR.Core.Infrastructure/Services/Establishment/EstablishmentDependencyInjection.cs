using Microsoft.Extensions.DependencyInjection;

namespace HR.Core.Infrastructure.Services.Establishment;

public static class EstablishmentDependencyInjection
{
    public static IServiceCollection AddHrEstablishmentTemporal(this IServiceCollection services)
    {
        services.AddScoped<IJobCatalogVersionService, JobCatalogVersionService>();
        services.AddScoped<IFundedPositionVersionService, FundedPositionVersionService>();
        services.AddScoped<EstablishmentAsOfService>();
        // PLAN-63 (§1): the separation party's position effects, and the repair of positions left occupied by leavers.
        services.AddScoped<HR.Core.Infrastructure.Services.Separation.SeparationHrCoreEffectsService>();
        // PLAN-74 (P-6): the free positions of a grade for a promotion, by the one definition of «free».
        services.AddScoped<PromotionPositionFinder>();
        services.AddScoped<PromotionPositionHoldService>();
        services.AddScoped<PromotionRecordService>();
        return services;
    }

    public static IServiceCollection AddHrEstablishmentPlanning(this IServiceCollection services)
    {
        services.AddScoped<IEstablishmentMetricsService, EstablishmentMetricsService>();
        services.AddScoped<IEstablishmentGapAnalysisService, EstablishmentGapAnalysisService>();
        services.AddScoped<IWorkforcePlanService, WorkforcePlanService>();
        services.AddScoped<IFinanceBudgetPort, FileFinanceBudgetPort>();
        services.AddScoped<IFinanceBudgetImportService, FinanceBudgetImportService>();
        services.AddScoped<IJobCatalogImportPort, FileJobCatalogPort>();
        services.AddScoped<IJobCatalogImportService, JobCatalogImportService>();
        services.AddScoped<IEstablishmentFinanceReconciliationService, EstablishmentFinanceReconciliationService>();
        return services;
    }
}
