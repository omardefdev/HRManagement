using HR.Health.Domain.Entities;
using HR.Health.Domain.Enums;
using HR.Health.Domain.Services;

namespace HRManagement.UnitTests;

/// <summary>
/// PLAN-78 (P-6, P-7, P-12): a committee that can sit and its quorum — two, three, four and five members, the chair absent, a tie; the
/// approver as the maker and as one who attended; an approval from each status; and what each type must carry.
/// </summary>
public class Tbh078QuorumTests
{
    private static readonly DateOnly Today = new(2027, 3, 10);

    private static List<MedicalCommitteeMember> Members(int count, bool withChair = true) =>
        Enumerable.Range(0, count).Select(i => new MedicalCommitteeMember
        {
            UserId = Guid.NewGuid(),
            ConfirmedAt = new DateTime(2027, 1, 1, 8, 0, 0, DateTimeKind.Utc),
            FirstDay = Today.AddDays(-30),
            IsChair = withChair && i == 0
        }).ToList();

    private static List<MedicalCommitteeAttendance> Attend(IEnumerable<MedicalCommitteeMember> members, params bool[] votes) =>
        members.Zip(votes, (m, v) => new MedicalCommitteeAttendance { UserId = m.UserId, Present = true, VotesFor = v }).ToList();

    [Fact]
    public void A_committee_sits_with_three_confirmed_members_within_their_days_one_of_them_the_chair()
    {
        var committee = new MedicalCommittee { Name = "لجنة" };
        Assert.False(MedicalCommitteeRules.CanSit(committee, Members(2), Today));
        Assert.True(MedicalCommitteeRules.CanSit(committee, Members(3), Today));
        Assert.False(MedicalCommitteeRules.CanSit(committee, Members(3, withChair: false), Today));

        var members = Members(3);
        members[1].LastDay = Today.AddDays(-1);
        Assert.False(MedicalCommitteeRules.CanSit(committee, members, Today));
        members[1].LastDay = Today;
        Assert.True(MedicalCommitteeRules.CanSit(committee, members, Today));
        members[2].ConfirmedAt = null;
        Assert.False(MedicalCommitteeRules.CanSit(committee, members, Today));
        members[2].ConfirmedAt = DateTime.UtcNow;
        members[2].RemovedAt = DateTime.UtcNow;
        Assert.False(MedicalCommitteeRules.CanSit(committee, members, Today));
        members[2].RemovedAt = null;
        members[2].FirstDay = Today.AddDays(1);
        Assert.False(MedicalCommitteeRules.CanSit(committee, members, Today));
        members[2].FirstDay = Today;
        committee.ClosedAt = DateTime.UtcNow;
        Assert.False(MedicalCommitteeRules.CanSit(committee, members, Today));
    }

    [Theory]
    // members, present, of whom for, the chair present, reached
    [InlineData(3, 2, 2, true, false)]
    [InlineData(3, 3, 2, true, true)]
    [InlineData(4, 3, 3, false, false)]
    [InlineData(4, 2, 2, true, false)]
    [InlineData(4, 3, 2, true, true)]
    [InlineData(4, 4, 2, true, false)]
    [InlineData(4, 4, 3, true, true)]
    [InlineData(5, 3, 2, true, true)]
    [InlineData(5, 3, 1, true, false)]
    [InlineData(5, 2, 2, true, false)]
    [InlineData(6, 3, 3, true, false)]
    [InlineData(6, 4, 3, true, true)]
    public void The_quorum_is_more_than_half_never_fewer_than_three_the_chair_present_and_a_majority_of_those_present(
        int memberCount, int present, int votesFor, bool chairPresent, bool reached)
    {
        var members = Members(memberCount);
        var attending = chairPresent ? members.Take(present).ToList() : members.Skip(1).Take(present).ToList();
        var votes = Enumerable.Range(0, present).Select(i => i < votesFor).ToArray();
        var result = MedicalCommitteeDecisionRules.EvaluateQuorum(members, Attend(attending, votes), Today);

        Assert.Equal(reached, result.Reached);
        Assert.Equal(memberCount, result.Members);
        Assert.Equal(present, result.Present);
        Assert.Equal(reached, result.Missing is null);
    }

