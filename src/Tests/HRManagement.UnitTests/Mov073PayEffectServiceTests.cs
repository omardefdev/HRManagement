using Microsoft.EntityFrameworkCore;
using Payroll.Application.Features.Movements;
using Payroll.Application.Features.PayProfileChanges;
using Payroll.Domain.Entities;
using Payroll.Domain.Enums;
using H = HRManagement.UnitTests.Iam053SalaryChangeHarness;

namespace HRManagement.UnitTests;

/// <summary>
/// PLAN-73 (P-4, P-5, P-6, P-9): the one point of application of a transfer's pay effect, on PLAN-53's harness (15 November 2026; the
/// employee at 4,500 in G5 — bounds 4,000–6,000 — in <c>Unit</c>, regime law50; G6 has a scale value of 6,500 and bounds 6,000–8,000).
/// </summary>
public sealed class Mov073PayEffectServiceTests
{
    private static readonly DateOnly November = new(2026, 11, 1);
    private static readonly DateOnly December = new(2026, 12, 1);

    private static ApprovedPayEstimate Approved(decimal newBase, DateOnly start, string grade = "G6") => new(grade, newBase, start);

    private static async Task SetBaseAsync(H h, decimal salary, string? regime = "law50")
    {
        await using var db = h.Db();
        var profile = await db.EmployeePayProfiles.SingleAsync(p => p.Id == h.ProfileId);
        profile.BaseSalary = salary;
        profile.RegimeCode = regime;
        await db.SaveChangesAsync();
    }

    [Fact]
    public async Task A_transfer_to_a_higher_grade_is_one_dated_version_through_the_applier_and_no_one_off_payment()
    {
        var h = await new H().SeedAsync();
        var events = new Mov073RecordingEvents();
        var request = Guid.NewGuid();

        var result = await h.ApplyAsync(Mov073PayEffectHarness.Transfer(request, November, "G6", approved: Approved(6_500m, November)), events);

        var (profiles, requests, effects, adjustments) = await h.StateAsync();
        var change = Assert.Single(requests);
        Assert.Equal($"payroll:transfer:{change.Id:D}", result.Evidence);
        Assert.False(result.Replayed);
        Assert.Equal(2, profiles.Count);
        var active = profiles.Active();
        Assert.Equal((6_500m, h.HigherGradeId, Mov073PayEffectHarness.OtherUnit, "law50", new DateTime(2026, 11, 1, 0, 0, 0, DateTimeKind.Utc)),
            (active.BaseSalary, active.PayGradeId!.Value, active.OrgUnitId!.Value, active.RegimeCode, active.EffectiveFrom));
        Assert.Equal(new DateTime(2026, 10, 31, 0, 0, 0, DateTimeKind.Utc), profiles.Single(p => !p.IsActive).EffectiveTo);
        Assert.Equal((PayProfileChangeSource.Transfer, PayProfileChangeState.Applied, $"TransferRequest:{request:D}", PayProfileChangeKind.BaseSalaryAndGrade),
            (change.Source, change.State, change.SourceReference, change.ChangeKind));
        Assert.Equal((Mov073PayEffectHarness.OtherUnit, active.Id), (change.ProposedOrgUnitId!.Value, change.AppliedProfileId!.Value));
        var effect = Assert.Single(effects);
        Assert.Equal((MovementPayEffectOutcome.Applied, change.Id, November, 4_500m, 6_500m),
            (effect.Outcome, effect.ChangeRequestId!.Value, effect.AppliedFrom!.Value, effect.BaseSalaryBefore!.Value, effect.BaseSalaryAfter!.Value));
        Assert.Null(effect.PendingRetroAmount);
        Assert.Equal(0, adjustments);
        var published = Assert.Single(events.Published);
        Assert.Equal(("Transfer", "Applied", "G5", "G6", change.Id),
            (published.MovementType, published.Outcome, published.PayGradeCodeBefore, published.PayGradeCodeAfter, published.ChangeRequestId!.Value));
    }

