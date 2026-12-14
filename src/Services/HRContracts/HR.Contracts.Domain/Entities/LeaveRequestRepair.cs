using System.ComponentModel.DataAnnotations;
using HR.Contracts.Domain.Enums;
using HRManagement.SharedKernel.Entities;

namespace HR.Contracts.Domain.Entities;

/// <summary>
/// PLAN-71 (§1, P-10, D-71-5): the repair of one broken approved leave request, of one kind — recorded with a reason by one person,
/// approved (or rejected) by another who is not its maker. Its approval does the repair in one transaction and says what it did; no repair
/// is made in bulk, and none by a job.
/// </summary>
[Display(Name = "إصلاح طلب إجازة")]
public class LeaveRequestRepair : BaseEntity
{
    public const int TextMaxLength = 500;

    [Display(Name = "طلب الإجازة")]
    public Guid LeaveRequestId { get; set; }

    [Display(Name = "الموظف")]
    public Guid EmployeeId { get; set; }

    [Display(Name = "الخلل")]
    public LeaveIntegrityKind Kind { get; set; }

    [Display(Name = "السبب")]
    [MaxLength(TextMaxLength)]
    public string Reason { get; set; } = string.Empty;

    [Display(Name = "المسجِّل")]
    public Guid MakerId { get; set; }

    [Display(Name = "الحالة")]
    public LeaveAdjustmentState State { get; set; }

    [Display(Name = "صاحب القرار")]
    public Guid? DeciderId { get; set; }

    [Display(Name = "تاريخ القرار")]
    public DateTime? DecidedAt { get; set; }

    /// <summary>What the approval did (Arabic), or why it was refused.</summary>
    [Display(Name = "النتيجة")]
    [MaxLength(TextMaxLength)]
    public string? Result { get; set; }
}
