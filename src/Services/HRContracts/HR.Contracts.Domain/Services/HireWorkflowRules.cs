using System.Linq.Expressions;
using HR.Contracts.Domain.Entities;
using HR.Contracts.Domain.Enums;

namespace HR.Contracts.Domain.Services;

public static class HireWorkflowRules
{
    /// <summary>
    /// PLAN-81 (P-8): a hire that is still going on. One whose saga has ended (<see cref="ServiceTransaction.CompletedAt"/>) is over, though its
    /// state says «مكتمل» until the archive answers; one published and still running has no such time and is open, as before.
    /// </summary>
    public static readonly Expression<Func<ServiceTransaction, bool>> IsOpenHire = t =>
        t.TransactionType == ServiceTransactionType.Appointment
        && t.State != ServiceTransactionState.Archived
        && t.State != ServiceTransactionState.Cancelled
        && t.CompletedAt == null;

    private static readonly Func<ServiceTransaction, bool> OpenHire = IsOpenHire.Compile();

    public static bool HasOpenAppointmentTransaction(IEnumerable<ServiceTransaction> transactions) => transactions.Any(OpenHire);

    public static bool CanAdvanceToPendingApproval(
        ServiceTransaction transaction,
        bool hasContract,
        bool hasCommencement)
    {
        if (transaction.TransactionType != ServiceTransactionType.Appointment)
            return true;

        return hasContract && hasCommencement;
    }

    public static bool CanAdvanceToCompleted(IEnumerable<HireChecklist> checklist)
    {
        var items = checklist.ToList();
        if (items.Count == 0)
            return false;

        return items.All(c => c.IsCompleted);
    }

    public static bool CanPublishHireCompleted(
        ServiceTransaction transaction,
        IEnumerable<HireChecklist> checklist)
    {
        if (transaction.TransactionType != ServiceTransactionType.Appointment)
            return false;

        if (transaction.State is not ServiceTransactionState.PostProcessing
            and not ServiceTransactionState.Completed
            and not ServiceTransactionState.Executing)
            return false;

        // INT-003: HireArchived is acknowledged by Archive party inside the saga — not required before start.
        var requiredBeforeSaga = checklist
            .Where(c => c.Step != HireStep.HireArchived)
            .ToList();
        if (requiredBeforeSaga.Count == 0)
            return false;
        return requiredBeforeSaga.All(c => c.IsCompleted);
    }

    public static void MarkStepCompleted(
        HireChecklist item,
        string? notes = null,
        string? evidenceRef = null,
        Guid? completedBy = null,
        string? completedByName = null)
    {
        var (_, _, requiresEvidence) = HireChecklistDefaults.GovernanceFor(item.Step);
        var evidence = string.IsNullOrWhiteSpace(evidenceRef) ? notes : evidenceRef;
        if (requiresEvidence && string.IsNullOrWhiteSpace(evidence) && string.IsNullOrWhiteSpace(item.EvidenceRef))
            throw new InvalidOperationException($"الدليل (EvidenceRef) مطلوب لخطوة {item.Step}.");

        item.IsCompleted = true;
        item.CompletedAt = DateTime.UtcNow;
        if (!string.IsNullOrWhiteSpace(notes))
            item.Notes = notes;
        if (!string.IsNullOrWhiteSpace(evidence))
            item.EvidenceRef = evidence.Trim();
        if (completedBy.HasValue)
            item.CompletedBy = completedBy;
        if (!string.IsNullOrWhiteSpace(completedByName))
            item.CompletedByName = completedByName.Trim();
    }

    public const string IdentityManualFieldsMessage = "أدخل مرجع الدليل وسبب إكمال بند الهوية يدوياً.";
    public const string IdentityManualClosedHireMessage = "معاملة التعيين ملغاة أو مرفوضة أو منتهية؛ لا يُكمل بند الهوية.";
    public const string IdentityManualDoneMessage = "بند الهوية مكتمل سابقاً.";
    public const string IdentityManualNoItemMessage = "لا بند هوية في قائمة تحقق هذه المعاملة.";

    /// <summary>
    /// PLAN-77 (P-8, D-77-2): where an agency issues no card for a category, the hire's identity item is completed by hand — with an evidence
    /// reference and a reason, both required, while the item is open and the hire is neither cancelled, rejected nor archived. Who may do it is
    /// a policy (HrManagement.Approve, which the hire's maker does not hold). Answers the refusal, or null.
    /// </summary>
    public static string? IdentityManualCompletionRefusal(ServiceTransaction transaction, HireChecklist? item, string? evidenceRef, string? reason)
    {
        if (string.IsNullOrWhiteSpace(evidenceRef) || string.IsNullOrWhiteSpace(reason))
            return IdentityManualFieldsMessage;
        if (transaction.TransactionType != ServiceTransactionType.Appointment || IsRejectedOrCancelled(transaction))
            return IdentityManualClosedHireMessage;
        if (item is null)
            return IdentityManualNoItemMessage;
        return item.IsCompleted ? IdentityManualDoneMessage : null;
    }

    /// <summary>
    /// FUN-001-D: reject starting saga when appointment already cancelled/rejected. PLAN-81 (P-8): nor one whose saga has ended, archived or
    /// still waiting for the archive's answer.
    /// </summary>
    public static bool IsRejectedOrCancelled(ServiceTransaction transaction) =>
        transaction.State is ServiceTransactionState.Cancelled
            or ServiceTransactionState.Archived
            or ServiceTransactionState.Rejected
        || (transaction.TransactionType == ServiceTransactionType.Appointment && transaction.CompletedAt is not null);
}
