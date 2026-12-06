using Payroll.Domain.Entities;

namespace Payroll.Web.ViewModels;

/// <summary>
/// PLAN-64 (§3): how the settlement page names what it stores as codes — the separation's type (HR.Contracts' names), the clearance's
/// status, and the legal references a reader looks up (a law's or an STR-002 exception's number, like a decree's), or a dash.
/// </summary>
public static class EosSettlementDisplay
{
    private static readonly IReadOnlyDictionary<string, string> SeparationTypes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        ["Resignation"] = "استقالة",
        ["Termination"] = "إنهاء",
        ["EndOfContract"] = "انتهاء عقد",
        ["Retirement"] = "تقاعد",
        ["Medical"] = "طبية",
        ["Judicial"] = "قضائية",
        ["Disciplinary"] = "تأديبية",
        ["Death"] = "وفاة",
        [EosRule.AnyType] = "كل الأنواع",
    };

    public static string SeparationType(string? code) =>
        string.IsNullOrWhiteSpace(code) ? "—" : SeparationTypes.TryGetValue(code.Trim(), out var name) ? name : code.Trim();

    public static string Clearance(string? status) => status switch
    {
        SeparationClearanceState.Closed => "مغلقة",
        SeparationClearanceState.Open => "مفتوحة",
        _ => "لم تبدأ"
    };

    public static string Citation(string? reference) => string.IsNullOrWhiteSpace(reference) ? "—" : reference.Trim();
}
