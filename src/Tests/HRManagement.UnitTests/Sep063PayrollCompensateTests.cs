using Microsoft.EntityFrameworkCore;
using Payroll.Application.Features.InboundEvents;
using Payroll.Domain.Entities;
using Payroll.Domain.Enums;
using Payroll.Infrastructure.Data;
using Payroll.Infrastructure.Repositories;

namespace HRManagement.UnitTests;

/// <summary>
/// PLAN-63 (§2, P-7): Payroll's separation, executed then compensated. The profile the separation closed (its marker) is active again with
/// its amounts as before and a history snapshot; the separation's unapplied deduction is Rejected «تعويض فصل ملغى» (never deleted); the
/// draft settlement is Cancelled. An older inactive profile, an older deduction and an older settlement are never touched (rule 1). An
/// approved or paid settlement, or a separation deduction applied in a run, faults before anything changes (no money moves); a newer active
/// profile faults with nothing reactivated.
/// </summary>
public sealed class Sep063PayrollCompensateTests
{
    private static PayrollDbContext Db(string name) =>
        new(new DbContextOptionsBuilder<PayrollDbContext>().UseInMemoryDatabase(name)
            .ConfigureWarnings(w => w.Ignore(Microsoft.EntityFrameworkCore.Diagnostics.InMemoryEventId.TransactionIgnoredWarning)).Options);

    private sealed record Seeded(string Database, Guid Employee, Guid Separation, Guid Profile, Guid OlderProfile, Guid OlderDeduction, Guid OlderSettlement);

    private static async Task<Seeded> ExecutedAsync()
    {
        var name = Guid.NewGuid().ToString();
        var employee = Guid.NewGuid();
        var separation = Guid.NewGuid();
        await using var db = Db(name);
        var profile = new EmployeePayProfile { EmployeeId = employee, BaseSalary = 750_000m, EffectiveFrom = new DateTime(2024, 1, 1), IsActive = true };
        // Planted history: an older profile closed long ago, an older approved recovery and an older paid settlement.
        var older = new EmployeePayProfile { EmployeeId = employee, BaseSalary = 500_000m, EffectiveFrom = new DateTime(2020, 1, 1), EffectiveTo = new DateTime(2023, 12, 31), IsActive = false };
        var olderDeduction = new DeductionRecord { EmployeeId = employee, DeductionType = "AdvanceRecovery", Amount = 40_000m, SourceReference = "AdvanceRequestId=old" };
        var olderSettlement = new EndOfServiceSettlement { EmployeeId = employee, SeparationRecordId = Guid.NewGuid(), Status = EosStatus.Paid, NetSettlement = 10m };
        db.EmployeePayProfiles.AddRange(profile, older);
        db.DeductionRecords.Add(olderDeduction);
        db.EndOfServiceSettlements.Add(olderSettlement);
        await db.SaveChangesAsync();

        await new HandleSeparationCompletedHandler(new PayrollRepository(db)).Handle(
            new HandleSeparationCompletedCommand(employee, "Termination", DateTime.UtcNow.Date, separation, 0, null), CancellationToken.None);
        return new Seeded(name, employee, separation, profile.Id, older.Id, olderDeduction.Id, olderSettlement.Id);
    }

    private static async Task<string> CompensateAsync(Seeded s)
    {
        await using var db = Db(s.Database);
        return await new CompensateSeparationHandler(new PayrollRepository(db))
            .Handle(new CompensateSeparationCommand(s.Employee, s.Separation), CancellationToken.None);
    }

    [Fact]
    public async Task The_execution_marks_the_profile_and_its_deduction_and_the_compensation_gives_back_only_those()
    {
        var s = await ExecutedAsync();
        await using (var db = Db(s.Database))
        {
            var closed = await db.EmployeePayProfiles.SingleAsync(p => p.Id == s.Profile);
            Assert.Equal((false, (Guid?)s.Separation), (closed.IsActive, closed.DeactivatedBySeparationId));
            var recovery = await db.DeductionRecords.SingleAsync(d => d.DeductionType == "AdvanceFinalRecovery");
            Assert.Equal(SeparationCompensation.DeductionSourceReference(s.Separation), recovery.SourceReference);
            Assert.Equal(EosStatus.Draft, (await db.EndOfServiceSettlements.SingleAsync(e => e.SeparationRecordId == s.Separation)).Status);
        }

        Assert.Equal("payroll:compensated:profile=1:deductions=1:eos-cancelled=1", await CompensateAsync(s));

        await using (var db = Db(s.Database))
        {
            var profile = await db.EmployeePayProfiles.SingleAsync(p => p.Id == s.Profile);
            Assert.Equal((true, (DateTime?)null, 750_000m, (Guid?)null), (profile.IsActive, profile.EffectiveTo, profile.BaseSalary, profile.DeactivatedBySeparationId));
            Assert.Contains(await db.EmployeePayProfileHistories.Where(h => h.SourceProfileId == s.Profile).ToListAsync(),
                h => h.ChangeReason == SeparationCompensation.CompensationNote);
            var recovery = await db.DeductionRecords.SingleAsync(d => d.DeductionType == "AdvanceFinalRecovery");
            Assert.Equal((ManualInputApprovalStatus.Rejected, SeparationCompensation.CompensationNote), (recovery.ApprovalStatus, recovery.DecisionNote!));
            Assert.Equal(EosStatus.Cancelled, (await db.EndOfServiceSettlements.SingleAsync(e => e.SeparationRecordId == s.Separation)).Status);

            var older = await db.EmployeePayProfiles.SingleAsync(p => p.Id == s.OlderProfile);
            Assert.Equal((false, (DateTime?)new DateTime(2023, 12, 31)), (older.IsActive, older.EffectiveTo));
            var olderDeduction = await db.DeductionRecords.SingleAsync(d => d.Id == s.OlderDeduction);
            Assert.Equal((ManualInputApprovalStatus.Approved, (string?)null), (olderDeduction.ApprovalStatus, olderDeduction.DecisionNote));
            Assert.Equal(EosStatus.Paid, (await db.EndOfServiceSettlements.SingleAsync(e => e.Id == s.OlderSettlement)).Status);
        }

        Assert.Equal("payroll:compensate-noop", await CompensateAsync(s));
    }

    [Theory]
    [InlineData(EosStatus.Approved)]
    [InlineData(EosStatus.Paid)]
    public async Task An_approved_or_paid_settlement_faults_and_nothing_moves(EosStatus status)
    {
        var s = await ExecutedAsync();
        await using (var db = Db(s.Database))
        {
            (await db.EndOfServiceSettlements.SingleAsync(e => e.SeparationRecordId == s.Separation)).Status = status;
            await db.SaveChangesAsync();
        }

        var refused = await Assert.ThrowsAsync<SeparationCompensationException>(() => CompensateAsync(s));
        Assert.Equal(SeparationCompensation.ApprovedSettlementMessage, refused.Message);
        await using var after = Db(s.Database);
        Assert.False((await after.EmployeePayProfiles.SingleAsync(p => p.Id == s.Profile)).IsActive);
        Assert.Equal(ManualInputApprovalStatus.Approved, (await after.DeductionRecords.SingleAsync(d => d.DeductionType == "AdvanceFinalRecovery")).ApprovalStatus);
    }

    [Fact]
    public async Task A_separation_deduction_applied_in_a_run_faults()
    {
        var s = await ExecutedAsync();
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
