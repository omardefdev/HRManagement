using System.ComponentModel.DataAnnotations;

namespace Payroll.Domain.Enums;

/// <summary>PLAN-64 (§2): whether a rule grants an end-of-service gratuity, and how.</summary>
public enum EosGratuityMode
{
    [Display(Name = "بلا مكافأة")]
    None = 0,
    [Display(Name = "مكافأة متدرجة")]
    Tiered = 1
}

/// <summary>PLAN-64 (§2): the monthly amount a gratuity tier multiplies.</summary>
public enum EosGratuityBase
{
    [Display(Name = "الراتب الأساسي")]
    BaseSalary = 0,
    [Display(Name = "الأساسي مع البدلات الثابتة")]
    BasePlusFixedAllowances = 1
}

/// <summary>PLAN-64 (§2, the owner's default: interim <c>Exempt</c>): the settlement's tax treatment.</summary>
public enum EosTaxTreatment
{
    [Display(Name = "معفاة")]
    Exempt = 0,
    [Display(Name = "خاضعة للضريبة")]
    Taxable = 1
}

/// <summary>PLAN-64 (§4): who the settlement is paid to. An estate's settlement is held until the heirs are known (wave 2).</summary>
public enum EosPayeeKind
{
    [Display(Name = "الموظف")]
    Employee = 0,
    [Display(Name = "التركة")]
    Estate = 1
}

/// <summary>PLAN-64 (§2): one component of a settlement, each its own explained line.</summary>
public enum EosLineKind
{
    [Display(Name = "راتب الأيام الأخيرة")]
    FinalPay = 0,
    [Display(Name = "بدل الإجازات")]
    LeavePayout = 1,
    [Display(Name = "مكافأة نهاية الخدمة")]
    Gratuity = 2,
    [Display(Name = "استرداد ما دُفع بعد النفاذ")]
    OverpaymentRecovery = 3,
    [Display(Name = "استرداد السلف")]
    AdvanceRecovery = 4,
    [Display(Name = "الضريبة")]
    Tax = 5,
    [Display(Name = "بنود براءة الذمة (معلوماتي)")]
    AssetLiabilityInfo = 6
}

/// <summary>PLAN-64 (§2): a receivable on the employee when the settlement's debt exceeds its entitlement. Recorded only (its collection is
/// wave 2's); a cancelled separation's compensation cancels it.</summary>
public enum EmployeeReceivableStatus
{
    [Display(Name = "قائمة")]
    Open = 0,
    [Display(Name = "ملغاة")]
    Cancelled = 1
}