    [Fact]
    public void The_closing_names_what_is_missing()
    {
        var members = Members(3);
        Assert.StartsWith("لم يكتمل النصاب: حضر 2 من 3",
            MedicalCommitteeDecisionRules.EvaluateQuorum(members, Attend(members.Take(2), true, true), Today).Missing);
        var four = Members(4);
        Assert.Equal("لم يكتمل النصاب: رئيس اللجنة لم يحضر",
            MedicalCommitteeDecisionRules.EvaluateQuorum(four, Attend(four.Skip(1), true, true, true), Today).Missing);
        Assert.StartsWith("لم تنل التوصية أغلبية الحاضرين: أيّدها 2 من 4",
            MedicalCommitteeDecisionRules.EvaluateQuorum(four, Attend(four, true, true, false, false), Today).Missing);
        // A presence recorded by one who is no longer a sitting member does not count.
        members[2].RemovedAt = DateTime.UtcNow;
        Assert.False(MedicalCommitteeDecisionRules.EvaluateQuorum(members, Attend(members, true, true, true), Today).Reached);
    }

    private static MedicalCommitteeReport Report(MedicalCommitteeReportStatus status, Guid maker, params Guid[] attended) => new()
    {
        Status = status,
        MakerId = maker,
        Attendance = attended.Select(a => new MedicalCommitteeAttendance { UserId = a, Present = true, VotesFor = true }).ToList()
    };

    [Theory]
    [InlineData(MedicalCommitteeReportStatus.Draft, false)]
    [InlineData(MedicalCommitteeReportStatus.QuorumReached, true)]
    [InlineData(MedicalCommitteeReportStatus.Approved, false)]
    [InlineData(MedicalCommitteeReportStatus.Rejected, false)]
    public void The_director_approves_only_from_quorum_reached(MedicalCommitteeReportStatus status, bool allowed)
    {
        var maker = Guid.NewGuid();
        var report = Report(status, maker, maker, Guid.NewGuid(), Guid.NewGuid());
        var error = MedicalCommitteeDecisionRules.CheckDecider(report, Guid.NewGuid(), consentActive: true, approving: true);
        Assert.Equal(allowed, error is null);
        if (!allowed)
            Assert.Equal(MedicalCommitteeDecisionRules.NotQuorumReachedMessage, error);
    }

    [Fact]
    public void The_approver_is_neither_the_maker_nor_one_who_attended_and_needs_the_consent_still_active()
    {
        var maker = Guid.NewGuid();
        var member = Guid.NewGuid();
        var report = Report(MedicalCommitteeReportStatus.QuorumReached, maker, maker, member, Guid.NewGuid());

        Assert.Equal(MedicalCommitteeDecisionRules.ApproverIsMakerMessage, MedicalCommitteeDecisionRules.CheckDecider(report, maker, true, true));
        Assert.Equal(MedicalCommitteeDecisionRules.ApproverAttendedMessage, MedicalCommitteeDecisionRules.CheckDecider(report, member, true, true));
        Assert.Equal(MedicalCommitteeDecisionRules.ApproverIsMakerMessage, MedicalCommitteeDecisionRules.CheckDecider(report, null, true, true));
        Assert.Equal(MedicalCommitteeDecisionRules.NoConsentMessage, MedicalCommitteeDecisionRules.CheckDecider(report, Guid.NewGuid(), false, true));
        // A rejection needs no consent; a revision's approval needs no new consent (P-10).
        Assert.Null(MedicalCommitteeDecisionRules.CheckDecider(report, Guid.NewGuid(), false, approving: false));
        report.RevisesReportId = Guid.NewGuid();
        Assert.Null(MedicalCommitteeDecisionRules.CheckDecider(report, Guid.NewGuid(), false, true));
    }

    [Fact]
    public void A_report_is_edited_by_its_maker_while_it_is_a_draft_only()
    {
        var maker = Guid.NewGuid();
        Assert.Null(MedicalCommitteeDecisionRules.CheckEdit(Report(MedicalCommitteeReportStatus.Draft, maker), maker));
        Assert.Equal(MedicalCommitteeDecisionRules.NotMakerMessage, MedicalCommitteeDecisionRules.CheckEdit(Report(MedicalCommitteeReportStatus.Draft, maker), Guid.NewGuid()));
        foreach (var status in new[] { MedicalCommitteeReportStatus.QuorumReached, MedicalCommitteeReportStatus.Approved, MedicalCommitteeReportStatus.Rejected })
            Assert.Equal(MedicalCommitteeDecisionRules.LockedMessage, MedicalCommitteeDecisionRules.CheckEdit(Report(status, maker), maker));
    }

