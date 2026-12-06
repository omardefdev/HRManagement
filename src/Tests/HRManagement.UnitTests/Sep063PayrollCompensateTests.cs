using Microsoft.EntityFrameworkCore;
using Payroll.Application.Features.InboundEvents;
using Payroll.Application.Services;
using Payroll.Domain.Entities;
using Payroll.Domain.Enums;
using Payroll.Domain.Services;
using Payroll.Infrastructure.Data;
using Payroll.Infrastructure.Repositories;

namespace HRManagement.UnitTests;

/// <summary>
/// PLAN-63 (§2, P-7), adapted by PLAN-64 (P-9): Payroll's separation, executed then compensated. The profile the separation closed (its
/// marker) is active again with its amounts as before and a history snapshot; the draft settlement — held until the clearance closes — is
/// Cancelled; the installment the settlement took (marked with it) is released and returns to the ledger as it was; an older settlement
/// is never touched (rule 1). PLAN-64's premise: the execution no longer makes an <c>AdvanceFinalRecovery</c>; an older one, made before
/// this release and carrying the separation's marker, is still Rejected by the compensation (PLAN-63's handling stays). An approved,
/// payment-requested or paid settlement (held or not), or a separation deduction applied in a run, faults before anything changes (no money
/// moves); a newer active profile faults with nothing reactivated.
/// </summary>
public sealed class Sep063PayrollCompensateTests
{
    private static PayrollDbContext Db(string name) =>
        new(new DbContextOptionsBuilder<PayrollDbContext>().UseInMemoryDatabase(name)
            .ConfigureWarnings(w => w.Ignore(Microsoft.EntityFrameworkCore.Diagnostics.InMemoryEventId.TransactionIgnoredWarning)).Options);

    private sealed record Seeded(string Database, Guid Employee, Guid Separation, Guid Profile, Guid OlderProfile, Guid Installment, Guid OlderSettlement);

    private static async Task<Seeded> ExecutedAsync(bool withLegacyRecovery = false)
    {
        var name = Guid.NewGuid().ToString();
        var employee = Guid.NewGuid();
        var separation = Guid.NewGuid();
        await using var db = Db(name);
        db.PayrollConfigurations.Add(PayrollRegimeSeed.CreateLaw50Configuration());
        var profile = new EmployeePayProfile { EmployeeId = employee, BaseSalary = 750_000m, EffectiveFrom = new DateTime(2024, 1, 1), IsActive = true };
        // Planted history: an older profile closed long ago, an approved unapplied installment and an older paid settlement.
        var older = new EmployeePayProfile { EmployeeId = employee, BaseSalary = 500_000m, EffectiveFrom = new DateTime(2020, 1, 1), EffectiveTo = new DateTime(2023, 12, 31), IsActive = false };
        var installment = new DeductionRecord { EmployeeId = employee, DeductionType = "AdvanceRecovery", Amount = 40_000m, SourceReference = "AdvanceRequestId=old" };
        var olderSettlement = new EndOfServiceSettlement { EmployeeId = employee, SeparationRecordId = Guid.NewGuid(), Status = EosStatus.Paid, NetSettlement = 10m, IsLegacy = true };
        db.EmployeePayProfiles.AddRange(profile, older);
        db.DeductionRecords.Add(installment);
        db.EndOfServiceSettlements.Add(olderSettlement);
        if (withLegacyRecovery)
        {
            // A recovery a release before PLAN-64 made for this separation (PLAN-63's marker).
            db.DeductionRecords.Add(new DeductionRecord
            {
                EmployeeId = employee,
                DeductionType = "AdvanceFinalRecovery",
                Amount = 15_000m,
                SourceReference = SeparationCompensation.DeductionSourceReference(separation)
            });
        }

        await db.SaveChangesAsync();

        await new HandleSeparationCompletedHandler(new PayrollRepository(db), legalGuard: new Pay054FakeLegalGuard()).Handle(
            new HandleSeparationCompletedCommand(employee, "Termination", DateTime.UtcNow.Date, separation,
                SourceLegalRegimeId: "law50", PayrollRegimeCode: "LAW_50_2004", ServiceStartDate: new DateTime(2024, 1, 1),
                ServiceInterruptionDays: 0, LeaveDaysBalance: 0m, LeaveBalanceBasis: "اختبار"),
            CancellationToken.None);
        return new Seeded(name, employee, separation, profile.Id, older.Id, installment.Id, olderSettlement.Id);
    }

    private static async Task<string> CompensateAsync(Seeded s)
    {
        await using var db = Db(s.Database);
        return await new CompensateSeparationHandler(new PayrollRepository(db))
            .Handle(new CompensateSeparationCommand(s.Employee, s.Separation), CancellationToken.None);
    }

