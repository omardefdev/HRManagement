using Microsoft.EntityFrameworkCore;
using Payroll.Application.Services.EndOfService;
using Payroll.Domain.Entities;
using Payroll.Domain.Enums;
using Payroll.Domain.Services;
using Payroll.Domain.Services.EndOfService;
using Payroll.Infrastructure.Data;
using Payroll.Infrastructure.Repositories;

namespace HRManagement.UnitTests;

/// <summary>
/// PLAN-64 (§2): what was paid beyond the effective date. The detector reads <b>posted regular</b> runs only — an unposted run, a
/// correction run and another employee's line are not what paid him; the last posted regular period that paid him gives the first unpaid
/// day; every free approved correction recovery whose correction is posted joins the settlement (a recovery another settlement took, or one
/// of an unposted correction, does not). The calculator recovers a posted period's gross for its working days after the date.
/// </summary>
public sealed class Sep064OverpaymentTests
{
    private static readonly Guid Employee = Guid.Parse("64000000-0000-4000-8004-000000000001");

    private static PayrollDbContext Db(string name) =>
        new(new DbContextOptionsBuilder<PayrollDbContext>().UseInMemoryDatabase(name)
            .ConfigureWarnings(w => w.Ignore(Microsoft.EntityFrameworkCore.Diagnostics.InMemoryEventId.TransactionIgnoredWarning)).Options);

    private static PayrollRun Run(int year, int month, PayrollRunStatus status, PayrollRunType type = PayrollRunType.Regular) => new()
    {
        PeriodStart = new DateTime(year, month, 1, 0, 0, 0, DateTimeKind.Utc),
        PeriodEnd = new DateTime(year, month, DateTime.DaysInMonth(year, month), 0, 0, 0, DateTimeKind.Utc),
        RunDate = new DateTime(year, month, 25, 0, 0, 0, DateTimeKind.Utc),
        Status = status,
        RunType = type
    };

    [Fact]
    public async Task Only_posted_regular_lines_of_the_employee_count_and_the_last_one_gives_the_first_unpaid_day()
    {
        var name = Guid.NewGuid().ToString();
        await using (var db = Db(name))
        {
            var april = Run(2026, 4, PayrollRunStatus.Posted);
            var may = Run(2026, 5, PayrollRunStatus.Posted);
            var june = Run(2026, 6, PayrollRunStatus.Calculated);
            var correction = Run(2026, 5, PayrollRunStatus.Posted, PayrollRunType.Correction);
            db.PayrollRuns.AddRange(april, may, june, correction);
            db.SalaryLines.AddRange(
                new SalaryLine { PayrollRunId = april.Id, EmployeeId = Employee, GrossPay = 500_000m },
                new SalaryLine { PayrollRunId = may.Id, EmployeeId = Employee, GrossPay = 520_000m },
                new SalaryLine { PayrollRunId = june.Id, EmployeeId = Employee, GrossPay = 530_000m },
                new SalaryLine { PayrollRunId = correction.Id, EmployeeId = Employee, GrossPay = 9_000m },
                new SalaryLine { PayrollRunId = may.Id, EmployeeId = Guid.NewGuid(), GrossPay = 1m });
            await db.SaveChangesAsync();
        }

        await using var read = Db(name);
        var paid = await OverpaymentDetector.LoadAsync(new PayrollRepository(read), Employee, new DateOnly(2026, 5, 20), null, CancellationToken.None);
        Assert.Equal(new DateOnly(2026, 5, 31), paid.LastPaidPeriodEnd);
        var past = Assert.Single(paid.PostedLinesPastEffective);
        Assert.Equal((new DateOnly(2026, 5, 1), new DateOnly(2026, 5, 31), 520_000m), (past.PeriodStart, past.PeriodEnd, past.GrossPay));
    }

