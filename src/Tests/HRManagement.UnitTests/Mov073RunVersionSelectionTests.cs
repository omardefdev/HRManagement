using Microsoft.EntityFrameworkCore;
using Payroll.Application.Features.Movements;
using Payroll.Application.Features.PayrollRuns;
using Payroll.Domain.Entities;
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
