using System.ComponentModel.DataAnnotations;
using HR.Contracts.Domain.Enums;

namespace HR.Contracts.Web.ViewModels;

public class LeavePolicyCreateViewModel
{
    [Display(Name = "نوع الإجازة")]
    [Required]
    public LeaveType LeaveType { get; set; }

    [Display(Name = "الحد الأقصى للأيام سنوياً")]
    [Range(0, int.MaxValue)]
    public int MaxDaysPerYear { get; set; }

    [Display(Name = "تتطلب شهادة طبية")]
    public bool RequiresMedicalCertificate { get; set; }

    [Display(Name = "مدفوعة")]
    public bool IsPaid { get; set; } = true;

    [Display(Name = "الحد الأدنى لأيام الإشعار المسبق")]
    [Range(0, int.MaxValue)]
    public int MinNoticeDays { get; set; }

    [Display(Name = "ملاحظات")]
    public string? Description { get; set; }

    /// <summary>PLAN-71 (D-71-1): the type counts against a yearly balance (otherwise it is measured by the two limits).</summary>
    [Display(Name = "يُحتسب من رصيد سنوي")]
    public bool UsesBalance { get; set; }

    /// <summary>PLAN-71 (P-8): the longest single request; empty, no limit per request.</summary>
    [Display(Name = "الحد الأقصى للطلب الواحد (أيام)")]
    [Range(1, 366, ErrorMessage = "الحد بين 1 و366 يوماً")]
    public int? MaxDaysPerRequest { get; set; }

    /// <summary>PLAN-71 (D-71-3): the year's closing — empty writes nothing; 0 expires what remains; n carries up to n days.</summary>
    [Display(Name = "الحد الأقصى للترحيل إلى السنة التالية (أيام)")]
    [Range(0, 366, ErrorMessage = "الحد بين 0 و366 يوماً")]
    public int? CarryOverMaxDays { get; set; }
}

public class LeavePolicyEditViewModel : LeavePolicyCreateViewModel
{
    public Guid Id { get; set; }
}
