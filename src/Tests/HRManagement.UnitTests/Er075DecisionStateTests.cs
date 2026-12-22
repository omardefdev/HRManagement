using Compliance.Domain.Enums;
using Compliance.Domain.Services;

namespace HRManagement.UnitTests;

/// <summary>
/// PLAN-75 (P-7, D-ER-3, D-75-2, D-75-3): every allowed and refused move of the decision's cycle, and the notification's rules — its day
/// neither after today nor before the approval, a method, the refusal with two witnesses, its document; an expedited execution needs a reason.
/// </summary>
public sealed class Er075DecisionStateTests
{
    private static readonly DateOnly Approved = new(2027, 3, 1);
    private static readonly DateOnly Today = new(2027, 3, 10);

    public static TheoryData<DisciplinaryDecisionState, DisciplinaryDecisionState> AllowedMoves() => new()
    {
        { DisciplinaryDecisionState.None, DisciplinaryDecisionState.AwaitingNotification },
        { DisciplinaryDecisionState.AwaitingNotification, DisciplinaryDecisionState.Notified },
        { DisciplinaryDecisionState.Notified, DisciplinaryDecisionState.Appealed },
        { DisciplinaryDecisionState.Notified, DisciplinaryDecisionState.Final },
        { DisciplinaryDecisionState.Appealed, DisciplinaryDecisionState.Final },
        { DisciplinaryDecisionState.Appealed, DisciplinaryDecisionState.Annulled },
    };

    [Theory]
    [MemberData(nameof(AllowedMoves))]
    public void An_allowed_move_is_allowed(DisciplinaryDecisionState from, DisciplinaryDecisionState to) =>
        Assert.True(DisciplinaryDecisionRules.CanMove(from, to));

    [Fact]
    public void Every_other_move_is_refused()
    {
        var allowed = AllowedMoves().Select(row => ((DisciplinaryDecisionState)row[0], (DisciplinaryDecisionState)row[1])).ToHashSet();
        var states = Enum.GetValues<DisciplinaryDecisionState>();
        var refused = 0;
        foreach (var from in states)
            foreach (var to in states)
            {
                if (allowed.Contains((from, to)))
                    continue;
                Assert.False(DisciplinaryDecisionRules.CanMove(from, to), $"{from} -> {to}");
                refused++;
            }

        Assert.Equal(states.Length * states.Length - allowed.Count, refused);
        // A final or annulled decision never moves; an approved decision is never final without its notification.
        Assert.False(DisciplinaryDecisionRules.CanMove(DisciplinaryDecisionState.AwaitingNotification, DisciplinaryDecisionState.Final));
        Assert.False(DisciplinaryDecisionRules.CanMove(DisciplinaryDecisionState.Final, DisciplinaryDecisionState.Appealed));
        Assert.False(DisciplinaryDecisionRules.CanMove(DisciplinaryDecisionState.Annulled, DisciplinaryDecisionState.Final));
    }

    [Fact]
    public void A_notification_with_the_acknowledgement_and_its_document_is_accepted()
    {
        Assert.Null(Check(Today));
        Assert.Null(Check(Approved));
    }

    [Fact]
    public void A_notification_is_refused_after_today_before_the_approval_or_twice()
    {
        Assert.Equal(DisciplinaryDecisionRules.NotificationInFutureMessage, Check(Today.AddDays(1)));
        Assert.Equal(DisciplinaryDecisionRules.NotificationBeforeApprovalMessage, Check(Approved.AddDays(-1)));
        Assert.Equal(DisciplinaryDecisionRules.NotAwaitingNotificationMessage, Check(Today, state: DisciplinaryDecisionState.Notified));
        Assert.Equal(DisciplinaryDecisionRules.NotAwaitingNotificationMessage, Check(Today, state: DisciplinaryDecisionState.None));
    }

    [Fact]
    public void A_refusal_to_receive_is_recorded_with_two_different_witnesses()
    {
        Assert.Equal(DisciplinaryDecisionRules.RefusalWitnessesMessage, Check(Today, refused: true, one: "سامر", two: null));
        Assert.Equal(DisciplinaryDecisionRules.RefusalWitnessesMessage, Check(Today, refused: true, one: "سامر", two: " سامر "));
        Assert.Null(Check(Today, refused: true, one: "سامر", two: "رامي"));
    }

    [Fact]
    public void A_notification_needs_its_method_and_document()
    {
        Assert.Equal(DisciplinaryDecisionRules.NotificationMethodMessage, Check(Today, method: null));
        Assert.Equal(DisciplinaryDecisionRules.NotificationDocumentMessage, Check(Today, document: Guid.Empty));
    }

    [Fact]
    public void The_deadline_is_the_notification_day_plus_the_window()
    {
        Assert.Equal(new DateOnly(2027, 3, 25), DisciplinaryDecisionRules.AppealDeadline(Today, 15));
        Assert.False(DisciplinaryDecisionRules.WindowElapsed(new DateOnly(2027, 3, 25), new DateOnly(2027, 3, 25)));
        Assert.True(DisciplinaryDecisionRules.WindowElapsed(new DateOnly(2027, 3, 25), new DateOnly(2027, 3, 26)));
    }

    [Fact]
    public void An_expedited_execution_needs_a_reason()
    {
        Assert.Equal(DisciplinaryDecisionRules.ExpeditedReasonMessage, DisciplinaryDecisionRules.CheckExpedited(true, " "));
        Assert.Null(DisciplinaryDecisionRules.CheckExpedited(true, "خطر على سلامة العمل"));
        Assert.Null(DisciplinaryDecisionRules.CheckExpedited(false, null));
    }

    private static string? Check(
        DateOnly notifiedOn,
        DisciplinaryDecisionState state = DisciplinaryDecisionState.AwaitingNotification,
        DisciplinaryNotificationMethod? method = DisciplinaryNotificationMethod.InPerson,
        bool refused = false,
        string? one = null,
        string? two = null,
        Guid? document = null) =>
        DisciplinaryDecisionRules.CheckNotification(state, notifiedOn, Approved, Today, method, refused, one, two, document ?? Guid.NewGuid());
}
