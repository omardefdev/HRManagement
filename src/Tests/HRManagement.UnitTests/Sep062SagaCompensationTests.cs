using HR.Contracts.Infrastructure.Sagas;
using HRManagement.MessageContracts.Commands;
using HRManagement.ServiceDefaults;
using MassTransit;
using MassTransit.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace HRManagement.UnitTests;

/// <summary>
/// PLAN-62 (§1, the independent review's M1): a separation cancelled through its intervention after the Auth.Directory party faulted
/// compensates that party too — its cut-off may have taken roles and disabled the user before the fault, and its compensation gives
/// back only what its snapshot owns. Another faulted party is not compensated here (its compensation by marker is PLAN-63's).
/// </summary>
public sealed class Sep062SagaCompensationTests
{
    private static async Task<(ServiceProvider Provider, ITestHarness Harness)> StartAsync(params string[] parties)
    {
        var services = new ServiceCollection();
        services.AddLogging(b => b.SetMinimumLevel(LogLevel.Warning));
        services.AddSingleton<SagaMetrics>();
        services.Configure<SeparationSagaOptions>(o =>
        {
            o.MandatoryParties = parties;
            o.PartyTimeoutMinutes = 30;
        });
        services.AddMassTransitTestHarness(cfg =>
        {
            cfg.AddSagaStateMachine<SeparationStateMachine, SeparationSagaState>().InMemoryRepository();
            cfg.UsingInMemory((context, bus) =>
            {
                bus.UseDelayedMessageScheduler();
                bus.ConfigureEndpoints(context);
            });
        });
        var provider = services.BuildServiceProvider(true);
        var harness = provider.GetRequiredService<ITestHarness>();
        // As QA-034 (D-QA-14) found for Hcm029CandidateAcceptedV4Tests: Published.Any() returns false once the bus has been idle for
        // the harness's inactivity window, and in the full unit run on a CI runner the in-memory delivery can start later than that
        // window (failed twice on PLAN-70's PR, green in every local run). The assertions are unchanged; the harness only waits long
        // enough for a loaded machine.
        harness.TestInactivityTimeout = TimeSpan.FromSeconds(30);
        harness.TestTimeout = TimeSpan.FromSeconds(90);
        await harness.Start();
        return (provider, harness);
    }

    private static async Task<List<string>> CompensatedPartiesAfterAsync(string faultedParty, string completedParty)
    {
        var (provider, harness) = await StartAsync(completedParty, faultedParty);
        try
        {
            var separation = Guid.NewGuid();
            var employee = Guid.NewGuid();
            var tenant = Guid.NewGuid();
            await harness.Bus.Publish<IStartSeparationSaga>(new
            {
                SeparationRecordId = separation,
                EmployeeId = employee,
                SeparationType = "Termination",
                EffectiveDate = DateTime.UtcNow,
                ContractId = (Guid?)null,
                CorrelationId = separation.ToString(),
                TenantId = tenant,
                RemainingLeaveDays = 0
            });
            Assert.True(await harness.Published.Any<IExecuteSeparationParty>(x => x.Context.Message.SeparationRecordId == separation && !x.Context.Message.Compensate));

            await harness.Bus.Publish<ISeparationPartyCompleted>(new
            {
                SeparationRecordId = separation,
                EmployeeId = employee,
                Party = completedParty,
                EvidenceRef = "done",
                CorrelationId = separation.ToString(),
                TenantId = tenant
            });
            await harness.Bus.Publish<ISeparationPartyFaulted>(new
            {
                SeparationRecordId = separation,
                EmployeeId = employee,
                Party = faultedParty,
                Reason = "fault after the snapshot",
                CorrelationId = separation.ToString(),
                TenantId = tenant
            });
            Assert.True(await harness.Published.Any<IProcessInterventionRequested>(x => x.Context.Message.CorrelationId == separation));

            await harness.Bus.Publish<ICancelSeparationSaga>(new
            {
                SeparationRecordId = separation,
                Reason = "AC-SEP-62: cancelled through the intervention",
                CorrelationId = separation.ToString(),
                TenantId = tenant
            });
            Assert.True(await harness.Published.Any<IExecuteSeparationParty>(x => x.Context.Message.SeparationRecordId == separation && x.Context.Message.Compensate));
            await harness.InactivityTask;
            return harness.Published.Select<IExecuteSeparationParty>()
                .Where(x => x.Context.Message.SeparationRecordId == separation && x.Context.Message.Compensate)
                .Select(x => x.Context.Message.Party)
                .ToList();
        }
        finally
        {
            await harness.Stop();
            await provider.DisposeAsync();
        }
    }

    [Fact]
    public async Task A_cancel_after_the_Auth_party_faulted_compensates_it_with_the_parties_that_completed()
    {
        var compensated = await CompensatedPartiesAfterAsync(ProcessParties.AuthDirectory, ProcessParties.Payroll);
        Assert.Equal([ProcessParties.AuthDirectory, ProcessParties.Payroll], compensated);
    }

    [Fact]
    public async Task A_cancel_after_another_party_faulted_compensates_only_the_parties_that_completed()
    {
        var compensated = await CompensatedPartiesAfterAsync(ProcessParties.Payroll, ProcessParties.AuthDirectory);
        Assert.Equal([ProcessParties.AuthDirectory], compensated);
    }
}
