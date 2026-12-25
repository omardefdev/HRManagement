using System.ComponentModel.DataAnnotations;
using HRManagement.SharedKernel;
using HRManagement.SharedKernel.Entities;

namespace HR.Health.Domain.Entities;

[Display(Name = "ملف التقاعد الصحي")]
public class HealthRetirementRecord : AuditableEntity
{
    [Required]
    [Display(Name = "الموظف")]
    public Guid EmployeeId { get; set; }

    [Required]
    [Display(Name = "تاريخ النفاذ")]
    public DateOnly EffectiveDate { get; set; }

    [Display(Name = "السبب")]
    [AuditRedact]
    public string? Reason { get; set; }

    [Display(Name = "المستندات")]
    public string? Documents { get; set; }

    /// <summary>PLAN-78 (P-7): the committee report whose approval made it (null for one written before PLAN-78 or by hand).</summary>
    public Guid? ReportId { get; set; }

    /// <summary>PLAN-78 (P-10): withdrawn when the committee revised the decision that made it; nothing else of it changes.</summary>
    public DateTime? WithdrawnAt { get; set; }

    public Guid? WithdrawnByReportId { get; set; }
}