    [Fact]
    public async Task The_execution_marks_the_profile_and_the_installment_and_the_compensation_gives_back_only_those()
    {
        var s = await ExecutedAsync();
        Guid settlementId;
        await using (var db = Db(s.Database))
        {
            var closed = await db.EmployeePayProfiles.SingleAsync(p => p.Id == s.Profile);
            Assert.Equal((false, (Guid?)s.Separation), (closed.IsActive, closed.DeactivatedBySeparationId));
            Assert.Empty(await db.DeductionRecords.Where(d => d.DeductionType == "AdvanceFinalRecovery").ToListAsync());
            var settlement = await db.EndOfServiceSettlements.SingleAsync(e => e.SeparationRecordId == s.Separation);
            settlementId = settlement.Id;
            // Held until the clearance closes (none heard: fail-closed), its stage the draft.
            Assert.Equal((EosStatus.OnHold, (EosStatus?)EosStatus.Draft), (settlement.Status, settlement.StatusBeforeHold));
            Assert.Equal(settlementId, (await db.DeductionRecords.SingleAsync(d => d.Id == s.Installment)).SettledBySettlementId);
        }

        Assert.Equal("payroll:compensated:profile=1:deductions=0:eos-cancelled=1:released=1", await CompensateAsync(s));

        await using (var db = Db(s.Database))
        {
            var profile = await db.EmployeePayProfiles.SingleAsync(p => p.Id == s.Profile);
            Assert.Equal((true, (DateTime?)null, 750_000m, (Guid?)null), (profile.IsActive, profile.EffectiveTo, profile.BaseSalary, profile.DeactivatedBySeparationId));
            Assert.Contains(await db.EmployeePayProfileHistories.Where(h => h.SourceProfileId == s.Profile).ToListAsync(),
                h => h.ChangeReason == SeparationCompensation.CompensationNote);
            var installment = await db.DeductionRecords.SingleAsync(d => d.Id == s.Installment);
            Assert.Equal((ManualInputApprovalStatus.Approved, (string?)null, (Guid?)null, (Guid?)null),
                (installment.ApprovalStatus, installment.DecisionNote, installment.SettledBySettlementId, installment.AppliedInRunId));
            Assert.Equal(EosStatus.Cancelled, (await db.EndOfServiceSettlements.SingleAsync(e => e.Id == settlementId)).Status);

            var older = await db.EmployeePayProfiles.SingleAsync(p => p.Id == s.OlderProfile);
            Assert.Equal((false, (DateTime?)new DateTime(2023, 12, 31)), (older.IsActive, older.EffectiveTo));
            Assert.Equal(EosStatus.Paid, (await db.EndOfServiceSettlements.SingleAsync(e => e.Id == s.OlderSettlement)).Status);
        }

        Assert.Equal("payroll:compensate-noop", await CompensateAsync(s));
    }

    [Fact]
    public async Task An_older_final_recovery_with_the_separation_s_marker_is_still_rejected()
    {
        var s = await ExecutedAsync(withLegacyRecovery: true);
        Assert.Equal("payroll:compensated:profile=1:deductions=1:eos-cancelled=1:released=1", await CompensateAsync(s));
        await using var db = Db(s.Database);
        var recovery = await db.DeductionRecords.SingleAsync(d => d.DeductionType == "AdvanceFinalRecovery");
        Assert.Equal((ManualInputApprovalStatus.Rejected, SeparationCompensation.CompensationNote), (recovery.ApprovalStatus, recovery.DecisionNote!));
    }

    [Theory]
    [InlineData(EosStatus.Approved, false)]
    [InlineData(EosStatus.PaymentRequested, false)]
    [InlineData(EosStatus.Paid, false)]
    [InlineData(EosStatus.Approved, true)]
    public async Task An_approved_requested_or_paid_settlement_faults_and_nothing_moves(EosStatus stage, bool held)
    {
        var s = await ExecutedAsync();
        await using (var db = Db(s.Database))
        {
            var settlement = await db.EndOfServiceSettlements.SingleAsync(e => e.SeparationRecordId == s.Separation);
            settlement.Status = held ? EosStatus.OnHold : stage;
            settlement.StatusBeforeHold = held ? stage : null;
            await db.SaveChangesAsync();
        }

        var refused = await Assert.ThrowsAsync<SeparationCompensationException>(() => CompensateAsync(s));
        Assert.Equal(SeparationCompensation.ApprovedSettlementMessage, refused.Message);
        await using var after = Db(s.Database);
        Assert.False((await after.EmployeePayProfiles.SingleAsync(p => p.Id == s.Profile)).IsActive);
        Assert.NotNull((await after.DeductionRecords.SingleAsync(d => d.Id == s.Installment)).SettledBySettlementId);
    }

    [Fact]
    public async Task A_separation_deduction_applied_in_a_run_faults()
    {
        var s = await ExecutedAsync(withLegacyRecovery: true);
        await using (var db = Db(s.Database))
        {
            (await db.DeductionRecords.SingleAsync(d => d.DeductionType == "AdvanceFinalRecovery")).AppliedInRunId = Guid.NewGuid();
            await db.SaveChangesAsync();
        }

        Assert.Equal(SeparationCompensation.ApprovedSettlementMessage,
            (await Assert.ThrowsAsync<SeparationCompensationException>(() => CompensateAsync(s))).Message);
    }

    [Fact]
    public async Task A_newer_active_profile_faults_and_nothing_is_reactivated()
    {
        var s = await ExecutedAsync();
        await using (var db = Db(s.Database))
        {
            db.EmployeePayProfiles.Add(new EmployeePayProfile { EmployeeId = s.Employee, BaseSalary = 800_000m, EffectiveFrom = DateTime.UtcNow, IsActive = true });
            await db.SaveChangesAsync();
        }

        Assert.Equal(SeparationCompensation.NewerProfileMessage,
            (await Assert.ThrowsAsync<SeparationCompensationException>(() => CompensateAsync(s))).Message);
        await using var after = Db(s.Database);
        Assert.False((await after.EmployeePayProfiles.SingleAsync(p => p.Id == s.Profile)).IsActive);
    }
}
