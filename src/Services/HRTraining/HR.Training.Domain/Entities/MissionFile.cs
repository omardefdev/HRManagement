using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using HR.Training.Domain.Enums;
using HRManagement.SharedKernel.Entities;

namespace HR.Training.Domain.Entities;

[Display(Name = "ملف البعثة")]
public class MissionFile : AuditableEntity
{
    [Required]
    [Display(Name = "الموظف")]
    public Guid EmployeeId { get; set; }

    [Required(ErrorMessage = "الوجهة مطلوبة")]
    [Display(Name = "الوجهة")]
    public string Destination { get; set; } = default!;

    [Required]
    [Display(Name = "تاريخ البداية")]
    public DateOnly StartDate { get; set; }

    [Display(Name = "تاريخ النهاية")]
    public DateOnly? EndDate { get; set; }

    [Display(Name = "الغرض")]
    public string? Purpose { get; set; }

    [Display(Name = "الجهة الراعية")]
    public string? Sponsor { get; set; }

    [Display(Name = "الحالة")]
    public MissionStatus Status { get; set; }

    /// <summary>PLAN-80 (review): who last prepared the mission's content (its creation or its last edit) — never its decider.</summary>
    [Display(Name = "آخر من أعدّه")]
    public Guid? EditedBy { get; set; }

    /// <summary>PLAN-80 (P-6): the organiser's review, the first of the two steps.</summary>
    [Display(Name = "راجعه")]
    public Guid? ReviewedBy { get; set; }

    [Display(Name = "تاريخ المراجعة")]
    public DateTime? ReviewedAt { get; set; }

    /// <summary>PLAN-80 (P-6): who approved or rejected the mission, and when — neither its creator nor its reviewer.</summary>
    [Display(Name = "بتّ فيه")]
    public Guid? DecidedBy { get; set; }

    [Display(Name = "تاريخ البتّ")]
    public DateTime? DecidedAt { get; set; }

    /// <summary>PLAN-80 (P-6): the administrative decision's number and day, required to approve.</summary>
    [Display(Name = "رقم القرار الإداري")]
    [MaxLength(100)]
    public string? DecisionNumber { get; set; }

    [Display(Name = "تاريخ القرار الإداري")]
    public DateOnly? DecisionDate { get; set; }

    [Display(Name = "سبب الرفض")]
    [MaxLength(1000)]
    public string? RejectionReason { get; set; }

    [Display(Name = "المستندات")]
    [Column(TypeName = "jsonb")]
    public string? Documents { get; set; }
}
