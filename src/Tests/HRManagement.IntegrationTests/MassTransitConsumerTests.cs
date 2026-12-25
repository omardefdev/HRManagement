using MassTransit;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Payroll.Application;
using Payroll.Application.Abstractions;
using Payroll.Domain.Entities;
using Payroll.Infrastructure.Consumers;
using Payroll.Infrastructure.Data;
using Payroll.Infrastructure.Repositories;
using HRManagement.MessageContracts.Commands;
using HRManagement.MessageContracts.Events;
using HRManagement.SharedKernel.Entities;

namespace HRManagement.IntegrationTests;

[Collection("IntegrationSerial")]
public class MassTransitConsumerTests
{
    private static async Task<MassTransitTestScope> CreatePayrollScopeAsync()
    {
        var scope = await MassTransitTestScope.CreateAsync(
            (services, connections) =>
            {
                var connection = new Microsoft.Data.Sqlite.SqliteConnection("Data Source=:memory:");
                connection.Open();
                connections.Add(connection);
                IntegrationTestHelpers.AddSqliteDbContext<PayrollDbContext>(services, connection);
                PayrollIntegrationTestSetup.AddPayrollConsumerServices(services);
            },
            cfg =>
            {
                cfg.AddConsumer<LeaveApprovedConsumer>();
                cfg.AddConsumer<SeparationPartyConsumer>();
                cfg.AddConsumer<EmployeeCreatedConsumer>();
                cfg.AddConsumer<SecondmentExecutedConsumer>();
                cfg.AddConsumer<MissionApprovedConsumer>();
                cfg.AddConsumer<DisciplinaryActionTakenConsumer>();
            },
            agencyHeaders: true);

        await scope.GetDb<PayrollDbContext>().Database.EnsureCreatedAsync();
        return scope;
    }

    [Fact]
    public async Task LeaveApproved_UnpaidLeave_Creates_ExactlyOneDeductionHolder()
    {
        await using var scope = await CreatePayrollScopeAsync();
        var db = scope.GetDb<PayrollDbContext>();
        var empId = Guid.NewGuid();
        var leaveId = Guid.NewGuid();
        var start = new DateTime(2026, 6, 10, 0, 0, 0, DateTimeKind.Utc);
        db.EmployeePayProfiles.Add(new EmployeePayProfile
        {
            EmployeeId = empId,
            BaseSalary = 30000m,
            IsActive = true,
            EffectiveFrom = DateTime.UtcNow.AddYears(-1)
        });
        await db.SaveChangesAsync();

        await scope.Harness.Bus.Publish<ILeaveApproved>(new
        {
            TransactionId = Guid.NewGuid(),
            LeaveRequestId = leaveId,
            EmployeeId = empId,
            ApprovedBy = Guid.NewGuid(),
            OccurredAt = DateTime.UtcNow,
            CorrelationId = (string?)null,
            SourceSystem = "Test",
            LeaveType = "Unpaid",
            StartDate = start,
            EndDate = start.AddDays(4),
            DurationDays = 5
        });

        await IntegrationTestHelpers.AssertConsumedAsync<ILeaveApproved>(scope.Harness);
        db.ChangeTracker.Clear();

        // Unpaid leave used to produce both a DeductionRecord and an AbsenceDeduction of the same
        // amount, and the engine charged both — the employee paid twice for one leave.
        var deductions = await db.DeductionRecords.Where(d => d.EmployeeId == empId).ToListAsync();
        Assert.Empty(deductions);

        var absences = await db.AbsenceDeductions.Where(a => a.EmployeeId == empId).ToListAsync();
        var absence = Assert.Single(absences);
        Assert.True(absence.Amount > 0);
        Assert.Equal(5, absence.AbsentDays);
        Assert.Equal($"LeaveRequestId={leaveId}", absence.SourceReference);

        // Period comes from the leave, not from the approval date, so the charge lands in the
        // payroll period the employee was actually absent in.
        Assert.Equal(DateOnly.FromDateTime(start), absence.PeriodStart);
        Assert.Equal(DateOnly.FromDateTime(start.AddDays(4)), absence.PeriodEnd);
    }

