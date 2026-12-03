using HR.Core.Domain.Entities;
using HR.Core.Domain.Enums;
using HRManagement.SharedKernel.Enums;

namespace HR.Core.Domain.Services;

public static class EmployeeLifecycleService
{
    /// <summary>PLAN-61 (§2): a terminal status from any path but its own source.</summary>
    public const string TerminalSourceMessage = "الحالات النهائية تأتي من رحلة إنهاء الخدمة فقط.";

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

        if (!allowAdminOverride && !EmploymentStatusRules.CanTransition(oldStatus, newStatus))
            return (false, $"لا يمكن الانتقال من {oldStatus} إلى {newStatus}.");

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
}
