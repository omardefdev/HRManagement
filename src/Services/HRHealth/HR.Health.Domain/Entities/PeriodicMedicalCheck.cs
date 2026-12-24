using System.ComponentModel.DataAnnotations;
using HRManagement.SharedKernel;
using HRManagement.SharedKernel.Entities;

namespace HR.Health.Domain.Entities;

[Display(Name = "الفحص الطبي الدوري")]
public class PeriodicMedicalCheck : AuditableEntity
{
    [Required]
    [Display(Name = "الموظف")]
    public Guid EmployeeId { get; set; }

    [Required]
    [Display(Name = "تاريخ الفحص")]
    public DateOnly CheckDate { get; set; }

    [Display(Name = "الملخص")]
    [AuditRedact]
    public string? Summary { get; set; }

    [Display(Name = "القياسات")]
    [AuditRedact]
    public string? Vitals { get; set; }

    [Display(Name = "الفحص التالي")]
    public DateOnly? NextDue { get; set; }
}
