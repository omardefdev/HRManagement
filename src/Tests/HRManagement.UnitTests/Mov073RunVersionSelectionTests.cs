using Microsoft.EntityFrameworkCore;
using Payroll.Application.Features.Movements;
using Payroll.Application.Features.PayrollRuns;
using Payroll.Domain.Entities;
using Payroll.Domain.Enums;
using Payroll.Infrastructure.Repositories;
using H = HRManagement.UnitTests.Iam053SalaryChangeHarness;

namespace HRManagement.UnitTests;

/// <summary>
/// PLAN-73 (P-6): a month's run reads one version of each profile — the one in force in that month. A transfer dated 10 November applies
/// from 1 December and is active at once; November's run, calculated after it, must still read the November version (before, it read the
/// December one, and paid its salary for the whole of November: a version that starts after the period has no day in it, and zero days
/// pays the whole month).
/// </summary>
public sealed class Mov073RunVersionSelectionTests
{
    private static async Task<List<EmployeePayProfile>> SelectAsync(H h, DateOnly periodEnd)
    {
        await using var db = h.Db();
        var active = await db.EmployeePayProfiles.AsNoTracking().Where(p => p.IsActive).OrderBy(p => p.EmployeeId).ToListAsync();
        return await PayrollRunProfileSelection.ForPeriodAsync(new PayrollRepository(db), active, periodEnd, CancellationToken.None);
    }