    [Fact]
    public async Task LeaveApproved_PaidLeave_NoDeduction()
    {
        await using var scope = await CreatePayrollScopeAsync();
        var empId = Guid.NewGuid();

        await scope.Harness.Bus.Publish<ILeaveApproved>(new
        {
            TransactionId = Guid.NewGuid(),
            LeaveRequestId = Guid.NewGuid(),
            EmployeeId = empId,
            ApprovedBy = Guid.NewGuid(),
            OccurredAt = DateTime.UtcNow,
            CorrelationId = (string?)null,
            SourceSystem = "Test",
            LeaveType = "Annual",
            StartDate = DateTime.UtcNow,
            EndDate = DateTime.UtcNow.AddDays(10),
            DurationDays = 10
        });

        await IntegrationTestHelpers.AssertConsumedAsync<ILeaveApproved>(scope.Harness);
        var db = scope.GetDb<PayrollDbContext>();
        db.ChangeTracker.Clear();
        var deductions = await db.DeductionRecords
            .Where(d => d.EmployeeId == empId && d.DeductionType == "UnpaidLeave")
            .ToListAsync();
        Assert.Empty(deductions);
    }

    [Fact]
    public async Task SeparationCompleted_DeactivatesProfile_CreatesSettlement()
    {
        await using var scope = await CreatePayrollScopeAsync();
        var db = scope.GetDb<PayrollDbContext>();
        var empId = Guid.NewGuid();
        db.EmployeePayProfiles.Add(new EmployeePayProfile
        {
            EmployeeId = empId,
            BaseSalary = 50000m,
            IsActive = true,
            EffectiveFrom = DateTime.UtcNow.AddYears(-3)
        });
        Sep064PayrollTestData.SeedGoverningVersions(db);
        await db.SaveChangesAsync();

        var sepId = Guid.NewGuid();
        await scope.Harness.Bus.Publish<IExecuteSeparationParty>(new
        {
            SeparationRecordId = sepId,
            EmployeeId = empId,
            Party = ProcessParties.Payroll,
            SeparationType = "Resignation",
            EffectiveDate = DateTime.UtcNow,
            ContractId = (Guid?)null,
            CorrelationId = (string?)null,
            TenantId = (Guid?)null,
            Compensate = false,
            RemainingLeaveDays = 0,
            // PLAN-64 (§1): the execution's service snapshot (messages v4); the settlement is calculated by the governing version's rule.
            SourceLegalRegimeId = "law50",
            PayrollRegimeCode = "LAW_50_2004",
            ServiceStartDate = (DateTime?)new DateTime(2015, 1, 1, 0, 0, 0, DateTimeKind.Utc),
            ServiceInterruptionDays = (int?)0,
            LeaveDaysBalance = (decimal?)0m,
            LeaveBalanceBasis = "اختبار",
            SchemaVersion = 4
        });

        await IntegrationTestHelpers.AssertConsumedAsync<IExecuteSeparationParty>(scope.Harness);
        db.ChangeTracker.Clear();
        var profile = await db.EmployeePayProfiles.AsNoTracking()
            .FirstOrDefaultAsync(p => p.EmployeeId == empId);
        Assert.NotNull(profile);
        Assert.False(profile.IsActive);

        var settlements = await db.EndOfServiceSettlements.Where(e => e.EmployeeId == empId).ToListAsync();
        Assert.Single(settlements);
    }

    /// <summary>PLAN-64 (§1): a separation message without the execution's service snapshot (a saga started before this release) faults
    /// Payroll's party — no settlement, the profile untouched, never «payroll:settled».</summary>
    [Fact]
    public async Task A_separation_without_the_service_snapshot_faults_and_changes_nothing()
    {
        await using var scope = await CreatePayrollScopeAsync();
        var db = scope.GetDb<PayrollDbContext>();
        var empId = Guid.NewGuid();
        db.EmployeePayProfiles.Add(new EmployeePayProfile { EmployeeId = empId, BaseSalary = 50000m, IsActive = true, EffectiveFrom = DateTime.UtcNow.AddYears(-3) });
        Sep064PayrollTestData.SeedGoverningVersions(db);
        await db.SaveChangesAsync();

        await scope.Harness.Bus.Publish<IExecuteSeparationParty>(new
        {
            SeparationRecordId = Guid.NewGuid(),
            EmployeeId = empId,
            Party = ProcessParties.Payroll,
            SeparationType = "Resignation",
            EffectiveDate = DateTime.UtcNow,
            ContractId = (Guid?)null,
            CorrelationId = (string?)null,
            TenantId = (Guid?)null,
            Compensate = false,
            RemainingLeaveDays = 12,
            SchemaVersion = 3
        });

        await IntegrationTestHelpers.AssertConsumedAsync<IExecuteSeparationParty>(scope.Harness);
        Assert.True(await scope.Harness.Published.Any<ISeparationPartyFaulted>(x =>
            x.Context.Message.Reason == Payroll.Application.Services.EndOfService.EndOfServiceSettlementBuilder.NoSnapshotMessage));
        Assert.False(await scope.Harness.Published.Any<ISeparationPartyCompleted>());
        db.ChangeTracker.Clear();
        Assert.True((await db.EmployeePayProfiles.AsNoTracking().SingleAsync(p => p.EmployeeId == empId)).IsActive);
        Assert.Empty(await db.EndOfServiceSettlements.Where(e => e.EmployeeId == empId).ToListAsync());
    }

