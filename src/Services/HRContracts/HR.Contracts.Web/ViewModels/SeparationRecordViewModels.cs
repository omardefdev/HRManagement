using HRManagement.ServiceDefaults;
using System.ComponentModel.DataAnnotations;
using HR.Contracts.Domain.Enums;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace HR.Contracts.Web.ViewModels;

public class SeparationRecordCreateViewModel
{
    [Display(Name = "الموظف")]
    [Required]
    public Guid EmployeeId { get; set; }

    [Display(Name = "العقد (اختياري)")]
    public Guid? ContractId { get; set; }

    [Display(Name = "نوع الإنهاء")]
    public SeparationType SeparationType { get; set; }

    [Display(Name = "تاريخ النفاذ")]
    [Required]
    [DataType(DataType.Date)]
    public DateOnly EffectiveDate { get; set; } = DateOnly.FromDateTime(DateTime.UtcNow);

    [Display(Name = "السبب")]
    public string? Reason { get; set; }

    [Display(Name = "المستندات")]
    public string? Documents { get; set; }

    /// <summary>PLAN-61 (§1, rule 4): the type's evidence — a letter's, a decision's, a judgment's or a report's reference, a death certificate's number.</summary>
    [Display(Name = "مرجع الدليل")]
    [StringLength(200)]
    public string? EvidenceReference { get; set; }

    /// <summary>The death's date, from its certificate: the effective date of a death.</summary>
    [Display(Name = "تاريخ الوفاة (حسب الشهادة)")]
    [DataType(DataType.Date)]
    public DateOnly? EvidenceDate { get; set; }

    /// <summary>PLAN-61 (rule 3): why the effective date is shorter than the type's notice (20 characters or more).</summary>
    [Display(Name = "سبب استثناء مهلة الإشعار")]
    [StringLength(1000)]
    public string? NoticeExceptionReason { get; set; }

    /// <summary>PLAN-61 (P-5): an optional scan of the evidence, uploaded to FileStorage and held by the record (the file-reference client).</summary>
    [Display(Name = "صورة الدليل (اختياري)")]
    [NotOrgScopeKey("a FileStorage file the record holds as its evidence's scan, not an organisational record")]
    public Guid? EvidenceFileId { get; set; }

    /// <summary>Shown only: the chosen employee's name, when the page opens with him chosen.</summary>
    public string? EmployeeLabel { get; set; }

    /// <summary>Shown only: the request date the notice counts from (the record's creation date in Damascus; today for a new one).</summary>
    public DateOnly? RequestDate { get; set; }

    public SelectList? Contracts { get; set; }
}

public class SeparationRecordEditViewModel : SeparationRecordCreateViewModel
{
    public Guid Id { get; set; }

    /// <summary>Shown only: PLAN-60 never takes a status from a form.</summary>
    public SeparationStatus Status { get; set; }
}
