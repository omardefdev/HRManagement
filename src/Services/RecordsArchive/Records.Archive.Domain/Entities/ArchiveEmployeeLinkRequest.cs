using System.ComponentModel.DataAnnotations;
using HRManagement.SharedKernel.Entities;
using Records.Archive.Domain.Enums;

namespace Records.Archive.Domain.Entities;

/// <summary>
/// PLAN-81 (P-13, D-81-3): one person's request to tie an item that has no employee to its employee, with his reason, and another person's
/// decision on it. One request of an item is open at a time (an index). The row is kept whatever the decision.
/// </summary>
[Display(Name = "طلب ربط عنصر بموظف")]
public class ArchiveEmployeeLinkRequest : AuditableEntity
{
    public const int TextMaxLength = 1000;

    public Guid ArchiveItemId { get; set; }

    [Display(Name = "الموظف")]
    public Guid EmployeeId { get; set; }

    [Required]
    [MaxLength(TextMaxLength)]
    [Display(Name = "السبب")]
    public string Reason { get; set; } = string.Empty;

    public Guid RequestedBy { get; set; }

    public DateTime RequestedAt { get; set; }

    [Display(Name = "الحالة")]
    public ArchiveEmployeeLinkStatus Status { get; set; } = ArchiveEmployeeLinkStatus.Pending;

    public Guid? DecidedBy { get; set; }

    public DateTime? DecidedAt { get; set; }

    [MaxLength(TextMaxLength)]
    [Display(Name = "ملاحظة القرار")]
    public string? DecisionNote { get; set; }

    public ArchiveItem? ArchiveItem { get; set; }
}
