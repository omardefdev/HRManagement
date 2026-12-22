using System.ComponentModel.DataAnnotations;

namespace Compliance.Web.Models;

/// <summary>
/// PLAN-75 (P-4, P-9, G-ER-08): what the maker of a disciplinary decision enters. The employee is the inquiry's; the row's id, the approval's
/// status and fields, the decision's state and the appeal are the server's, and are never read from a form. PLAN-76: the sanction's type by
/// its id only — its version, snapshot, category and parameters are the server's.
/// </summary>
public sealed class DisciplinaryActionInput
{
    [Display(Name = "التحقيق")]
    [Required(ErrorMessage = Compliance.Domain.Services.DisciplinaryInquiryRules.NoClosedInquiryMessage)]
    public Guid? InquiryId { get; set; }

    /// <summary>PLAN-76 (P-6): a type of the catalogue published for the employee's service regime; the four words are derived on the server.</summary>
    [Display(Name = "نوع العقوبة")]
    [Required(ErrorMessage = Compliance.Infrastructure.Services.DisciplinarySanctionResolver.TypeRequiredMessage)]
    public Guid? SanctionTypeId { get; set; }

    [Display(Name = "تاريخ الإصدار")]
    public DateTime IssuedAt { get; set; }

    [Display(Name = "ملاحظات")]
    [StringLength(2000, ErrorMessage = "الملاحظات 2000 حرف على الأكثر")]
    public string? Notes { get; set; }

    [Display(Name = "الشكوى المصدر")]
    public Guid? ComplaintId { get; set; }

    [Display(Name = "مرفق")]
    public Guid? EvidenceFileId { get; set; }

    /// <summary>PLAN-75 (P-7): the maker asks for an expedited execution with its reason; the chain approves it with the decision.</summary>
    [Display(Name = "تنفيذ معجّل")]
    public bool ExpeditedExecution { get; set; }

    [Display(Name = "سبب التنفيذ المعجّل")]
    [StringLength(1000, ErrorMessage = "سبب التنفيذ المعجّل 1000 حرف على الأكثر")]
    public string? ExpeditedReason { get; set; }
}
