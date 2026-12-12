using System.ComponentModel.DataAnnotations;
using HR.Contracts.Domain.Enums;
using HRManagement.SharedKernel.Entities;

namespace HR.Contracts.Domain.Entities;

[Display(Name = "سياسة الإجازة")]
public class LeavePolicy : BaseEntity
{
    [Display(Name = "نوع الإجازة")]
    [Required]
    public LeaveType LeaveType { get; set; }

    [Display(Name = "الحد الأقصى للأيام سنوياً")]
    public int MaxDaysPerYear { get; set; }

    [Display(Name = "تتطلب شهادة طبية")]
    public bool RequiresMedicalCertificate { get; set; }

    [Display(Name = "مدفوعة")]
    public bool IsPaid { get; set; } = true;

    [Display(Name = "الحد الأدنى لأيام الإشعار المسبق")]
    public int MinNoticeDays { get; set; }

    [Display(Name = "ملاحظات")]
    public string? Description { get; set; }

    /// <summary>
    /// PLAN-71 (D-71-1): whether this type is counted against a yearly balance (made at hire and at the year's opening, debited by an
    /// approval). A type without one is measured by <see cref="MaxDaysPerRequest"/> and by <see cref="MaxDaysPerYear"/> over the approved
    /// requests of the year. The migration set it for <c>Annual</c> alone.
    /// </summary>
    [Display(Name = "يُحتسب من رصيد سنوي")]
    public bool UsesBalance { get; set; }

    /// <summary>PLAN-71 (P-8): the longest single request, in working days; empty means no limit per request.</summary>
    [Display(Name = "الحد الأقصى للطلب الواحد (أيام)")]
    public int? MaxDaysPerRequest { get; set; }

    /// <summary>
    /// PLAN-71 (D-71-3, P-6): at the year's closing — empty: nothing is written and the year's balance stays as it is (the default until
    /// the legal catalog decides); 0: what remains expires; n: up to n days are carried into the new year and the rest expires.
    /// </summary>
    [Display(Name = "الحد الأقصى للترحيل إلى السنة التالية (أيام)")]
    public int? CarryOverMaxDays { get; set; }
}
