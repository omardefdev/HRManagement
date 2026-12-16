using HR.Movements.Infrastructure.Sagas;
using HRManagement.MessageContracts.Commands;
using HRManagement.MessageContracts.Events;
using HRManagement.ServiceDefaults;
using HRManagement.SharedKernel.Legal;
using MassTransit;
using MassTransit.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace HRManagement.IntegrationTests;

/// <summary>FUN-003-C/E: transfer/secondment saga cancel/compensate.</summary>
[Collection("IntegrationSerial")]
public class Fun003MovementsSagaIntegrationTests
{
    [Fact]
    public async Task TransferSaga_Cancel_DispatchesCompensateTrue()
    {
        await using var env = await CreateTransferEnvAsync(
            parties: [ProcessParties.Payroll, "Slow.Party"],
            registerPartyConsumer: true);

        var id = Guid.NewGuid();
        await env.Harness.Bus.Publish<IStartTransferSaga>(new
        {
            TransferRequestId = id,
            EmployeeId = Guid.NewGuid(),
            FromOrgUnitId = Guid.NewGuid(),
            ToOrgUnitId = Guid.NewGuid(),
            ExecutedAt = DateTime.UtcNow,
            SalaryChange = (decimal?)null,
            AllowanceChange = (decimal?)null,
            CorrelationId = "fun003-trf-cancel",
            TenantId = (Guid?)null
        });

        Assert.True(await env.Harness.Published.Any<ITransferPartyCompleted>(
            x => x.Context.Message.Party == ProcessParties.Payroll
                 && x.Context.Message.TransferRequestId == id));

        await env.Harness.Bus.Publish<ICancelTransferSaga>(new
        {
            TransferRequestId = id,
            Reason = "abort",
            CorrelationId = "fun003-trf-cancel",
            TenantId = (Guid?)null
        });

        Assert.True(await env.Harness.Published.Any<IExecuteTransferParty>(
            x => x.Context.Message.Compensate
                 && x.Context.Message.Party == ProcessParties.Payroll
                 && x.Context.Message.TransferRequestId == id));
        Assert.False(await env.Harness.Published.Any<ITransferExecuted>(
            x => x.Context.Message.TransferRequestId == id));
    }

    [Fact]
    public async Task TransferSaga_Cancel_AlsoCompensatesPayroll_WhoseStepWasSentButNotAcknowledged()
    {
        // PLAN-73: Payroll may apply after the saga stopped waiting (its acknowledgement is then ignored); a cancel must reach it.
        await using var env = await CreateTransferEnvAsync(
            parties: [ProcessParties.Payroll, "Slow.Party"],
            registerPartyConsumer: false);

        var id = Guid.NewGuid();
        await env.Harness.Bus.Publish<IStartTransferSaga>(new
        {
            TransferRequestId = id,
            EmployeeId = Guid.NewGuid(),
            FromOrgUnitId = Guid.NewGuid(),
            ToOrgUnitId = Guid.NewGuid(),
            ExecutedAt = DateTime.UtcNow,
            SalaryChange = (decimal?)null,
            AllowanceChange = (decimal?)null,
            CorrelationId = "mov073-trf-cancel-pending",
            TenantId = (Guid?)null
        });
        Assert.True(await env.Harness.Published.Any<IExecuteTransferParty>(
            x => x.Context.Message.Party == ProcessParties.Payroll && !x.Context.Message.Compensate && x.Context.Message.TransferRequestId == id));

        await env.Harness.Bus.Publish<ITransferPartyFaulted>(new
        {
            TransferRequestId = id,
            EmployeeId = Guid.Empty,
            Party = "Slow.Party",
            Reason = "down",
            CorrelationId = "mov073-trf-cancel-pending",
            TenantId = (Guid?)null
        });
        Assert.True(await env.Harness.Published.Any<IProcessInterventionRequested>(x => x.Context.Message.CorrelationId == id));

        await env.Harness.Bus.Publish<ICancelTransferSaga>(new
        {
            TransferRequestId = id,
            Reason = "abort",
            CorrelationId = "mov073-trf-cancel-pending",
            TenantId = (Guid?)null
        });

        Assert.True(await env.Harness.Published.Any<IExecuteTransferParty>(
            x => x.Context.Message.Compensate && x.Context.Message.Party == ProcessParties.Payroll && x.Context.Message.TransferRequestId == id));
        // The party that faulted applied nothing and was never acknowledged as done: it is not compensated.
        Assert.False(await env.Harness.Published.Any<IExecuteTransferParty>(
            x => x.Context.Message.Compensate && x.Context.Message.Party == "Slow.Party" && x.Context.Message.TransferRequestId == id));
    }

