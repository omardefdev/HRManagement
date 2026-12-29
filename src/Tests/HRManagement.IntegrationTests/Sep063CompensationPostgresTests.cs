using HR.Contracts.Application.Abstractions;
using HR.Contracts.Domain.Entities;
using HR.Contracts.Domain.Enums;
using HR.Contracts.Domain.Services;
using HR.Contracts.Infrastructure.Consumers;
using HR.Contracts.Infrastructure.Data;
using HR.Contracts.Infrastructure.Repositories;
using HR.Contracts.Infrastructure.Sagas;
using HRManagement.MessageContracts.Events;
using HRManagement.SharedKernel.Entities;
using MassTransit;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Payroll.Application.Features.InboundEvents;
using Payroll.Domain.Entities;
using Payroll.Domain.Enums;
using Payroll.Domain.Services;
using Payroll.Infrastructure.Data;
using Payroll.Infrastructure.Repositories;

namespace HRManagement.IntegrationTests;

/// <summary>
/// PLAN-63 (the plan's PostgreSQL classes): Payroll's compensation with a newer active profile reactivates nothing (it faults, and its
/// transaction rolls back), and the saga's cancelled end puts the record and its transaction in Cancelled in one save — with its open
/// clearance items withdrawn and the intervention its end left open closed.
/// </summary>
[Collection("PostgreSql")]
public sealed class Sep063CompensationPostgresTests(PostgreSqlFixture fixture)
{
    private static readonly Guid Tenant = Guid.Parse("a0000063-0000-4000-8000-0000000000f1");

    [Trait("Category", "Testcontainers")]
    [SkippableFact]
    public async Task A_newer_active_profile_stops_the_payroll_compensation_with_nothing_reactivated()
    {
        Skip.IfNot(RealInfra.IsEnabled);
        var connection = await fixture.CreateDatabaseAsync($"sep063p_{Guid.NewGuid():N}"[..40]);
        PayrollDbContext Db() => new(new DbContextOptionsBuilder<PayrollDbContext>().UseNpgsql(connection).Options, new Msg040FixedTenant(Tenant));
        var employee = Guid.NewGuid();
        var separation = Guid.NewGuid();
        Guid closedId;
        await using (var db = Db())
        {
            await db.Database.MigrateAsync();
            var profile = new EmployeePayProfile { TenantId = Tenant, EmployeeId = employee, BaseSalary = 900_000m, EffectiveFrom = new DateTime(2024, 1, 1, 0, 0, 0, DateTimeKind.Utc), IsActive = true };
            db.EmployeePayProfiles.Add(profile);
            // PLAN-64: the settlement is calculated by the rule of the version that governs the effective date (the seed's law-50 version).
            var law50 = PayrollRegimeSeed.CreateLaw50Configuration();
            law50.TenantId = Tenant;
            foreach (var row in law50.TaxBrackets) row.TenantId = Tenant;
            foreach (var row in law50.EosRules) row.TenantId = Tenant;
            db.PayrollConfigurations.Add(law50);
            await db.SaveChangesAsync();
            closedId = profile.Id;
            await new HandleSeparationCompletedHandler(new PayrollRepository(db), legalGuard: new Pay054CatalogGuard()).Handle(
                new HandleSeparationCompletedCommand(employee, "Termination", DateTime.UtcNow.Date, separation,
                    SourceLegalRegimeId: "law50", PayrollRegimeCode: "LAW_50_2004", ServiceStartDate: new DateTime(2024, 1, 1, 0, 0, 0, DateTimeKind.Utc),
                    ServiceInterruptionDays: 0, LeaveDaysBalance: 0m, LeaveBalanceBasis: "اختبار"),
                CancellationToken.None);
            // A newer profile became active after the separation closed the first one.
            db.EmployeePayProfiles.Add(new EmployeePayProfile { TenantId = Tenant, EmployeeId = employee, BaseSalary = 950_000m, EffectiveFrom = DateTime.UtcNow, IsActive = true });
            await db.SaveChangesAsync();
        }

        await using (var db = Db())
        {
            await using var transaction = await db.Database.BeginTransactionAsync();
            var refused = await Assert.ThrowsAsync<SeparationCompensationException>(() =>
                new CompensateSeparationHandler(new PayrollRepository(db)).Handle(new CompensateSeparationCommand(employee, separation), CancellationToken.None));
            Assert.Equal(SeparationCompensation.NewerProfileMessage, refused.Message);
            await transaction.RollbackAsync();
        }

        await using (var db = Db())
        {
            var closed = await db.EmployeePayProfiles.AsNoTracking().SingleAsync(p => p.Id == closedId);
            Assert.Equal((false, (Guid?)separation), (closed.IsActive, closed.DeactivatedBySeparationId));
            Assert.Equal(1, await db.EmployeePayProfiles.CountAsync(p => p.EmployeeId == employee && p.IsActive));
            // The settlement the handler added carries no tenant here (the service stamps it; this context does not): read past the filter.
            // PLAN-64: held until the clearance closes (none heard), its stage the draft.
            var settlement = await db.EndOfServiceSettlements.IgnoreQueryFilters().AsNoTracking().SingleAsync(e => e.SeparationRecordId == separation);
            Assert.Equal((EosStatus.OnHold, (EosStatus?)EosStatus.Draft), (settlement.Status, settlement.StatusBeforeHold));
        }
    }

