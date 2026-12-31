using HRManagement.ServiceDefaults.Imports;
using MassTransit;
using Microsoft.Extensions.DependencyInjection;
using Payroll.Infrastructure.Consumers;
using Payroll.Infrastructure.Data;

namespace Payroll.Infrastructure.Imports;

public static class PayImportDependencyInjection
{
    /// <summary>PLAN-82 (P-7): the salaries and the accounts of an agency's file, and the bank's file.</summary>
    public static IServiceCollection AddPayImport(this IServiceCollection services)
    {
        services.AddScoped(sp => new ImportBatches(
            sp.GetRequiredService<PayrollDbContext>(), sp.GetRequiredService<IPublishEndpoint>(), ImportStepConsumer.ServiceKey));
        services.AddScoped<PayImport>();
        services.AddScoped<BankFileImport>();
        services.AddScoped<PayImportTemplate>();
        return services;
    }
}
