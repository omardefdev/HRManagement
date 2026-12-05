using System.ComponentModel.DataAnnotations;
using HRManagement.SharedKernel.Entities;
using Payroll.Domain.Enums;

namespace Payroll.Domain.Entities;

/// <summary>
/// PLAN-64 (§2, §3): a separation's end-of-service settlement — calculated by the separation's party only (never typed), its lines
/// explained, its inputs' snapshot and fingerprint kept with the rule and the framework version that decided it. Its approver is never
/// whoever created, calculated or recalculated it; its payment is requested by someone else, through PLAN-58's single payment path, and it
/// is <see cref="EosStatus.Paid"/> only when the batch's settlement is confirmed. It is held while the separation's clearance is not
/// closed (D-SEP-5) and while an estate's heirs are not known. A settlement made before PLAN-64 (typed, no snapshot) is
/// <see cref="IsLegacy"/>: read-only, never approved, requested or paid.
/// </summary>
[Display(Name = "مستحقات نهاية الخدمة")]
public class EndOfServiceSettlement : AuditableEntity
{
    public const int ReasonMaxLength = 500;
    public const int RecalculationReasonMinLength = 20;
    public const int HashLength = 64;

    [Required]
    [Display(Name = "الموظف")]
    public Guid EmployeeId { get; set; }

    [Display(Name = "سجل الفصل")]
    public Guid? SeparationRecordId { get; set; }

    [MaxLength(50)]
    [Display(Name = "نوع الإنهاء")]
    public string? SeparationType { get; set; }

    [Display(Name = "تاريخ النفاذ")]
    public DateOnly? EffectiveDate { get; set; }

    [MaxLength(50)]
    [Display(Name = "نظام الخدمة")]
    public string? ServiceRegimeCode { get; set; }

    [MaxLength(50)]
    [Display(Name = "نظام الرواتب")]
    public string? PayrollRegimeCode { get; set; }

    [Display(Name = "سنوات الخدمة")]
    public decimal ServiceYears { get; set; }

    [Display(Name = "الراتب الأساسي")]
    public decimal BaseSalary { get; set; }

    [Display(Name = "رصيد الإجازات المستحقة")]
    public decimal LeaveBalancePayout { get; set; }

    [Display(Name = "مكافأة نهاية الخدمة")]
    public decimal GratuityAmount { get; set; }

    [Display(Name = "تعويضات أخرى")]
    public decimal OtherCompensation { get; set; }

    [Display(Name = "إجمالي الخصومات")]
    public decimal TotalDeductions { get; set; }

    /// <summary>The signed net of the lines: negative when the debt exceeds the entitlement (then <see cref="ReceivableAmount"/>).</summary>
    [Display(Name = "صافي التسوية")]
    public decimal NetSettlement { get; set; }

    /// <summary>What is paid: the net when positive, else 0.</summary>
    [Display(Name = "الصافي المستحق للصرف")]
    public decimal NetPayable { get; set; }

    /// <summary>The debt beyond the entitlement, recorded as an <see cref="EmployeeReceivable"/>.</summary>
    [Display(Name = "ذمة على الموظف")]
    public decimal ReceivableAmount { get; set; }

    [Display(Name = "الحالة")]
    public EosStatus Status { get; set; } = EosStatus.Draft;

    /// <summary>The stage an <see cref="EosStatus.OnHold"/> settlement holds (Draft, Approved or PaymentRequested); null when not held.</summary>
    [Display(Name = "الحالة قبل الحجز")]
    public EosStatus? StatusBeforeHold { get; set; }

    [MaxLength(ReasonMaxLength)]
    [Display(Name = "سبب الحجز")]
    public string? HoldReason { get; set; }

    [Display(Name = "تاريخ الحساب")]
    public DateTime CalculatedAt { get; set; } = DateTime.UtcNow;

    /// <summary>Null when the system calculated it (the separation's party).</summary>
    [Display(Name = "المحتسِب")]
    public Guid? CalculatedBy { get; set; }

    [Display(Name = "معيد الحساب")]
    public Guid? RecalculatedBy { get; set; }

    [Display(Name = "تاريخ إعادة الحساب")]
    public DateTime? RecalculatedAt { get; set; }

    [MaxLength(ReasonMaxLength)]
    [Display(Name = "سبب إعادة الحساب")]
    public string? RecalculationReason { get; set; }

    [Display(Name = "المعتمد")]
    public Guid? ApprovedBy { get; set; }

    [Display(Name = "تاريخ الاعتماد")]
    public DateTime? ApprovedAt { get; set; }

    [Display(Name = "طالب الصرف")]
    public Guid? PaymentRequestedBy { get; set; }

    [Display(Name = "تاريخ طلب الصرف")]
    public DateTime? PaymentRequestedAt { get; set; }

    [Display(Name = "دفعة الصرف")]
    public Guid? PaymentBatchId { get; set; }

    /// <summary>The verified account the payment was requested to (pinned at the request).</summary>
    [Display(Name = "الحساب المصرفي")]
    public Guid? BankAccountId { get; set; }

    [Display(Name = "تاريخ الصرف")]
    public DateTime? PaidAt { get; set; }

    [MaxLength(ReasonMaxLength)]
    [Display(Name = "سبب إعادة الدفعة")]
    public string? PaymentReturnReason { get; set; }

    [Display(Name = "المراجعة")]
    public int Revision { get; set; } = 1;

    /// <summary>The separation's clearance as Payroll last heard it (PLAN-62's event); <c>NotStarted</c> until one arrives.</summary>
    [MaxLength(20)]
    [Display(Name = "براءة الذمة")]
    public string ClearanceStatus { get; set; } = SeparationClearanceState.NotStarted;

    [Display(Name = "المستفيد")]
    public EosPayeeKind PayeeKind { get; set; } = EosPayeeKind.Employee;

    [Display(Name = "نسخة الإطار")]
    public Guid? FrameworkVersionId { get; set; }

    [Display(Name = "القاعدة")]
    public Guid? EosRuleId { get; set; }

    [Display(Name = "لقطة المدخلات")]
    public string? InputsJson { get; set; }

    [MaxLength(HashLength)]
    [Display(Name = "بصمة المدخلات")]
    public string? InputsHash { get; set; }

    /// <summary>A settlement made before PLAN-64 (typed, no inputs' snapshot): marked by the migration, read-only.</summary>
    [Display(Name = "قديمة")]
    public bool IsLegacy { get; set; }

    public ICollection<EndOfServiceSettlementLine> Lines { get; set; } = new List<EndOfServiceSettlementLine>();

    /// <summary>The stage the settlement is at, held or not: its status, or the status its hold keeps.</summary>
    public EosStatus Stage => Status == EosStatus.OnHold ? StatusBeforeHold ?? EosStatus.Draft : Status;

    public bool IsHeld => Status == EosStatus.OnHold;
}