    [Fact]
    public async Task EmployeeCreated_CreatesPayProfile()
    {
        await using var scope = await CreatePayrollScopeAsync();
        var empId = Guid.NewGuid();

        await scope.Harness.Bus.Publish<IEmployeeCreated>(new
        {
            EmployeeId = empId,
            FullName = "Test Employee",
            NationalId = "1234567890",
            EmploymentType = "FullTime",
            TenantId = (Guid?)null
        });

        await IntegrationTestHelpers.AssertConsumedAsync<IEmployeeCreated>(scope.Harness);
        var db = scope.GetDb<PayrollDbContext>();
        db.ChangeTracker.Clear();
        var profile = await db.EmployeePayProfiles.FirstOrDefaultAsync(p => p.EmployeeId == empId);
        Assert.NotNull(profile);
    }

    [Fact]
    public async Task LeaveApproved_WithExistingMarker_DoesNotDuplicateAdjustment()
    {
        await using var scope = await CreatePayrollScopeAsync();
        var db = scope.GetDb<PayrollDbContext>();
        var empId = Guid.NewGuid();
        var leaveId = Guid.NewGuid();
        db.EmployeePayProfiles.Add(new EmployeePayProfile
        {
            EmployeeId = empId,
            BaseSalary = 30000m,
            IsActive = true,
            EffectiveFrom = DateTime.UtcNow.AddYears(-1)
        });
        db.PayrollAdjustments.Add(new PayrollAdjustment
        {
            EmployeeId = empId,
            AdjustmentReason = $"existing — LeaveRequestId={leaveId}"
        });
        await db.SaveChangesAsync();

        await scope.Harness.Bus.Publish<ILeaveApproved>(new
        {
            TransactionId = Guid.NewGuid(),
            LeaveRequestId = leaveId,
            EmployeeId = empId,
            ApprovedBy = Guid.NewGuid(),
            OccurredAt = DateTime.UtcNow,
            CorrelationId = (string?)null,
            SourceSystem = "Test",
            LeaveType = "Unpaid",
            StartDate = DateTime.UtcNow,
            EndDate = DateTime.UtcNow.AddDays(5),
            DurationDays = 5
        });

        await IntegrationTestHelpers.AssertConsumedAsync<ILeaveApproved>(scope.Harness);
        db.ChangeTracker.Clear();
        var adjustments = await db.PayrollAdjustments.Where(a => a.EmployeeId == empId).ToListAsync();
        Assert.Equal(2, adjustments.Count);
    }

    [Fact]
    public async Task SecondmentExecuted_makes_no_PayrollAdjustment()
    {
        await using var scope = await CreatePayrollScopeAsync();
        var empId = Guid.NewGuid();
        var secondmentId = Guid.NewGuid();

        await scope.Harness.Bus.Publish<ISecondmentExecuted>(new
        {
            SecondmentRequestId = secondmentId,
            EmployeeId = empId,
            HostOrg = "Host Unit",
            StartDate = DateTime.UtcNow,
            EndDate = DateTime.UtcNow.AddMonths(3),
            CorrelationId = Guid.NewGuid(),
            SourceSystem = "Test"
        });

        await IntegrationTestHelpers.AssertConsumedAsync<ISecondmentExecuted>(scope.Harness);
        var db = scope.GetDb<PayrollDbContext>();
        db.ChangeTracker.Clear();
        // PLAN-73 (P-4, D-MOV-6): the final event applies nothing — before, it made a «انتداب لدى» line (and its percent as a one-off) a
        // second time after the party step. The secondment's «no change» is the party step's (Mov073TransferPayEffectPostgresTests).
        Assert.Equal(0, await db.PayrollAdjustments.CountAsync(a => a.EmployeeId == empId));
        Assert.Equal(0, await db.MovementPayEffects.CountAsync(e => e.MovementRequestId == secondmentId));
    }

