using System.ComponentModel.DataAnnotations;
using HRManagement.SharedKernel.Entities;

namespace HR.Core.Domain.Entities;

/// <summary>PLAN-74 (P-9): the state of an employee's delegation («ندب») in HR.Core.</summary>
public enum DelegationRecordState
{
    [Display(Name = "نشط")]
    Active,

    [Display(Name = "منتهٍ")]
    Ended,

    [Display(Name = "ملغى")]
    Cancelled,
}

/// <summary>
/// PLAN-74 (P-9): a delegation of the employee, as HR.Movements executed it — one row per request (a unique index), closed by its end event.
/// It replaces the line of notes the executed event left before; it changes no regime and no pay (D-MOV-6).
/// </summary>
public class DelegationRecord : BaseEntity
{
    public const int HostOrgMaxLength = 256;

    public Guid EmployeeId { get; set; }

    public Guid DelegationRequestId { get; set; }

    [MaxLength(HostOrgMaxLength)]
    [Display(Name = "الجهة المستضيفة")]
    public string HostOrg { get; set; } = string.Empty;

    [Display(Name = "تاريخ البداية")]
    public DateOnly StartDate { get; set; }

    [Display(Name = "تاريخ النهاية")]
    public DateOnly EndDate { get; set; }

    [Display(Name = "الحالة")]
    public DelegationRecordState State { get; set; }

    public DateTime? EndedAt { get; set; }

    public virtual Employee? Employee { get; set; }
}
