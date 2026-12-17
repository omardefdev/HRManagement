using HRManagement.SharedKernel.Enums;

namespace HRManagement.SharedKernel.Employment;

/// <summary>
/// PLAN-72 (§2, P-6): HR.Core's answer for a movement — the status today, whether it stops a movement and why, and a running leave.
/// PLAN-74 (D-74-1): and the service's start (the hire date), for a promotion whose grade has no reliable date (null from an older HR.Core).
/// </summary>
public sealed record EmployeeMovementStatusAnswer(
    Guid EmployeeId, string Status, bool StopsMovement, string? StopReason, bool OnLeave, DateOnly? ServiceStartDate = null);

/// <summary>
/// PLAN-74 (P-5, P-6): HR.Core's answer for a promotion — a free funded position in the target grade, in the employee's unit or an
/// ancestor (the nearest first, then by code), or the position already held for this request.
/// </summary>
public sealed record PromotionVacancyAnswer(
    Guid EmployeeId, string GradeCode, bool Available, Guid? PositionId, string? PositionCode, Guid? OrgUnitId, bool HeldForThisRequest);

/// <summary>PLAN-72 (§2, P-6): HR.Contracts' answer — whether the employee has an open separation record (PLAN-60's open statuses).</summary>
public sealed record OpenSeparationAnswer(Guid EmployeeId, bool HasOpenSeparation, Guid? SeparationRecordId);

/// <summary>PLAN-72 (D-72-3): which statuses stop a movement.</summary>
public static class EmployeeMovementStatusRules
{
    public const string Separated = "Separated";
    public const string Suspended = "Suspended";

    /// <summary>
    /// Separated in any way (terminated, retired, resigned, deceased, merged into another record — and an anonymized record,
    /// which only a separated one becomes), or suspended. A leave does not stop a movement (a notice); an active, seconded or
    /// pending-activation employee is not stopped by his status (the conflict table decides about his movements).
    /// </summary>
    public static string? StopReason(EmploymentStatus status) => status switch
    {
        EmploymentStatus.Terminated or EmploymentStatus.Retired or EmploymentStatus.Resigned or EmploymentStatus.Deceased
            or EmploymentStatus.Merged or EmploymentStatus.Anonymized => Separated,
        EmploymentStatus.Suspended => Suspended,
        _ => null,
    };

    public static EmployeeMovementStatusAnswer Answer(Guid employeeId, EmploymentStatus status, DateOnly? serviceStart = null)
    {
        var reason = StopReason(status);
        return new EmployeeMovementStatusAnswer(employeeId, status.ToString(), reason is not null, reason, status == EmploymentStatus.OnLeave, serviceStart);
    }
}
