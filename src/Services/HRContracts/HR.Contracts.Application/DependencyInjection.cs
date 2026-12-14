using FluentValidation;
using MediatR;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace HR.Contracts.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddHrContractsApplication(this IServiceCollection services)
    {
        services.AddMediatR(cfg => cfg.RegisterServicesFromAssembly(typeof(DependencyInjection).Assembly));
        services.AddValidatorsFromAssembly(typeof(DependencyInjection).Assembly);
        services.AddTransient(typeof(IPipelineBehavior<,>), typeof(ValidationBehavior<,>));
        // PLAN-60: the one creation path of a separation, and the Separation section (defaults when it is absent).
        services.AddOptions<Features.SeparationRecords.SeparationOptions>();
        services.AddScoped<Features.SeparationRecords.SeparationRecordFactory>();
        services.AddScoped<Features.SeparationRecords.SeparationApprovalService>();
        // PLAN-61 (§1): the separation types catalog of the employee's service regime (HR.Core's active-regime client, fail-closed).
        services.AddScoped<Services.SeparationTypeCatalog>();
        // PLAN-60 (§5): Damascus's «today». The web host's AddHrLocalization registers the calendar first; a test host gets the default.
        services.TryAddSingleton(TimeProvider.System);
        services.TryAddSingleton<HRManagement.ServiceDefaults.Localization.ICalendarService>(
            _ => new HRManagement.ServiceDefaults.Localization.DamascusCalendarService());
        services.TryAddSingleton<Features.SeparationRecords.SeparationClock>();
        // PLAN-71 (P-5, P-6): the year's entitlement, its opening and closing, through the ledger (defaults when the Leave section is absent).
        services.AddOptions<Services.LeaveAccrualOptions>();
        services.AddOptions<Services.LeaveYearOpeningOptions>();
        services.AddScoped<Services.LeaveEntitlementService>();
        services.AddScoped<Services.LeaveYearClosingService>();
        services.AddScoped<Services.LeaveYearRunner>();
        // PLAN-71 (P-7): corrections and the opening file, each by two people.
        services.AddOptions<Services.LeaveAdjustmentOptions>();
        services.AddOptions<Services.LeaveOpeningImportOptions>();
        services.AddScoped<Services.LeaveAdjustmentService>();
        services.AddScoped<Services.LeaveOpeningBalanceImport>();
        // PLAN-71 (P-10): the integrity report of approved leave requests, and their repair by two people.
        services.AddScoped<Services.LeaveIntegrityService>();
        return services;
    }
}