    [Fact]
    public async Task The_month_before_a_later_version_reads_the_version_in_force_in_it_and_the_next_month_reads_the_new_one()
    {
        var h = await new H().SeedAsync();
        await h.ApplyAsync(Mov073PayEffectHarness.Transfer(
            Guid.NewGuid(), new DateOnly(2026, 11, 10), "G6", approved: new ApprovedPayEstimate("G6", 6_500m, new DateOnly(2026, 12, 1))));

        var november = Assert.Single(await SelectAsync(h, new DateOnly(2026, 11, 30)));
        Assert.Equal((h.ProfileId, 4_500m), (november.Id, november.BaseSalary));

        var december = Assert.Single(await SelectAsync(h, new DateOnly(2026, 12, 31)));
        Assert.Equal((6_500m, new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc)), (december.BaseSalary, december.EffectiveFrom));
    }

    [Fact]
    public async Task Two_transfers_of_one_employee_in_one_month_both_apply_and_each_month_reads_its_own_version()
    {
        var h = await new H().SeedAsync();
        var first = Guid.NewGuid();
        var second = Guid.NewGuid();
        var secondUnit = Guid.Parse("73000000-0000-4000-8000-0000000000b3");

        // The first: 3 November, to another unit in the same grade — a version from 1 December, no pay change.
        await h.ApplyAsync(Mov073PayEffectHarness.Transfer(first, new DateOnly(2026, 11, 3)));
        // The second: 10 November, a date before the first one's version, to G6 — it replaces that version on its first day.
        await h.ApplyAsync(Mov073PayEffectHarness.Transfer(
            second, new DateOnly(2026, 11, 10), "G6", to: secondUnit,
            approved: new ApprovedPayEstimate("G6", 6_500m, new DateOnly(2026, 12, 1))));

        var (profiles, requests, effects, adjustments) = await h.StateAsync();
        Assert.Equal(2, requests.Count);
        Assert.Equal(3, profiles.Count);
        var active = profiles.Active();
        Assert.Equal((6_500m, h.HigherGradeId, secondUnit, new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc)),
            (active.BaseSalary, active.PayGradeId!.Value, active.OrgUnitId!.Value, active.EffectiveFrom));
        var firstEffect = effects.Single(e => e.MovementRequestId == first);
        var secondEffect = effects.Single(e => e.MovementRequestId == second);
        Assert.Equal((MovementPayEffectOutcome.Applied, MovementPayEffectOutcome.Applied), (firstEffect.Outcome, secondEffect.Outcome));
        Assert.Null(firstEffect.PendingRetroAmount);
        // 10–30 November at 2,000 a month: 21 of 30 days, the days November's run pays at the old base.
        Assert.Equal((1_400m, new DateOnly(2026, 11, 10), new DateOnly(2026, 11, 30)),
            (secondEffect.PendingRetroAmount!.Value, secondEffect.PendingFrom!.Value, secondEffect.PendingTo!.Value));
        Assert.Equal(0, adjustments);

        // November follows the chain back to the version in force on its last day; December reads the second transfer's version.
        var november = Assert.Single(await SelectAsync(h, new DateOnly(2026, 11, 30)));
        Assert.Equal((h.ProfileId, 4_500m), (november.Id, november.BaseSalary));
        var december = Assert.Single(await SelectAsync(h, new DateOnly(2026, 12, 31)));
        Assert.Equal(active.Id, december.Id);
    }

    [Fact]
    public async Task The_pending_stretch_starts_on_the_first_day_the_employee_was_paid()
    {
        var h = await new H().SeedAsync();
        await using (var db = h.Db())
        {
            // An employee whose first priced version started on 10 November, after the transfer's date.
            db.EmployeePayProfiles.Add(new EmployeePayProfile
            {
                EmployeeId = H.OtherEmployee,
                PayGradeId = h.GradeId,
                BaseSalary = 4_500m,
                EffectiveFrom = new DateTime(2026, 11, 10, 0, 0, 0, DateTimeKind.Utc),
                IsActive = true,
                OrgUnitId = H.Unit,
                RegimeCode = "law50",
            });
            await db.SaveChangesAsync();
        }

        await h.ApplyAsync(Mov073PayEffectHarness.Transfer(
            Guid.NewGuid(), new DateOnly(2026, 11, 5), "G6",
            approved: new ApprovedPayEstimate("G6", 6_500m, new DateOnly(2026, 12, 1)), employee: H.OtherEmployee));

        await using var read = h.Db();
        var effect = await read.MovementPayEffects.AsNoTracking().SingleAsync();
        Assert.Equal((MovementPayEffectOutcome.Applied, 1_400m, new DateOnly(2026, 11, 10), new DateOnly(2026, 11, 30)),
            (effect.Outcome, effect.PendingRetroAmount!.Value, effect.PendingFrom!.Value, effect.PendingTo!.Value));
    }

    [Fact]
    public async Task The_target_grade_is_the_one_in_force_when_the_new_version_starts()
    {
        // The scale starts on 1 January 2026; a transfer decided on 15 December 2025 starts its version on 1 January, when G6 is in force.
        var h = await new H().SeedAsync();

        await h.ApplyAsync(Mov073PayEffectHarness.Transfer(
            Guid.NewGuid(), new DateOnly(2025, 12, 15), "G6", approved: new ApprovedPayEstimate("G6", 6_500m, new DateOnly(2026, 1, 1))));

        var (profiles, _, effects, _) = await h.StateAsync();
        var effect = Assert.Single(effects);
        Assert.Equal((MovementPayEffectOutcome.Applied, new DateOnly(2026, 1, 1)), (effect.Outcome, effect.AppliedFrom!.Value));
        // No day before the employee's first version is owed.
        Assert.Null(effect.PendingRetroAmount);
        Assert.Equal((6_500m, h.HigherGradeId), (profiles.Active().BaseSalary, profiles.Active().PayGradeId!.Value));
    }

    [Fact]
    public void The_version_text_a_run_records_fits_its_column_for_a_closed_version_and_is_unchanged_for_one_in_force()
    {
        // PayrollRunInputSnapshot.ProfileVersion is 128 characters (PayrollDbContext); the run now records a closed version too.
        var closed = new EmployeePayProfile
        {
            EmployeeId = Guid.NewGuid(),
            BaseSalary = 9_999_999_999_999_999.99m,
            PayGradeId = Guid.NewGuid(),
            EffectiveFrom = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc),
            EffectiveTo = new DateTime(2026, 11, 30, 0, 0, 0, DateTimeKind.Utc),
            UpdatedAt = new DateTime(2026, 12, 15, 18, 44, 0, 123, DateTimeKind.Utc).AddTicks(4567),
            IsActive = false,
        };
        var text = Payroll.Application.Services.PayrollEmployeeCalculationUnit.ComputeProfileVersion(closed);
        Assert.True(text.Length <= 128, $"{text.Length}: {text}");
        Assert.EndsWith("|2026-11-30", text, StringComparison.Ordinal);

        closed.EffectiveTo = null;
        closed.IsActive = true;
        Assert.Equal(
            FormattableString.Invariant($"{closed.UpdatedAt:O}|{closed.BaseSalary:F2}|{closed.PayGradeId:D}|{closed.EffectiveFrom:O}|"),
            Payroll.Application.Services.PayrollEmployeeCalculationUnit.ComputeProfileVersion(closed));
    }

    [Fact]
    public async Task A_version_in_force_in_the_period_and_a_profile_without_a_change_request_are_taken_as_before()
    {
        var h = await new H().SeedAsync();
        await h.ApplyAsync(Mov073PayEffectHarness.Transfer(Guid.NewGuid(), new DateOnly(2026, 11, 1)));
        await using (var db = h.Db())
        {
            // An employee whose only version starts after the period and replaced nothing (a first contract): unchanged.
            db.EmployeePayProfiles.Add(new EmployeePayProfile
            {
                EmployeeId = H.OtherEmployee,
                BaseSalary = 5_000m,
                EffectiveFrom = new DateTime(2027, 1, 1, 0, 0, 0, DateTimeKind.Utc),
                IsActive = true,
            });
            await db.SaveChangesAsync();
        }

        var selected = await SelectAsync(h, new DateOnly(2026, 11, 30));

        Assert.Equal(2, selected.Count);
        Assert.Equal(new DateTime(2026, 11, 1, 0, 0, 0, DateTimeKind.Utc), selected.Single(p => p.EmployeeId == H.Employee).EffectiveFrom);
        Assert.Equal(new DateTime(2027, 1, 1, 0, 0, 0, DateTimeKind.Utc), selected.Single(p => p.EmployeeId == H.OtherEmployee).EffectiveFrom);
    }
}