    /// <summary>
    /// PLAN-80 (P-7, D-TBH-8): with the allowance's switch off (the default, set in no environment) a mission's message writes no row in
    /// Payroll — neither an allowance nor the zero-amount row it wrote before — and its receipt is recorded, so a redelivery is skipped.
    /// </summary>
    [Fact]
    public async Task MissionApproved_Creates_PayrollAdjustment()
    {
        await using var scope = await CreatePayrollScopeAsync();
        var empId = Guid.NewGuid();
        var missionId = Guid.NewGuid();

        await scope.Harness.Bus.Publish<IMissionApproved>(new
        {
            MissionFileId = missionId,
            EmployeeId = empId,
            Destination = "UK",
            StartDate = DateTime.UtcNow,
            EndDate = DateTime.UtcNow.AddYears(1),
            CorrelationId = Guid.NewGuid(),
            SourceSystem = "Test",
            DecisionNumber = "80/ق",
            DecisionDate = (DateOnly?)DateOnly.FromDateTime(DateTime.UtcNow)
        });

        await IntegrationTestHelpers.AssertConsumedAsync<IMissionApproved>(scope.Harness);
        var db = scope.GetDb<PayrollDbContext>();
        db.ChangeTracker.Clear();
        Assert.Equal(0, await db.PayrollAdjustments.CountAsync(a => a.EmployeeId == empId));
        Assert.Equal(1, await db.Set<IntegrationMessageReceipt>().CountAsync(r => r.ConsumerType == nameof(MissionApprovedConsumer)));
    }

    /// <summary>
    /// PLAN-76 (P-7): a suspension's unpaid days reach Payroll through the typed effect the decision froze — priced as the configuration
    /// prices a day, one row per month it touches, named by the decision. The days of a message with no effect (before PLAN-76) are no
    /// longer priced by a constant: it writes no deduction.
    /// </summary>
    [Fact]
    public async Task DisciplinaryActionTaken_Suspension_Creates_Deduction()
    {
        await using var scope = await CreatePayrollScopeAsync();
        var db = scope.GetDb<PayrollDbContext>();
        var empId = Guid.NewGuid();
        db.EmployeePayProfiles.Add(new EmployeePayProfile
        {
            EmployeeId = empId,
            BaseSalary = 30000m,
            IsActive = true,
            EffectiveFrom = DateTime.UtcNow.AddYears(-1)
        });
        await db.SaveChangesAsync();

        var untyped = Guid.NewGuid();
        await scope.Harness.Bus.Publish<IDisciplinaryActionTaken>(new
        {
            EmployeeId = empId,
            ActionType = "Suspension",
            IssuedAt = DateTime.UtcNow,
            Notes = "test",
            ComplaintId = (Guid?)null,
            CorrelationId = (Guid?)null,
            ActionId = untyped,
            SourceSystem = "Test",
            PenaltyDays = 3
        });
        await IntegrationTestHelpers.AssertConsumedAsync<IDisciplinaryActionTaken>(scope.Harness, minimumCount: 1);

        var typed = Guid.NewGuid();
        var suspension = new DisciplinaryEffectDto("LAB-SUSP-10", "وقف عن العمل عشرة أيام بلا أجر", 5, "Major", "SYR-LAW-50-2004", "137",
            true, null, null, 10, 0m, null, null, 24, 25m);
        await scope.Harness.Bus.Publish<IDisciplinaryActionTaken>(new
        {
            EmployeeId = empId,
            ActionType = "Suspension",
            IssuedAt = DateTime.UtcNow,
            Notes = "test",
            ComplaintId = (Guid?)null,
            CorrelationId = (Guid?)null,
            ActionId = typed,
            SourceSystem = "Test",
            PenaltyDays = 10,
            Effect = suspension,
            EffectFrom = DateOnly.FromDateTime(DateTime.UtcNow)
        });
        await IntegrationTestHelpers.AssertConsumedAsync<IDisciplinaryActionTaken>(scope.Harness, minimumCount: 2);

        db.ChangeTracker.Clear();
        var deductions = await db.DeductionRecords.Where(d => d.EmployeeId == empId).ToListAsync();
        Assert.NotEmpty(deductions);
        Assert.All(deductions, d =>
        {
            Assert.Equal("DisciplinaryDeduction", d.DeductionType);
            Assert.StartsWith($"DISC:{typed:N}:S:", d.SourceReference);
            Assert.True(d.Amount > 0);
        });
        Assert.DoesNotContain(deductions, d => d.SourceReference!.Contains($"{untyped:N}", StringComparison.Ordinal));
    }
}
