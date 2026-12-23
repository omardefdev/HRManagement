using Payroll.Domain.Entities;
using Payroll.Domain.Enums;

namespace Payroll.Domain.Services;

/// <summary>
/// PLAN-78 (P-9, P-10, D-78-2): a medical compensation is a request with the committee's explicit amount and legal reference. Payroll's
/// approver approves it once — and its approval, in the same save, writes one approved adjustment of system origin — or rejects it with a
/// note. No amount comes from a text, a default or a recommendation.
/// </summary>
public static class MedicalCompensationRequestRules
{
    public const string CompensationCode = "COMPENSATION";

    public const string NotPendingMessage = "لا يُبتّ إلا في طلب بانتظار الاعتماد";
    public const string MissingRejectionNoteMessage = "سبب الرفض مطلوب";
    public const string NoAmountMessage = "لا يُعتمد تعويض بلا مبلغ صريح يزيد على الصفر وسند قانوني";
    public const string RevisionCancelReason = "عُدّل القرار الطبي بقرار مراجعة من اللجنة الطبية";
    public const string NeedsDecisionPrefix = "يحتاج قراراً: عُدّل القرار الطبي بقرار مراجعة والتسوية في تشغيل رواتب";

    /// <summary>The message's amount and reference are what the request takes, or nothing is written.</summary>
    public static bool IsValidDecision(decimal? amount, string? legalReference) =>
        amount is > 0m && !string.IsNullOrWhiteSpace(legalReference);

    /// <summary>The adjustment's reason: «تعويض طبي — السند — MedicalDecision-id».</summary>
    public static string AdjustmentReason(MedicalCompensationRequest request) =>
        $"تعويض طبي — {request.LegalReference} — MedicalDecision-{request.DecisionId:D}";

    public static string RevisionNote(Guid revisionId) => $"{RevisionCancelReason} — MedicalDecision-{revisionId:D}";

    /// <summary>An approval: the request approved and its one adjustment, approved and of the system, with the approver and the time.</summary>
    public static (string? Error, PayrollAdjustment? Adjustment) Approve(MedicalCompensationRequest request, Guid? by, string? byName, DateTime utcNow)
    {
        if (request.Status != MedicalCompensationStatus.Pending) return (NotPendingMessage, null);
        if (!IsValidDecision(request.Amount, request.LegalReference)) return (NoAmountMessage, null);
        var adjustment = new PayrollAdjustment
        {
            TenantId = request.TenantId,
            EmployeeId = request.EmployeeId,
            Amount = request.Amount,
            AdjustmentReason = AdjustmentReason(request),
            ApprovedBy = by,
            ApprovedAt = utcNow
        };
        request.Status = MedicalCompensationStatus.Approved;
        request.DecidedBy = by;
        request.DecidedByName = Truncate(byName, MedicalCompensationRequest.NameMaxLength);
        request.DecidedAt = utcNow;
        request.AdjustmentId = adjustment.Id;
        return (null, adjustment);
    }

    public static string? Reject(MedicalCompensationRequest request, string? note, Guid? by, string? byName, DateTime utcNow)
    {
        if (request.Status != MedicalCompensationStatus.Pending) return NotPendingMessage;
        if (string.IsNullOrWhiteSpace(note)) return MissingRejectionNoteMessage;
        request.Status = MedicalCompensationStatus.Rejected;
        request.DecidedBy = by;
        request.DecidedByName = Truncate(byName, MedicalCompensationRequest.NameMaxLength);
        request.DecidedAt = utcNow;
        request.DecisionNote = Truncate(note.Trim(), MedicalCompensationRequest.NoteMaxLength);
        return null;
    }

    public static string? Truncate(string? value, int max) =>
        value is null ? null : value.Length <= max ? value : value[..max];
}
