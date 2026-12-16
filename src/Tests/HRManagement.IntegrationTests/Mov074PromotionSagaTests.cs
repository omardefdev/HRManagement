using HR.Movements.Domain.Entities;
using HR.Movements.Domain.Enums;
using HR.Movements.Infrastructure.Data;
using HR.Movements.Infrastructure.Messaging;
using HR.Movements.Infrastructure.Sagas;
using HRManagement.MessageContracts.Commands;
using HRManagement.MessageContracts.Events;
using HRManagement.ServiceDefaults;
using HRManagement.SharedKernel.Entities;
using MassTransit;
using MassTransit.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace HRManagement.IntegrationTests;

/// <summary>
/// PLAN-74 (P-7): the promotion's saga on MassTransit's test harness, with Payroll as its one party — completed (the final event, version 2,
/// with its deterministic id), faulted then resumed, timed out, cancelled with a compensation sent to Payroll even when its step was not
/// acknowledged, and a second start of one attempt that does nothing.
/// </summary>
[Collection("IntegrationSerial")]
public sealed class Mov074PromotionSagaTests
{
    /// <summary>Payroll as the saga sees it: acknowledges, faults the first <see cref="Faults"/> times, or stays silent.</summary>
    private sealed class FakePayroll : IConsumer<IExecutePromotionParty>
    {
        public static int Faults;
        public static bool Silent;
        public static bool SilentForward;

        public async Task Consume(ConsumeContext<IExecutePromotionParty> context)
        {
            var m = context.Message;
            if (Silent || (SilentForward && !m.Compensate))
                return;
            if (!m.Compensate && Interlocked.Decrement(ref Faults) >= 0)
            {
                await context.Publish<IPromotionPartyFaulted>(new
                {
                    m.PromotionRequestId,
                    m.ExecutionId,
                    m.EmployeeId,
                    m.Party,
                    Reason = "تغيّرت درجة الموظف منذ تقديم الطلب",
                    Compensated = false,
                    m.CorrelationId,
                    m.TenantId,
                });
                return;
            }

            await context.Publish<IPromotionPartyCompleted>(new
            {
                m.PromotionRequestId,
                m.ExecutionId,
                m.EmployeeId,
                m.Party,
                EvidenceRef = m.Compensate ? "payroll:promotion-compensate:none" : "payroll:promotion:test",
                Compensated = m.Compensate,
                m.CorrelationId,
                m.TenantId,
            });
        }
    }

    private sealed class Env(ServiceProvider provider, ITestHarness harness) : IAsyncDisposable
    {
        public ITestHarness Harness => harness;

        public ISagaStateMachineTestHarness<PromotionStateMachine, PromotionSagaState> Saga =>
            harness.GetSagaStateMachineHarness<PromotionStateMachine, PromotionSagaState>();

        /// <summary>Review M3: the saga's start reads the request (same database) — approved, with this attempt as its current one.</summary>
        public async Task<(Guid Request, Guid Execution)> SeedAsync(
            Guid? execution = null, PromotionRequestStatus status = PromotionRequestStatus.Approved, bool cancelled = false, Guid? current = null)
        {
            var request = Guid.NewGuid();
            var attempt = execution ?? Guid.NewGuid();
            await using var scope = provider.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<MovementsDbContext>();
            db.PromotionRequests.Add(new PromotionRequest
            {
                Id = request,
                TenantId = Guid.Parse("74000000-0000-4000-8000-0000000000a1"),
                EmployeeId = Guid.Parse("74000000-0000-4000-8000-0000000000e1"),
                SourceLegalRegimeId = "law50",
                FromGradeCode = "G5",
                ToGradeCode = "G4",
                TransitionDecisionRef = "قرار ترفيع 74",
                EffectiveDate = new DateOnly(2026, 12, 1),
                Status = status,
                IsCancelled = cancelled,
                ExecutionId = current ?? attempt,
                ExecutionAttempt = 1,
            });
            await db.SaveChangesAsync();
            return (request, attempt);
        }

        public async ValueTask DisposeAsync()
        {
            await harness.Stop();
            await provider.DisposeAsync();
        }
    }

