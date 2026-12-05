using HR.Contracts.Application.Abstractions;
using HR.Contracts.Application.Features.SeparationRecords;
using HR.Contracts.Domain.Entities;
using HR.Contracts.Domain.Enums;
using HR.Contracts.Domain.Services;
using HR.Contracts.Infrastructure.Data;
using HR.Contracts.Infrastructure.Repositories;
using MediatR;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using HRManagement.IntegrationTests.Support;
using HRManagement.SharedKernel.Legal;
using HRManagement.TestSupport.Integration;

namespace HRManagement.IntegrationTests;

[Collection("IntegrationSerial")]
public class Fun002SeparationRecordIntegrationTests
{
    private static async Task<(IServiceScope Scope, SpyEventPublisher Spy, ContractsDbContext Db)> CreateScopeAsync(
        IEmployeeLifecycleGate? gate = null,
        FakeHrCoreActiveRegimeClient? activeRegimes = null)
    {
        var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        var spy = new SpyEventPublisher();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddDbContext<ContractsDbContext>(o => o.UseSqlite(connection));
        services.AddSingleton<IEventPublisher>(spy);
        services.AddSingleton<IEmployeeLifecycleGate>(gate ?? new AllowAllGate());
        services.AddContractsApplicationForTests(activeRegimes);

        var provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true });
        var scope = provider.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ContractsDbContext>();
        await db.Database.EnsureCreatedAsync();
        return (scope, spy, db);
    }

    [Fact]
    public async Task Cancel_SoftCancels_DoesNotDelete()
    {
        var (scope, spy, db) = await CreateScopeAsync();
        using (scope)
        {
            var id = await SeedOpenSeparationAsync(db, DateOnly.FromDateTime(DateTime.UtcNow));
            var mediator = scope.ServiceProvider.GetRequiredService<IMediator>();
            var (ok, err) = await mediator.Send(new CancelSeparationCommand(id, "اختبار", Guid.NewGuid()));
            Assert.True(ok);
            Assert.Null(err);

            db.ChangeTracker.Clear();
            var record = await db.SeparationRecords.SingleAsync(r => r.Id == id);
            Assert.True(record.IsCancelled);
            Assert.Equal(0, spy.SeparationSagaCancelledCount);
        }
    }

    [Fact]
    public async Task Publish_FutureEffectiveDate_Rejected()
    {
        var (scope, spy, db) = await CreateScopeAsync();
        using (scope)
        {
            var future = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(10));
            var id = await SeparationJourneyDriver.ReadyToExecuteAsync(scope.ServiceProvider, Guid.NewGuid(), null, future);
            var (ok, err) = await SeparationJourneyDriver.ExecuteAsync(scope.ServiceProvider, id);
            Assert.False(ok);
            Assert.Contains("النفاذ", err ?? "");
            Assert.Equal(0, spy.SeparationSagaStartedCount);
        }
    }

    [Fact]
    public async Task Publish_LegalHold_Rejected()
    {
        var (scope, spy, db) = await CreateScopeAsync(new BlockHoldGate());
        using (scope)
        {
            var id = await SeparationJourneyDriver.ReadyToExecuteAsync(scope.ServiceProvider, Guid.NewGuid(), null, DateOnly.FromDateTime(DateTime.UtcNow.AddDays(-1)));
            var (ok, err) = await SeparationJourneyDriver.ExecuteAsync(scope.ServiceProvider, id);
            Assert.False(ok);
            Assert.Contains("Legal Hold", err ?? "", StringComparison.OrdinalIgnoreCase);
            Assert.Equal(0, spy.SeparationSagaStartedCount);
        }
    }

    // QA-034 (AC-QA-34e): the separation publish snapshots the employee's active regime from HR.Core.
    [Fact]
    public async Task Publish_with_law50_regime_publishes_once_and_snapshots_the_regime()
    {
        var regimes = new FakeHrCoreActiveRegimeClient();
        var (scope, spy, db) = await CreateScopeAsync(activeRegimes: regimes);
        using (scope)
        {
            var id = await SeparationJourneyDriver.ReadyToExecuteAsync(scope.ServiceProvider, Guid.NewGuid(), null, DateOnly.FromDateTime(DateTime.UtcNow.AddDays(-1)));
            var (ok, err) = await SeparationJourneyDriver.ExecuteAsync(scope.ServiceProvider, id);
            Assert.True(ok, err);
            Assert.Equal(1, spy.SeparationSagaStartedCount);
            // PLAN-61: the catalog reads the regime at the creation, the submission and the execution; the execution snapshots it.
            Assert.Equal(3, regimes.Requests.Count);

            db.ChangeTracker.Clear();
            var record = await db.SeparationRecords.SingleAsync(r => r.Id == id);
            Assert.Equal(FakeHrCoreActiveRegimeClient.Law50, record.SourceLegalRegimeId);
            Assert.Equal(SeparationStatus.Executing, record.Status);
            Assert.True(record.SeparationEventPublished);
        }
    }

    [Fact]
    public async Task Publish_without_an_active_regime_is_refused_without_an_event()
    {
        // PLAN-61: the regime is read at the creation too; it is gone by the execution, which refuses (fail-closed).
        var regimes = new FakeHrCoreActiveRegimeClient();
        var (scope, spy, db) = await CreateScopeAsync(activeRegimes: regimes);
        using (scope)
        {
            var id = await SeparationJourneyDriver.ReadyToExecuteAsync(scope.ServiceProvider, Guid.NewGuid(), null, DateOnly.FromDateTime(DateTime.UtcNow.AddDays(-1)));
            regimes.Mode = FakeRegimeMode.NoRegime;
            var (ok, err) = await SeparationJourneyDriver.ExecuteAsync(scope.ServiceProvider, id);
            Assert.False(ok);
            Assert.Equal(HR.Contracts.Application.Services.SeparationTypeCatalog.RegimeUnverifiedMessage, err);
            Assert.Equal(0, spy.SeparationSagaStartedCount);
            db.ChangeTracker.Clear();
            Assert.False((await db.SeparationRecords.SingleAsync(r => r.Id == id)).SeparationEventPublished);
        }
    }

    // PLAN-61 (rule 6): with HR.Core unreachable the execution no longer throws: the catalog refuses with its message (fail-closed), and
    // nothing is published or saved. (Before, this pinned a throw as a recorded defect.)
    [Fact]
    public async Task Publish_with_hr_core_unavailable_fails_without_an_event()
    {
        var regimes = new FakeHrCoreActiveRegimeClient();
        var (scope, spy, db) = await CreateScopeAsync(activeRegimes: regimes);
        using (scope)
        {
            var id = await SeparationJourneyDriver.ReadyToExecuteAsync(scope.ServiceProvider, Guid.NewGuid(), null, DateOnly.FromDateTime(DateTime.UtcNow.AddDays(-1)));
            regimes.Mode = FakeRegimeMode.Unavailable;
            Assert.Equal((false, HR.Contracts.Application.Services.SeparationTypeCatalog.RegimeUnverifiedMessage),
                await SeparationJourneyDriver.ExecuteAsync(scope.ServiceProvider, id));
            Assert.Equal(0, spy.SeparationSagaStartedCount);
            db.ChangeTracker.Clear();
            Assert.False((await db.SeparationRecords.SingleAsync(r => r.Id == id)).SeparationEventPublished);
        }
    }

    // PLAN-60 (§1, rule 2): before, an executed record was cancelled while its date was in the future and its saga compensated; PLAN-60
    // refused any cancel after the execution. PLAN-63 (P-12, the premise flipped): the executed record's cancel is the compensation —
    // with a reason of 20 characters or more the record goes to Compensating (not Cancelled: the saga's end cancels it) and the saga is
    // told once; with a short reason nothing moves.
    [Fact]
    public async Task Cancel_after_the_execution_goes_through_the_compensation()
    {
        var (scope, spy, db) = await CreateScopeAsync();
        using (scope)
        {
            var id = await SeparationJourneyDriver.ReadyToExecuteAsync(scope.ServiceProvider, Guid.NewGuid(), null, DateOnly.FromDateTime(DateTime.UtcNow.AddDays(-1)));
            Assert.True((await SeparationJourneyDriver.ExecuteAsync(scope.ServiceProvider, id)).Success);
            await SeparationJourneyDriver.SagaStartedAsync(scope.ServiceProvider, id);

            var mediator = scope.ServiceProvider.GetRequiredService<IMediator>();
            var (ok, err) = await mediator.Send(new CancelSeparationCommand(id, "قبل النفاذ", Guid.NewGuid()));
            Assert.False(ok);
            Assert.Equal(SeparationWorkflowRules.ExecutionCancelReasonTooShortMessage, err);
            Assert.Equal(0, spy.SeparationSagaCancelledCount);

            (ok, err) = await mediator.Send(new CancelSeparationCommand(id, "FUN-002: إلغاء فصل قيد التنفيذ بسبب كافٍ", Guid.NewGuid()));
            Assert.True(ok, err);
            Assert.Equal(1, spy.SeparationSagaCancelledCount);
            Assert.Equal(id, spy.LastCancelledSeparationRecordId);
            Assert.Equal(1, spy.SeparationSagaStartedCount);

            db.ChangeTracker.Clear();
            var stored = await db.SeparationRecords.SingleAsync(r => r.Id == id);
            Assert.False(stored.IsCancelled);
            Assert.Equal(SeparationStatus.Compensating, stored.Status);
        }
    }

    private static async Task<Guid> SeedOpenSeparationAsync(
        ContractsDbContext db,
        DateOnly effectiveDate,
        bool completeChecklist = false)
    // completeChecklist is kept for the draft's own items only; a record is approved through SeparationJourneyDriver.
    {
        var record = new SeparationRecord
        {
            EmployeeId = Guid.NewGuid(),
            SeparationType = SeparationType.Resignation,
            EffectiveDate = effectiveDate
        };
        // PLAN-60: a record ready for the execution is approved (through the state machine) with its pre-execution items done.
        if (completeChecklist)
            SeparationTestJourney.MoveTo(record, SeparationStatus.Approved);
        db.SeparationRecords.Add(record);
        foreach (var item in SeparationChecklistDefaults.CreateForRecord(record.Id))
        {
            if (completeChecklist)
            {
                item.IsCompleted = true;
                item.CompletedAt = DateTime.UtcNow;
                item.CompletedBy = Guid.NewGuid();
                item.EvidenceRef = "test:seed";
            }
            db.SeparationChecklists.Add(item);
        }
        await db.SaveChangesAsync();
        return record.Id;
    }

    private sealed class AllowAllGate : IEmployeeLifecycleGate
    {
        public Task<SeparationGateResult> AssertCanStartSeparationAsync(Guid employeeId, CancellationToken ct) =>
            Task.FromResult(SeparationGateResult.Allow);

        public Task<SeparationGateResult> AssertCanPublishSeparationAsync(Guid employeeId, CancellationToken ct) =>
            Task.FromResult(SeparationGateResult.Allow);
    }

    private sealed class BlockHoldGate : IEmployeeLifecycleGate
    {
        public Task<SeparationGateResult> AssertCanStartSeparationAsync(Guid employeeId, CancellationToken ct) =>
            Task.FromResult(SeparationGateResult.Allow);

        public Task<SeparationGateResult> AssertCanPublishSeparationAsync(Guid employeeId, CancellationToken ct) =>
            Task.FromResult(SeparationGateResult.Refuse(SeparationRefusalKind.LegalHold, "الموظف تحت حجز قانوني (Legal Hold) — لا يمكن نشر الفصل."));
    }
}
