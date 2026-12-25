using System.ComponentModel.DataAnnotations;
using HR.Health.Domain.Enums;
using HRManagement.SharedKernel;
using HRManagement.SharedKernel.Entities;

using HR.Health.Domain.Services;

namespace HR.Health.Domain.Entities;

[Display(Name = "حادث عمل")]
public class WorkplaceAccident : AuditableEntity, ICancellableHealthRecord
{
    [Required]
    [Display(Name = "الموظف")]
    public Guid EmployeeId { get; set; }

    [Display(Name = "اسم الموظف")]
    [StringLength(300)]
    public string? EmployeeName { get; set; }

    [Required]
    [Display(Name = "تاريخ الحادث")]
    public DateOnly AccidentDate { get; set; }

    [Required(ErrorMessage = "الموقع مطلوب")]
    [Display(Name = "موقع الحادث")]
    [StringLength(200)]
    public string Location { get; set; } = string.Empty;

    /// <summary>
    /// PLAN-79 (D-79-1): what happened and what was done — administrative, without medical detail. Required on the form; empty only on
    /// an accident whose old description moved whole into <see cref="MedicalDescription"/> (TBH079_AccidentMedicalDescription).
    /// </summary>
    [Display(Name = "وصف الحادث")]
    public string Description { get; set; } = string.Empty;

    /// <summary>
    /// PLAN-79 (D-79-1, P-4): the accident's medical description — clinical, encrypted at rest, read and written only by who passes the
    /// clinical policy, on its own page (WorkplaceAccidentMedicalController). No administrative model carries it.
    /// </summary>
    [Display(Name = "الوصف الطبي")]
    [AuditRedact]
    public string? MedicalDescription { get; set; }

    [Display(Name = "درجة الخطورة")]
    public AccidentSeverity Severity { get; set; } = AccidentSeverity.Minor;

    [Display(Name = "أيام الإجازة المرضية الناتجة")]
    [Range(0, 365)]
    public int RelatedSickLeaveDays { get; set; }

    [Display(Name = "إجراءات التحقيق والوقاية")]
    public string? InvestigationNotes { get; set; }

    [Display(Name = "السجل الطبي المرتبط")]
    public Guid? MedicalRecordId { get; set; }

    // PLAN-79 (P-6, G-TBH-10): a cancellation with its reason replaces the delete; a cancelled record stays in its list and takes no
    // further edit. The columns have a database default or are nullable (the previous release still writes after a rollback).
    public bool IsCancelled { get; set; }

    public DateTime? CancelledAt { get; set; }

    [MaxLength(HealthRecordCancellation.ReasonMaxLength)]
    public string? CancellationReason { get; set; }
}
