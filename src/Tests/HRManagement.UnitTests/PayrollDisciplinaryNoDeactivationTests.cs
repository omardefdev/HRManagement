using MediatR;
using Microsoft.EntityFrameworkCore;
using Moq;
using Payroll.Application.Features.DisciplinaryDeactivations;
using Payroll.Application.Features.InboundEvents;
using Payroll.Domain.Entities;
using Payroll.Domain.Enums;
using Payroll.Infrastructure.Data;
using Payroll.Infrastructure.Repositories;

namespace HRManagement.UnitTests;

/// <summary>
/// PLAN-61 (§3, P-8, G-ER-02): a disciplinary action never touches a pay profile — a dismissal opens a separation Draft in HR.Contracts,
/// and Payroll ends the pay only on <c>ISeparationCompleted</c>. The deduction for penalty days and the marker adjustment stay.
/// </summary>
public sealed class PayrollDisciplinaryNoDeactivationTests
{
    private static readonly Guid Employee = Guid.Parse("61610000-0000-4000-8000-0000000000e1");

    internal static PayrollDbContext CreateDb() =>
        new(new DbContextOptionsBuilder<PayrollDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);

    internal static async Task<EmployeePayProfile> ActiveProfileAsync(PayrollDbContext db, Guid employee, decimal salary = 456000m)
    {
        var profile = new EmployeePayProfile
        {
            EmployeeId = employee,
            BaseSalary = salary,
            EffectiveFrom = new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc),
            IsActive = true
        };
        db.EmployeePayProfiles.Add(profile);
        await db.SaveChangesAsync();
        return profile;
    }

    private static Task HandleAsync(PayrollDbContext db, string type, int penaltyDays = 0, Guid? action = null) =>
        new HandleDisciplinaryActionHandler(new PayrollRepository(db),
                new Payroll.Application.Services.DisciplinaryEffectScheduler(new PayrollRepository(db), new Payroll.Application.Services.PayrollCalendar(TimeProvider.System)))
            .Handle(new HandleDisciplinaryActionCommand(action ?? Guid.NewGuid(), Employee, type, penaltyDays, "قرار"), CancellationToken.None);

    [Fact]
    public async Task A_dismissal_leaves_the_profile_active_and_writes_its_marker()
    {
        await using var db = CreateDb();
        var profile = await ActiveProfileAsync(db, Employee);
        var action = Guid.NewGuid();

        await HandleAsync(db, "Dismissal", action: action);

        db.ChangeTracker.Clear();
        var after = await db.EmployeePayProfiles.SingleAsync(p => p.Id == profile.Id);
        Assert.True(after.IsActive);
        Assert.Null(after.EffectiveTo);
        Assert.Equal(profile.BaseSalary, after.BaseSalary);
        var marker = await db.PayrollAdjustments.SingleAsync();
        Assert.Equal(0m, marker.Amount);
        Assert.Contains($"DisciplinaryAction-{action}", marker.AdjustmentReason);
        Assert.StartsWith(DisciplinaryDeactivationRules.MarkerPrefix, marker.AdjustmentReason);
        Assert.False(await db.EmployeePayProfileHistories.AnyAsync());
    }

    /// <summary>
    /// PLAN-76 (P-7): the pricing of <c>PenaltyDays</c> by a constant divisor is gone (it never ran: Compliance sends 0); a typed effect is
    /// scheduled from <c>Effect</c> instead. The profile is still untouched.
    /// </summary>
    [Theory]
    [InlineData("Suspension")]
    [InlineData("Dismissal")]
    public async Task Penalty_days_price_nothing_and_the_profile_is_untouched(string type)
    {
        await using var db = CreateDb();
        var profile = await ActiveProfileAsync(db, Employee, 300000m);

        await HandleAsync(db, type, penaltyDays: 3);

        db.ChangeTracker.Clear();
        Assert.True((await db.EmployeePayProfiles.SingleAsync(p => p.Id == profile.Id)).IsActive);
        Assert.False(await db.DeductionRecords.AnyAsync());
        Assert.Equal(0m, (await db.PayrollAdjustments.SingleAsync()).Amount);
    }

    [Fact]
    public async Task A_dismissal_is_no_writer_of_a_pay_profile_any_more()
    {
        var writers = HRManagement.UnitTests.Architecture.PayProfileWritersTests.AllowedWriters;
        Assert.False(writers.ContainsKey(nameof(HandleDisciplinaryActionHandler)));
        Assert.True(writers.ContainsKey(nameof(RestoreDisciplinaryDeactivationHandler)));
        await Task.CompletedTask;
    }
}

