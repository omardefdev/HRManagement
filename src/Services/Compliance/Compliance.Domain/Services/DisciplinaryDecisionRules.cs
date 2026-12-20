using Compliance.Domain.Enums;

namespace Compliance.Domain.Services;

/// <summary>
/// PLAN-75 (P-7, P-8, D-ER-3, D-75-2, D-75-3): the decision's cycle on the server — notification, the appeal's window, finality, and the
/// appeal. Every action names the states it may start from through <see cref="CanMove"/>; the pages only show what these allow. Days are
/// the agency's (Damascus) days, passed in by the caller.
/// </summary>
public static class DisciplinaryDecisionRules
{
    public const string NotAwaitingNotificationMessage = "يُبلَّغ القرار بعد اعتماده ومرة واحدة.";
    public const string NotificationInFutureMessage = "تاريخ التبليغ لا يكون بعد اليوم.";
    public const string NotificationBeforeApprovalMessage = "تاريخ التبليغ لا يكون قبل اعتماد القرار.";
    public const string NotificationMethodMessage = "حدّد طريقة التبليغ.";
    public const string RefusalWitnessesMessage = "الامتناع عن الاستلام يُسجَّل بشاهدين.";
    public const string NotificationDocumentMessage = "لا يُسجَّل التبليغ بلا وثيقته في مخزن الملفات.";
    public const string ExpeditedReasonMessage = "التنفيذ المعجّل يحتاج سبباً.";
    public const string NotNotifiedMessage = "يُستأنف القرار بعد تبليغه.";
    public const string WindowElapsedMessage = "انقضت مهلة الاستئناف.";
    public const string NotAppealableMessage = "لا يُستأنف القرار في حالته هذه.";
    public const string AppealGroundsMessage = "أسباب الاستئناف مطلوبة.";
    public const string RepresentativeMessage = "الوكيل يُسجَّل باسمه ووثيقة وكالته.";
    public const string ParticipantMessage = "لا يبتّ في الاستئناف من شارك في القرار.";
    public const string NotAppealedMessage = "لا استئناف قائماً على هذا القرار.";
    public const string ReasoningMessage = "تعليل قرار الاستئناف مطلوب.";
    public const string HeavierMessage = "لا يُشدَّد الجزاء بالاستئناف: يُعدَّل إلى نوع أخف فقط.";
    public const string NotModifiableMessage = "لا يُعدَّل الإنذار ولا الجزاء غير المسمّى: يؤيَّد أو يُلغى.";
    public const string OutcomeMessage = "حدّد نتيجة الاستئناف.";

    /// <summary>Every allowed move; anything else is refused.</summary>
    public static readonly IReadOnlySet<(DisciplinaryDecisionState From, DisciplinaryDecisionState To)> Moves =
        new HashSet<(DisciplinaryDecisionState, DisciplinaryDecisionState)>
        {
            (DisciplinaryDecisionState.None, DisciplinaryDecisionState.AwaitingNotification),        // the engine approves
            (DisciplinaryDecisionState.AwaitingNotification, DisciplinaryDecisionState.Notified),    // the notification is recorded
            (DisciplinaryDecisionState.Notified, DisciplinaryDecisionState.Appealed),                // an appeal inside the window
            (DisciplinaryDecisionState.Notified, DisciplinaryDecisionState.Final),                   // the window elapsed with no appeal
            (DisciplinaryDecisionState.Appealed, DisciplinaryDecisionState.Final),                   // upheld or modified
            (DisciplinaryDecisionState.Appealed, DisciplinaryDecisionState.Annulled),                // revoked
        };

    public static bool CanMove(DisciplinaryDecisionState from, DisciplinaryDecisionState to) => Moves.Contains((from, to));

    /// <summary>The appeal's deadline: the notification's day plus the window, stored so a later change of the setting moves no running window.</summary>
    public static DateOnly AppealDeadline(DateOnly notifiedOn, int windowDays) => notifiedOn.AddDays(Math.Max(1, windowDays));

    /// <summary>The window has elapsed the day after its deadline; the deadline itself is the window's last day.</summary>
    public static bool WindowElapsed(DateOnly deadline, DateOnly today) => today > deadline;

