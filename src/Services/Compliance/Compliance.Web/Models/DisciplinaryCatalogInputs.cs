using System.ComponentModel.DataAnnotations;
using Compliance.Domain.Enums;

namespace Compliance.Web.Models;

/// <summary>PLAN-76 (P-4): a new draft of a regime's catalogue. The version's number, state, editors and the three people are the server's.</summary>
public sealed class CatalogDraftInput
{
    [Display(Name = "نظام الخدمة")]
    [Required(ErrorMessage = "نظام الخدمة مطلوب")]
    [StringLength(64)]
    public string? LegalRegimeId { get; set; }

    [Display(Name = "سقف الحسم الشهري (٪ من الأساس)")]
    [Range(0.01, 100, ErrorMessage = "سقف الحسم الشهري نسبة أكبر من صفر ولا تتجاوز 100")]
    public decimal MonthlyDeductionCapPercent { get; set; }
}

/// <summary>PLAN-76 (P-4): a draft's monthly cap.</summary>
public sealed class CatalogCapInput
{
    [Display(Name = "سقف الحسم الشهري (٪ من الأساس)")]
    [Range(0.01, 100, ErrorMessage = "سقف الحسم الشهري نسبة أكبر من صفر ولا تتجاوز 100")]
    public decimal MonthlyDeductionCapPercent { get; set; }
}

/// <summary>PLAN-76 (P-4): a sanction type of a draft; its version and id are the route's, never the form's.</summary>
public sealed class SanctionTypeInput
{
    [Display(Name = "الرمز")]
    [Required(ErrorMessage = "رمز النوع مطلوب")]
    [StringLength(32)]
    public string? Code { get; set; }

    [Display(Name = "الرتبة (1 الأخف)")]
    [Range(1, 99, ErrorMessage = "رتبة العقوبة عدد من 1 فما فوق (1 الأخف)")]
    public int Rank { get; set; }

    [Display(Name = "اسم العقوبة")]
    [Required(ErrorMessage = "اسم العقوبة مطلوب")]
    [StringLength(200)]
    public string? NameAr { get; set; }

    [Display(Name = "الفئة")]
    public SanctionCategory Category { get; set; }

    [Display(Name = "المرجع القانوني")]
    [Required(ErrorMessage = "المرجع القانوني مطلوب")]
    [StringLength(64)]
    public string? LegalSourceId { get; set; }

    [Display(Name = "المادة")]
    [Required(ErrorMessage = "رقم المادة القانونية مطلوب")]
    [StringLength(64)]
    public string? Article { get; set; }

    [Display(Name = "الاستثناء القانوني النافذ")]
    [StringLength(64)]
    public string? Str002ExceptionId { get; set; }

    [Display(Name = "نسبة الحسم من الأساس (٪)")]
    [Range(0.01, 100)]
    public decimal? DeductionPercent { get; set; }

    [Display(Name = "أشهر الحسم")]
    [Range(1, 60)]
    public int? DeductionMonths { get; set; }

    [Display(Name = "أيام الوقف عن العمل")]
    [Range(1, 365)]
    public int? SuspensionDays { get; set; }

    [Display(Name = "نسبة الأجر المحفوظة خلال الوقف (٪)")]
    [Range(0, 100)]
    public decimal? SuspensionPayPercent { get; set; }

    [Display(Name = "أشهر حجب الترفيع")]
    [Range(1, 240)]
    public int? PromotionBlockMonths { get; set; }

    [Display(Name = "أشهر حجب الزيادة")]
    [Range(1, 240)]
    public int? RaiseBlockMonths { get; set; }

    [Display(Name = "أشهر المحو")]
    [Range(1, 240)]
    public int? ErasureMonths { get; set; }
}