/// <summary>
/// PLAN-61 (§3, P-8): the profiles a dismissal closed before PLAN-61 — listed, and restored by a payroll approver case by case, with a
/// reason, a history snapshot and an audit entry; refused after a settlement, 409 during a calculation, idempotent, never automatic.
/// </summary>
public sealed class Sep061DisciplinaryRestoreTests
{
    private static readonly Guid Approver = Guid.Parse("61610000-0000-4000-8000-0000000000a1");
    private const string Reason = "قرار المحكمة الإدارية بوقف تنفيذ الفصل التأديبي";

    /// <summary>A profile closed as the old code closed it: inactive, ended at the marker's moment, with its dismissal marker.</summary>
    private static async Task<(EmployeePayProfile Profile, Guid Action)> LegacyDeactivationAsync(PayrollDbContext db, Guid employee)
    {
        var profile = await PayrollDisciplinaryNoDeactivationTests.ActiveProfileAsync(db, employee);
        var action = Guid.NewGuid();
        var at = new DateTime(2026, 9, 14, 8, 30, 0, DateTimeKind.Utc);
        profile.IsActive = false;
        profile.EffectiveTo = at;
        db.PayrollAdjustments.Add(new PayrollAdjustment
        {
            EmployeeId = employee,
            Amount = 0,
            AdjustmentReason = $"إجراء تأديبي: Dismissal — قرار — DisciplinaryAction-{action}",
            CreatedAt = at.AddSeconds(1)
        });
        await db.SaveChangesAsync();
        return (profile, action);
    }

    private static ISender Sender(PayrollDbContext db)
    {
        var sender = new Mock<ISender>();
        sender.Setup(s => s.Send(It.IsAny<ListDisciplinaryDeactivationsQuery>(), It.IsAny<CancellationToken>()))
            .Returns((ListDisciplinaryDeactivationsQuery q, CancellationToken ct) =>
                new ListDisciplinaryDeactivationsHandler(new PayrollRepository(db)).Handle(q, ct));
        return sender.Object;
    }

    private static Task<DisciplinaryRestoreResult> RestoreAsync(PayrollDbContext db, Guid profile, string? reason = Reason) =>
        new RestoreDisciplinaryDeactivationHandler(new PayrollRepository(db), Sender(db))
            .Handle(new RestoreDisciplinaryDeactivationCommand(profile, reason, Approver, "معتمد الرواتب"), CancellationToken.None);

    private static Task<IReadOnlyList<DisciplinaryDeactivationItem>> ListAsync(PayrollDbContext db) =>
        new ListDisciplinaryDeactivationsHandler(new PayrollRepository(db)).Handle(new ListDisciplinaryDeactivationsQuery(), CancellationToken.None);

    [Fact]
    public async Task The_report_lists_the_profile_a_dismissal_closed_and_nothing_else()
    {
        await using var db = PayrollDisciplinaryNoDeactivationTests.CreateDb();
        var employee = Guid.NewGuid();
        var (profile, action) = await LegacyDeactivationAsync(db, employee);
        // An employee with a marker and an active profile (after PLAN-61), and one with a settlement: not listed.
        var stillActive = Guid.NewGuid();
        await PayrollDisciplinaryNoDeactivationTests.ActiveProfileAsync(db, stillActive);
        db.PayrollAdjustments.Add(new PayrollAdjustment { EmployeeId = stillActive, AdjustmentReason = $"إجراء تأديبي: Dismissal — x — DisciplinaryAction-{Guid.NewGuid()}" });
        var settledEmployee = Guid.NewGuid();
        await LegacyDeactivationAsync(db, settledEmployee);
        db.EndOfServiceSettlements.Add(new EndOfServiceSettlement { EmployeeId = settledEmployee });
        await db.SaveChangesAsync();

        var item = Assert.Single(await ListAsync(db));
        Assert.Equal((profile.Id, employee, (Guid?)action), (item.ProfileId, item.EmployeeId, item.ActionId));
        Assert.Equal(profile.EffectiveTo, item.EffectiveTo);
    }