    [Fact]
    public async Task TransferSaga_PublishesRegimeFields_OnComplete()
    {
        await using var env = await CreateTransferEnvAsync(
            parties: [ProcessParties.Payroll],
            registerPartyConsumer: true);

        var id = Guid.NewGuid();
        await env.Harness.Bus.Publish<IStartTransferSaga>(new
        {
            TransferRequestId = id,
            EmployeeId = Guid.NewGuid(),
            FromOrgUnitId = Guid.NewGuid(),
            ToOrgUnitId = Guid.NewGuid(),
            ExecutedAt = DateTime.UtcNow,
            SalaryChange = (decimal?)null,
            AllowanceChange = (decimal?)null,
            SourceLegalRegimeId = "law50",
            TargetLegalRegimeId = "law53",
            TransitionDecisionRef = "DEC-TRANSFER-2026",
            ConditionCode = "agency_reclassification",
            ConflictNotes = "Article 159 note",
            CorrelationId = "fun003-trf-regime",
            TenantId = (Guid?)null
        });

        Assert.True(await env.Harness.Published.Any<ITransferExecuted>(
            x => x.Context.Message.TransferRequestId == id
                 && x.Context.Message.FromLegalRegimeId == "law50"
                 && x.Context.Message.ToLegalRegimeId == "law53"
                 && x.Context.Message.PayrollRegimeCode == ServiceRegimeToPayrollMapper.PayrollLaw53
                 && x.Context.Message.TransitionDecisionRef == "DEC-TRANSFER-2026"
                 && x.Context.Message.ConflictNotes == "Article 159 note"));
    }

    /// <summary>
    /// PLAN-73 (P-5, P-9, P-12): the saga carries the decision's effective date, the target grade and the estimate stored with the approval to
    /// every party (Payroll compares the estimate and never pays from it), and the date and the grade on the final event; the amounts
    /// are sent empty. Payroll's party here is the stub that acknowledges (it applies no amount); the real party is proved in
    /// Mov073TransferPayEffectPostgresTests.
    /// </summary>
    [Fact]
    public async Task TransferSaga_CarriesTheDecisionDate_TheTargetGrade_AndTheApprovedEstimate()
    {
        await using var env = await CreateTransferEnvAsync(
            parties: [ProcessParties.Payroll],
            registerPartyConsumer: true);

        var id = Guid.NewGuid();
        var effective = DateOnly.FromDateTime(DateTime.UtcNow.Date);
        var start = new DateOnly(effective.Year, effective.Month, 1).AddMonths(1);
        await env.Harness.Bus.Publish<IStartTransferSaga>(new
        {
            TransferRequestId = id,
            EmployeeId = Guid.NewGuid(),
            FromOrgUnitId = Guid.NewGuid(),
            ToOrgUnitId = Guid.NewGuid(),
            ExecutedAt = DateTime.UtcNow,
            SalaryChange = (decimal?)null,
            AllowanceChange = (decimal?)null,
            SourceLegalRegimeId = "law50",
            CorrelationId = "fun003-trf-pay",
            TenantId = (Guid?)null,
            EffectiveDate = effective,
            TargetPayGradeCode = "G4",
            ApprovedPayGradeCode = "G4",
            ApprovedBaseSalary = 550_000m,
            ApprovedPayStartsFrom = start,
        });

        Assert.True(await env.Harness.Published.Any<IExecuteTransferParty>(
            x => x.Context.Message.TransferRequestId == id
                 && x.Context.Message.Party == ProcessParties.Payroll
                 && x.Context.Message.EffectiveDate == effective
                 && x.Context.Message.TargetPayGradeCode == "G4"
                 && x.Context.Message.ApprovedPayGradeCode == "G4"
                 && x.Context.Message.ApprovedBaseSalary == 550_000m
                 && x.Context.Message.ApprovedPayStartsFrom == start
                 && x.Context.Message.SalaryChange == null
                 && x.Context.Message.AllowanceChange == null));
        Assert.True(await env.Harness.Published.Any<ITransferExecuted>(
            x => x.Context.Message.TransferRequestId == id
                 && x.Context.Message.EffectiveDate == effective
                 && x.Context.Message.TargetPayGradeCode == "G4"
                 && x.Context.Message.SalaryChange == null));
    }

