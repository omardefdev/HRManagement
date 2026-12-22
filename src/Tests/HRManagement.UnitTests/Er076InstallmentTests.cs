using Payroll.Domain.Services;

namespace HRManagement.UnitTests;

/// <summary>
/// PLAN-76 (P-7, D-76-2, D-76-3): a deduction penalty becomes one installment a month, each the percent of the base, under the monthly cap of
/// all the employee's disciplinary installments; a suspension's unpaid days are priced as the configuration prices a day, month by month; a
/// row is due in its own month, or in the first later month whose regular run is not calculated yet.
/// </summary>
public sealed class Er076InstallmentTests
{
    private static readonly DateOnly January = new(2027, 1, 1);
    private static decimal Round2(decimal v) => decimal.Round(v, 2, MidpointRounding.AwayFromZero);
    private static decimal Round0(decimal v) => decimal.Round(v, 0, MidpointRounding.AwayFromZero);
    private static bool None(DateOnly _) => false;
    private static decimal Nothing(DateOnly _) => 0m;

    [Fact]
    public void Three_installments_of_the_percent_one_a_month_from_the_effects_month()
    {
        var plan = DisciplinaryDeductionPlanner.Installments(1_000_000m, 10m, 3, 25m, January, None, Nothing, Round2);

        Assert.Equal([100_000m, 100_000m, 100_000m], plan.Rows.Select(r => r.Amount));
        Assert.Equal([January, January.AddMonths(1), January.AddMonths(2)], plan.Rows.Select(r => r.DueMonth));
        Assert.Equal([1, 2, 3], plan.Rows.Select(r => r.Number));
        Assert.Empty(plan.Notes);
    }

    [Fact]
    public void The_first_month_moves_past_a_calculated_regular_run_and_the_rest_follow_one_a_month()
    {
        var plan = DisciplinaryDeductionPlanner.Installments(1_000_000m, 10m, 3, 25m, January, m => m == January, Nothing, Round2);
        Assert.Equal([January.AddMonths(1), January.AddMonths(2), January.AddMonths(3)], plan.Rows.Select(r => r.DueMonth));
    }

    [Fact]
    public void A_second_decision_is_cut_to_the_room_left_under_the_cap()
    {
        // The first decision took 10 % in each month; the cap is 25 %: the second's 20 % becomes 15 %.
        var plan = DisciplinaryDeductionPlanner.Installments(1_000_000m, 20m, 2, 25m, January, None, _ => 100_000m, Round2);
        Assert.Equal([150_000m, 150_000m], plan.Rows.Select(r => r.Amount));
        Assert.Equal(2, plan.Notes.Count);
    }

    [Fact]
    public void At_the_caps_exact_boundary_nothing_is_written_and_nothing_moves_to_a_later_month()
    {
        var plan = DisciplinaryDeductionPlanner.Installments(1_000_000m, 10m, 2, 25m, January, None, m => m == January ? 250_000m : 0m, Round2);

        var only = Assert.Single(plan.Rows);
        Assert.Equal(January.AddMonths(1), only.DueMonth);
        Assert.Equal(2, only.Number);
        Assert.Contains(plan.Notes, n => n.Contains("2027-01", StringComparison.Ordinal));
    }

    [Fact]
    public void Three_decisions_never_pass_the_cap_together()
    {
        var plan = DisciplinaryDeductionPlanner.Installments(1_000_000m, 10m, 1, 25m, January, None, _ => 200_000m, Round2);
        Assert.Equal(50_000m, Assert.Single(plan.Rows).Amount);
        Assert.Equal(250_000m, DisciplinaryDeductionPlanner.CapAmount(1_000_000m, 25m, Round2));
    }

    [Fact]
    public void An_installment_is_rounded_once_by_the_configurations_rule()
    {
        Assert.Equal(123_456.70m, DisciplinaryDeductionPlanner.Installments(1_234_567m, 10m, 1, 25m, January, None, Nothing, Round2).Rows[0].Amount);
        Assert.Equal(123_457m, DisciplinaryDeductionPlanner.Installments(1_234_567m, 10m, 1, 25m, January, None, Nothing, Round0).Rows[0].Amount);
    }

