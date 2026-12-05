using Payroll.Domain.Constants;
using Payroll.Domain.Entities;
using Payroll.Domain.Enums;

namespace Payroll.Domain.Services.EndOfService;

/// <summary>
/// PLAN-64 (§2, P-5): the interim end-of-service rules the owner accepted on 2026-10-31 (D-SEP-2, D-PAY-7, D-SEP-3, the tax default).
/// They are the packs' rules (<c>docs/syr/payroll-framework-packs/law50-interim.json</c> and <c>law53-interim.json</c>), given here to the
/// seed's legacy (v1) versions of a fresh installation; the migration <c>SEP064_SettlementGovernance</c> gives the same values to an
/// installation's existing v1 versions. A parity test holds the three equal. Every rule is <c>Interim</c> and cites its STR-002 exception.
/// <list type="bullet">
/// <item><c>law50</c>, <c>special_banking</c>, <c>special_judiciary</c> (in the law50 pack; each regime carries a pension,
/// <c>covers_pension</c>): no gratuity; the last days' pay and the leave payout with no cap (the badge «بانتظار التصديق»).</item>
/// <item><c>law53</c>: a tiered gratuity, 0.5 of a month a year up to five years and 1.0 after; the last days and the leave payout.</item>
/// <item><c>Death</c> of every regime: the same, paid to the estate (held until the heirs are known).</item>
/// </list>
/// </summary>
public static class EosInterimRules
{
    public const string Law50ExceptionId = "EX-STR2-LAW50-UNCERTIFIED";
    public const string Law53ExceptionId = "EX-STR2-LAW53-UNCERTIFIED";
    public const string LegalSourceId = LegalDecisionIds.EosFormula;
    public const int LeaveDailyDivisor = 30;
    public const string DeathType = "Death";

    public const string PensionArticle = "D-SEP-2 (2026-10-31): نظام يستحق معاشاً — بلا مكافأة؛ راتب الأيام الأخيرة وبدل الإجازات";
    public const string TieredArticle = "D-PAY-7 (2026-10-31): مكافأة متدرجة 0.5 شهر عن كل سنة حتى 5 سنوات ثم 1.0؛ راتب الأيام الأخيرة وبدل الإجازات";
    public const string EstateSuffix = " — تُصرف للتركة بعد حصر الإرث";

    /// <summary>The service regimes whose rules ride in a payroll regime's pack: the special regimes map to no payroll regime and are read
    /// under the law-50 version (the payroll's default regime), named so in the settlement's inputs.</summary>
    public static IReadOnlyList<string> ServiceRegimesOf(string payrollRegimeCode) => payrollRegimeCode switch
    {
        LegalRegimeCodes.Law50_2004 => ["law50", "special_banking", "special_judiciary"],
        LegalRegimeCodes.Law53_2021 => ["law53"],
        _ => []
    };

    /// <summary>The interim rules of a payroll regime's version (none for a regime the packs do not cover).</summary>
    public static IReadOnlyList<EosRule> For(string payrollRegimeCode)
    {
        var rules = new List<EosRule>();
        var order = 0;
        foreach (var regime in ServiceRegimesOf(payrollRegimeCode))
        {
            var tiered = regime == "law53";
            var exception = tiered ? Law53ExceptionId : Law50ExceptionId;
            rules.Add(Rule(regime, EosRule.AnyType, tiered, EosPayeeKind.Employee, exception, order++));
            rules.Add(Rule(regime, DeathType, tiered, EosPayeeKind.Estate, exception, order++));
        }

        return rules;
    }

    private static EosRule Rule(string regime, string type, bool tiered, EosPayeeKind payee, string exception, int order) => new()
    {
        RegimeCode = regime,
        SeparationTypeCode = type,
        GratuityMode = tiered ? EosGratuityMode.Tiered : EosGratuityMode.None,
        GratuityTiersJson = tiered ? EosGratuityTiers.Serialize([new EosGratuityTier(5m, 0.5m), new EosGratuityTier(null, 1.0m)]) : "[]",
        GratuityBase = EosGratuityBase.BaseSalary,
        LeavePayout = true,
        LeavePayoutMaxDays = null,
        LeaveDailyDivisor = LeaveDailyDivisor,
        FinalPay = true,
        TaxTreatment = EosTaxTreatment.Exempt,
        PayeeKind = payee,
        LegalSourceId = LegalSourceId,
        Article = (tiered ? TieredArticle : PensionArticle) + (payee == EosPayeeKind.Estate ? EstateSuffix : ""),
        LegalStatus = PayrollLegalValueStatus.Interim,
        InterimExceptionId = exception,
        SortOrder = order
    };
}
