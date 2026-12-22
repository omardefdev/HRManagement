using HR.Core.Domain.Entities;
using HR.Core.Domain.Enums;
using HRManagement.SharedKernel.Enums;

namespace HR.Core.Domain.Services;

public static class EmployeeLifecycleService
{
    /// <summary>PLAN-61 (§2): a terminal status from any path but its own source.</summary>
    public const string TerminalSourceMessage = "الحالات النهائية تأتي من رحلة إنهاء الخدمة فقط.";

    /// <summary>PLAN-63 (§4, G-SEP-14): a service-ending status is left only by a rehire (or anonymized by the legal lifecycle).</summary>
    public const string LeaveOnlyByRehireMessage = "لا يُخرج من حالة منتهية الخدمة إلا بإعادة التعيين.";

    /// <summary>PLAN-76 (P-8): a disciplinary suspension in force is lifted only by its return or an appeal, never by another source.</summary>
    public static string DisciplinarySuspensionMessage(DateOnly until) =>
        $"الموظف موقوف بقرار تأديبي حتى {until:yyyy-MM-dd}";

    public static string RehireRefusedMessage(EmploymentStatus from) =>
        $"لا تُتاح إعادة التعيين من الحالة «{from}»: تُعاد الحالات المنتهية بالفصل أو الاستقالة أو التقاعد فقط إلى «بانتظار التفعيل».";

    /// <summary>PLAN-63 (§4): the statuses a rehire leaves (to PendingActivation). Deceased, Merged and Anonymized never.</summary>
    public static bool CanRehireFrom(EmploymentStatus status) =>
        status is EmploymentStatus.Terminated or EmploymentStatus.Resigned or EmploymentStatus.Retired;

    /// <summary>The statuses that end a service: only the separation journey's completion sets them.</summary>
    public static bool IsServiceEnding(EmploymentStatus status) =>
        status is EmploymentStatus.Terminated or EmploymentStatus.Retired or EmploymentStatus.Resigned or EmploymentStatus.Deceased;

    /// <summary>The legal lifecycle's statuses: only anonymize and merge set them.</summary>
    public static bool IsLegalLifecycle(EmploymentStatus status) =>
        status is EmploymentStatus.Anonymized or EmploymentStatus.Merged;

    /// <summary>
    /// PLAN-61 (§2, G-SEP-10): whether <paramref name="source"/> may ask for <paramref name="target"/>. <c>Terminated</c>, <c>Retired</c>,
    /// <c>Resigned</c> and <c>Deceased</c> come only from <see cref="StatusChangeSource.SeparationCompleted"/>; <c>Anonymized</c> and
    /// <c>Merged</c> only from <see cref="StatusChangeSource.LegalLifecycle"/>. Every other status, from any source.
    /// </summary>
    public static bool SourceAllows(StatusChangeSource source, EmploymentStatus target) =>
        IsServiceEnding(target) ? source == StatusChangeSource.SeparationCompleted
        : IsLegalLifecycle(target) ? source == StatusChangeSource.LegalLifecycle
        : true;

    /// <summary>
    /// Changes an employee's status with its history row. <paramref name="source"/> is required (PLAN-61): the source rule is judged first,
    /// and <paramref name="allowAdminOverride"/> overrides the transition table only, never the source rule.
    /// </summary>
    public static (bool Success, string? Error) TryChangeStatus(
        Employee employee,
        EmploymentStatus newStatus,
        string? reason,
        Guid? changedBy,
        ICollection<EmploymentStatusHistory> historyEntries,
        StatusChangeSource source,
        bool allowAdminOverride = false)
    {
        var oldStatus = employee.CurrentStatus;
        if (oldStatus == newStatus)
            return (true, null);

        if (!SourceAllows(source, newStatus))
            return (false, TerminalSourceMessage);

        // PLAN-76 (P-8): nobody lifts a disciplinary suspension by hand (an edit, a correction, a medical decision): only its own source. A
        // status that ends the service or the legal lifecycle's is not a lift: the separation journey and the legal lifecycle go on.
        if (oldStatus == EmploymentStatus.Suspended && employee.DisciplinarySuspendedUntil is DateOnly until
            && source != StatusChangeSource.DisciplinarySanction && !IsServiceEnding(newStatus) && !IsLegalLifecycle(newStatus))
            return (false, DisciplinarySuspensionMessage(until));

        // PLAN-63 (§4): Rehire is the one way out of a service-ending status — Terminated, Resigned or Retired to PendingActivation, never
        // Deceased — whatever the override; and Rehire does nothing else. Anonymizing a terminal status stays the legal lifecycle's.
        if (source == StatusChangeSource.Rehire)
        {
            if (!CanRehireFrom(oldStatus) || newStatus != EmploymentStatus.PendingActivation)
                return (false, RehireRefusedMessage(oldStatus));
        }
        else if (IsServiceEnding(oldStatus) && newStatus != EmploymentStatus.Anonymized)
        {
            return (false, LeaveOnlyByRehireMessage);
        }
        else if (!allowAdminOverride && !EmploymentStatusRules.CanTransition(oldStatus, newStatus))
        {
            return (false, $"لا يمكن الانتقال من {oldStatus} إلى {newStatus}.");
        }

        if (employee.LegalHold && newStatus == EmploymentStatus.Anonymized)
            return (false, "لا يمكن إخفاء الهوية أثناء الحجز القانوني (Legal Hold).");

        employee.CurrentStatus = newStatus;
        historyEntries.Add(new EmploymentStatusHistory
        {
            EmployeeId = employee.Id,
            OldStatus = oldStatus.ToString(),
            NewStatus = newStatus.ToString(),
            ChangedAt = DateTime.UtcNow,
            ChangedBy = changedBy,
            Reason = reason
        });

        return (true, null);
    }

    /// <summary>
    /// PLAN-63 (§4): the rehire's move — Terminated, Resigned or Retired to PendingActivation, with its history row and the source
    /// <see cref="StatusChangeSource.Rehire"/>. The hire's link decides who may come back (<see cref="RehireRules"/>); this only moves.
    /// </summary>
    public static (bool Success, string? Error) Rehire(
        Employee employee, string? reason, Guid? changedBy, ICollection<EmploymentStatusHistory> historyEntries) =>
        TryChangeStatus(employee, EmploymentStatus.PendingActivation, reason, changedBy, historyEntries, StatusChangeSource.Rehire);
}