    [Fact]
    public async Task The_same_request_again_finds_its_row_and_changes_nothing()
    {
        var h = await new H().SeedAsync();
        var request = Guid.NewGuid();
        var command = Mov073PayEffectHarness.Transfer(request, November, "G6", approved: Approved(6_500m, November));

        var first = await h.ApplyAsync(command);
        var events = new Mov073RecordingEvents();
        var again = await h.ApplyAsync(command with { ExecutedAt = command.ExecutedAt.AddMinutes(40) }, events);

        Assert.Equal(first.Evidence, again.Evidence);
        Assert.True(again.Replayed);
        Assert.Empty(events.Published);
        var (profiles, requests, effects, _) = await h.StateAsync();
        Assert.Equal((2, 1, 1), (profiles.Count, requests.Count, effects.Count));
        Assert.Equal(6_500m, profiles.Active().BaseSalary);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("G5")]
    [InlineData("g5")]
    public async Task A_transfer_inside_the_same_grade_changes_the_unit_alone_in_one_version(string? target)
    {
        var h = await new H().SeedAsync();

        await h.ApplyAsync(Mov073PayEffectHarness.Transfer(Guid.NewGuid(), November, target));

        var (profiles, requests, effects, adjustments) = await h.StateAsync();
        var active = profiles.Active();
        Assert.Equal((4_500m, h.GradeId, Mov073PayEffectHarness.OtherUnit), (active.BaseSalary, active.PayGradeId!.Value, active.OrgUnitId!.Value));
        Assert.Equal(PayProfileChangeKind.Placement, Assert.Single(requests).ChangeKind);
        Assert.Equal((MovementPayEffectOutcome.Applied, 0), (Assert.Single(effects).Outcome, adjustments));
    }

    [Fact]
    public async Task A_transfer_never_lowers_the_base_it_changes_the_grade_and_keeps_the_higher_base()
    {
        var h = await new H().SeedAsync();
        await SetBaseAsync(h, 7_000m);

        await h.ApplyAsync(Mov073PayEffectHarness.Transfer(Guid.NewGuid(), November, "G6", approved: Approved(7_000m, November)));

        var (profiles, requests, _, _) = await h.StateAsync();
        Assert.Equal((7_000m, h.HigherGradeId), (profiles.Active().BaseSalary, profiles.Active().PayGradeId!.Value));
        Assert.Equal(PayProfileChangeKind.PayGrade, Assert.Single(requests).ChangeKind);
    }

    [Fact]
    public async Task A_result_outside_the_target_grade_bounds_is_refused_by_name_and_nothing_is_applied()
    {
        var h = await new H().SeedAsync();
        await SetBaseAsync(h, 9_000m);

        var refused = await Assert.ThrowsAsync<MovementPayEffectRefusedException>(() =>
            h.ApplyAsync(Mov073PayEffectHarness.Transfer(Guid.NewGuid(), November, "G6", approved: Approved(9_000m, November))));

        Assert.Equal(PayProfileChangeMessages.OutOfGradeBounds("G6", 6_000m, 8_000m), refused.Message);
        var (profiles, requests, effects, _) = await h.StateAsync();
        Assert.Equal((1, 0), (profiles.Count, requests.Count));
        Assert.DoesNotContain(effects, e => e.Outcome != MovementPayEffectOutcome.Pending);
    }

