using Microsoft.EntityFrameworkCore;
using Payroll.Application.Features.Movements;
using Payroll.Application.Features.PayProfileChanges;
using Payroll.Domain.Enums;
using H = HRManagement.UnitTests.Iam053SalaryChangeHarness;

namespace HRManagement.UnitTests;

/// <summary>
/// PLAN-73 (P-7): Payroll's party undoes its own pay change, once — and refuses by name when the profile was changed again since. The four
/// cases: no row or «no change» (nothing to undo); applied and still in force (one reverse change); applied and changed since (a fault, nothing
/// changed); a second compensation (nothing).
/// </summary>
public sealed class Mov073CompensationTests
{
    private static readonly DateOnly November = new(2026, 11, 1);

    private static async Task<Guid> TransferAsync(H h)
    {
        var request = Guid.NewGuid();
        await h.ApplyAsync(Mov073PayEffectHarness.Transfer(request, November, "G6", approved: new ApprovedPayEstimate("G6", 6_500m, November)));
        return request;
    }

    [Fact]
    public async Task An_applied_transfer_is_undone_by_one_reverse_change_from_the_same_date_and_a_second_compensation_does_nothing()
    {
        var h = await new H().SeedAsync();
        var request = await TransferAsync(h);
        var events = new Mov073RecordingEvents();

        var first = await h.CompensateAsync(request, events);

        var (profiles, requests, effects, adjustments) = await h.StateAsync();
        var reverse = requests.Single(r => r.Source == PayProfileChangeSource.Correction);
        Assert.Equal($"payroll:transfer-compensate:{reverse.Id:D}", first.Evidence);
        Assert.Equal($"TransferRequest:{request:D}:compensate", reverse.SourceReference);
        Assert.Equal(3, profiles.Count);
        var active = profiles.Active();
        Assert.Equal((4_500m, h.GradeId, H.Unit, "law50", new DateTime(2026, 11, 1, 0, 0, 0, DateTimeKind.Utc)),
            (active.BaseSalary, active.PayGradeId!.Value, active.OrgUnitId!.Value, active.RegimeCode, active.EffectiveFrom));
        var effect = Assert.Single(effects);
        Assert.Equal((MovementPayCompensation.Compensated, reverse.Id), (effect.Compensation, effect.CompensationChangeRequestId!.Value));
        Assert.Equal(0, adjustments);
        Assert.Equal("Compensated", Assert.Single(events.Published).Outcome);

        var second = await h.CompensateAsync(request);
        Assert.Equal((first.Evidence, true), (second.Evidence, second.Replayed));
        Assert.Equal(3, (await h.StateAsync()).Profiles.Count);
    }

    [Fact]
    public async Task A_profile_changed_again_since_the_transfer_is_not_overwritten_the_compensation_faults_by_name()
    {
        var h = await new H().SeedAsync();
        var request = await TransferAsync(h);
        await using (var db = h.Db())
        {
            var raise = await h.Applier(db).ApplySystemChangeAsync(
                H.Employee, PayProfileChangeKind.BaseSalary, PayProfileChangeSource.Correction, "raise-after-transfer", 7_000m, null, November);
            Assert.True(raise.Success, raise.Error);
        }

        var refused = await Assert.ThrowsAsync<MovementPayEffectRefusedException>(() => h.CompensateAsync(request));

        Assert.Equal(MovementPayMessages.ChangedSinceTransfer, refused.Message);
        var (profiles, requests, _, _) = await h.StateAsync();
        Assert.Equal(7_000m, profiles.Active().BaseSalary);
        Assert.DoesNotContain(requests, r => r.SourceReference == $"TransferRequest:{request:D}:compensate");
    }

    [Fact]
    public async Task A_change_asked_for_against_the_transfers_version_is_a_later_change_the_compensation_faults_and_supersedes_nothing()
    {
        var h = await new H().SeedAsync();
        var request = await TransferAsync(h);
        // A raise from 1 December, asked for after the transfer (on its version) and not decided yet.
        var raise = await h.SubmitAsync(7_000m, effectiveFrom: new DateOnly(2026, 12, 1));
        Assert.True(raise.Success, raise.Error);

        var refused = await Assert.ThrowsAsync<MovementPayEffectRefusedException>(() => h.CompensateAsync(request));

        Assert.Equal(MovementPayMessages.ChangedSinceTransfer, refused.Message);
        var (profiles, requests, effects, _) = await h.StateAsync();
        Assert.Equal(6_500m, profiles.Active().BaseSalary);
        Assert.Equal(PayProfileChangeState.PendingApproval, requests.Single(r => r.Source == PayProfileChangeSource.Manual).State);
        Assert.DoesNotContain(requests, r => r.SourceReference == $"TransferRequest:{request:D}:compensate");
        // (The claim the refusal leaves here is rolled back with the consumer's transaction on PostgreSQL.)
        Assert.NotEqual(MovementPayCompensation.Compensated, Assert.Single(effects).Compensation);
    }