    private static async Task<Env> StartAsync(int faults = 0, bool silent = false, bool silentForward = false, double timeoutMinutes = 30)
    {
        FakePayroll.Faults = faults;
        FakePayroll.Silent = silent;
        FakePayroll.SilentForward = silentForward;
        var services = new ServiceCollection();
        services.AddLogging(b => b.SetMinimumLevel(LogLevel.Warning));
        services.AddSingleton<SagaMetrics>();
        // One database for every scope (the options action runs per scope): the start reads the request the test seeded.
        var database = $"mov074-saga-{Guid.NewGuid():N}";
        services.AddDbContext<MovementsDbContext>(o => o.UseInMemoryDatabase(database));
        services.Configure<PromotionSagaOptions>(o => o.PartyTimeoutMinutes = timeoutMinutes);
        services.AddMassTransitTestHarness(cfg =>
        {
            cfg.AddSagaStateMachine<PromotionStateMachine, PromotionSagaState>().InMemoryRepository();
            cfg.AddConsumer<FakePayroll>();
            cfg.UsingInMemory((context, bus) =>
            {
                bus.UseDelayedMessageScheduler();
                bus.ConfigureEndpoints(context);
            });
        });
        var provider = services.BuildServiceProvider(true);
        var harness = provider.GetRequiredService<ITestHarness>();
        await harness.Start();
        return new Env(provider, harness);
    }

    private static object Start(Guid request, Guid execution) => new
    {
        PromotionRequestId = request,
        ExecutionId = execution,
        EmployeeId = Guid.Parse("74000000-0000-4000-8000-0000000000e1"),
        ExecutedAt = DateTime.UtcNow,
        EffectiveDate = new DateOnly(2026, 12, 1),
        FromGradeCode = "G5",
        ToGradeCode = "G4",
        GradeStep = 2,
        SourceLegalRegimeId = "law50",
        TransitionDecisionRef = "قرار ترفيع 74",
        HeldPositionId = Guid.Parse("74000000-0000-4000-8000-0000000000b1"),
        HeldPositionCode = "POS-74",
        ApprovedPayGradeCode = "G4",
        ApprovedBaseSalary = 550_000m,
        ApprovedPayStartsFrom = new DateOnly(2026, 12, 1),
        CorrelationId = "mov074-saga",
        TenantId = (Guid?)Guid.Parse("74000000-0000-4000-8000-0000000000a1"),
    };

    [Fact]
    public async Task Payrolls_acknowledgement_publishes_the_final_event_version_2_with_its_deterministic_id()
    {
        await using var env = await StartAsync();
        var (request, execution) = await env.SeedAsync();

        await env.Harness.Bus.Publish<IStartPromotionSaga>(Start(request, execution));

        Assert.True(await env.Harness.Published.Any<IPromotionExecuted>(x => x.Context.Message.PromotionRequestId == request));
        var final = env.Harness.Published.Select<IPromotionExecuted>().Single(x => x.Context.Message.PromotionRequestId == request).Context;
        Assert.Equal(MovementExecutedEvents.PromotionMessageId(request), final.MessageId);
        Assert.Equal(("G5", "G4", (int?)2, "POS-74", (Guid?)execution, 2),
            (final.Message.FromGradeCode, final.Message.ToGradeCode, final.Message.GradeStep, final.Message.HeldPositionCode, final.Message.ExecutionId,
             final.Message.SchemaVersion));
        Assert.NotNull(await env.Saga.Exists(execution, x => x.Completed));
        // The party command carried the approved estimate for Payroll's comparison.
        var party = env.Harness.Published.Select<IExecutePromotionParty>().Single(x => x.Context.Message.ExecutionId == execution).Context.Message;
        Assert.Equal(("G4", 550_000m, false), (party.ApprovedPayGradeCode, party.ApprovedBaseSalary!.Value, party.Compensate));
    }

    [Fact]
    public async Task A_fault_opens_an_intervention_with_Payrolls_reason_and_a_resume_sends_the_command_again()
    {
        await using var env = await StartAsync(faults: 1);
        var (request, execution) = await env.SeedAsync();

        await env.Harness.Bus.Publish<IStartPromotionSaga>(Start(request, execution));
        Assert.True(await env.Harness.Published.Any<IProcessInterventionRequested>(x =>
            x.Context.Message.CorrelationId == execution && x.Context.Message.SagaType == SagaTypeNames.Promotion
            && x.Context.Message.Reason == "تغيّرت درجة الموظف منذ تقديم الطلب"));
        Assert.NotNull(await env.Saga.Exists(execution, x => x.AwaitingIntervention));
        Assert.False(await env.Harness.Published.Any<IPromotionExecuted>(x => x.Context.Message.PromotionRequestId == request));

        await env.Harness.Bus.Publish<IResumePromotionSaga>(new { ExecutionId = execution, CorrelationId = "mov074-saga", TenantId = (Guid?)null });

        // The harness went idle once; the resume's effects are polled for.
        var deadline = DateTime.UtcNow.AddSeconds(30);
        while (DateTime.UtcNow < deadline && !env.Harness.Published.Select<IPromotionExecuted>().Any(x => x.Context.Message.PromotionRequestId == request))
            await Task.Delay(250);
        Assert.Contains(env.Harness.Published.Select<IPromotionExecuted>(), x => x.Context.Message.PromotionRequestId == request);
        Assert.Equal(2, env.Harness.Published.Select<IExecutePromotionParty>().Count(x => x.Context.Message.ExecutionId == execution && !x.Context.Message.Compensate));
    }

