using Compliance.Domain.Enums;
using Compliance.Domain.Services;

namespace HRManagement.UnitTests;

/// <summary>
/// PLAN-75 (P-8, G-ER-07): the appeal — recorded on or before the window's last day and refused the day after, never before the
/// notification; decided by nobody who took part in the decision; «modified» only to a lighter type.
/// </summary>
public sealed class Er075AppealRulesTests
{
    private static readonly DateOnly Deadline = new(2027, 3, 25);

    [Fact]
    public void The_windows_last_day_is_accepted_and_the_day_after_refused()
    {
        Assert.Null(DisciplinaryDecisionRules.CheckAppealWindow(DisciplinaryDecisionState.Notified, Deadline, Deadline));
        Assert.Null(DisciplinaryDecisionRules.CheckAppealWindow(DisciplinaryDecisionState.Notified, Deadline, Deadline.AddDays(-14)));
        Assert.Equal(DisciplinaryDecisionRules.WindowElapsedMessage,
            DisciplinaryDecisionRules.CheckAppealWindow(DisciplinaryDecisionState.Notified, Deadline, Deadline.AddDays(1)));
        // Made final by the job meanwhile: the same answer.
        Assert.Equal(DisciplinaryDecisionRules.WindowElapsedMessage,
            DisciplinaryDecisionRules.CheckAppealWindow(DisciplinaryDecisionState.Final, Deadline, Deadline.AddDays(1)));
    }

    [Theory]
    [InlineData(DisciplinaryDecisionState.None, DisciplinaryDecisionRules.NotNotifiedMessage)]
    [InlineData(DisciplinaryDecisionState.AwaitingNotification, DisciplinaryDecisionRules.NotNotifiedMessage)]
    [InlineData(DisciplinaryDecisionState.Appealed, DisciplinaryDecisionRules.NotAppealableMessage)]
    [InlineData(DisciplinaryDecisionState.Final, DisciplinaryDecisionRules.NotAppealableMessage)]
    [InlineData(DisciplinaryDecisionState.Annulled, DisciplinaryDecisionRules.NotAppealableMessage)]
    public void An_appeal_is_recorded_for_a_notified_decision_only(DisciplinaryDecisionState state, string message) =>
        Assert.Equal(message, DisciplinaryDecisionRules.CheckAppealWindow(state, Deadline, Deadline.AddDays(-1)));

    [Fact]
    public void Nobody_who_took_part_decides_the_appeal()
    {
        var creator = Guid.NewGuid();
        var investigator = Guid.NewGuid();
        var approver = Guid.NewGuid();
        var participants = new Guid?[] { creator, investigator, approver, null };

        foreach (var who in new[] { creator, investigator, approver })
            Assert.Equal(DisciplinaryDecisionRules.ParticipantMessage, DisciplinaryDecisionRules.CheckAppealDecider(who, participants));
        Assert.Equal(DisciplinaryDecisionRules.ParticipantMessage, DisciplinaryDecisionRules.CheckAppealDecider(null, participants));
        Assert.Null(DisciplinaryDecisionRules.CheckAppealDecider(Guid.NewGuid(), participants));
    }

    [Theory]
    [InlineData(ActionType.Dismissal, ActionType.Suspension, true)]
    [InlineData(ActionType.Dismissal, ActionType.Warning, true)]
    [InlineData(ActionType.Suspension, ActionType.Warning, true)]
    [InlineData(ActionType.Suspension, ActionType.Dismissal, false)]
    [InlineData(ActionType.Suspension, ActionType.Suspension, false)]
    [InlineData(ActionType.Dismissal, ActionType.Other, false)]
    [InlineData(ActionType.Warning, ActionType.Warning, false)]
    public void Modified_takes_a_lighter_type_only(ActionType decided, ActionType substitute, bool accepted)
    {
        var error = DisciplinaryDecisionRules.CheckAppealOutcome(AppealOutcome.Modified, decided, substitute, "تعليل");
        if (accepted)
            Assert.Null(error);
        else
            Assert.NotNull(error);
    }

    [Theory]
    [InlineData(ActionType.Warning)]
    [InlineData(ActionType.Other)]
    public void A_warning_and_other_cannot_be_modified(ActionType decided) =>
        Assert.Equal(DisciplinaryDecisionRules.NotModifiableMessage,
            DisciplinaryDecisionRules.CheckAppealOutcome(AppealOutcome.Modified, decided, ActionType.Warning, "تعليل"));

    [Fact]
    public void An_outcome_and_its_reasoning_are_required()
    {
        Assert.Equal(DisciplinaryDecisionRules.OutcomeMessage, DisciplinaryDecisionRules.CheckAppealOutcome(null, ActionType.Warning, null, "تعليل"));
        Assert.Equal(DisciplinaryDecisionRules.ReasoningMessage,
            DisciplinaryDecisionRules.CheckAppealOutcome(AppealOutcome.Revoked, ActionType.Warning, null, " "));
        Assert.Null(DisciplinaryDecisionRules.CheckAppealOutcome(AppealOutcome.Upheld, ActionType.Dismissal, null, "تعليل"));
        Assert.Null(DisciplinaryDecisionRules.CheckAppealOutcome(AppealOutcome.Revoked, ActionType.Other, null, "تعليل"));
    }
}
