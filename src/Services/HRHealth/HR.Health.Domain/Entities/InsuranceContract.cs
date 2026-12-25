using System.ComponentModel.DataAnnotations;
using HRManagement.SharedKernel.Entities;

using HR.Health.Domain.Services;

namespace HR.Health.Domain.Entities;

[Display(Name = "عقد التأمين الصحي")]
public class InsuranceContract : AuditableEntity, ICancellableHealthRecord
{
    [Required(ErrorMessage = "اسم المزود مطلوب")]
    [Display(Name = "المزود")]
    public string Provider { get; set; } = null!;

    [Display(Name = "تفاصيل التغطية")]
    public string? CoverageDetails { get; set; }

    [Display(Name = "تاريخ البداية")]
    public DateOnly StartDate { get; set; }

    [Display(Name = "تاريخ النهاية")]
    public DateOnly? EndDate { get; set; }

    // PLAN-79 (P-6, G-TBH-10): a cancellation with its reason replaces the delete; a cancelled record stays in its list and takes no
    // further edit. The columns have a database default or are nullable (the previous release still writes after a rollback).
    public bool IsCancelled { get; set; }

    public DateTime? CancelledAt { get; set; }

    [MaxLength(HealthRecordCancellation.ReasonMaxLength)]
    public string? CancellationReason { get; set; }
}
