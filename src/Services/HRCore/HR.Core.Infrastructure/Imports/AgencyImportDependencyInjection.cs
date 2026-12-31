using HR.Core.Infrastructure.Consumers;
using HR.Core.Infrastructure.Data;
using HRManagement.ServiceDefaults.Imports;
using MassTransit;
using Microsoft.Extensions.DependencyInjection;

namespace HR.Core.Infrastructure.Imports;

public static class AgencyImportDependencyInjection
{
    /// <summary>PLAN-82: the import of an agency's units and employees.</summary>
    public static IServiceCollection AddAgencyImport(this IServiceCollection services)
    {
        services.AddScoped(sp => new ImportBatches(
            sp.GetRequiredService<HRCoreDbContext>(), sp.GetRequiredService<IPublishEndpoint>(), ImportStepConsumer.ServiceKey));
        services.AddScoped<AgencyReferenceReader>();
        services.AddScoped<AgencyImport>();
        services.AddScoped<AgencyImportTemplate>();
        services.AddScoped<AgencyReconciliations>();
        return services;
    }
}
