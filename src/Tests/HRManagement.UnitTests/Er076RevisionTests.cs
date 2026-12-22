using Payroll.Domain.Services;

namespace HRManagement.UnitTests;

/// <summary>
/// PLAN-76 (P-10, D-76-4): an appeal that revokes or lightens an executed decision brings Payroll's rows to the standing effect — what a run
/// applied beyond it returns by one positive amount, what no run applied goes, and what the standing effect still asks for starts from the
/// first open month. A posted row is never changed.
/// </summary>
public sealed class Er076RevisionTests
{
    private static readonly DateOnly January = new(2027, 1, 1);
    private static decimal Round2(decimal v) => decimal.Round(v, 2, MidpointRounding.AwayFromZero);
    private static readonly DisciplinaryDeductionPlan None = new([], []);

    private static ExistingDisciplinaryRow Installment(int number, decimal amount, bool applied) =>
        new(DisciplinaryRowKind.Installment, number, January.AddMonths(number - 1), amount, applied);

    private static DisciplinaryRevision Revise(IReadOnlyList<ExistingDisciplinaryRow> existing, DisciplinaryDeductionPlan installments,
        DisciplinaryDeductionPlan? suspension = null, DateOnly? firstOpen = null) =>
        DisciplinaryDeductionPlanner.Revise(existing, installments, suspension ?? None, 1_000_000m, 25m, firstOpen ?? January.AddMonths(1),
            _ => false, _ => 0m, Round2);

    [Fact]
    public void Revoked_with_one_of_three_installments_applied_returns_that_installment_and_asks_nothing_more()
    {
        var revision = Revise([Installment(1, 100_000m, true), Installment(2, 100_000m, false), Installment(3, 100_000m, false)], None);
        Assert.Equal(100_000m, revision.Refund);
        Assert.Empty(revision.Remaining);
    }

    [Fact]
    public void Modified_to_a_lighter_plan_with_one_applied_returns_the_excess_or_asks_the_rest_from_the_first_open_month()
    {
        // 20 % × 2 with its first installment applied (200 000); the standing 5 % × 2 asks 100 000 in all: 100 000 returns.
        var lighter = DisciplinaryDeductionPlanner.Installments(1_000_000m, 5m, 2, 25m, January, _ => false, _ => 0m, Round2);
        var excess = Revise([Installment(1, 200_000m, true), Installment(2, 200_000m, false)], lighter);
        Assert.Equal(100_000m, excess.Refund);
        Assert.Empty(excess.Remaining);

        // The standing 10 % × 3 asks 300 000: the applied 200 000 covers two installments, the third is asked in the first open month.
        var longer = DisciplinaryDeductionPlanner.Installments(1_000_000m, 10m, 3, 25m, January, _ => false, _ => 0m, Round2);
        var rest = Revise([Installment(1, 200_000m, true), Installment(2, 200_000m, false)], longer);
        Assert.Equal(0m, rest.Refund);
        var asked = Assert.Single(rest.Remaining);
        Assert.Equal(100_000m, asked.Amount);
        Assert.Equal(January.AddMonths(1), asked.DueMonth);
        Assert.Equal(2, asked.Number);
    }

    [Fact]
    public void Nothing_applied_returns_nothing_and_a_revoked_decision_asks_nothing()
    {
        var revision = Revise([Installment(1, 100_000m, false), Installment(2, 100_000m, false)], None);
        Assert.Equal(0m, revision.Refund);
        Assert.Empty(revision.Remaining);
    }

    [Fact]
    public void A_suspensions_applied_days_beyond_the_standing_effect_return()
    {
        // Ten unpaid days applied in January (100 000); the standing effect is a warning: all of it returns.
        var applied = new ExistingDisciplinaryRow(DisciplinaryRowKind.SuspensionDays, 1, January, 100_000m, true);
        var revision = Revise([applied], None);
        Assert.Equal(100_000m, revision.Refund);

        // Standing: five days of the same start (50 000): half returns.
        var five = DisciplinaryDeductionPlanner.Suspension(300_000m, new DateOnly(2027, 1, 5), 5, 0m, true, 30, (_, _) => 0, _ => false, Round2);
        Assert.Equal(50_000m, Revise([applied], None, five).Refund);
    }

    [Fact]
    public void A_standing_suspension_not_applied_yet_is_asked_in_its_month_or_the_first_open_one()
    {
        var five = DisciplinaryDeductionPlanner.Suspension(300_000m, new DateOnly(2027, 1, 5), 5, 0m, true, 30, (_, _) => 0, _ => false, Round2);
        var revision = Revise([new ExistingDisciplinaryRow(DisciplinaryRowKind.SuspensionDays, 1, January, 100_000m, false)], None, five,
            firstOpen: January.AddMonths(1));

        Assert.Equal(0m, revision.Refund);
        var asked = Assert.Single(revision.Remaining);
        Assert.Equal(50_000m, asked.Amount);
        Assert.Equal(January, asked.SourceMonth);
        Assert.Equal(January.AddMonths(1), asked.DueMonth);
    }

    [Fact]
    public void A_standing_effect_is_trimmed_to_what_the_original_of_its_kind_asked()
    {
        // Review of PLAN-76: an appeal never makes a penalty heavier — 20 % × 2 (400 000) standing for an original of 300 000 asks 300 000,
        // the rows kept in order and the last one cut; an original that asked nothing of a kind leaves nothing of it.
        var heavier = DisciplinaryDeductionPlanner.Installments(1_000_000m, 20m, 2, 25m, January, _ => false, _ => 0m, Round2);
        var trimmed = DisciplinaryDeductionPlanner.TrimTo(heavier, 300_000m);
        Assert.Equal([200_000m, 100_000m], trimmed.Rows.Select(r => r.Amount));
        Assert.Equal([1, 2], trimmed.Rows.Select(r => r.Number));
        Assert.Empty(DisciplinaryDeductionPlanner.TrimTo(heavier, 0m).Rows);
        Assert.Equal(heavier.Rows, DisciplinaryDeductionPlanner.TrimTo(heavier, 1_000_000m).Rows);

        // Through the revision: nothing applied, the standing effect asks what the original asked at most.
        var revision = Revise([Installment(1, 100_000m, false), Installment(2, 100_000m, false), Installment(3, 100_000m, false)], trimmed);
        Assert.Equal(0m, revision.Refund);
        Assert.Equal(300_000m, revision.Remaining.Sum(r => r.Amount));
    }
}