    [Fact]
    public async Task A_month_settled_at_the_transfers_pay_is_not_rewritten_the_compensation_faults_by_name()
    {
        var h = await new H().SeedAsync();
        var request = await TransferAsync(h);
        await using (var db = h.Db())
        {
            // November's regular run, approved at the new base, before the compensation came.
            db.PayrollRuns.Add(new Payroll.Domain.Entities.PayrollRun
            {
                PeriodStart = new DateTime(2026, 11, 1, 0, 0, 0, DateTimeKind.Utc),
                PeriodEnd = new DateTime(2026, 11, 30, 0, 0, 0, DateTimeKind.Utc),
                RunDate = new DateTime(2026, 11, 14, 0, 0, 0, DateTimeKind.Utc),
                RunType = PayrollRunType.Regular,
                Status = PayrollRunStatus.Approved,
            });
            await db.SaveChangesAsync();
        }

        var refused = await Assert.ThrowsAsync<MovementPayEffectRefusedException>(() => h.CompensateAsync(request));

        Assert.Equal(MovementPayMessages.CompensationInSettledMonth, refused.Message);
        var (profiles, requests, effects, _) = await h.StateAsync();
        Assert.Equal(6_500m, profiles.Active().BaseSalary);
        Assert.DoesNotContain(requests, r => r.SourceReference == $"TransferRequest:{request:D}:compensate");
        // (The claim the refusal leaves here is rolled back with the consumer's transaction on PostgreSQL.)
        Assert.NotEqual(MovementPayCompensation.Compensated, Assert.Single(effects).Compensation);
    }

    [Fact]
    public async Task A_profile_paid_its_grades_value_is_recorded_at_that_value_and_restored_to_it()
    {
        var h = await new H().SeedAsync();
        await using (var db = h.Db())
        {
            // The profile stores no base: it is paid G5's scale value, 4,500.
            var profile = await db.EmployeePayProfiles.SingleAsync(p => p.Id == h.ProfileId);
            profile.BaseSalary = 0m;
            await db.SaveChangesAsync();
        }

        var request = await TransferAsync(h);
        var compensated = await h.CompensateAsync(request);

        var (profiles, requests, effects, _) = await h.StateAsync();
        var effect = Assert.Single(effects);
        Assert.Equal((4_500m, 6_500m, MovementPayCompensation.Compensated), (effect.BaseSalaryBefore!.Value, effect.BaseSalaryAfter!.Value, effect.Compensation));
        var reverse = requests.Single(r => r.Source == PayProfileChangeSource.Correction);
        Assert.Equal($"payroll:transfer-compensate:{reverse.Id:D}", compensated.Evidence);
        var active = profiles.Active();
        Assert.Equal((4_500m, h.GradeId), (active.BaseSalary, active.PayGradeId!.Value));
    }

    [Fact]
    public async Task No_row_is_nothing_to_undo_and_a_late_forward_step_then_applies_nothing()
    {
        var h = await new H().SeedAsync();
        var request = Guid.NewGuid();

        var compensated = await h.CompensateAsync(request);
        var late = await h.ApplyAsync(Mov073PayEffectHarness.Transfer(request, November, "G6", approved: new ApprovedPayEstimate("G6", 6_500m, November)));

        Assert.Equal(MovementPayEffectService.TransferCompensateNoneEvidence, compensated.Evidence);
        Assert.Equal((MovementPayEffectService.TransferNoChangeEvidence, true), (late.Evidence, late.Replayed));
        var (profiles, requests, effects, _) = await h.StateAsync();
        Assert.Equal((1, 0), (profiles.Count, requests.Count));
        Assert.Equal((MovementPayEffectOutcome.NoChange, MovementPayCompensation.NothingToUndo), (Assert.Single(effects).Outcome, effects[0].Compensation));
    }

    [Fact]
    public async Task A_no_change_transfer_has_nothing_to_undo()
    {
        var h = await new H().SeedAsync();
        var request = Guid.NewGuid();
        await h.ApplyAsync(Mov073PayEffectHarness.Transfer(request, November, to: H.Unit));

        var result = await h.CompensateAsync(request);

        Assert.Equal(MovementPayEffectService.TransferCompensateNoneEvidence, result.Evidence);
        var (profiles, requests, effects, _) = await h.StateAsync();
        Assert.Equal((1, 0, MovementPayCompensation.NothingToUndo), (profiles.Count, requests.Count, Assert.Single(effects).Compensation));
    }

    [Fact]
    public async Task A_regime_that_was_empty_before_the_transfer_is_emptied_again()
    {
        var h = await new H().SeedAsync();
        await using (var db = h.Db())
        {
            var profile = await db.EmployeePayProfiles.SingleAsync(p => p.Id == h.ProfileId);
            profile.RegimeCode = null;
            await db.SaveChangesAsync();
        }

        var request = Guid.NewGuid();
        await h.ApplyAsync(Mov073PayEffectHarness.Transfer(request, November, regime: "law53"));
        Assert.Equal("law53", (await h.StateAsync()).Profiles.Active().RegimeCode);

        await h.CompensateAsync(request);

        var active = (await h.StateAsync()).Profiles.Active();
        Assert.Equal(((string?)null, H.Unit), (active.RegimeCode, active.OrgUnitId!.Value));
    }

    [Fact]
    public async Task A_secondment_compensation_has_nothing_to_undo_once()
    {
        var h = await new H().SeedAsync();
        var request = Guid.NewGuid();
        await using (var db = h.Db())
            await h.Service(db, new Mov073RecordingEvents()).ApplySecondmentAsync(request, H.Employee, November, DateTime.UtcNow, false, CancellationToken.None);

        for (var delivery = 0; delivery < 2; delivery++)
        {
            await using var db = h.Db();
            var result = await h.Service(db, new Mov073RecordingEvents())
                .CompensateSecondmentAsync(request, H.Employee, DateTime.UtcNow, CancellationToken.None);
            Assert.Equal((MovementPayEffectService.SecondmentCompensateNoneEvidence, delivery == 1), (result.Evidence, result.Replayed));
        }

        Assert.Equal(MovementPayCompensation.NothingToUndo, Assert.Single((await h.StateAsync()).Effects).Compensation);
    }
}
