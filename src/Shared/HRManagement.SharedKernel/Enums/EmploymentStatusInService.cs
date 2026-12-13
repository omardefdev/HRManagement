namespace HRManagement.SharedKernel.Enums;

/// <summary>
/// PLAN-71 (P-5): the employment statuses of a person in service — the people a leave year is opened for. Active, on leave, seconded and
/// suspended are still employed; an appointment waiting for its checklist (<see cref="EmploymentStatus.PendingActivation"/>) has not
/// started yet (its hire made its balance already), and the terminal statuses (<see cref="EmploymentStatusTerminal"/>) have ended.
/// </summary>
public static class EmploymentStatusInService
{
    public static IReadOnlySet<EmploymentStatus> Statuses { get; } = new HashSet<EmploymentStatus>
    {
        EmploymentStatus.Active,
        EmploymentStatus.OnLeave,
        EmploymentStatus.Seconded,
        EmploymentStatus.Suspended
    };

    public static bool IsInService(EmploymentStatus status) => Statuses.Contains(status);
}
