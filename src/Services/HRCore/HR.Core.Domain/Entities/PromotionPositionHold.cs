using System.ComponentModel.DataAnnotations;
using HRManagement.SharedKernel.Entities;

namespace HR.Core.Domain.Entities;

/// <summary>PLAN-74 (P-6): the state of a promotion's hold.</summary>
public enum PromotionPositionHoldState
{
    /// <summary>The position is reserved for the approved promotion: no requisition and no other hold may take it.</summary>
    Held,

    /// <summary>Released by a rejection or a cancellation (or recorded before any hold, so a late hold takes nothing).</summary>
    Released,

    /// <summary>The promotion was executed: the employee occupies the position.</summary>
    Occupied,
}

/// <summary>
/// PLAN-74 (P-6): a funded position held for one approved promotion. One row per promotion request (a unique index), and at most one
/// <see cref="PromotionPositionHoldState.Held"/> row per position (a filtered unique index): a position is never held twice.
/// </summary>
public class PromotionPositionHold : BaseEntity
{
    public const int ReasonMaxLength = 500;

    public Guid PromotionRequestId { get; set; }

    public Guid EmployeeId { get; set; }

    /// <summary>Null for a release recorded before any hold.</summary>
    public Guid? FundedPositionId { get; set; }

    [MaxLength(30)]
    public string? PositionCode { get; set; }

    public PromotionPositionHoldState State { get; set; }

    public DateTime? HeldAt { get; set; }

    public DateTime? ReleasedAt { get; set; }

    [MaxLength(ReasonMaxLength)]
    public string? ReleaseReason { get; set; }

    public DateTime? OccupiedAt { get; set; }

    /// <summary>The position the employee held before and left when he occupied this one (none: he held none).</summary>
    public Guid? VacatedPositionId { get; set; }

    public virtual FundedPosition? FundedPosition { get; set; }
}