    [Fact]
    public void A_draft_is_not_edited_once_a_member_voted_on_it()
    {
        // Review (PLAN-78): the votes are cast on what the report says; an edit after them would count them for another recommendation.
        var maker = Guid.NewGuid();
        var report = Report(MedicalCommitteeReportStatus.Draft, maker);
        Assert.Null(MedicalCommitteeDecisionRules.CheckEdit(report, maker));
        report.Attendance.Add(new MedicalCommitteeAttendance { UserId = Guid.NewGuid(), VotesFor = true });
        Assert.Equal(MedicalCommitteeDecisionRules.AttendedMessage, MedicalCommitteeDecisionRules.CheckEdit(report, maker));
    }

    [Fact]
    public void The_director_confirms_others_on_an_open_committee_never_himself()
    {
        var director = Guid.NewGuid();
        var own = new MedicalCommitteeMember { UserId = director, RequestedAt = DateTime.UtcNow };
        Assert.Equal(MedicalCommitteeRules.OwnMembershipMessage, MedicalCommitteeRules.Confirm(own, Today, null, director, "d", DateTime.UtcNow));
        var other = new MedicalCommitteeMember { UserId = Guid.NewGuid(), RequestedAt = DateTime.UtcNow };
        Assert.Equal(MedicalCommitteeRules.ClosedCommitteeMessage, MedicalCommitteeRules.Confirm(other, Today, null, director, "d", DateTime.UtcNow, committeeClosed: true));
        Assert.Equal(MedicalCommitteeRules.DaysOrderMessage, MedicalCommitteeRules.Confirm(other, Today, Today.AddDays(-1), director, "d", DateTime.UtcNow));
        Assert.Null(MedicalCommitteeRules.Confirm(other, Today, null, director, "d", DateTime.UtcNow));
        Assert.Equal(MedicalCommitteeRules.NotPendingMessage, MedicalCommitteeRules.Confirm(other, Today, null, director, "d", DateTime.UtcNow));
    }

    [Fact]
    public void A_member_attends_once_himself_while_it_is_a_draft_and_a_non_clinician_never()
    {
        var members = Members(3);
        var report = Report(MedicalCommitteeReportStatus.Draft, members[0].UserId);
        Assert.Null(MedicalCommitteeDecisionRules.CheckAttendance(report, members, members[1].UserId, true, Today));
        Assert.Equal(MedicalCommitteeDecisionRules.NotSittingMemberMessage, MedicalCommitteeDecisionRules.CheckAttendance(report, members, members[1].UserId, false, Today));
        Assert.Equal(MedicalCommitteeDecisionRules.NotSittingMemberMessage, MedicalCommitteeDecisionRules.CheckAttendance(report, members, Guid.NewGuid(), true, Today));
        report.Attendance.Add(new MedicalCommitteeAttendance { UserId = members[1].UserId, VotesFor = true });
        Assert.Equal(MedicalCommitteeDecisionRules.AlreadyAttendedMessage, MedicalCommitteeDecisionRules.CheckAttendance(report, members, members[1].UserId, true, Today));
        report.Status = MedicalCommitteeReportStatus.QuorumReached;
        Assert.Equal(MedicalCommitteeDecisionRules.NotDraftMessage, MedicalCommitteeDecisionRules.CheckAttendance(report, members, members[2].UserId, true, Today));
    }

    [Fact]
    public void The_session_is_closed_by_its_maker_or_the_chair()
    {
        var members = Members(3);
        var maker = members[1].UserId;
        var report = Report(MedicalCommitteeReportStatus.Draft, maker);
        Assert.Null(MedicalCommitteeDecisionRules.CheckCloser(report, members, maker, Today));
        Assert.Null(MedicalCommitteeDecisionRules.CheckCloser(report, members, members[0].UserId, Today));
        Assert.Equal(MedicalCommitteeDecisionRules.CloserMessage, MedicalCommitteeDecisionRules.CheckCloser(report, members, members[2].UserId, Today));
    }

