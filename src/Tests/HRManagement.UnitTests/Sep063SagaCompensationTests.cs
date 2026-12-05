using HR.Contracts.Infrastructure.Sagas;
using HRManagement.MessageContracts.Commands;
using HRManagement.MessageContracts.Events;
using HRManagement.ServiceDefaults;
using MassTransit;
using MassTransit.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace HRManagement.UnitTests;

/// <summary>
/// PLAN-63 (§2, P-5): the separation saga keeps its mode across interventions — a resume of a compensation compensates, never executes;
/// an acknowledgement counts only in the saga's mode; a late one is recorded while an intervention waits and ends the saga by its mode;
/// an execution acknowledged after the cancel is answered with its compensation (AC-SEP-62g's held command); a compensation times out
/// into an intervention; the end publishes the record's finalization (Cancelled); a compensation never publishes ISeparationCompleted; a
/// saga started before this release is never compensated by the new rules; a cancel that arrives before the start is redelivered.
/// </summary>
public sealed class Sep063SagaCompensationTests
{
    private const string A = ProcessParties.Payroll;
    private const string B = ProcessParties.IdCard;

    private sealed class Rig(ServiceProvider provider, ITestHarness harness) : IAsyncDisposable
    {
        public ITestHarness Harness { get; } = harness;
        public Guid Separation { get; } = Guid.NewGuid();
        public Guid Employee { get; } = Guid.NewGuid();
        public Guid Tenant { get; } = Guid.NewGuid();

        public ISagaStateMachineTestHarness<SeparationStateMachine, SeparationSagaState> Saga =>
            Harness.GetSagaStateMachineHarness<SeparationStateMachine, SeparationSagaState>();

        public Task StartAsync(string? decision = "DEC-SEP-2026-00042") => Harness.Bus.Publish<IStartSeparationSaga>(new
        {
            SeparationRecordId = Separation,
            EmployeeId = Employee,
            SeparationType = "Termination",
            EffectiveDate = DateTime.UtcNow.Date,
            ContractId = (Guid?)null,
            CorrelationId = Separation.ToString(),
            TenantId = Tenant,
            RemainingLeaveDays = 0,
            DecisionNumber = decision,
            SchemaVersion = 3
        });

        public Task AckAsync(string party, bool compensated) => Harness.Bus.Publish<ISeparationPartyCompleted>(new
        {
            SeparationRecordId = Separation,
            EmployeeId = Employee,
            Party = party,
            EvidenceRef = compensated ? $"{party}:compensate" : $"{party}:ack",
            CorrelationId = Separation.ToString(),
            TenantId = Tenant,
            Compensated = compensated
        });

        public Task FaultAsync(string party, bool compensated) => Harness.Bus.Publish<ISeparationPartyFaulted>(new
        {
            SeparationRecordId = Separation,
            EmployeeId = Employee,
            Party = party,
            Reason = compensated ? "compensation refused" : "execution refused",
            CorrelationId = Separation.ToString(),
            TenantId = Tenant,
            Compensated = compensated
        });

        public Task CancelAsync() => Harness.Bus.Publish<ICancelSeparationSaga>(new
        {
            SeparationRecordId = Separation,
            Reason = "AC-SEP-63: the executing separation is cancelled",
            CorrelationId = Separation.ToString(),
            TenantId = Tenant
        });

        public Task ResumeAsync() => Harness.Bus.Publish<IResumeSeparationSaga>(new
        {
            SeparationRecordId = Separation,
            CorrelationId = Separation.ToString(),
            TenantId = Tenant
        });

        public async Task<SeparationSagaState> InStateAsync(Func<SeparationStateMachine, State> state)
        {
            var id = await Saga.Exists(Separation, state, TimeSpan.FromSeconds(10));
            Assert.True(id.HasValue, $"the saga never reached {state(Saga.StateMachine).Name}");
            return Saga.Sagas.Contains(Separation)!;
        }

        /// <summary>The harness's inactivity task completes once; later waits let the in-memory bus deliver what is in flight.</summary>
        public Task SettleAsync() => Task.Delay(TimeSpan.FromMilliseconds(600));