    [Fact]
    public async Task Payrolls_silence_times_out_into_an_intervention()
    {
        await using var env = await StartAsync(silent: true, timeoutMinutes: 0.05);
        var (request, execution) = await env.SeedAsync();

        await env.Harness.Bus.Publish<IStartPromotionSaga>(Start(request, execution));

        var deadline = DateTime.UtcNow.AddSeconds(30);
        while (DateTime.UtcNow < deadline && !env.Harness.Published.Select<IProcessInterventionRequested>().Any(x => x.Context.Message.CorrelationId == execution))
            await Task.Delay(250);
        Assert.Contains(env.Harness.Published.Select<IProcessInterventionRequested>(), x =>
            x.Context.Message.CorrelationId == execution && x.Context.Message.Reason == PromotionStateMachine.TimeoutReason);
        Assert.NotNull(await env.Saga.Exists(execution, x => x.AwaitingIntervention));
    }

    [Fact]
    public async Task A_cancel_compensates_Payroll_even_when_its_step_was_not_acknowledged_and_publishes_no_final_event()
    {
        await using var env = await StartAsync(silentForward: true);
        var (request, execution) = await env.SeedAsync();

        await env.Harness.Bus.Publish<IStartPromotionSaga>(Start(request, execution));
        Assert.True(await env.Harness.Published.Any<IExecutePromotionParty>(x => x.Context.Message.ExecutionId == execution && !x.Context.Message.Compensate));

        await env.Harness.Bus.Publish<ICancelPromotionSaga>(new { ExecutionId = execution, Reason = "إلغاء من التدخل", CorrelationId = "mov074-saga", TenantId = (Guid?)null });

        Assert.True(await env.Harness.Published.Any<IExecutePromotionParty>(x =>
            x.Context.Message.ExecutionId == execution && x.Context.Message.Compensate && x.Context.Message.Party == ProcessParties.Payroll));
        Assert.NotNull(await env.Saga.Exists(execution, x => x.Cancelled));
        Assert.False(await env.Harness.Published.Any<IPromotionExecuted>(x => x.Context.Message.PromotionRequestId == request));
    }

    /// <summary>
    /// Review M3: a start that is no longer the request's current attempt (a lost start replaced by a later one), or whose request was
    /// cancelled or is no longer approved, sends nothing to Payroll and ends cancelled with its reason.
    /// </summary>
    [Theory]
    [InlineData("replaced")]
    [InlineData("cancelled")]
    [InlineData("executed")]
    public async Task A_start_that_is_not_the_requests_current_attempt_sends_nothing_to_Payroll(string why)
    {
        await using var env = await StartAsync();
        var (request, execution) = why switch
        {
            "replaced" => await env.SeedAsync(current: Guid.NewGuid()),
            "cancelled" => await env.SeedAsync(status: PromotionRequestStatus.Cancelled, cancelled: true),
            _ => await env.SeedAsync(status: PromotionRequestStatus.Executed),
        };

        await env.Harness.Bus.Publish<IStartPromotionSaga>(Start(request, execution));

        Assert.NotNull(await env.Saga.Exists(execution, x => x.Cancelled));
        var saga = env.Saga.Sagas.Contains(execution);
        Assert.Equal(PromotionStateMachine.StaleStartReason, saga!.LastFaultReason);
        Assert.False(await env.Harness.Published.Any<IExecutePromotionParty>(x => x.Context.Message.ExecutionId == execution));
        Assert.False(await env.Harness.Published.Any<IPromotionExecuted>(x => x.Context.Message.PromotionRequestId == request));
    }

    [Fact]
    public async Task A_second_start_of_one_attempt_does_nothing()
    {
        await using var env = await StartAsync(silentForward: true);
        var (request, execution) = await env.SeedAsync();

        await env.Harness.Bus.Publish<IStartPromotionSaga>(Start(request, execution));
        Assert.NotNull(await env.Saga.Exists(execution, x => x.AwaitingParties));
        await env.Harness.Bus.Publish<IStartPromotionSaga>(Start(request, execution));
        Assert.True(await env.Saga.Consumed.Any<IStartPromotionSaga>(x => x.Context.Message.ExecutionId == execution && x.Exception is null));
        await Task.Delay(500);

        Assert.Equal(1, env.Harness.Published.Select<IExecutePromotionParty>().Count(x => x.Context.Message.ExecutionId == execution));
        Assert.False(await env.Harness.Published.Any<Fault<IStartPromotionSaga>>());
    }
}