    [Fact]
    public void A_proposal_comes_from_a_sitting_clinician_of_a_committee_that_can_sit()
    {
        var committee = new MedicalCommittee { Name = "لجنة" };
        var members = Members(3);
        Assert.Null(MedicalCommitteeDecisionRules.CheckProposer(committee, members, members[1].UserId, true, Today));
        Assert.Equal(MedicalCommitteeDecisionRules.NotSittingMemberMessage, MedicalCommitteeDecisionRules.CheckProposer(committee, members, members[1].UserId, false, Today));
        Assert.Equal(MedicalCommitteeDecisionRules.NotSittingMemberMessage, MedicalCommitteeDecisionRules.CheckProposer(committee, members, Guid.NewGuid(), true, Today));
        Assert.Equal(MedicalCommitteeDecisionRules.CommitteeCannotSitMessage, MedicalCommitteeDecisionRules.CheckProposer(committee, members.Take(2).ToList(), members[1].UserId, true, Today));
        Assert.Equal(MedicalCommitteeDecisionRules.CommitteeCannotSitMessage, MedicalCommitteeDecisionRules.CheckProposer(null, members, members[1].UserId, true, Today));
    }

    [Theory]
    [InlineData(MedicalCommitteeRecommendation.Retirement, null, null, null, null, null, MedicalCommitteeDecisionRules.MissingEffectiveDateMessage)]
    [InlineData(MedicalCommitteeRecommendation.Retirement, "2027-04-01", null, null, null, null, null)]
    [InlineData(MedicalCommitteeRecommendation.LimitedDuties, null, null, null, null, null, MedicalCommitteeDecisionRules.MissingFirstDayMessage)]
    [InlineData(MedicalCommitteeRecommendation.DeskWork, null, "2027-04-01", "2027-04-01", null, null, MedicalCommitteeDecisionRules.ReviewBeforeFirstMessage)]
    [InlineData(MedicalCommitteeRecommendation.DeskWork, null, "2027-04-01", "2027-07-01", null, null, null)]
    [InlineData(MedicalCommitteeRecommendation.LimitedDuties, null, "2027-04-01", null, null, null, null)]
    [InlineData(MedicalCommitteeRecommendation.Compensation, null, null, null, null, "المادة 12", MedicalCommitteeDecisionRules.MissingAmountMessage)]
    [InlineData(MedicalCommitteeRecommendation.Compensation, null, null, null, "0", "المادة 12", MedicalCommitteeDecisionRules.MissingAmountMessage)]
    [InlineData(MedicalCommitteeRecommendation.Compensation, null, null, null, "-5", "المادة 12", MedicalCommitteeDecisionRules.MissingAmountMessage)]
    [InlineData(MedicalCommitteeRecommendation.Compensation, null, null, null, "250000", " ", MedicalCommitteeDecisionRules.MissingLegalReferenceMessage)]
    [InlineData(MedicalCommitteeRecommendation.Compensation, null, null, null, "250000", "المادة 12", null)]
    [InlineData(MedicalCommitteeRecommendation.ReturnToWork, null, null, null, null, null, null)]
    [InlineData(MedicalCommitteeRecommendation.Other, null, null, null, null, null, null)]
    public void Each_type_carries_what_it_needs(
        MedicalCommitteeRecommendation recommendation, string? effective, string? first, string? review, string? amount, string? reference, string? expected)
    {
        static DateOnly? Day(string? s) => s is null ? null : DateOnly.Parse(s);
        Assert.Equal(expected, MedicalCommitteeDecisionRules.CheckDecisionFields(
            recommendation, Day(effective), Day(first), Day(review), amount is null ? null : decimal.Parse(amount, System.Globalization.CultureInfo.InvariantCulture), reference));
    }

    [Fact]
    public void Only_the_fields_of_its_type_are_kept()
    {
        var report = new MedicalCommitteeReport { Recommendation = MedicalCommitteeRecommendation.Other, CommitteeDate = Today };
        MedicalCommitteeDecisionRules.ApplyDecisionFields(report, Today, Today, Today.AddDays(5), 100m, "المادة 12");
        Assert.Equal((null, null, null, null, null),
            (report.EffectiveDate, report.DutyFirstDay, report.DutyReviewDay, report.CompensationAmount, report.CompensationLegalReference));
        Assert.Equal(Today, MedicalCommitteeDecisionRules.DecisionDay(report));

        report.Recommendation = MedicalCommitteeRecommendation.Compensation;
        MedicalCommitteeDecisionRules.ApplyDecisionFields(report, null, null, null, 1234.567m, " المادة 12 ");
        Assert.Equal((1234.57m, "المادة 12"), (report.CompensationAmount!.Value, report.CompensationLegalReference!));
        Assert.False(MedicalCommitteeDecisionRules.HasEffect(MedicalCommitteeRecommendation.ReturnToWork));
    }
}