    [Trait("Category", "Testcontainers")]
    [SkippableFact]
    public async Task The_sagas_cancelled_end_cancels_the_record_and_its_transaction_in_one_save()
    {
        Skip.IfNot(RealInfra.IsEnabled);
        var connection = await fixture.CreateDatabaseAsync($"sep063f_{Guid.NewGuid():N}"[..40]);
        ContractsDbContext Db() => new(new DbContextOptionsBuilder<ContractsDbContext>().UseNpgsql(connection).Options, new Msg040FixedTenant(Tenant));
        var record = new SeparationRecord { TenantId = Tenant, EmployeeId = Guid.NewGuid(), SeparationType = SeparationType.Termination, EffectiveDate = new DateOnly(2026, 11, 1) };
        await using (var db = Db())
        {
            await db.Database.MigrateAsync();
            foreach (var step in new[] { SeparationStatus.PendingApproval, SeparationStatus.Approved, SeparationStatus.Executing, SeparationStatus.Compensating })
                SeparationWorkflowRules.Transition(record, step, Guid.NewGuid(), "AC-SEP-63: سبب الإلغاء بعد التنفيذ",
                    step == SeparationStatus.PendingApproval ? new SeparationSubmission(Guid.NewGuid(), "SEPARATION-APPROVAL", 1) : null);
            db.SeparationRecords.Add(record);
            var tx = new ServiceTransaction
            {
                TenantId = Tenant,
                EmployeeId = record.EmployeeId,
                TransactionType = ServiceTransactionType.Separation,
                SeparationRecordId = record.Id
            };
            HR.Contracts.Application.Features.SeparationRecords.SeparationStatusSync.Follow(tx, SeparationStatus.Draft, SeparationStatus.PendingApproval, null, null);
            HR.Contracts.Application.Features.SeparationRecords.SeparationStatusSync.Follow(tx, SeparationStatus.PendingApproval, SeparationStatus.Approved, null, null);
            HR.Contracts.Application.Features.SeparationRecords.SeparationStatusSync.Follow(tx, SeparationStatus.Approved, SeparationStatus.Executing, null, null);
            Assert.Equal(ServiceTransactionState.Executing, tx.State);
            db.ServiceTransactions.Add(tx);
            db.SeparationClearanceItems.Add(new SeparationClearanceItem
            {
                TenantId = Tenant,
                SeparationRecordId = record.Id,
                Service = "Admin.Logistics",
                ItemRef = "asset-assignment:x",
                Status = SeparationClearanceItemStatus.Open
            });
            db.ProcessInterventions.Add(new ProcessIntervention
            {
                TenantId = Tenant,
                SagaType = SagaTypeNames.Separation,
                CorrelationId = record.Id,
                Reason = "انتهت مهلة انتظار إقرار التعويض",
                Status = ProcessInterventionStatuses.Open
            });
            await db.SaveChangesAsync();
        }

        await using (var db = Db())
        {
            await using var transaction = await db.Database.BeginTransactionAsync();
            var context = new Mock<ConsumeContext<ISeparationSagaFinalized>>();
            context.SetupGet(c => c.Message).Returns(Mock.Of<ISeparationSagaFinalized>(m => m.SeparationRecordId == record.Id && !m.Success && m.Cancelled));
            context.SetupGet(c => c.CancellationToken).Returns(CancellationToken.None);
            context.Setup(c => c.Publish<ISeparationClearanceStatusChanged>(It.IsAny<object>(), It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);
            await new SeparationSagaFinalizedConsumer(db, new ContractsRepository(db), NullLogger<SeparationSagaFinalizedConsumer>.Instance)
                .Consume(context.Object);
            await transaction.CommitAsync();
        }

        await using (var db = Db())
        {
            var cancelled = await db.SeparationRecords.AsNoTracking().SingleAsync(r => r.Id == record.Id);
            Assert.Equal((SeparationStatus.Cancelled, true, "AC-SEP-63: سبب الإلغاء بعد التنفيذ"), (cancelled.Status, cancelled.IsCancelled, cancelled.CancellationReason!));
            Assert.Equal(ServiceTransactionState.Cancelled, (await db.ServiceTransactions.AsNoTracking().SingleAsync(t => t.SeparationRecordId == record.Id)).State);
            Assert.Equal(SeparationClearanceItemStatus.Withdrawn, (await db.SeparationClearanceItems.AsNoTracking().SingleAsync(i => i.SeparationRecordId == record.Id)).Status);
            Assert.Equal(ProcessInterventionStatuses.Resolved, (await db.ProcessInterventions.AsNoTracking().SingleAsync(i => i.CorrelationId == record.Id)).Status);
        }
    }
    [Trait("Category", "Testcontainers")]
    [SkippableFact]
    public async Task HR_Cores_refusal_after_the_completion_opens_an_intervention_and_keeps_the_record_completed()
    {
        Skip.IfNot(RealInfra.IsEnabled);
        var connection = await fixture.CreateDatabaseAsync($"sep063pc_{Guid.NewGuid():N}"[..40]);
        ContractsDbContext Db() => new(new DbContextOptionsBuilder<ContractsDbContext>().UseNpgsql(connection).Options, new Msg040FixedTenant(Tenant));
        var record = new SeparationRecord { TenantId = Tenant, EmployeeId = Guid.NewGuid(), SeparationType = SeparationType.Termination, EffectiveDate = new DateOnly(2026, 11, 1) };
        await using (var db = Db())
        {
            await db.Database.MigrateAsync();
            foreach (var step in new[] { SeparationStatus.PendingApproval, SeparationStatus.Approved, SeparationStatus.Executing, SeparationStatus.Completed })
                SeparationWorkflowRules.Transition(record, step, Guid.NewGuid(), null,
                    step == SeparationStatus.PendingApproval ? new SeparationSubmission(Guid.NewGuid(), "SEPARATION-APPROVAL", 1) : null);
            db.SeparationRecords.Add(record);
            await db.SaveChangesAsync();
        }

        const string reason = "تعذر تطبيق الحالة في HR.Core: لا يُخرج من حالة منتهية الخدمة إلا بإعادة التعيين.";
        for (var delivery = 0; delivery < 2; delivery++)
        {
            await using var db = Db();
            var context = new Mock<ConsumeContext<ISeparationPostCompletionFaulted>>();
            context.SetupGet(c => c.Message).Returns(Mock.Of<ISeparationPostCompletionFaulted>(m =>
                m.SeparationRecordId == record.Id && m.EmployeeId == record.EmployeeId && m.Reason == reason));
            context.SetupGet(c => c.CancellationToken).Returns(CancellationToken.None);
            await new SeparationPostCompletionFaultedConsumer(db, NullLogger<SeparationPostCompletionFaultedConsumer>.Instance).Consume(context.Object);
        }

        await using (var db = Db())
        {
            var completed = await db.SeparationRecords.AsNoTracking().SingleAsync(r => r.Id == record.Id);
            Assert.Equal((SeparationStatus.Completed, true), (completed.Status, completed.PostCompletionIssue));
            var intervention = await db.ProcessInterventions.AsNoTracking().SingleAsync(i => i.CorrelationId == record.Id);
            Assert.Equal((SagaTypeNames.Separation, ProcessInterventionStatuses.Open, "HR.Core", reason),
                (intervention.SagaType, intervention.Status, intervention.FailedParty!, intervention.Reason));
        }
    }
    private static async Task FinalizeAsync(ContractsDbContext db, Guid record, bool success, bool cancelled)
    {
        var context = new Mock<ConsumeContext<ISeparationSagaFinalized>>();
        context.SetupGet(c => c.Message).Returns(Mock.Of<ISeparationSagaFinalized>(m => m.SeparationRecordId == record && m.Success == success && m.Cancelled == cancelled));
        context.SetupGet(c => c.CancellationToken).Returns(CancellationToken.None);
        context.Setup(c => c.Publish<ISeparationClearanceStatusChanged>(It.IsAny<object>(), It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);
        await new SeparationSagaFinalizedConsumer(db, new ContractsRepository(db), NullLogger<SeparationSagaFinalizedConsumer>.Instance).Consume(context.Object);
    }

    private static async Task<SeparationRecord> ExecutingAsync(Func<ContractsDbContext> open, SeparationStatus to)
    {
        var record = new SeparationRecord { TenantId = Tenant, EmployeeId = Guid.NewGuid(), SeparationType = SeparationType.Termination, EffectiveDate = new DateOnly(2026, 11, 1) };
        await using var db = open();
        await db.Database.MigrateAsync();
        var path = new List<SeparationStatus> { SeparationStatus.PendingApproval, SeparationStatus.Approved, SeparationStatus.Executing };
        if (to != SeparationStatus.Executing)
            path.Add(to);
        foreach (var step in path)
            SeparationWorkflowRules.Transition(record, step, Guid.NewGuid(), "AC-SEP-63: سبب الإلغاء بعد التنفيذ",
                step == SeparationStatus.PendingApproval ? new SeparationSubmission(Guid.NewGuid(), "SEPARATION-APPROVAL", 1) : null);
        db.SeparationRecords.Add(record);
        var tx = new ServiceTransaction { TenantId = Tenant, EmployeeId = record.EmployeeId, TransactionType = ServiceTransactionType.Separation, SeparationRecordId = record.Id };
        HR.Contracts.Application.Features.SeparationRecords.SeparationStatusSync.Follow(tx, SeparationStatus.Draft, SeparationStatus.PendingApproval, null, null);
        HR.Contracts.Application.Features.SeparationRecords.SeparationStatusSync.Follow(tx, SeparationStatus.PendingApproval, SeparationStatus.Approved, null, null);
        HR.Contracts.Application.Features.SeparationRecords.SeparationStatusSync.Follow(tx, SeparationStatus.Approved, SeparationStatus.Executing, null, null);
        db.ServiceTransactions.Add(tx);
        await db.SaveChangesAsync();
        return record;
    }

    /// <summary>
    /// PLAN-63 (review): a cancel staged while the saga completed — every party acknowledged first, ISeparationCompleted is out. The record
    /// completes with its transaction (never left «قيد التعويض»), and a person's intervention says the cancel came too late.
    /// </summary>
    [Trait("Category", "Testcontainers")]
    [SkippableFact]
    public async Task A_cancel_that_came_after_every_party_acknowledged_completes_the_record_and_opens_an_intervention()
    {
        Skip.IfNot(RealInfra.IsEnabled);
        var connection = await fixture.CreateDatabaseAsync($"sep063lc_{Guid.NewGuid():N}"[..40]);
        ContractsDbContext Db() => new(new DbContextOptionsBuilder<ContractsDbContext>().UseNpgsql(connection).Options, new Msg040FixedTenant(Tenant));
        var record = await ExecutingAsync(Db, SeparationStatus.Compensating);

        await using (var db = Db())
        {
            await using var transaction = await db.Database.BeginTransactionAsync();
            await FinalizeAsync(db, record.Id, success: true, cancelled: false);
            await transaction.CommitAsync();
        }

        await using (var db = Db())
        {
            Assert.Equal(SeparationStatus.Completed, (await db.SeparationRecords.AsNoTracking().SingleAsync(r => r.Id == record.Id)).Status);
            // As every completion: the transaction follows to its end (Completed; the archive's answer archives it, PLAN-81).
            Assert.Equal(ServiceTransactionState.Completed, (await db.ServiceTransactions.AsNoTracking().SingleAsync(t => t.SeparationRecordId == record.Id)).State);
            var intervention = await db.ProcessInterventions.AsNoTracking().SingleAsync(i => i.CorrelationId == record.Id);
            Assert.Equal((ProcessInterventionStatuses.Open, SeparationSagaFinalizedConsumer.CancelAfterCompletionReason), (intervention.Status, intervention.Reason));
        }
    }

    /// <summary>
    /// PLAN-63 (review): HR.Core's refusal after the completion keeps its own intervention whatever else was open, and the saga's end closes
    /// the others, never this one — the record keeps its issue and a person resolves it.
    /// </summary>
    [Trait("Category", "Testcontainers")]
    [SkippableFact]
    public async Task HR_Cores_refusal_keeps_its_own_intervention_beside_another_and_through_the_sagas_end()
    {
        Skip.IfNot(RealInfra.IsEnabled);
        var connection = await fixture.CreateDatabaseAsync($"sep063pk_{Guid.NewGuid():N}"[..40]);
        ContractsDbContext Db() => new(new DbContextOptionsBuilder<ContractsDbContext>().UseNpgsql(connection).Options, new Msg040FixedTenant(Tenant));
        var record = await ExecutingAsync(Db, SeparationStatus.AwaitingIntervention);
        Guid timeout;
        await using (var db = Db())
        {
            var open = new ProcessIntervention { TenantId = Tenant, SagaType = SagaTypeNames.Separation, CorrelationId = record.Id, Reason = "انتهت مهلة انتظار الأطراف", Status = ProcessInterventionStatuses.Open };
            db.ProcessInterventions.Add(open);
            await db.SaveChangesAsync();
            timeout = open.Id;
        }

        const string reason = "تعذر تطبيق الحالة في HR.Core: لا يُخرج من حالة منتهية الخدمة إلا بإعادة التعيين.";
        await using (var db = Db())
        {
            var context = new Mock<ConsumeContext<ISeparationPostCompletionFaulted>>();
            context.SetupGet(c => c.Message).Returns(Mock.Of<ISeparationPostCompletionFaulted>(m =>
                m.SeparationRecordId == record.Id && m.EmployeeId == record.EmployeeId && m.Reason == reason));
            context.SetupGet(c => c.CancellationToken).Returns(CancellationToken.None);
            await new SeparationPostCompletionFaultedConsumer(db, NullLogger<SeparationPostCompletionFaultedConsumer>.Instance).Consume(context.Object);
        }

        // The late acknowledgement ended the saga from the intervention: the finalize closes the timeout's intervention, not HR.Core's.
        await using (var db = Db())
        {
            await using var transaction = await db.Database.BeginTransactionAsync();
            await FinalizeAsync(db, record.Id, success: true, cancelled: false);
            await transaction.CommitAsync();
        }

        await using (var db = Db())
        {
            var completed = await db.SeparationRecords.AsNoTracking().SingleAsync(r => r.Id == record.Id);
            Assert.Equal((SeparationStatus.Completed, true), (completed.Status, completed.PostCompletionIssue));
            var interventions = await db.ProcessInterventions.AsNoTracking().Where(i => i.CorrelationId == record.Id).ToListAsync();
            Assert.Equal(ProcessInterventionStatuses.Resolved, interventions.Single(i => i.Id == timeout).Status);
            var own = interventions.Single(i => i.Id != timeout);
            Assert.Equal((ProcessInterventionStatuses.Open, reason), (own.Status, own.Reason));
        }
    }
}