    [Fact]
    public async Task SecondmentSaga_PassesTheStartDate_ToItsParties()
    {
        await using var env = await CreateSecondmentEnvAsync(
            parties: [ProcessParties.Payroll],
            registerPartyConsumer: true);

        var id = Guid.NewGuid();
        var start = DateOnly.FromDateTime(DateTime.UtcNow.Date);
        await env.Harness.Bus.Publish<IStartSecondmentSaga>(new
        {
            SecondmentRequestId = id,
            EmployeeId = Guid.NewGuid(),
            ActivatedAt = DateTime.UtcNow,
            HostOrg = "جهة-مضيفة-اختبار",
            EndDate = DateTime.UtcNow.Date.AddMonths(4),
            CorrelationId = "fun003-sec-start",
            TenantId = (Guid?)null,
            StartDate = start,
        });

        Assert.True(await env.Harness.Published.Any<IExecuteSecondmentParty>(
            x => x.Context.Message.SecondmentRequestId == id && x.Context.Message.StartDate == start && !x.Context.Message.Compensate));
    }

    [Fact]
    public async Task SecondmentSaga_UsesHostOrgAndEndDate_FromStart()
    {
        await using var env = await CreateSecondmentEnvAsync(
            parties: [ProcessParties.Payroll],
            registerPartyConsumer: true);

        var id = Guid.NewGuid();
        var end = DateTime.UtcNow.Date.AddMonths(4);
        await env.Harness.Bus.Publish<IStartSecondmentSaga>(new
        {
            SecondmentRequestId = id,
            EmployeeId = Guid.NewGuid(),
            ActivatedAt = DateTime.UtcNow,
            HostOrg = "جهة-مضيفة-اختبار",
            EndDate = end,
            CorrelationId = "fun003-sec",
            TenantId = (Guid?)null
        });

        Assert.True(await env.Harness.Published.Any<ISecondmentExecuted>(
            x => x.Context.Message.SecondmentRequestId == id
                 && x.Context.Message.HostOrg == "جهة-مضيفة-اختبار"
                 && x.Context.Message.EndDate == end));
    }

    [Fact]
    public async Task SecondmentSaga_Cancel_DispatchesCompensateTrue()
    {
        await using var env = await CreateSecondmentEnvAsync(
            parties: [ProcessParties.Payroll, "Slow.Party"],
            registerPartyConsumer: true);

        var id = Guid.NewGuid();
        await env.Harness.Bus.Publish<IStartSecondmentSaga>(new
        {
            SecondmentRequestId = id,
            EmployeeId = Guid.NewGuid(),
            ActivatedAt = DateTime.UtcNow,
            HostOrg = "H",
            EndDate = DateTime.UtcNow.AddMonths(3),
            CorrelationId = "fun003-sec-cancel",
            TenantId = (Guid?)null
        });

        Assert.True(await env.Harness.Published.Any<ISecondmentPartyCompleted>(
            x => x.Context.Message.Party == ProcessParties.Payroll
                 && x.Context.Message.SecondmentRequestId == id));

        await env.Harness.Bus.Publish<ICancelSecondmentSaga>(new
        {
            SecondmentRequestId = id,
            Reason = "abort",
            CorrelationId = "fun003-sec-cancel",
            TenantId = (Guid?)null
        });

        Assert.True(await env.Harness.Published.Any<IExecuteSecondmentParty>(
            x => x.Context.Message.Compensate
                 && x.Context.Message.Party == ProcessParties.Payroll
                 && x.Context.Message.SecondmentRequestId == id));
    }

