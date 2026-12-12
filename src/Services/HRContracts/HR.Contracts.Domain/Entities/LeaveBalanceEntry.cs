using System.ComponentModel.DataAnnotations;
using HR.Contracts.Domain.Enums;
using HRManagement.SharedKernel.Entities;

namespace HR.Contracts.Domain.Entities;

/// <summary>
/// PLAN-71 (§1, P-4): one movement of a leave balance. A balance's <c>TotalEntitlement</c> is the sum of its lines on the entitlement side
/// and its <c>Used</c> the sum of its lines on the used side; only <c>LeaveBalanceLedger</c> writes a line, in the same transaction as the
/// change it records. A line is never changed or removed: a correction is a new line. <c>(LeaveBalanceId, Kind, Side, SourceRef)</c> is
/// unique, so the same movement cannot be written twice.
/// </summary>
[Display(Name = "حركة رصيد الإجازة")]
public class LeaveBalanceEntry : BaseEntity
{
    /// <summary>Longest <see cref="SourceRef"/>.</summary>
    public const int SourceRefMaxLength = 100;

    [Display(Name = "الرصيد")]
    public Guid LeaveBalanceId { get; set; }

    [Display(Name = "نوع الحركة")]
    public LeaveBalanceEntryKind Kind { get; set; }

    [Display(Name = "الجانب")]
    public LeaveBalanceSide Side { get; set; }

    /// <summary>Days with their sign: positive adds to the side, negative takes from it.</summary>
    [Display(Name = "الأيام")]
    public int Days { get; set; }

    [Display(Name = "المصدر")]
    public LeaveBalanceEntrySource Source { get; set; }

    /// <summary>The item the line comes from: a request's or an adjustment's id, a run's or an import's id, or the migration's name.</summary>
    [Display(Name = "مرجع المصدر")]
    [MaxLength(SourceRefMaxLength)]
    public string SourceRef { get; set; } = string.Empty;

    /// <summary>The person who made the movement (the approver of a leave or an adjustment); empty for a job or the migration.</summary>
    [Display(Name = "المنفّذ")]
    public Guid? ActorId { get; set; }

    [Display(Name = "ملاحظة")]
    [MaxLength(300)]
    public string? Note { get; set; }
}