    [Fact]
    public async Task Free_correction_recoveries_of_posted_corrections_join_and_others_do_not()
    {
        var name = Guid.NewGuid().ToString();
        Guid free, taken, unposted;
        await using (var db = Db(name))
        {
            var posted = Run(2026, 3, PayrollRunStatus.Posted, PayrollRunType.Correction);
            var draft = Run(2026, 4, PayrollRunStatus.Calculated, PayrollRunType.Correction);
            db.PayrollRuns.AddRange(posted, draft);
            var postedLine = new SalaryLine { PayrollRunId = posted.Id, EmployeeId = Employee };
            var draftLine = new SalaryLine { PayrollRunId = draft.Id, EmployeeId = Employee };
            db.SalaryLines.AddRange(postedLine, draftLine);
            var freeRow = new DeductionRecord { EmployeeId = Employee, DeductionType = CorrectionRecovery.DeductionType, Amount = 3_000m, SourceReference = CorrectionRecovery.SourceReferenceOf(postedLine.Id) };
            var takenRow = new DeductionRecord { EmployeeId = Employee, DeductionType = CorrectionRecovery.DeductionType, Amount = 4_000m, SourceReference = CorrectionRecovery.SourceReferenceOf(postedLine.Id), SettledBySettlementId = Guid.NewGuid() };
            var unpostedRow = new DeductionRecord { EmployeeId = Employee, DeductionType = CorrectionRecovery.DeductionType, Amount = 5_000m, SourceReference = CorrectionRecovery.SourceReferenceOf(draftLine.Id) };
            db.DeductionRecords.AddRange(freeRow, takenRow, unpostedRow);
            await db.SaveChangesAsync();
            (free, taken, unposted) = (freeRow.Id, takenRow.Id, unpostedRow.Id);
        }

        await using var read = Db(name);
        var paid = await OverpaymentDetector.LoadAsync(new PayrollRepository(read), Employee, new DateOnly(2026, 5, 20), null, CancellationToken.None);
        Assert.Equal([free], paid.CorrectionRecoveries.Select(d => d.Id));
        Assert.DoesNotContain(paid.CorrectionRecoveries, d => d.Id == taken || d.Id == unposted);
    }

    [Fact]
    public void A_posted_period_is_recovered_for_its_working_days_after_the_date_and_a_period_wholly_after_it_in_full()
    {
        var version = Sep064Fixtures.Law50();
        var rule = Sep064Fixtures.Rule(version, "law50", "Resignation");
        var inputs = Sep064Fixtures.Inputs(version, "law50", "Resignation", new DateOnly(2015, 1, 1), new DateOnly(2026, 4, 30), 500_000m,
            unpaidFrom: new DateOnly(2026, 6, 1), lastPaid: new DateOnly(2026, 5, 31),
            posted: [new EosPostedLineInput(Guid.NewGuid(), Guid.NewGuid(), new DateOnly(2026, 5, 1), new DateOnly(2026, 5, 31), 560_000m)]);

        var result = EndOfServiceCalculator.Calculate(inputs, rule, version);
        var recovery = Assert.Single(result.Lines, l => l.Kind == EosLineKind.OverpaymentRecovery);
        Assert.Equal(-560_000m, recovery.Amount);

        // 1 May (a holiday) and the weekends are not working days of the period.
        var holidays = inputs.Holidays.ToHashSet();
        Assert.Equal(PayrollPeriodRules.CountWorkingDays(new DateOnly(2026, 5, 1), new DateOnly(2026, 5, 31), version, holidays), recovery.Quantity);
        Assert.DoesNotContain(new DateOnly(2026, 5, 1), Enumerable.Range(0, 31).Select(i => new DateOnly(2026, 5, 1).AddDays(i))
            .Where(d => PayrollPeriodRules.IsWorkingDay(d, version, holidays)));
    }

    [Fact]
    public void A_correction_recovery_is_its_own_negative_line()
    {
        var version = Sep064Fixtures.Law50();
        var inputs = Sep064Fixtures.Inputs(version, "law50", "Resignation", new DateOnly(2015, 1, 1), new DateOnly(2026, 4, 30), 500_000m,
            unpaidFrom: new DateOnly(2026, 5, 1), lastPaid: new DateOnly(2026, 4, 30),
            corrections: [new EosDeductionInput(Guid.NewGuid(), 3_000m, null, new DateOnly(2026, 4, 1), "CorrectionRecovery:x"),
                new EosDeductionInput(Guid.NewGuid(), 1_500m, null, new DateOnly(2026, 4, 1), "CorrectionRecovery:y")]);
        var result = EndOfServiceCalculator.Calculate(inputs, Sep064Fixtures.Rule(version, "law50", "Resignation"), version);
        Assert.Equal([-3_000m, -1_500m], result.Lines.Where(l => l.Kind == EosLineKind.OverpaymentRecovery).Select(l => l.Amount).Order());
        Assert.Equal(-4_500m, result.Lines.Where(l => l.Kind == EosLineKind.OverpaymentRecovery).Sum(l => l.Amount));
    }
}
