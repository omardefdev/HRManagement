using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using HRManagement.SharedKernel.Entities;
using HRManagement.SharedKernel.Enums;

namespace HR.Training.Domain.Entities;

[Display(Name = "ترشيح للتدريب")]
public class TrainingNomination : BaseEntity
{
    [Required]
    [Display(Name = "الموظف")]
    public Guid EmployeeId { get; set; }

    [Required]
    [Display(Name = "الدورة")]
    public Guid CourseId { get; set; }

    /// <summary>PLAN-80 (P-4): the user who nominated — the session's, never the form's. Before PLAN-80 a form's value (often an employee's id).</summary>
    [Display(Name = "رشّح بواسطة")]
    public Guid? NominatedBy { get; set; }

    /// <summary>PLAN-80 (P-4): who approved or rejected the nomination, and when — never its nominator.</summary>
    [Display(Name = "بتّ فيه")]
    public Guid? DecidedBy { get; set; }

    [Display(Name = "تاريخ البتّ")]
    public DateTime? DecidedAt { get; set; }

    [Display(Name = "تاريخ الترشيح")]
    public DateTime NominatedAt { get; set; }

    [Display(Name = "الحالة")]
    public ApprovalStatus Status { get; set; }

    [Display(Name = "خطة التدريب")]
    public Guid? TrainingPlanId { get; set; }

    [ForeignKey(nameof(CourseId))]
    public virtual TrainingCourse Course { get; set; } = default!;

    [ForeignKey(nameof(TrainingPlanId))]
    public virtual TrainingPlan? TrainingPlan { get; set; }
}