    /// <summary>An expedited execution is asked for with its reason.</summary>
    public static string? CheckExpedited(bool expedited, string? reason) =>
        expedited && string.IsNullOrWhiteSpace(reason) ? ExpeditedReasonMessage : null;

    /// <summary>
    /// A notification: from «awaiting notification» only; its day neither after today nor before the approval's day; a method; the
    /// employee's acknowledgement, or his refusal with two witnesses (two different names); and its document.
    /// </summary>
    public static string? CheckNotification(
        DisciplinaryDecisionState state,
        DateOnly notifiedOn,
        DateOnly approvedOn,
        DateOnly today,
        DisciplinaryNotificationMethod? method,
        bool refused,
        string? witnessOne,
        string? witnessTwo,
        Guid? documentFileId)
    {
        if (!CanMove(state, DisciplinaryDecisionState.Notified))
            return NotAwaitingNotificationMessage;
        if (notifiedOn > today)
            return NotificationInFutureMessage;
        if (notifiedOn < approvedOn)
            return NotificationBeforeApprovalMessage;
        if (method is null || !Enum.IsDefined(method.Value))
            return NotificationMethodMessage;
        if (refused
            && (string.IsNullOrWhiteSpace(witnessOne)
                || string.IsNullOrWhiteSpace(witnessTwo)
                || string.Equals(witnessOne.Trim(), witnessTwo.Trim(), StringComparison.OrdinalIgnoreCase)))
            return RefusalWitnessesMessage;
        return documentFileId is Guid file && file != Guid.Empty ? null : NotificationDocumentMessage;
    }

    /// <summary>
    /// An appeal is recorded for a notified decision, on or before its deadline. After the deadline the answer is «the window elapsed»,
    /// whether or not the finality job has made the decision final yet.
    /// </summary>
    public static string? CheckAppealWindow(DisciplinaryDecisionState state, DateOnly? deadline, DateOnly today) => state switch
    {
        DisciplinaryDecisionState.None or DisciplinaryDecisionState.AwaitingNotification => NotNotifiedMessage,
        DisciplinaryDecisionState.Notified or DisciplinaryDecisionState.Final when deadline is DateOnly last && WindowElapsed(last, today)
            => WindowElapsedMessage,
        DisciplinaryDecisionState.Notified when deadline is not null => null,
        _ => NotAppealableMessage
    };

    /// <summary>Severity for «modified»: warning, suspension, dismissal. A penalty with no name of its own has no place in the order.</summary>
    public static int? Severity(ActionType type) => type switch
    {
        ActionType.Warning => 1,
        ActionType.Suspension => 2,
        ActionType.Dismissal => 3,
        _ => null
    };

    /// <summary>
    /// The appeal's decision: an outcome, a reasoning, and for «modified» a substitute lighter than the decision's type (a warning and
    /// «other» cannot be modified). An appeal never makes the penalty heavier.
    /// </summary>
    public static string? CheckAppealOutcome(AppealOutcome? outcome, ActionType decided, ActionType? substitute, string? reasoning)
    {
        if (outcome is null || !Enum.IsDefined(outcome.Value))
            return OutcomeMessage;
        if (string.IsNullOrWhiteSpace(reasoning))
            return ReasoningMessage;
        if (outcome != AppealOutcome.Modified)
            return null;
        if (Severity(decided) is not int from || from == 1)
            return NotModifiableMessage;
        return substitute is ActionType lighter && Severity(lighter) is int to && to < from ? null : HeavierMessage;
    }

    /// <summary>Nobody who took part in the decision decides its appeal: its creator, its submitter, its investigator, any approver.</summary>
    public static string? CheckAppealDecider(Guid? decider, IEnumerable<Guid?> participants) =>
        decider is Guid who && who != Guid.Empty && !participants.Any(p => p == who) ? null : ParticipantMessage;

    /// <summary>The approvers stored with the approval (a comma-separated list of user ids).</summary>
    public static IReadOnlyList<Guid> ParseDeciders(string? stored) =>
        string.IsNullOrWhiteSpace(stored)
            ? []
            : stored.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select(s => Guid.TryParse(s, out var id) ? id : Guid.Empty)
                .Where(id => id != Guid.Empty)
                .ToList();
}
