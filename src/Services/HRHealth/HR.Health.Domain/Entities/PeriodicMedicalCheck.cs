using System.ComponentModel.DataAnnotations;
using HRManagement.SharedKernel;
using HRManagement.SharedKernel.Entities;

using HR.Health.Domain.Services;

namespace HR.Health.Domain.Entities;

[Display(Name = "الفحص الطبي الدوري")]
public class PeriodicMedicalCheck : AuditableEntity, ICancellableHealthRecord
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

    // PLAN-79 (P-6, G-TBH-10): a cancellation with its reason replaces the delete; a cancelled record stays in its list and takes no
    // further edit. The columns have a database default or are nullable (the previous release still writes after a rollback).
    public bool IsCancelled { get; set; }

    public DateTime? CancelledAt { get; set; }

    [MaxLength(HealthRecordCancellation.ReasonMaxLength)]
    public string? CancellationReason { get; set; }
}
