using Microsoft.Extensions.DependencyInjection;
using Payroll.Application;
using Payroll.Application.Abstractions;
using Payroll.Infrastructure.Imports;
using Payroll.Infrastructure.Integration;
using Payroll.Infrastructure.Repositories;
using Payroll.Infrastructure.Services;
using HRManagement.Integration.FileAdapters;
using HRManagement.ServiceDefaults;
using HRManagement.ServiceDefaults.Integration;

namespace Payroll.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddPayrollInfrastructure(this IServiceCollection services, Microsoft.Extensions.Configuration.IConfiguration? configuration = null)
    {
        services.AddPayrollApplication();
        services.AddScoped<IPayrollRepository, PayrollRepository>();
        // PLAN-78 (P-9): the medical compensation requests (their consumer, the approver's decision, a revision).
        services.AddScoped<Services.MedicalCompensationService>();
        services.AddScoped<IPayrollEventPublisher, PayrollEventPublisher>();
        services.AddScoped<IPayProfileChangeEventPublisher, PayProfileChangeEventPublisher>();
        services.AddScoped<IMovementPayEffectEventPublisher, MovementPayEffectEventPublisher>();
        services.AddScoped<IEmployeeLookup, EmployeeLookupService>();
        services.AddScoped<IPayrollNationalScopeGuard, PayrollNationalScopeGuard>();
        services.AddScoped<IPaymentDisbursementGate, Services.PaymentDisbursementGate>();
        services.AddScoped<IPayrollLegalControlGuard, PayrollLegalControlGuard>();
        services.AddScoped<PayrollExternalExportService>();
        services.AddScoped<PaymentOrderService>();
        services.AddScoped<IPaymentOrderCoordinator, PaymentOrderCoordinator>();
        // PLAN-58 (§2): the bank file of each sending, built from its orders and stored.
        services.AddScoped<PaymentBatchFileWriter>();
        services.AddScoped<IPaymentBatchFileWriter>(sp => sp.GetRequiredService<PaymentBatchFileWriter>());
        services.AddScoped<IBankReconciliationCoordinator, BankReconciliationCoordinator>();
        services.AddScoped<BankReconciliationService>();
        services.AddScoped<ExportJobs.IPayrollExportJobService, ExportJobs.PayrollExportJobService>();
        // PLAN-82 (P-7): the salaries and the accounts of an agency's file, and the bank's file.
        services.AddPayImport();
        // PLAN-84 (P-5): a new pay grade's code is checked against HR.Core's reference (the client is registered below).
        services.AddScoped<IPayGradeReferenceCheck, HrCoreGradeReferenceCheck>();

        if (configuration is not null)
        {
            services.AddExportJobInfrastructure(configuration);
            services.Configure<Payroll.Application.Options.PayrollBatchOptions>(
                configuration.GetSection(Payroll.Application.Options.PayrollBatchOptions.SectionName));
            services.Configure<Payroll.Application.Options.PayrollActivationOptions>(
                configuration.GetSection(Payroll.Application.Options.PayrollActivationOptions.SectionName));
            // PLAN-80 (P-7, D-TBH-8): the mission allowance's switch, off unless the host's configuration turns it on.
            services.Configure<Payroll.Application.Options.MissionAllowanceOptions>(
                configuration.GetSection(Payroll.Application.Options.MissionAllowanceOptions.SectionName));
            services.AddHrPayrollExternalIntegrations(configuration);
            services.AddHrCoreLookupClient(configuration);
            services.AddHrCoreServiceRegimeClient(configuration);
            // PLAN-64 (§3): a settlement's recalculation reads HR.Core's service record again.
            services.AddHrCoreServiceRecordClient(configuration);
            // PLAN-84 (P-5): the reference lookup of a grade's code (scope hr-core.lookup, which svc-payroll holds).
            services.AddHrCoreReferenceClient(configuration);
        }
        else
        {
            services.AddHrCoreServiceRecordClient(null);
            services.AddHrCoreReferenceClient(null);
            services.AddHttpClient(HrCoreLookupClient.HttpClientName);
            services.AddScoped<IHrCoreLookupClient, HrCoreLookupClient>();
            services.Configure<HRManagement.SharedKernel.Exports.ExportJobOptions>(_ => { });
            services.AddSingleton<IExportArtifactStore, LocalExportArtifactStore>();
        }

        return services;
    }
}