    private static async Task<SagaTestEnv> CreateTransferEnvAsync(string[] parties, bool registerPartyConsumer)
    {
        var services = new ServiceCollection();
        services.AddLogging(b => b.SetMinimumLevel(LogLevel.Warning));
        services.AddSingleton<SagaMetrics>();
        services.Configure<TransferSagaOptions>(o =>
        {
            o.MandatoryParties = parties;
            o.PartyTimeoutMinutes = 30;
        });

        services.AddMassTransitTestHarness(cfg =>
        {
            cfg.AddSagaStateMachine<TransferStateMachine, TransferSagaState>().InMemoryRepository();
            if (registerPartyConsumer)
                cfg.AddConsumer<TestPayrollTransferPartyConsumer>();
            cfg.UsingInMemory((context, busCfg) =>
            {
                busCfg.UseDelayedMessageScheduler();
                busCfg.ConfigureEndpoints(context);
            });
        });

        var provider = services.BuildServiceProvider(true);
        var harness = provider.GetRequiredService<ITestHarness>();
        await harness.Start();
        return new SagaTestEnv(provider, harness);
    }

    private static async Task<SagaTestEnv> CreateSecondmentEnvAsync(string[] parties, bool registerPartyConsumer)
    {
        var services = new ServiceCollection();
        services.AddLogging(b => b.SetMinimumLevel(LogLevel.Warning));
        services.AddSingleton<SagaMetrics>();
        services.Configure<SecondmentSagaOptions>(o =>
        {
            o.MandatoryParties = parties;
            o.PartyTimeoutMinutes = 30;
        });

        services.AddMassTransitTestHarness(cfg =>
        {
            cfg.AddSagaStateMachine<SecondmentStateMachine, SecondmentSagaState>().InMemoryRepository();
            if (registerPartyConsumer)
                cfg.AddConsumer<TestPayrollSecondmentPartyConsumer>();
            cfg.UsingInMemory((context, busCfg) =>
            {
                busCfg.UseDelayedMessageScheduler();
                busCfg.ConfigureEndpoints(context);
            });
        });

        var provider = services.BuildServiceProvider(true);
        var harness = provider.GetRequiredService<ITestHarness>();
        await harness.Start();
        return new SagaTestEnv(provider, harness);
    }

    private sealed class SagaTestEnv(ServiceProvider provider, ITestHarness harness) : IAsyncDisposable
    {
        public ITestHarness Harness => harness;
        public async ValueTask DisposeAsync()
        {
            await harness.Stop();
            await provider.DisposeAsync();
        }
    }

    private sealed class TestPayrollTransferPartyConsumer : IConsumer<IExecuteTransferParty>
    {
        public async Task Consume(ConsumeContext<IExecuteTransferParty> context)
        {
            var m = context.Message;
            if (!string.Equals(m.Party, ProcessParties.Payroll, StringComparison.OrdinalIgnoreCase))
                return;
            await context.Publish<ITransferPartyCompleted>(new
            {
                m.TransferRequestId,
                m.EmployeeId,
                m.Party,
                EvidenceRef = m.Compensate ? "test:compensate" : "payroll:test",
                m.CorrelationId,
                m.TenantId
            });
        }
    }

    private sealed class TestPayrollSecondmentPartyConsumer : IConsumer<IExecuteSecondmentParty>
    {
        public async Task Consume(ConsumeContext<IExecuteSecondmentParty> context)
        {
            var m = context.Message;
            if (!string.Equals(m.Party, ProcessParties.Payroll, StringComparison.OrdinalIgnoreCase))
                return;
            await context.Publish<ISecondmentPartyCompleted>(new
            {
                m.SecondmentRequestId,
                m.EmployeeId,
                m.Party,
                EvidenceRef = m.Compensate ? "test:compensate" : "payroll:test",
                m.CorrelationId,
                m.TenantId
            });
        }
    }
}
