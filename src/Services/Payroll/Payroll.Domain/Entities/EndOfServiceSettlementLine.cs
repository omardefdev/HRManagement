using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using HRManagement.SharedKernel.Entities;
using Payroll.Domain.Enums;

namespace Payroll.Domain.Entities;

/// <summary>
/// PLAN-64 (§2): one component of a settlement with its basis, quantity, rate, amount, Arabic explanation and legal source. The lines of
/// every revision are kept: a recalculation adds the next revision's lines and never deletes the earlier ones.
/// </summary>
[Display(Name = "سطر تسوية نهاية الخدمة")]
public class EndOfServiceSettlementLine : BaseEntity
{
    public const int BasisMaxLength = 300;
    public const int ExplanationMaxLength = 1000;
    public const int ReferenceMaxLength = 100;

    [Required]
    [ForeignKey(nameof(Settlement))]
    public Guid EndOfServiceSettlementId { get; set; }

    [Display(Name = "المراجعة")]
    public int Revision { get; set; } = 1;

    [Display(Name = "المكوّن")]
    public EosLineKind Kind { get; set; }

    [MaxLength(BasisMaxLength)]
    [Display(Name = "الأساس")]
    public string Basis { get; set; } = string.Empty;

    [Display(Name = "الكمية")]
    public decimal Quantity { get; set; }

    [Display(Name = "المعدل")]
    public decimal Rate { get; set; }

    [Display(Name = "المبلغ")]
    public decimal Amount { get; set; }

    [MaxLength(ExplanationMaxLength)]
    [Display(Name = "الشرح")]
    public string ExplanationAr { get; set; } = string.Empty;

    [MaxLength(LegalValueRules.LegalReferenceMaxLength)]
    [Display(Name = "المرجع القانوني")]
    public string? LegalSourceId { get; set; }

    [MaxLength(ReferenceMaxLength)]
    [Display(Name = "مرجع المصدر")]
    public string? SourceReference { get; set; }

    [Display(Name = "الترتيب")]
    public int SortOrder { get; set; }

    public EndOfServiceSettlement Settlement { get; set; } = null!;
}