    [Fact]
    public async Task A_decision_dated_inside_a_month_applies_from_the_next_month_and_records_the_rest_as_pending()
    {
        var h = await new H().SeedAsync();
        var from = new DateOnly(2026, 11, 10);

        await h.ApplyAsync(Mov073PayEffectHarness.Transfer(Guid.NewGuid(), from, "G6", approved: Approved(6_500m, December)));

        var (profiles, _, effects, adjustments) = await h.StateAsync();
        Assert.Equal(new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc), profiles.Active().EffectiveFrom);
        var effect = Assert.Single(effects);
        // 2,000 a month × 21 of November's 30 days.
        Assert.Equal((December, 1_400m, from, new DateOnly(2026, 11, 30)),
            (effect.AppliedFrom!.Value, effect.PendingRetroAmount!.Value, effect.PendingFrom!.Value, effect.PendingTo!.Value));
        Assert.Equal(0, adjustments);
    }

    [Fact]
    public async Task A_decision_dated_in_a_settled_month_applies_from_the_first_open_month_and_the_settled_month_is_pending()
    {
        var h = await new H().SeedAsync();
        await using (var db = h.Db())
        {
            db.PayrollRuns.Add(new PayrollRun
            {
                PeriodStart = new DateTime(2026, 10, 1, 0, 0, 0, DateTimeKind.Utc),
                PeriodEnd = new DateTime(2026, 10, 31, 0, 0, 0, DateTimeKind.Utc),
                RunDate = new DateTime(2026, 10, 28, 0, 0, 0, DateTimeKind.Utc),
                RunType = PayrollRunType.Regular,
                Status = PayrollRunStatus.Approved,
            });
            await db.SaveChangesAsync();
        }

        var october = new DateOnly(2026, 10, 1);
        await h.ApplyAsync(Mov073PayEffectHarness.Transfer(Guid.NewGuid(), october, "G6", approved: Approved(6_500m, November)));

        var (profiles, _, effects, adjustments) = await h.StateAsync();
        Assert.Equal(new DateTime(2026, 11, 1, 0, 0, 0, DateTimeKind.Utc), profiles.Active().EffectiveFrom);
        var effect = Assert.Single(effects);
        Assert.Equal((November, 2_000m, october, new DateOnly(2026, 10, 31)),
            (effect.AppliedFrom!.Value, effect.PendingRetroAmount!.Value, effect.PendingFrom!.Value, effect.PendingTo!.Value));
        Assert.Equal(0, adjustments);
    }

    [Fact]
    public async Task A_decision_date_not_reached_and_a_date_before_the_current_version_are_refused_by_name()
    {
        var h = await new H().SeedAsync();

        var future = await Assert.ThrowsAsync<MovementPayEffectRefusedException>(() =>
            h.ApplyAsync(Mov073PayEffectHarness.Transfer(Guid.NewGuid(), new DateOnly(2026, 11, 20))));
        Assert.Equal(MovementPayMessages.FutureDate, future.Message);

        var before = await Assert.ThrowsAsync<MovementPayEffectRefusedException>(() =>
            h.ApplyAsync(Mov073PayEffectHarness.Transfer(Guid.NewGuid(), new DateOnly(2025, 12, 1))));
        Assert.Equal(PayProfileChangeMessages.BeforeCurrentVersion, before.Message);
        Assert.Single((await h.StateAsync()).Profiles);
    }

    [Fact]
    public async Task An_approved_estimate_that_no_longer_holds_or_none_refuses_and_applies_nothing()
    {
        var h = await new H().SeedAsync();

        var stale = await Assert.ThrowsAsync<MovementPayEffectRefusedException>(() =>
            h.ApplyAsync(Mov073PayEffectHarness.Transfer(Guid.NewGuid(), November, "G6", approved: Approved(6_000m, November))));
        Assert.Equal(MovementPayMessages.StaleEstimate, stale.Message);
        var otherStart = await Assert.ThrowsAsync<MovementPayEffectRefusedException>(() =>
            h.ApplyAsync(Mov073PayEffectHarness.Transfer(Guid.NewGuid(), November, "G6", approved: Approved(6_500m, December))));
        Assert.Equal(MovementPayMessages.StaleEstimate, otherStart.Message);
        var none = await Assert.ThrowsAsync<MovementPayEffectRefusedException>(() =>
            h.ApplyAsync(Mov073PayEffectHarness.Transfer(Guid.NewGuid(), November, "G6")));
        Assert.Equal(MovementPayMessages.MissingEstimate, none.Message);

        var (profiles, requests, _, _) = await h.StateAsync();
        Assert.Equal((1, 0), (profiles.Count, requests.Count));
    }

    [Fact]
    public async Task An_employee_paid_nothing_yet_is_no_change_unless_a_grade_was_named()
    {
        var h = await new H().SeedAsync();

        var result = await h.ApplyAsync(Mov073PayEffectHarness.Transfer(Guid.NewGuid(), November, employee: H.OtherEmployee));
        Assert.Equal(MovementPayEffectService.TransferNoChangeEvidence, result.Evidence);

        var refused = await Assert.ThrowsAsync<MovementPayEffectRefusedException>(() => h.ApplyAsync(
            Mov073PayEffectHarness.Transfer(Guid.NewGuid(), November, "G6", employee: H.OtherEmployee, approved: Approved(6_500m, November))));
        Assert.Equal(PayProfileChangeMessages.NoActiveProfile, refused.Message);

        await using var db = h.Db();
        var effect = await db.MovementPayEffects.SingleAsync(e => e.EmployeeId == H.OtherEmployee && e.Outcome == MovementPayEffectOutcome.NoChange);
        Assert.Equal(MovementPayMessages.NoProfileNoEffect, effect.NoChangeReason);
        Assert.Equal(0, await db.PayProfileChangeRequests.CountAsync());
    }

    [Fact]
    public async Task A_transfer_that_moves_nothing_payroll_holds_records_no_change()
    {
        var h = await new H().SeedAsync();

        var result = await h.ApplyAsync(Mov073PayEffectHarness.Transfer(Guid.NewGuid(), November, to: H.Unit, regime: "law50"));

        Assert.Equal(MovementPayEffectService.TransferNoChangeEvidence, result.Evidence);
        var (profiles, requests, effects, _) = await h.StateAsync();
        Assert.Equal((1, 0, MovementPayMessages.NothingChanges), (profiles.Count, requests.Count, Assert.Single(effects).NoChangeReason));
    }

    [Fact]
    public async Task A_secondment_pays_nothing_whatever_its_percent_and_records_no_change_once()
    {
        var h = await new H().SeedAsync();
        await using (var db = h.Db())
        {
            var configuration = Payroll.Domain.Services.PayrollRegimeSeed.CreateLaw50Configuration();
            configuration.SecondmentAllowancePercent = 25m;
            db.PayrollConfigurations.Add(configuration);
            await db.SaveChangesAsync();
        }

        var request = Guid.NewGuid();
        var events = new Mov073RecordingEvents();
        for (var delivery = 0; delivery < 2; delivery++)
        {
            await using var db = h.Db();
            var result = await h.Service(db, events).ApplySecondmentAsync(request, H.Employee, November, DateTime.UtcNow, false, CancellationToken.None);
            Assert.Equal((MovementPayEffectService.SecondmentNoChangeEvidence, delivery == 1), (result.Evidence, result.Replayed));
        }

        var (profiles, requests, effects, adjustments) = await h.StateAsync();
        var effect = Assert.Single(effects);
        Assert.Equal((MovementPayEffectKind.Secondment, MovementPayEffectOutcome.NoChange, MovementPayMessages.SecondmentNoEffect),
            (effect.MovementType, effect.Outcome, effect.NoChangeReason));
        Assert.Equal((1, 0, 0), (profiles.Count, requests.Count, adjustments));
        Assert.Equal("NoChange", Assert.Single(events.Published).Outcome);
    }

    [Fact]
    public async Task The_final_event_check_finds_the_row_the_party_step_made_and_nothing_else()
    {
        var h = await new H().SeedAsync();
        var request = Guid.NewGuid();
        await h.ApplyAsync(Mov073PayEffectHarness.Transfer(request, November));

        await using var db = h.Db();
        var service = h.Service(db, new Mov073RecordingEvents());
        Assert.True(await service.HasEffectAsync(MovementPayEffectKind.Transfer, request, CancellationToken.None));
        Assert.False(await service.HasEffectAsync(MovementPayEffectKind.Transfer, Guid.NewGuid(), CancellationToken.None));
        Assert.False(await service.HasEffectAsync(MovementPayEffectKind.Secondment, request, CancellationToken.None));
    }
}
