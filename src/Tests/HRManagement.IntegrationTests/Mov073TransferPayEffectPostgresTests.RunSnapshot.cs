using Microsoft.EntityFrameworkCore;
using Payroll.Application.Features.PayrollRuns;
using Payroll.Application.Services;
using Payroll.Domain.Entities;
using Payroll.Domain.Enums;
using Payroll.Domain.Services;
using Payroll.Infrastructure.Repositories;

namespace HRManagement.IntegrationTests;

public sealed partial class Mov073TransferPayEffectPostgresTests
{
    /// <summary>
    /// PLAN-73 (P-6): the month before a transfer's version reads the version it replaced — a closed one. The run's input snapshot
    /// records that version's text in a 128-character column; with the end date in round-trip form it was 134 characters and the
    /// run's start answered 500 on PostgreSQL (seen on the prod-like stack in AC-IAM-53a after AC-MOV-73).
    /// </summary>
    [Trait("Category", "Testcontainers")]
    [SkippableFact]
    public async Task The_month_before_a_transfers_version_snapshots_the_closed_version_it_replaced()
    {
        Skip.IfNot(RealInfra.IsEnabled);
        await using var host = await Mov073PayrollHost.StartAsync(fixture);
        var (employee, _, _) = await host.SeedAsync();
        var request = Guid.NewGuid();
        await PartyStepAsync(host, request, employee, acks: 1);

        var lastMonthEnd = Mov073PayrollHost.FirstOfThisMonth.AddDays(-1);
        await using var db = Mov073PayrollHost.Context(host.App);
        var active = await db.EmployeePayProfiles.AsNoTracking().Where(p => p.EmployeeId == employee && p.IsActive).ToListAsync();
        var selected = Assert.Single(await PayrollRunProfileSelection.ForPeriodAsync(new PayrollRepository(db), active, lastMonthEnd, CancellationToken.None));
        Assert.False(selected.IsActive);
        Assert.Equal(EmployeePayProfileVersioning.ToStoredDate(lastMonthEnd), selected.EffectiveTo);

        var configuration = await db.PayrollConfigurations.AsNoTracking().FirstAsync(c => c.IsActive);
        var run = new PayrollRun
        {
            PeriodStart = EmployeePayProfileVersioning.ToStoredDate(MovementPayRules.FirstOfMonth(lastMonthEnd)),
            PeriodEnd = EmployeePayProfileVersioning.ToStoredDate(lastMonthEnd),
            RunDate = DateTime.UtcNow,
            RunType = PayrollRunType.Regular,
        };
        db.PayrollRuns.Add(run);
        var job = new PayrollRunJob { PayrollRunId = run.Id, Status = PayrollRunJobStatus.Running, Phase = PayrollRunJobPhase.Calculate, TotalEmployeeCount = 1 };
        job.InputSnapshots.Add(new PayrollRunInputSnapshot
        {
            EmployeeId = employee,
            EmployeePayProfileId = selected.Id,
            ProfileVersion = PayrollEmployeeCalculationUnit.ComputeProfileVersion(selected),
            PayrollConfigurationId = configuration.Id,
            ConfigContentHash = configuration.ContentHash,
            SortOrder = 0,
        });
        db.PayrollRunJobs.Add(job);
        await db.SaveChangesAsync();

        var stored = await host.ScalarAsync<string>(
            $"""SELECT "ProfileVersion" FROM "PayrollRunInputSnapshots" WHERE "EmployeePayProfileId" = '{selected.Id:D}'""");
        Assert.EndsWith(FormattableString.Invariant($"|{lastMonthEnd:yyyy-MM-dd}"), stored, StringComparison.Ordinal);
    }
}
