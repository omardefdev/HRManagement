using Payroll.Domain.Services;

namespace HRManagement.UnitTests;

/// <summary>PLAN-73 (P-5, P-6): the pure rules of a movement's pay effect — the base, the first day, the pending difference.</summary>
public sealed class Mov073PayRulesTests
{
    private static decimal Round(decimal v) => decimal.Round(v, 2, MidpointRounding.AwayFromZero);

    [Theory]
    [InlineData(400_000, 450_000, 450_000)]   // the target's scale value is higher: the base rises to it
    [InlineData(500_000, 450_000, 500_000)]   // the current base is higher: a transfer never lowers it
    [InlineData(450_000, 450_000, 450_000)]
    public void The_new_base_is_the_larger_of_the_current_base_and_the_target_grade_scale_value(decimal current, decimal scale, decimal expected) =>
        Assert.Equal(expected, MovementPayRules.NewBase(current, scale));

    [Fact]
    public void A_grade_changes_only_when_a_different_one_is_named()
    {
        var current = Guid.NewGuid();
        Assert.False(MovementPayRules.ChangesGrade(current, null));
        Assert.False(MovementPayRules.ChangesGrade(current, current));
        Assert.True(MovementPayRules.ChangesGrade(current, Guid.NewGuid()));
        Assert.True(MovementPayRules.ChangesGrade(null, Guid.NewGuid()));
    }

    [Theory]
    [InlineData("2026-11-01", "2026-11-01")]   // a month's first day holds the version itself
    [InlineData("2026-11-15", "2026-12-01")]   // inside a month: the next month's first day
    [InlineData("2026-12-31", "2027-01-01")]   // the year's last day crosses into the next year
    [InlineData("2028-02-29", "2028-03-01")]
    public void The_first_candidate_start_is_a_month_first_day(string effective, string expected) =>
        Assert.Equal(DateOnly.Parse(expected), MovementPayRules.FirstCandidateStart(DateOnly.Parse(effective)));

    [Fact]
    public void No_pending_difference_when_the_version_starts_on_the_decision_date_or_the_base_does_not_change()
    {
        Assert.Null(MovementPayRules.PendingDifference(50_000m, new DateOnly(2026, 11, 1), new DateOnly(2026, 11, 1), Round));
        Assert.Null(MovementPayRules.PendingDifference(0m, new DateOnly(2026, 11, 10), new DateOnly(2026, 12, 1), Round));
    }

    [Fact]
    public void A_part_of_a_month_is_its_days_over_the_month_days()
    {
        // 50,000 a month, from 10 November (21 of November's 30 days): 35,000.
        var pending = MovementPayRules.PendingDifference(50_000m, new DateOnly(2026, 11, 10), new DateOnly(2026, 12, 1), Round);
        Assert.Equal(new MovementPendingDifference(35_000m, new DateOnly(2026, 11, 10), new DateOnly(2026, 11, 30)), pending);
    }

    [Fact]
    public void Whole_settled_months_count_their_monthly_difference_and_a_first_part_month_its_days()
    {
        // From 15 September; September and October settled, the version from 1 November:
        // 16/30 of September (rounded) + October whole.
        var pending = MovementPayRules.PendingDifference(1_000m, new DateOnly(2026, 9, 15), new DateOnly(2026, 11, 1), Round);
        Assert.Equal(new MovementPendingDifference(533.33m + 1_000m, new DateOnly(2026, 9, 15), new DateOnly(2026, 10, 31)), pending);
    }

    [Fact]
    public void Several_whole_months_from_a_month_first_day()
    {
        var pending = MovementPayRules.PendingDifference(2_500m, new DateOnly(2026, 6, 1), new DateOnly(2026, 9, 1), Round);
        Assert.Equal(7_500m, pending!.Amount);
        Assert.Equal((new DateOnly(2026, 6, 1), new DateOnly(2026, 8, 31)), (pending.From, pending.To));
    }

    [Fact]
    public void Each_part_month_is_rounded_as_payroll_rounds_money()
    {
        // 1,000 × 1/31 = 32.258… → 32.26 away from zero; to even would give the same here, so check a midpoint: 1,000 × 15/16 is no
        // month; use 100.05 × 15/30 = 50.025 → 50.03 away from zero (50.02 to even).
        var pending = MovementPayRules.PendingDifference(100.05m, new DateOnly(2026, 11, 16), new DateOnly(2026, 12, 1), Round);
        Assert.Equal(50.03m, pending!.Amount);
        var toEven = MovementPayRules.PendingDifference(100.05m, new DateOnly(2026, 11, 16), new DateOnly(2026, 12, 1),
            v => decimal.Round(v, 2, MidpointRounding.ToEven));
        Assert.Equal(50.02m, toEven!.Amount);
    }
}
