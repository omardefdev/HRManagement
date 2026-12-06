using System.ComponentModel.DataAnnotations;
using HRManagement.SharedKernel.Entities;

namespace Payroll.Domain.Entities;

/// <summary>
/// PLAN-64 (§4, P-8): the latest clearance status Payroll heard for a separation (PLAN-62's <c>ISeparationClearanceStatusChanged</c>), kept
/// whether or not the settlement exists yet, so a settlement made later starts from it. An older event (by <see cref="ChangedAt"/>) never
/// overwrites a newer one.
/// </summary>
[Display(Name = "براءة ذمة فصل")]
public class SeparationClearanceState : BaseEntity
{
    public const string NotStarted = "NotStarted";
    public const string Open = "Open";
    public const string Closed = "Closed";

    [Required]
    [Display(Name = "سجل الفصل")]
    public Guid SeparationRecordId { get; set; }

    [Display(Name = "الموظف")]
    public Guid EmployeeId { get; set; }

    [Required, MaxLength(20)]
    [Display(Name = "الحالة")]
    public string Status { get; set; } = NotStarted;

    [Display(Name = "البنود المفتوحة")]
    public int OpenItems { get; set; }

    [Display(Name = "وقت التغيير")]
    public DateTime ChangedAt { get; set; }

    public static bool IsClosed(string? status) => string.Equals(status, Closed, StringComparison.Ordinal);
}
