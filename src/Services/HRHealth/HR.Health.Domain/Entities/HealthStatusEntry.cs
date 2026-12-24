using System.ComponentModel.DataAnnotations;
using HRManagement.SharedKernel;
using HRManagement.SharedKernel.Entities;

namespace HR.Health.Domain.Entities;

[Display(Name = "تسجيل الحالة الصحية")]
public class HealthStatusEntry : BaseEntity
{
    [Required]
    [Display(Name = "الموظف")]
    public Guid EmployeeId { get; set; }

    [Display(Name = "تاريخ التسجيل")]
    [DataType(DataType.Date)]
    public DateTime EntryDate { get; set; }

    /// <summary>PLAN-79 (P-4): a short code the clinician types; shown on the clinical pages only and redacted from the audit log.</summary>
    [Display(Name = "كود الحالة")]
    [AuditRedact]
    public string? StatusCode { get; set; }

    [Display(Name = "ملاحظات")]
    [AuditRedact]
    public string? Notes { get; set; }

    public Guid? CreatedBy { get; set; }
}
