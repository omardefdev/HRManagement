using Microsoft.EntityFrameworkCore;
using Payroll.Application.Features.Movements;
using Payroll.Domain.Entities;
using Payroll.Domain.Enums;
using H = HRManagement.UnitTests.Iam053SalaryChangeHarness;

namespace HRManagement.UnitTests;

/// <summary>
/// PLAN-74 (P-8, D-74-4, D-MOV-8): a promotion through PLAN-73's one point of application, on PLAN-53's harness (15 November 2026; G5 — scale
/// value 4,500, bounds 4,000–6,000 — held at 4,500; G6 — 6,500, 6,000–8,000). The base is the larger of the paid base and the target's scale
/// value inside the target's bounds; the date is a month's first day after every settled month; the rest is a pending difference, never paid;
/// the grade must still be the request's, the target higher; the estimate the approval stored must hold.
/// </summary>
public sealed class Mov074PromotionPayEffectTests
{
    private static readonly DateOnly November = new(2026, 11, 1);

    private static ApprovedPayEstimate Approved(decimal newBase, DateOnly? start = null, string grade = "G6") => new(grade, newBase, start ?? November);

    private static PromotionPayEffectCommand Promotion(
        Guid execution, DateOnly effective, ApprovedPayEstimate? approved, string from = "G5", string to = "G6", Guid? request = null) =>
        new(request ?? execution, execution, H.Employee, effective, from, to, new DateTime(2026, 11, 15, 9, 0, 0, DateTimeKind.Utc), approved);

    private static async Task<MovementPayEffectResult> ApplyAsync(H h, PromotionPayEffectCommand command)
    {
        await using var db = h.Db();
        return await h.Service(db, new Mov073RecordingEvents()).ApplyPromotionAsync(command, CancellationToken.None);
    }

    private static async Task<MovementPayPlan> PlanAsync(H h, string from, string to, DateOnly effective)
    {
        await using var db = h.Db();
        var repository = new Payroll.Infrastructure.Repositories.PayrollRepository(db);
        return await new MovementPayPlanner(repository, h.Rules(db), h.Applier(db), h.Calendar).PlanPromotionAsync(H.Employee, effective, from, to, false, CancellationToken.None);
    }

    [Fact]
    public async Task The_target_grades_scale_value_above_the_paid_base_is_the_new_base_from_the_decisions_month()
    {
        var h = await new H().SeedAsync();
        var execution = Guid.NewGuid();
        var request = Guid.NewGuid();

        var result = await ApplyAsync(h, Promotion(execution, November, Approved(6_500m), request: request));

        var (profiles, requests, effects, adjustments) = await h.StateAsync();
        var active = profiles.Active();
        Assert.Equal((6_500m, h.HigherGradeId, new DateTime(2026, 11, 1, 0, 0, 0, DateTimeKind.Utc)), (active.BaseSalary, active.PayGradeId!.Value, active.EffectiveFrom));
        var change = Assert.Single(requests);
        Assert.Equal((PayProfileChangeSource.Promotion, PayProfileChangeKind.BaseSalaryAndGrade, $"PromotionRequest:{request:D}"),
            (change.Source, change.ChangeKind, change.SourceReference));
        var effect = Assert.Single(effects);
        Assert.Equal((MovementPayEffectKind.Promotion, execution, MovementPayEffectOutcome.Applied), (effect.MovementType, effect.MovementRequestId, effect.Outcome));
        Assert.Equal(MovementPayEffectService.PromotionEvidence(change.Id), result.Evidence);
        Assert.Equal(0, adjustments);
        // The unit and the regime do not move.
        Assert.Equal((H.Unit, "law50"), (active.OrgUnitId!.Value, active.RegimeCode));
    }

    [Fact]
    public async Task A_paid_base_above_the_targets_value_stays_and_only_the_grade_changes()
    {
        var h = await new H().SeedAsync();
        await h.SetGradeBoundsAsync(h.GradeId, 4_000m, 8_000m);
        await using (var db = h.Db())
        {
            (await db.EmployeePayProfiles.SingleAsync(p => p.IsActive)).BaseSalary = 7_000m;
            await db.SaveChangesAsync();
        }

        var plan = await PlanAsync(h, "G5", "G6", November);
        Assert.Equal((7_000m, 0m, true, false), (plan.NewBase, plan.Difference, plan.ChangesGrade, plan.ChangesBase));

        await ApplyAsync(h, Promotion(Guid.NewGuid(), November, Approved(7_000m)));
        var (profiles, requests, _, _) = await h.StateAsync();
        Assert.Equal((7_000m, h.HigherGradeId), (profiles.Active().BaseSalary, profiles.Active().PayGradeId!.Value));
        Assert.Equal(PayProfileChangeKind.PayGrade, Assert.Single(requests).ChangeKind);
    }

