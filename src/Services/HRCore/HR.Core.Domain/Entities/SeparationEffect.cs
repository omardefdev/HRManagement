using HRManagement.SharedKernel.Entities;
using HRManagement.SharedKernel.Enums;

namespace HR.Core.Domain.Entities;

/// <summary>
/// PLAN-63 (§1, G-SEP-05): what HR.Core's separation party did for one separation — the position it vacated and the employee's status
/// before — so that its compensation gives back exactly that and nothing older. One row per separation (unique), written in the party's
/// save; a second delivery of the same command finds it and changes nothing.
/// </summary>
public class SeparationEffect : BaseEntity
{
    public Guid SeparationRecordId { get; set; }

    public Guid EmployeeId { get; set; }

    /// <summary>The funded position the party vacated; null when the employee held none (<c>hrcore:no-position</c>).</summary>
    public Guid? VacatedPositionId { get; set; }

    /// <summary>The employee's status when the party ran (the completion changes it later; a compensation never does).</summary>
    public EmploymentStatus PreviousEmploymentStatus { get; set; }

    /// <summary>The decision's number written on the vacated version.</summary>
    public string? DecisionNumber { get; set; }

    public DateTime ExecutedAt { get; set; }

    /// <summary>Set by the compensation once the position is occupied again (or there was none to give back).</summary>
    public DateTime? CompensatedAt { get; set; }
}