    [Fact]
    public async Task A_profile_is_listed_once_with_the_marker_nearest_its_end()
    {
        await using var db = PayrollDisciplinaryNoDeactivationTests.CreateDb();
        var employee = Guid.NewGuid();
        var (profile, action) = await LegacyDeactivationAsync(db, employee);
        // Another dismissal marker of the same employee three minutes earlier (a later dismissal that closed nothing).
        db.PayrollAdjustments.Add(new PayrollAdjustment
        {
            EmployeeId = employee,
            AdjustmentReason = $"إجراء تأديبي: Dismissal — x — DisciplinaryAction-{Guid.NewGuid()}",
            CreatedAt = profile.EffectiveTo!.Value.AddMinutes(-3)
        });
        await db.SaveChangesAsync();

        var item = Assert.Single(await ListAsync(db));
        Assert.Equal((profile.Id, (Guid?)action), (item.ProfileId, item.ActionId));
    }

    [Fact]
    public async Task The_approver_restores_it_with_a_reason_a_snapshot_and_an_audit_and_a_second_call_changes_nothing()
    {
        await using var db = PayrollDisciplinaryNoDeactivationTests.CreateDb();
        var (profile, action) = await LegacyDeactivationAsync(db, Guid.NewGuid());

        var restored = await RestoreAsync(db, profile.Id);
        Assert.Equal(DisciplinaryRestoreOutcome.Restored, restored.Outcome);

        db.ChangeTracker.Clear();
        var after = await db.EmployeePayProfiles.SingleAsync(p => p.Id == profile.Id);
        Assert.True(after.IsActive);
        Assert.Null(after.EffectiveTo);
        Assert.Equal(profile.BaseSalary, after.BaseSalary);
        var snapshot = await db.EmployeePayProfileHistories.SingleAsync();
        Assert.Equal((profile.Id, (DateTime?)new DateTime(2026, 9, 14, 8, 30, 0, DateTimeKind.Utc)), (snapshot.SourceProfileId, snapshot.EffectiveTo));
        Assert.Contains(Reason, snapshot.ChangeReason);
        var audit = await db.AuditLogs.SingleAsync(a => a.Action == RestoreDisciplinaryDeactivationHandler.AuditAction);
        Assert.Equal((restored.AuditEntryId, profile.Id, (Guid?)Approver), ((Guid?)audit.Id, audit.EntityId, audit.UserId));
        Assert.Contains(action.ToString(), audit.ChangedFields);
        Assert.Empty(await ListAsync(db));

        var again = await RestoreAsync(db, profile.Id);
        Assert.Equal(DisciplinaryRestoreOutcome.AlreadyActive, again.Outcome);
        Assert.Single(await db.EmployeePayProfileHistories.ToListAsync());
    }

    [Theory]
    [InlineData(null)]
    [InlineData("قصير")]
    [InlineData("nineteen characters")]
    public async Task A_restore_needs_a_reason_of_twenty_characters(string? reason)
    {
        Assert.True(reason is null || reason.Length < DisciplinaryDeactivationRules.MinimumReasonLength);
        await using var db = PayrollDisciplinaryNoDeactivationTests.CreateDb();
        var (profile, _) = await LegacyDeactivationAsync(db, Guid.NewGuid());
        var result = await RestoreAsync(db, profile.Id, reason);
        Assert.Equal((DisciplinaryRestoreOutcome.Refused, RestoreDisciplinaryDeactivationHandler.ReasonRequired), (result.Outcome, result.Error));
        Assert.False((await db.EmployeePayProfiles.AsNoTracking().SingleAsync(p => p.Id == profile.Id)).IsActive);
    }

    [Fact]
    public async Task A_settlement_refuses_the_restore()
    {
        await using var db = PayrollDisciplinaryNoDeactivationTests.CreateDb();
        var employee = Guid.NewGuid();
        var (profile, _) = await LegacyDeactivationAsync(db, employee);
        db.EndOfServiceSettlements.Add(new EndOfServiceSettlement { EmployeeId = employee });
        await db.SaveChangesAsync();

        var result = await RestoreAsync(db, profile.Id);
        Assert.Equal((DisciplinaryRestoreOutcome.Refused, RestoreDisciplinaryDeactivationHandler.Settled), (result.Outcome, result.Error));
    }

