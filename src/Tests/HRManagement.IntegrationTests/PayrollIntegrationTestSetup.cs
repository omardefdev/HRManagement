using HRManagement.SharedKernel.Legal;
using HRManagement.TestSupport;
using HRManagement.TestSupport.Integration;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Moq;
using Payroll.Application;
using Payroll.Application.Abstractions;
using Payroll.Application.Options;
using Payroll.Infrastructure.Repositories;
using Payroll.Infrastructure.Services;

namespace HRManagement.IntegrationTests;

internal static class PayrollIntegrationTestSetup
{
    public static void AddPayrollConsumerServices(IServiceCollection services)
    {
        services.AddSingleton<IConfiguration>(new ConfigurationBuilder().Build());
        services.AddScoped<IPayrollRepository, PayrollRepository>();
        services.AddPayrollApplication();

        services.AddScoped<IPaymentDisbursementGate, PaymentDisbursementGate>();
        services.Configure<PayrollBatchOptions>(o =>
        {
            o.MaxDegreeOfParallelism = 1;
            o.PartitionQueueCapacity = 4;
            o.BulkWriteSize = 25;
            o.DefaultPartitionSize = 200;
        });
        services.AddSingleton(Mock.Of<IPayrollEventPublisher>());
        // PLAN-53: the salary change events are recorded, not sent (the outbox itself is proved on the stack and in Iam053*PostgreSql*).
        services.TryAddSingleton<RecordingPayProfileChangeEvents>();
        services.TryAddScoped<IPayProfileChangeEventPublisher>(sp => sp.GetRequiredService<RecordingPayProfileChangeEvents>());
        // PLAN-73: a movement's IMovementPayEffectApplied, staged on the host's bus (the harness, or the outbox of a real host).
        services.TryAddScoped<IMovementPayEffectEventPublisher, Payroll.Infrastructure.Integration.MovementPayEffectEventPublisher>();
        // QA-034 (moved from PLAN-59): the calculator asks HR.Core for service-regime payroll blockers and refuses without
        // a client; integration hosts get the declared fake (nobody blocked). The blocked path itself is PLAN-59.
        services.TryAddScoped<IHrCoreServiceRegimeClient, FakeHrCoreServiceRegimeClient>();
        // PLAN-64 (P-5): a settlement passes the interim gate as a run does; integration hosts hold the real catalog's exceptions.
        services.TryAddSingleton<IPayrollLegalControlGuard>(new Pay054CatalogGuard());
        // PLAN-64 (P-7): a recalculation reads HR.Core's service record; a host that does not recalculate holds the refusing client.
        services.TryAddSingleton<HRManagement.ServiceDefaults.Integration.IHrCoreServiceRecordClient,
            HRManagement.ServiceDefaults.Integration.UnavailableHrCoreServiceRecordClient>();
        services.AddScoped<PaymentOrderService>();
        services.AddScoped<IPaymentOrderCoordinator, PaymentOrderCoordinator>();
        services.AddScoped<PaymentBatchFileWriter>();
        services.AddScoped<IPaymentBatchFileWriter>(sp => sp.GetRequiredService<PaymentBatchFileWriter>());
        services.AddScoped<BankReconciliationService>();
        services.AddScoped<IBankReconciliationCoordinator, BankReconciliationCoordinator>();
        services.AddSingleton<IHostEnvironment>(_ =>
        {
            var env = new Mock<IHostEnvironment>();
            env.Setup(e => e.ContentRootPath).Returns(RepoPaths.Root);
            env.Setup(e => e.EnvironmentName).Returns(Environments.Development);
            env.Setup(e => e.ApplicationName).Returns("Payroll.IntegrationTests");
            return env.Object;
        });
    }
}
