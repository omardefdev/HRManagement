using HR.Movements.Domain.Entities;
using HR.Movements.Domain.Enums;

namespace HR.Movements.Domain.Services;

/// <summary>
/// PLAN-78 (P-8, P-10): a medical assignment request — accepted or refused once by the movements office, cancelled by a revision while it
/// is pending, and marked for a person when a revision finds it accepted. Nothing executed is reversed.
/// </summary>
public static class MedicalDutyAdjustmentRules
{
    public const string LimitedDutiesCode = "LIMITED_DUTIES";
    public const string DeskWorkCode = "DESK_WORK";

    public const string NotPendingMessage = "لا يُبتّ إلا في طلب بانتظار القرار";
    public const string MissingRejectionNoteMessage = "سبب الرفض مطلوب";
    public const string RevisionCancelReason = "عُدّل القرار الطبي بقرار مراجعة من اللجنة الطبية";
    public const string NeedsDecisionPrefix = "يحتاج قراراً: عُدّل القرار الطبي بقرار مراجعة";

    public static MedicalDutyKind? KindOf(string? medicalRef) => medicalRef switch
    {
        LimitedDutiesCode => MedicalDutyKind.LimitedDuties,
        DeskWorkCode => MedicalDutyKind.DeskWork,
        _ => null
    };

    public static string? Decide(MedicalDutyAdjustmentRequest request, bool approve, string? note, Guid? by, string? byName, DateTime utcNow)
    {
        if (request.Status != MedicalDutyAdjustmentStatus.Pending) return NotPendingMessage;
        if (!approve && string.IsNullOrWhiteSpace(note)) return MissingRejectionNoteMessage;
        request.Status = approve ? MedicalDutyAdjustmentStatus.Approved : MedicalDutyAdjustmentStatus.Rejected;
        request.DecidedBy = by;
        request.DecidedByName = Truncate(byName, MedicalDutyAdjustmentRequest.NameMaxLength);
        request.DecidedAt = utcNow;
        request.DecisionNote = Truncate(note?.Trim(), MedicalDutyAdjustmentRequest.NoteMaxLength);
        return null;
    }

    /// <summary>
    /// A revision of the decision the request rests on: pending → cancelled with the revision's reason; accepted → marked «يحتاج قراراً»
    /// with the revision's reference; rejected or cancelled → untouched. True when the request changed.
    /// </summary>
    public static bool ApplyRevision(MedicalDutyAdjustmentRequest request, Guid revisionId)
    {
        switch (request.Status)
        {
            case MedicalDutyAdjustmentStatus.Pending:
                request.Status = MedicalDutyAdjustmentStatus.Cancelled;
                request.CancellationReason = RevisionCancelReason;
                return true;
            case MedicalDutyAdjustmentStatus.Approved when !request.NeedsDecision:
                request.NeedsDecision = true;
                request.NeedsDecisionNote = Truncate($"{NeedsDecisionPrefix} MedicalDecision-{revisionId:D}", MedicalDutyAdjustmentRequest.NoteMaxLength);
                return true;
            default:
                return false;
        }
    }

    private static string? Truncate(string? value, int max) =>
        value is null ? null : value.Length <= max ? value : value[..max];
}