    [Fact]
    public async Task A_paid_base_above_the_targets_bounds_is_refused_by_name_never_lowered()
    {
        var h = await new H().SeedAsync();
        await h.SetGradeBoundsAsync(h.GradeId, 4_000m, 10_000m);
        await using (var db = h.Db())
        {
            (await db.EmployeePayProfiles.SingleAsync(p => p.IsActive)).BaseSalary = 9_000m;
            await db.SaveChangesAsync();
        }

        var plan = await PlanAsync(h, "G5", "G6", November);
        var refused = await Assert.ThrowsAsync<MovementPayEffectRefusedException>(() => ApplyAsync(h, Promotion(Guid.NewGuid(), November, Approved(9_000m))));

        // 9,000 stays (never lowered) and is above G6's maximum (8,000): refused by the applier's bounds, by name, nothing applied.
        Assert.True(plan.Refused);
        Assert.Equal(plan.Refusal, refused.Message);
        var (profiles, requests, _, adjustments) = await h.StateAsync();
        Assert.Equal((1, 9_000m, h.GradeId, 0, 0), (profiles.Count, profiles.Active().BaseSalary, profiles.Active().PayGradeId!.Value, requests.Count, adjustments));
    }

    [Theory]
    [InlineData("G5", "G5", MovementPayMessages.SameGrade)]
    [InlineData("G4", "G6", MovementPayMessages.GradeChangedSinceRequest)]
    public async Task The_same_grade_or_a_grade_changed_since_the_request_is_refused_by_name(string from, string to, string expected)
    {
        var h = await new H().SeedAsync();
        Assert.Equal(expected, (await PlanAsync(h, from, to, November)).Refusal);
    }

    [Fact]
    public async Task A_target_with_a_lower_scale_value_is_not_higher_whatever_its_number()
    {
        var h = await new H().SeedAsync();
        await using (var db = h.Db())
        {
            var scale = await db.SalaryScales.SingleAsync();
            db.PayGrades.Add(new PayGrade { SalaryScaleId = scale.Id, GradeCode = "G1", GradeNameAr = "الأولى", BaseSalary = 3_000m, MinSalary = 2_000m, MaxSalary = 5_000m });
            await db.SaveChangesAsync();
        }

        Assert.Equal(MovementPayMessages.NotHigher, (await PlanAsync(h, "G5", "G1", November)).Refusal);
    }

    [Fact]
    public async Task A_decision_dated_in_a_settled_month_applies_from_the_first_open_month_and_the_rest_is_pending_never_paid()
    {
        var h = await new H().SeedAsync();
        await h.AddRunAsync(new DateOnly(2026, 10, 1), PayrollRunType.Regular, PayrollRunStatus.Approved, frozen: false);
        var october = new DateOnly(2026, 10, 1);

        await ApplyAsync(h, Promotion(Guid.NewGuid(), october, Approved(6_500m, November)));

        var (profiles, _, effects, adjustments) = await h.StateAsync();
        Assert.Equal(new DateTime(2026, 11, 1, 0, 0, 0, DateTimeKind.Utc), profiles.Active().EffectiveFrom);
        var effect = Assert.Single(effects);
        Assert.Equal((November, 2_000m, october, new DateOnly(2026, 10, 31)),
            (effect.AppliedFrom!.Value, effect.PendingRetroAmount!.Value, effect.PendingFrom!.Value, effect.PendingTo!.Value));
        Assert.Equal(0, adjustments);
    }

    [Fact]
    public async Task Without_the_approved_estimate_or_with_a_different_one_nothing_is_applied()
    {
        var h = await new H().SeedAsync();

        var missing = await Assert.ThrowsAsync<MovementPayEffectRefusedException>(() => ApplyAsync(h, Promotion(Guid.NewGuid(), November, null)));
        var stale = await Assert.ThrowsAsync<MovementPayEffectRefusedException>(() => ApplyAsync(h, Promotion(Guid.NewGuid(), November, Approved(6_600m))));

        Assert.Equal(MovementPayMessages.MissingPromotionEstimate, missing.Message);
        Assert.Equal(MovementPayMessages.StaleEstimate, stale.Message);
        await h.AssertProfileUntouchedAsync();
    }

    [Fact]
    public async Task The_compensation_restores_what_the_promotion_changed_once()
    {
        var h = await new H().SeedAsync();
        var execution = Guid.NewGuid();
        await ApplyAsync(h, Promotion(execution, November, Approved(6_500m)));

        await using (var db = h.Db())
            await h.Service(db, new Mov073RecordingEvents()).CompensatePromotionAsync(execution, H.Employee, DateTime.UtcNow, CancellationToken.None);
        MovementPayEffectResult again;
        await using (var db = h.Db())
            again = await h.Service(db, new Mov073RecordingEvents()).CompensatePromotionAsync(execution, H.Employee, DateTime.UtcNow, CancellationToken.None);

        var (profiles, requests, effects, _) = await h.StateAsync();
        Assert.Equal((H.Salary, h.GradeId), (profiles.Active().BaseSalary, profiles.Active().PayGradeId!.Value));
        Assert.Equal(2, requests.Count);
        Assert.Equal(PayProfileChangeSource.Correction, requests[1].Source);
        Assert.Equal(MovementPayCompensation.Compensated, Assert.Single(effects).Compensation);
        Assert.True(again.Replayed);
        Assert.StartsWith("payroll:promotion-compensate:", again.Evidence, StringComparison.Ordinal);
    }
}
