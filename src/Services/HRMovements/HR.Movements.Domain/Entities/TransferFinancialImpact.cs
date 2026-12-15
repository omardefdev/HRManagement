using System.ComponentModel.DataAnnotations;
using HRManagement.SharedKernel.Entities;

namespace HR.Movements.Domain.Entities;

/// <summary>
/// PLAN-73 (P-9): where a transfer's financial impact row comes from. Before this plan a person typed it (the execution's amount fields or
/// the free page); since, it is only what Payroll applied, filled from <c>IMovementPayEffectApplied</c>.
/// </summary>
public enum TransferFinancialImpactOrigin
{
    [Display(Name = "أُدخل يدوياً قبل الخطة 73")]
    EnteredByHandBeforePlan73 = 0,

    [Display(Name = "طبّقه نظام الرواتب")]
    AppliedByPayroll = 1,
}

/// <summary>
/// The financial impact of a transfer. PLAN-73 (P-9): a <b>read model</b> — HR.Movements' consumer of <c>IMovementPayEffectApplied</c>
/// writes one row per request (unique among Payroll's rows) with what Payroll applied, when, and the pending retroactive difference; nobody
/// types it any more. The rows entered by hand before this plan stay as they were, marked so.
/// </summary>
[Display(Name = "الأثر المالي للنقل")]
public class TransferFinancialImpact : BaseEntity
{
    public const int CodeMaxLength = 50;

    [Required]
    [Display(Name = "طلب النقل")]
    public Guid TransferRequestId { get; set; }

    [Required]
    [Display(Name = "الموظف")]
    public Guid EmployeeId { get; set; }

    /// <summary>The base's difference (Payroll's new base less the previous one); a row entered by hand: what was typed.</summary>
    [Display(Name = "فرق الراتب")]
    public decimal SalaryChange { get; set; }

    /// <summary>A row entered by hand before PLAN-73 only: a transfer applies no allowance (D-73-1).</summary>
    [Display(Name = "فرق البدلات")]
    public decimal AllowanceChange { get; set; }

    [Display(Name = "ملاحظات")]
    public string? Notes { get; set; }

    [Display(Name = "تاريخ الحساب")]
    public DateTime CalculatedAt { get; set; }

    [Display(Name = "المصدر")]
    public TransferFinancialImpactOrigin Origin { get; set; }

    /// <summary>Payroll's outcome: <c>Applied</c>, <c>NoChange</c> or <c>Compensated</c>.</summary>
    [MaxLength(30)]
    [Display(Name = "نتيجة الرواتب")]
    public string? PayrollOutcome { get; set; }

    [Display(Name = "طلب تغيير الراتب")]
    public Guid? ChangeRequestId { get; set; }

    [Display(Name = "يسري من")]
    public DateOnly? AppliedFrom { get; set; }

    [MaxLength(CodeMaxLength)]
    [Display(Name = "الدرجة قبل")]
    public string? PreviousGradeCode { get; set; }

    [MaxLength(CodeMaxLength)]
    [Display(Name = "الدرجة بعد")]
    public string? NewGradeCode { get; set; }

    [Display(Name = "الراتب قبل")]
    public decimal? PreviousBaseSalary { get; set; }

    [Display(Name = "الراتب بعد")]
    public decimal? NewBaseSalary { get; set; }

    /// <summary>D-MOV-8: recorded by Payroll and not paid (PAY-H).</summary>
    [Display(Name = "فرق رجعي معلّق")]
    public decimal? PendingRetroAmount { get; set; }

    [Display(Name = "الفرق المعلّق من")]
    public DateOnly? PendingFrom { get; set; }

    [Display(Name = "الفرق المعلّق إلى")]
    public DateOnly? PendingTo { get; set; }

    [MaxLength(300)]
    [Display(Name = "سبب عدم التغيير")]
    public string? NoChangeReason { get; set; }

    public TransferRequest TransferRequest { get; set; } = null!;
}