    /// <summary>
    /// The review's case: a separation completed after the dismissal found no active profile, so Payroll wrote only its marker and no
    /// settlement. The employee is neither listed nor restored: his pay does not come back.
    /// </summary>
    [Fact]
    public async Task A_separation_payroll_already_ran_refuses_the_restore_and_leaves_the_list()
    {
        await using var db = PayrollDisciplinaryNoDeactivationTests.CreateDb();
        var employee = Guid.NewGuid();
        var (profile, _) = await LegacyDeactivationAsync(db, employee);
        db.PayrollAdjustments.Add(new PayrollAdjustment
        {
            EmployeeId = employee,
            Amount = 0,
            AdjustmentReason = $"إنهاء خدمة (Disciplinary) — SeparationCompleted-{employee}-20260920"
        });
        await db.SaveChangesAsync();

        Assert.Empty(await ListAsync(db));
        var result = await RestoreAsync(db, profile.Id);
        Assert.Equal((DisciplinaryRestoreOutcome.Refused, RestoreDisciplinaryDeactivationHandler.Separated), (result.Outcome, result.Error));
        Assert.False((await db.EmployeePayProfiles.AsNoTracking().SingleAsync(p => p.Id == profile.Id)).IsActive);
    }

    [Theory]
    [InlineData(PayrollRunJobStatus.Pending)]
    [InlineData(PayrollRunJobStatus.Running)]
    public async Task A_calculation_in_progress_answers_409(PayrollRunJobStatus status)
    {
        await using var db = PayrollDisciplinaryNoDeactivationTests.CreateDb();
        var (profile, _) = await LegacyDeactivationAsync(db, Guid.NewGuid());
        db.PayrollRunJobs.Add(new PayrollRunJob { PayrollRunId = Guid.NewGuid(), Status = status });
        await db.SaveChangesAsync();

        var result = await RestoreAsync(db, profile.Id);
        Assert.Equal(DisciplinaryRestoreOutcome.CalculationInProgress, result.Outcome);
        Assert.False((await db.EmployeePayProfiles.AsNoTracking().SingleAsync(p => p.Id == profile.Id)).IsActive);
    }

    /// <summary>A paused job's employees are frozen in its input snapshot: it does not hold the restore back.</summary>
    [Fact]
    public async Task A_paused_calculation_does_not_hold_the_restore()
    {
        await using var db = PayrollDisciplinaryNoDeactivationTests.CreateDb();
        var (profile, _) = await LegacyDeactivationAsync(db, Guid.NewGuid());
        db.PayrollRunJobs.Add(new PayrollRunJob { PayrollRunId = Guid.NewGuid(), Status = PayrollRunJobStatus.Paused });
        await db.SaveChangesAsync();

        Assert.Equal(DisciplinaryRestoreOutcome.Restored, (await RestoreAsync(db, profile.Id)).Outcome);
    }

    [Fact]
    public async Task A_profile_no_dismissal_closed_is_not_restored_from_here()
    {
        await using var db = PayrollDisciplinaryNoDeactivationTests.CreateDb();
        var profile = await PayrollDisciplinaryNoDeactivationTests.ActiveProfileAsync(db, Guid.NewGuid());
        profile.IsActive = false;
        profile.EffectiveTo = new DateTime(2026, 5, 1, 0, 0, 0, DateTimeKind.Utc);
        await db.SaveChangesAsync();

        var result = await RestoreAsync(db, profile.Id);
        Assert.Equal((DisciplinaryRestoreOutcome.Refused, RestoreDisciplinaryDeactivationHandler.NotListed), (result.Outcome, result.Error));
        Assert.Equal(DisciplinaryRestoreOutcome.NotFound, (await RestoreAsync(db, Guid.NewGuid())).Outcome);
    }

    [Theory]
    [InlineData("إجراء تأديبي: Dismissal — قرار — DisciplinaryAction-0b7a2c1e-0000-4000-8000-000000000061", "0b7a2c1e-0000-4000-8000-000000000061")]
    [InlineData("إجراء تأديبي: Dismissal —  — DisciplinaryAction-zz", null)]
    public void The_action_id_is_read_from_the_marker(string marker, string? expected) =>
        Assert.Equal(expected is null ? null : Guid.Parse(expected), DisciplinaryDeactivationRules.ActionIdOf(marker));
}
