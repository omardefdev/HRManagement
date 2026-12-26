using HR.Training.Domain.Enums;
using HR.Training.Domain.Services;

namespace HRManagement.UnitTests;

/// <summary>
/// PLAN-80 (P-6): a mission's path at every status of <see cref="MissionStatus"/> — what each step accepts — and the decision an approval
/// needs. The four stored numbers of before PLAN-80 keep theirs; the two new statuses are appended.
/// </summary>
public class Tbh080MissionPathTests
{
    private static readonly DateOnly Today = new(2027, 2, 10);

    [Theory]
    //          status                     edit   review decide ongoing complete
    [InlineData(MissionStatus.Proposed, true, true, false, false, false)]
    [InlineData(MissionStatus.Reviewed, false, false, true, false, false)]
    [InlineData(MissionStatus.Approved, false, false, false, true, false)]
    [InlineData(MissionStatus.Ongoing, false, false, false, false, true)]
    [InlineData(MissionStatus.Completed, false, false, false, false, false)]
    [InlineData(MissionStatus.Rejected, false, false, false, false, false)]
    public void Each_step_accepts_its_status_only(MissionStatus status, bool edit, bool review, bool decide, bool ongoing, bool complete) =>
        Assert.Equal((edit, review, decide, ongoing, complete),
            (MissionRules.MayEdit(status), MissionRules.MayReview(status), MissionRules.MayDecide(status),
             MissionRules.MayMarkOngoing(status), MissionRules.MayComplete(status)));

    [Fact]
    public void Every_status_is_covered_and_the_stored_numbers_do_not_move()
    {
        Assert.Equal(6, Enum.GetValues<MissionStatus>().Length);
        Assert.Equal([0, 1, 2, 3, 4, 5],
            new[] { MissionStatus.Proposed, MissionStatus.Approved, MissionStatus.Ongoing, MissionStatus.Completed, MissionStatus.Reviewed, MissionStatus.Rejected }
                .Select(s => (int)s));
    }

    [Theory]
    [InlineData(null, "2027-02-01", MissionRules.DecisionRequired)]
    [InlineData("  ", "2027-02-01", MissionRules.DecisionRequired)]
    [InlineData("1234/ق", null, MissionRules.DecisionRequired)]
    [InlineData("1234/ق", "2027-02-11", MissionRules.DecisionDateInFuture)]
    [InlineData("1234/ق", "2027-02-10", null)]
    [InlineData("1234/ق", "2026-12-01", null)]
    public void An_approval_needs_the_decisions_number_and_a_day_not_after_today(string? number, string? day, string? refusal) =>
        Assert.Equal(refusal, MissionRules.DecisionRefusal(number, day is null ? null : DateOnly.Parse(day), Today));
}
