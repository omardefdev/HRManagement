using HR.Movements.Domain.Entities;
using HR.Movements.Domain.Enums;
using HRManagement.SharedKernel.Enums;

namespace HR.Movements.Domain.Services;

public static class MovementWorkflowRules
{
    public static bool IsEffectiveDateReached(DateOnly effectiveDate, DateOnly? todayUtc = null)
    {
        var today = todayUtc ?? DateOnly.FromDateTime(DateTime.UtcNow);
        return effectiveDate <= today;
    }

    public static bool CanCancelTransfer(TransferRequest t) =>
        !t.IsCancelled && t.Status is not ApprovalStatus.Executed;

    public static bool CanCancelAfterExecutePreEffective(TransferRequest t) =>
        !t.IsCancelled
        && t.Status == ApprovalStatus.Executed
        && t.EffectiveDate > DateOnly.FromDateTime(DateTime.UtcNow);

    public static void SoftCancelTransfer(TransferRequest t, string? reason)
    {
        t.IsCancelled = true;
        t.CancelledAt = DateTime.UtcNow;
        t.CancellationReason = string.IsNullOrWhiteSpace(reason) ? "إلغاء قبل النفاذ" : reason.Trim();
    }

    public static void SoftCancelSecondment(SecondmentRequest s, string? reason)
    {
        s.IsCancelled = true;
        s.CancelledAt = DateTime.UtcNow;
        s.CancellationReason = string.IsNullOrWhiteSpace(reason) ? "إلغاء قبل النفاذ" : reason.Trim();
    }

    public static void SoftCancelLoan(LoanAssignmentRequest l, string? reason)
    {
        l.IsCancelled = true;
        l.CancelledAt = DateTime.UtcNow;
        l.CancellationReason = string.IsNullOrWhiteSpace(reason) ? "إلغاء قبل النفاذ" : reason.Trim();
    }

    public static bool RequiredChecklistComplete(IEnumerable<MovementChecklist> items)
    {
        var required = items.Where(i => i.IsRequired).ToList();
        if (required.Count == 0) return false;
        return required.All(i => i.IsCompleted && !string.IsNullOrWhiteSpace(i.EvidenceRef));
    }

    public static bool PreExecuteChecklistComplete(IEnumerable<MovementChecklist> items)
    {
        // Party steps (Financial/Org/Directory/Assets/Executed/Ended) complete during/after saga.
        var gate = items
            .Where(i => i.IsRequired
                        && i.Step is MovementChecklistStep.RequestRecorded
                            or MovementChecklistStep.Approved)
            .ToList();
        if (gate.Count == 0) return false;
        return gate.All(i => i.IsCompleted && !string.IsNullOrWhiteSpace(i.EvidenceRef));
    }

    public static void MarkStep(
        MovementChecklist item,
        Guid? by,
        string evidence,
        string? notes = null)
    {
        if (string.IsNullOrWhiteSpace(evidence))
            throw new InvalidOperationException("EvidenceRef مطلوب.");
        item.IsCompleted = true;
        item.CompletedAt = DateTime.UtcNow;
        item.CompletedBy = by;
        item.EvidenceRef = evidence.Trim();
        if (!string.IsNullOrWhiteSpace(notes))
            item.Notes = notes.Trim();
    }

    /// <summary>PLAN-74 (P-6): a step undone with its decision (a refused hold returns the promotion to «قيد الانتظار»).</summary>
    public static void ClearStep(MovementChecklist item)
    {
        ArgumentNullException.ThrowIfNull(item);
        item.IsCompleted = false;
        item.CompletedAt = null;
        item.CompletedBy = null;
        item.CompletedByName = null;
        item.EvidenceRef = null;
        item.OnBehalfOfUserId = null;
        item.OnBehalfOfName = null;
    }
}
