using System.ComponentModel.DataAnnotations;
using Compliance.Domain.Enums;

namespace Compliance.Web.Models;

/// <summary>PLAN-75 (P-4, P-9): what a compliance user enters to open an inquiry. The state, the dates and who assigned are the server's.</summary>
public sealed class DisciplinaryInquiryInput
{
    [Display(Name = "الموظف المحقَّق معه")]
    [Required(ErrorMessage = "اختر الموظف المحقَّق معه")]
    public Guid? EmployeeId { get; set; }

    [Display(Name = "موضوع التحقيق")]
    [Required(ErrorMessage = "موضوع التحقيق مطلوب")]
    [StringLength(300, ErrorMessage = "موضوع التحقيق 300 حرف على الأكثر")]
    public string? Subject { get; set; }

    [Display(Name = "المحقق")]
    [Required(ErrorMessage = "اختر المحقق")]
    public Guid? InvestigatorEmployeeId { get; set; }

    [Display(Name = "الشكوى المصدر")]
    public Guid? ComplaintId { get; set; }
}

/// <summary>PLAN-75 (P-4): a new investigator for an open inquiry.</summary>
public sealed class DisciplinaryInquiryAssignInput
{
    [Display(Name = "المحقق")]
    [Required(ErrorMessage = "اختر المحقق")]
    public Guid? InvestigatorEmployeeId { get; set; }
}

/// <summary>PLAN-75 (P-4): the investigator's close: the hearing or the waiver, the record's file (in File.Storage), the conclusion.</summary>
public sealed class DisciplinaryInquiryCloseInput
{
    [Display(Name = "سماع الأقوال")]
    [Required(ErrorMessage = "حدّد سماع أقوال الموظف أو تنازله الخطي عنه")]
    public InquiryHearing? Hearing { get; set; }

    [Display(Name = "محضر سماع الأقوال أو التنازل")]
    public Guid? RecordFileId { get; set; }

    [Display(Name = "خلاصة التحقيق")]
    [Required(ErrorMessage = "خلاصة التحقيق مطلوبة")]
    [StringLength(2000, ErrorMessage = "خلاصة التحقيق 2000 حرف على الأكثر")]
    public string? Conclusion { get; set; }
}