    [Fact]
    public void A_suspension_across_a_months_end_on_the_30_day_basis_counts_calendar_days()
    {
        // 25 January for 10 days: 7 days of January, 3 of February; the day's wage is the base ÷ 30.
        var plan = DisciplinaryDeductionPlanner.Suspension(300_000m, new DateOnly(2027, 1, 25), 10, 0m, calendar30: true, dailyRateDivisor: 30,
            (_, _) => throw new InvalidOperationException("calendar days only"), None, Round2);

        Assert.Equal([70_000m, 30_000m], plan.Rows.Select(r => r.Amount));
        Assert.Equal([7, 3], plan.Rows.Select(r => r.Days));
        Assert.Equal([January, January.AddMonths(1)], plan.Rows.Select(r => r.DueMonth));
        Assert.Equal(100_000m, plan.Total);
    }

    [Fact]
    public void A_suspension_on_the_working_days_basis_takes_each_months_working_days()
    {
        int Working(DateOnly from, DateOnly to) => PayrollPeriodRules.CountWorkingDays(from, to, config: null, extraHolidays: null);
        var start = new DateOnly(2027, 1, 25);
        var plan = DisciplinaryDeductionPlanner.Suspension(300_000m, start, 10, 0m, calendar30: false, dailyRateDivisor: 30, Working, None, Round2);

        var janDays = Working(start, new DateOnly(2027, 1, 31));
        var febDays = Working(new DateOnly(2027, 2, 1), new DateOnly(2027, 2, 3));
        Assert.Equal([janDays, febDays], plan.Rows.Select(r => r.Days));
        Assert.Equal(Round2(300_000m / Working(January, new DateOnly(2027, 1, 31)) * janDays), plan.Rows[0].Amount);
        Assert.Equal(Round2(300_000m / Working(January.AddMonths(1), new DateOnly(2027, 2, 28)) * febDays), plan.Rows[1].Amount);
    }

    [Fact]
    public void Pay_kept_in_full_writes_no_row_and_half_kept_halves_it()
    {
        Assert.Empty(DisciplinaryDeductionPlanner.Suspension(300_000m, new DateOnly(2027, 1, 5), 10, 100m, true, 30, (_, _) => 0, None, Round2).Rows);
        Assert.Equal(50_000m, DisciplinaryDeductionPlanner.Suspension(300_000m, new DateOnly(2027, 1, 5), 10, 50m, true, 30, (_, _) => 0, None, Round2).Total);
    }

    [Fact]
    public void Days_another_suspension_already_prices_are_not_priced_again()
    {
        // Review of PLAN-76: ten days from 5 January, five of which (5–9) another suspension prices: five days on either basis.
        var start = new DateOnly(2027, 1, 5);
        bool Other(DateOnly d) => d >= start && d <= start.AddDays(4);
        var calendar = DisciplinaryDeductionPlanner.Suspension(300_000m, start, 10, 0m, true, 30, (_, _) => 0, None, Round2, excluded: Other);
        Assert.Equal(5, Assert.Single(calendar.Rows).Days);
        Assert.Equal(50_000m, calendar.Total);

        int Working(DateOnly from, DateOnly to) => PayrollPeriodRules.CountWorkingDays(from, to, config: null, extraHolidays: null);
        var working = DisciplinaryDeductionPlanner.Suspension(300_000m, start, 10, 0m, false, 30, Working, None, Round2, excluded: Other);
        var free = Working(start.AddDays(5), start.AddDays(9));
        Assert.Equal(free, Assert.Single(working.Rows).Days);
        Assert.Equal(Round2(300_000m / Working(January, new DateOnly(2027, 1, 31)) * free), working.Total);

        // A gap in the middle: the days on both sides of it are priced.
        bool Middle(DateOnly d) => d >= start.AddDays(3) && d <= start.AddDays(5);
        Assert.Equal(7, Assert.Single(DisciplinaryDeductionPlanner.Suspension(300_000m, start, 10, 0m, true, 30, (_, _) => 0, None, Round2,
            excluded: Middle).Rows).Days);

        // Every day priced elsewhere: no row.
        Assert.Empty(DisciplinaryDeductionPlanner.Suspension(300_000m, start, 10, 0m, true, 30, (_, _) => 0, None, Round2, excluded: _ => true).Rows);
    }

    [Fact]
    public void A_suspension_month_whose_run_is_calculated_is_due_in_the_next_open_month()
    {
        var plan = DisciplinaryDeductionPlanner.Suspension(300_000m, new DateOnly(2027, 1, 25), 10, 0m, true, 30, (_, _) => 0, m => m == January, Round2);
        Assert.Equal([January.AddMonths(1), January.AddMonths(1)], plan.Rows.Select(r => r.DueMonth));
        Assert.Equal([January, January.AddMonths(1)], plan.Rows.Select(r => r.SourceMonth));
    }
}