        /// <summary>Polls the published commands (the harness's own <c>Any</c> stops waiting once the harness was inactive once).</summary>
        public async Task CommandedAsync(string party, bool compensate)
        {
            var until = DateTime.UtcNow.AddSeconds(10);
            while (DateTime.UtcNow < until)
            {
                if (Commands().Contains((party, compensate)))
                    return;
                await Task.Delay(50);
            }

            Assert.Fail($"no command {party} compensate={compensate}");
        }

        public List<(string Party, bool Compensate)> Commands() =>
            Harness.Published.Select<IExecuteSeparationParty>()
                .Where(x => x.Context.Message.SeparationRecordId == Separation)
                .Select(x => (x.Context.Message.Party, x.Context.Message.Compensate))
                .ToList();

        public int Count<T>(Func<T, bool> where) where T : class =>
            Harness.Published.Select<T>().Count(x => where(x.Context.Message));

        public async ValueTask DisposeAsync()
        {
            await Harness.Stop();
            await provider.DisposeAsync();
        }
    }

    private static async Task<Rig> StartRigAsync(string[] parties, string[]? legacy = null)
    {
        var services = new ServiceCollection();
        services.AddLogging(b => b.SetMinimumLevel(LogLevel.Warning));
        services.AddSingleton<SagaMetrics>();
        services.Configure<SeparationSagaOptions>(o =>
        {
            o.MandatoryParties = parties;
            o.PartyTimeoutMinutes = 30;
            o.LegacyCompensationAckParties = legacy ?? [];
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
        await harness.Start();
        return new Rig(provider, harness);
    }

    [Fact]
    public async Task The_start_carries_the_decision_number_to_every_party_and_marks_the_saga_as_compensating_by_marker()
    {
        await using var rig = await StartRigAsync([A, B]);
        await rig.StartAsync();
        var saga = await rig.InStateAsync(m => m.AwaitingParties);
        await rig.SettleAsync();

        Assert.True(saga.CompensatesByMarker);
        Assert.False(saga.IsCompensating);
        Assert.Equal("DEC-SEP-2026-00042", saga.DecisionNumber);
        var executions = rig.Harness.Published.Select<IExecuteSeparationParty>()
            .Where(x => x.Context.Message.SeparationRecordId == rig.Separation).ToList();
        Assert.Equal(2, executions.Count);
        Assert.All(executions, x => Assert.Equal("DEC-SEP-2026-00042", x.Context.Message.DecisionNumber));
    }

    [Fact]
    public async Task A_resume_after_a_compensations_fault_compensates_again_and_never_executes_the_separation()
    {
        await using var rig = await StartRigAsync([A, B]);
        await rig.StartAsync();
        await rig.InStateAsync(m => m.AwaitingParties);
        await rig.AckAsync(A, compensated: false);
        await rig.AckAsync(B, compensated: false);
        await rig.InStateAsync(m => m.Completed);

        // A second saga: the cancel comes while it executes.
        await using var second = await StartRigAsync([A, B]);
        await second.StartAsync();
        await second.InStateAsync(m => m.AwaitingParties);
        await second.AckAsync(A, compensated: false);
        await second.SettleAsync();
        await second.CancelAsync();
        var compensating = await second.InStateAsync(m => m.Compensating);
        Assert.True(compensating.IsCompensating);

        await second.FaultAsync(A, compensated: true);
        var waiting = await second.InStateAsync(m => m.AwaitingIntervention);
        Assert.True(waiting.IsCompensating);
        await second.SettleAsync();
        var before = second.Commands().Count;

        await second.ResumeAsync();
        await second.InStateAsync(m => m.Compensating);
        await second.SettleAsync();
        var resent = second.Commands().Skip(before).ToList();
        Assert.Equal([(A, true)], resent);
        Assert.DoesNotContain(second.Commands().SkipWhile(c => !c.Compensate), c => !c.Compensate);

        await second.AckAsync(A, compensated: true);
        var cancelled = await second.InStateAsync(m => m.Cancelled);
        await second.SettleAsync();
        Assert.True(cancelled.IsCompensating);
        Assert.Equal(0, second.Count<ISeparationCompleted>(c => c.SeparationRecordId == second.Separation));
        Assert.Equal(1, second.Count<ISeparationSagaFinalized>(f => f.SeparationRecordId == second.Separation && f.Cancelled && !f.Success));
    }

    [Fact]
    public async Task A_late_execution_acknowledgement_in_an_intervention_is_recorded_and_completes_the_saga()
    {
        await using var rig = await StartRigAsync([A, B]);
        await rig.StartAsync();
        await rig.InStateAsync(m => m.AwaitingParties);
        await rig.AckAsync(A, compensated: false);
        await rig.FaultAsync(B, compensated: false);
        await rig.InStateAsync(m => m.AwaitingIntervention);
        await rig.SettleAsync();
        var before = rig.Commands().Count;

        // B's retry succeeded after all: its acknowledgement is not lost — nothing is pending any more, the saga completes by itself.
        await rig.AckAsync(B, compensated: false);
        var completed = await rig.InStateAsync(m => m.Completed);
        await rig.SettleAsync();
        Assert.Equal("", completed.PendingParties);
        Assert.Equal(before, rig.Commands().Count);
        Assert.Equal(1, rig.Count<ISeparationCompleted>(c => c.SeparationRecordId == rig.Separation));
        Assert.Equal(1, rig.Count<ISeparationSagaFinalized>(f => f.SeparationRecordId == rig.Separation && f.Success));
    }

    [Fact]
    public async Task A_late_compensation_acknowledgement_in_an_intervention_ends_the_compensation()
    {
        await using var rig = await StartRigAsync([A, B]);
        await rig.StartAsync();
        await rig.InStateAsync(m => m.AwaitingParties);
        await rig.AckAsync(A, compensated: false);
        await rig.AckAsync(B, compensated: false);
        await rig.InStateAsync(m => m.Completed);
        // The cancel of a completed saga is ignored (the record's command refuses it first).
        await rig.CancelAsync();
        await rig.SettleAsync();
        Assert.Equal(0, rig.Commands().Count(c => c.Compensate));

        await using var second = await StartRigAsync([A, B]);
        await second.StartAsync();
        await second.InStateAsync(m => m.AwaitingParties);
        await second.AckAsync(A, compensated: false);
        await second.FaultAsync(B, compensated: false);
        await second.InStateAsync(m => m.AwaitingIntervention);
        await second.CancelAsync();
        await second.InStateAsync(m => m.Compensating);
        await second.FaultAsync(A, compensated: true);
        await second.InStateAsync(m => m.AwaitingIntervention);
        await second.SettleAsync();
        var before = second.Commands().Count;

        await second.AckAsync(A, compensated: true);
        var cancelled = await second.InStateAsync(m => m.Cancelled);
        await second.SettleAsync();
        Assert.Equal(before, second.Commands().Count);
        Assert.True(cancelled.IsCompensating);
        Assert.Equal(0, second.Count<ISeparationCompleted>(c => c.SeparationRecordId == second.Separation));
        Assert.Equal(1, second.Count<ISeparationSagaFinalized>(f => f.SeparationRecordId == second.Separation && f.Cancelled));
    }

    [Fact]
    public async Task An_acknowledgement_in_the_wrong_mode_counts_for_nothing()
    {
        await using var rig = await StartRigAsync([A, B]);
        await rig.StartAsync();
        await rig.InStateAsync(m => m.AwaitingParties);
        // A compensation's acknowledgement while executing: A stays pending.
        await rig.AckAsync(A, compensated: true);
        await rig.FaultAsync(B, compensated: true);
        await rig.SettleAsync();
        var saga = await rig.InStateAsync(m => m.AwaitingParties);
        Assert.Contains(A, saga.PendingParties);
        Assert.Contains(B, saga.PendingParties);
        Assert.Equal("", saga.CompletedParties);
    }

    [Fact]
    public async Task An_execution_acknowledged_after_the_cancel_is_answered_with_its_compensation_which_the_cancel_waits_for()
    {
        await using var rig = await StartRigAsync([A, B]);
        await rig.StartAsync();
        await rig.InStateAsync(m => m.AwaitingParties);
        await rig.AckAsync(A, compensated: false);
        await rig.SettleAsync();
        await rig.CancelAsync();
        await rig.InStateAsync(m => m.Compensating);
        await rig.SettleAsync();
        Assert.Equal([(A, true)], rig.Commands().Where(c => c.Compensate).ToList());

        // B's command was held behind the cancel: it executes now — answered with B's compensation.
        await rig.AckAsync(B, compensated: false);
        await rig.CommandedAsync(B, compensate: true);
        var saga = await rig.InStateAsync(m => m.Compensating);
        Assert.Contains(B, saga.PendingParties);

        await rig.AckAsync(A, compensated: true);
        await rig.SettleAsync();
        Assert.Equal(SagaStateName(rig, m => m.Compensating), (await rig.InStateAsync(m => m.Compensating)).CurrentState);
        await rig.AckAsync(B, compensated: true);
        await rig.InStateAsync(m => m.Cancelled);
        await rig.SettleAsync();
        Assert.Equal(0, rig.Count<ISeparationCompleted>(c => c.SeparationRecordId == rig.Separation));
    }

    [Fact]
    public async Task An_execution_acknowledged_after_the_end_of_the_compensation_is_compensated_too()
    {
        await using var rig = await StartRigAsync([A, B]);
        await rig.StartAsync();
        await rig.InStateAsync(m => m.AwaitingParties);
        await rig.AckAsync(A, compensated: false);
        await rig.SettleAsync();
        await rig.CancelAsync();
        await rig.InStateAsync(m => m.Compensating);
        await rig.AckAsync(A, compensated: true);
        await rig.InStateAsync(m => m.Cancelled);
        await rig.SettleAsync();

        // AC-SEP-62g's finding: the held command runs after the saga ended.
        await rig.AckAsync(B, compensated: false);
        await rig.CommandedAsync(B, compensate: true);
        Assert.Equal(1, rig.Count<ISeparationSagaFinalized>(f => f.SeparationRecordId == rig.Separation && f.Cancelled));
        Assert.Equal(0, rig.Count<ISeparationCompleted>(c => c.SeparationRecordId == rig.Separation));
    }

    [Fact]
    public async Task An_executions_fault_during_the_compensation_undid_nothing_and_opens_no_intervention()
    {
        await using var rig = await StartRigAsync([A, B]);
        await rig.StartAsync();
        await rig.InStateAsync(m => m.AwaitingParties);
        await rig.AckAsync(A, compensated: false);
        await rig.SettleAsync();
        await rig.CancelAsync();
        await rig.InStateAsync(m => m.Compensating);
        await rig.FaultAsync(B, compensated: false);
        await rig.SettleAsync();
        await rig.InStateAsync(m => m.Compensating);
        Assert.Equal(0, rig.Count<IProcessInterventionRequested>(i => i.CorrelationId == rig.Separation));
    }

    [Fact]
    public async Task The_compensation_times_out_into_an_intervention_and_keeps_its_mode()
    {
        await using var rig = await StartRigAsync([A, B]);
        await rig.StartAsync();
        await rig.InStateAsync(m => m.AwaitingParties);
        await rig.AckAsync(A, compensated: false);
        await rig.SettleAsync();
        await rig.CancelAsync();
        var compensating = await rig.InStateAsync(m => m.Compensating);
        await rig.SettleAsync();
        Assert.NotNull(compensating.TimeoutTokenId);

        // The scheduled timeout, delivered now with its token (the schedule's 30 minutes are not waited for).
        var endpoint = await rig.Harness.Bus.GetSendEndpoint(new Uri($"queue:{DefaultEndpointNameFormatter.Instance.Saga<SeparationSagaState>()}"));
        await endpoint.Send(new SeparationPartyTimeoutMsg { SeparationRecordId = rig.Separation, Party = "*" },
            x => x.Headers.Set(MessageHeaders.SchedulingTokenId, compensating.TimeoutTokenId!.Value.ToString()));

        var waiting = await rig.InStateAsync(m => m.AwaitingIntervention);
        await rig.SettleAsync();
        Assert.True(waiting.IsCompensating);
        Assert.Equal(SeparationStateMachine.CompensationTimeoutReason, waiting.LastFaultReason);
        Assert.Equal(1, rig.Count<IProcessInterventionRequested>(i => i.CorrelationId == rig.Separation
                                                                       && i.Reason == SeparationStateMachine.CompensationTimeoutReason));
    }

    [Fact]
    public async Task A_cancel_compensates_HR_Contracts_always_and_last_with_the_parties_that_completed_in_reverse()
    {
        await using var rig = await StartRigAsync([ProcessParties.Contracts, A, B]);
        await rig.StartAsync();
        await rig.InStateAsync(m => m.AwaitingParties);
        await rig.AckAsync(B, compensated: false);
        await rig.AckAsync(A, compensated: false);
        await rig.SettleAsync();
        await rig.CancelAsync();
        await rig.InStateAsync(m => m.Compensating);
        await rig.SettleAsync();
        Assert.Equal([A, B, ProcessParties.Contracts], rig.Commands().Where(c => c.Compensate).Select(c => c.Party).ToList());
    }

    [Fact]
    public async Task A_saga_started_before_this_release_is_never_compensated_by_the_new_rules()
    {
        await using var rig = await StartRigAsync([A, B]);
        await rig.StartAsync();
        var saga = await rig.InStateAsync(m => m.AwaitingParties);
        await rig.AckAsync(A, compensated: false);
        await rig.SettleAsync();
        saga.CompensatesByMarker = false; // as the migration leaves every older row

        await rig.CancelAsync();
        var waiting = await rig.InStateAsync(m => m.AwaitingIntervention);
        await rig.SettleAsync();
        Assert.False(waiting.IsCompensating);
        Assert.DoesNotContain(rig.Commands(), c => c.Compensate);
        Assert.Equal(1, rig.Count<IProcessInterventionRequested>(i => i.CorrelationId == rig.Separation
                                                                       && i.Reason == SeparationStateMachine.LegacySagaReason));
    }

    [Fact]
    public async Task A_listed_older_party_acknowledges_a_compensation_without_the_flag()
    {
        await using var rig = await StartRigAsync([A, B], legacy: [A]);
        await rig.StartAsync();
        await rig.InStateAsync(m => m.AwaitingParties);
        await rig.AckAsync(A, compensated: false);
        await rig.AckAsync(B, compensated: false);
        await rig.InStateAsync(m => m.Completed);

        await using var second = await StartRigAsync([A, B], legacy: [A]);
        await second.StartAsync();
        await second.InStateAsync(m => m.AwaitingParties);
        await second.AckAsync(A, compensated: false);
        await second.SettleAsync();
        await second.CancelAsync();
        await second.InStateAsync(m => m.Compensating);
        await second.AckAsync(A, compensated: false);
        await second.InStateAsync(m => m.Cancelled);
    }

    [Fact]
    public async Task A_cancel_that_arrives_before_the_start_is_redelivered_not_lost()
    {
        await using var rig = await StartRigAsync([A, B]);
        await rig.CancelAsync();
        await Task.Delay(500);
        await rig.StartAsync();
        var saga = await rig.InStateAsync(m => m.AwaitingParties);
        Assert.NotNull(saga);
        // The redelivered cancel reaches the saga: nothing completed, so it ends cancelled at once.
        var cancelled = await rig.Saga.Exists(rig.Separation, m => m.Cancelled, TimeSpan.FromSeconds(20));
        Assert.True(cancelled.HasValue);
        await rig.SettleAsync();
        Assert.Equal(1, rig.Count<ISeparationSagaFinalized>(f => f.SeparationRecordId == rig.Separation && f.Cancelled));
    }

    [Fact]
    public async Task A_cancel_compensates_Auth_Directory_whenever_it_is_a_party_even_while_its_execution_is_still_retrying()
    {
        await using var rig = await StartRigAsync([ProcessParties.Contracts, A, ProcessParties.AuthDirectory]);
        await rig.StartAsync();
        await rig.InStateAsync(m => m.AwaitingParties);
        await rig.AckAsync(A, compensated: false);
        await rig.SettleAsync();
        await rig.CancelAsync();
        var saga = await rig.InStateAsync(m => m.Compensating);
        await rig.SettleAsync();
        // Its snapshot is its own: a compensation that finds nothing taken gives back nothing.
        Assert.Equal([ProcessParties.AuthDirectory, A, ProcessParties.Contracts], rig.Commands().Where(c => c.Compensate).Select(c => c.Party).ToList());
        Assert.Contains(ProcessParties.AuthDirectory, saga.PendingParties);
    }

    [Fact]
    public async Task An_Auth_Directory_execution_that_faults_after_the_cancel_is_answered_with_its_compensation_during_and_after_it()
    {
        await using var rig = await StartRigAsync([A, ProcessParties.AuthDirectory]);
        await rig.StartAsync();
        await rig.InStateAsync(m => m.AwaitingParties);
        await rig.AckAsync(A, compensated: false);
        await rig.SettleAsync();
        await rig.CancelAsync();
        await rig.InStateAsync(m => m.Compensating);
        await rig.SettleAsync();
        int AuthCompensations() => rig.Commands().Count(c => c.Party == ProcessParties.AuthDirectory && c.Compensate);
        Assert.Equal(1, AuthCompensations());

        // Its last attempt took the roles, then faulted: the fault is answered with its compensation, which the cancel waits for.
        await rig.FaultAsync(ProcessParties.AuthDirectory, compensated: false);
        for (var i = 0; i < 100 && AuthCompensations() < 2; i++)
            await Task.Delay(50);
        Assert.Equal(2, AuthCompensations());
        var saga = await rig.InStateAsync(m => m.Compensating);
        Assert.Contains(ProcessParties.AuthDirectory, saga.PendingParties);
        Assert.Equal(0, rig.Count<IProcessInterventionRequested>(i => i.CorrelationId == rig.Separation));

        await rig.AckAsync(A, compensated: true);
        await rig.AckAsync(ProcessParties.AuthDirectory, compensated: true);
        await rig.InStateAsync(m => m.Cancelled);
        await rig.SettleAsync();

        // After the end too.
        await rig.FaultAsync(ProcessParties.AuthDirectory, compensated: false);
        for (var i = 0; i < 100 && AuthCompensations() < 3; i++)
            await Task.Delay(50);
        Assert.Equal(3, AuthCompensations());
        Assert.Equal(0, rig.Count<ISeparationCompleted>(c => c.SeparationRecordId == rig.Separation));
    }

    [Fact]
    public async Task A_compensation_that_faulted_after_the_end_is_sent_again_by_the_interventions_resume()
    {
        await using var rig = await StartRigAsync([A, B]);
        await rig.StartAsync();
        await rig.InStateAsync(m => m.AwaitingParties);
        await rig.AckAsync(A, compensated: false);
        await rig.SettleAsync();
        await rig.CancelAsync();
        await rig.InStateAsync(m => m.Compensating);
        await rig.AckAsync(A, compensated: true);
        await rig.InStateAsync(m => m.Cancelled);
        await rig.SettleAsync();

        // B's held execution ran after the end; its compensation faulted: a person's intervention, then the resume sends it again.
        await rig.AckAsync(B, compensated: false);
        await rig.CommandedAsync(B, compensate: true);
        await rig.FaultAsync(B, compensated: true);
        for (var i = 0; i < 100 && rig.Count<IProcessInterventionRequested>(x => x.CorrelationId == rig.Separation) == 0; i++)
            await Task.Delay(50);
        Assert.Equal(1, rig.Count<IProcessInterventionRequested>(x => x.CorrelationId == rig.Separation));
        await rig.ResumeAsync();
        for (var i = 0; i < 100 && rig.Commands().Count(c => c == (B, true)) < 2; i++)
            await Task.Delay(50);
        Assert.Equal(2, rig.Commands().Count(c => c == (B, true)));
        Assert.Equal(SagaStateName(rig, m => m.Cancelled), (await rig.InStateAsync(m => m.Cancelled)).CurrentState);
        // Never an execution again: B's only execution command is the start's.
        Assert.Equal(1, rig.Commands().Count(c => c == (B, false)));
    }

    private static string SagaStateName(Rig rig, Func<SeparationStateMachine, State> state) => state(rig.Saga.StateMachine).Name;
}
