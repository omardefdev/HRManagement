using Payroll.Domain.Entities;
using Payroll.Domain.Services;
using Payroll.Application.Services.EndOfService;

namespace Payroll.Application.Services;

/// <summary>One choice of the deductions' filter: the word it stands for, its Arabic name, and every stored word it finds.</summary>
public sealed record DeductionTypeChoice(string Value, string NameAr, IReadOnlyList<string> Stored);

/// <summary>
/// PLAN-85 (P-9): the types of a manual deduction: the agency's own types that are not statutory, and «خصم آخر». What is stored is the
/// type's Arabic name — the payslip prints it and a run's hash covers it. The words the system writes for its own deductions are never a
/// person's to enter: the engine treats a row by them.
/// </summary>
public static class DeductionTypeChoices
{
    public const string Other = "خصم آخر";
    public const int NameMaxLength = 100;

    /// <summary>What the system writes, by the names a page prints. The stored words stay what they are.</summary>
    public static readonly IReadOnlyDictionary<string, string> System = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        [EndOfServiceSettlementBuilder.AdvanceRecoveryType] = "استرداد سلفة",
        ["AdvanceFinalRecovery"] = "الاسترداد النهائي للسلفة",
        [CorrectionRecovery.DeductionType] = "استرداد فرق تصحيح",
        [DisciplinaryEffectScheduler.DeductionType] = "حسم انضباطي",
        ["UnpaidLeave"] = "إجازة بلا أجر",
    };

    /// <summary>What a person may choose, whole.</summary>
    public static IReadOnlyList<string> Offered(IEnumerable<DeductionType> types) =>
        [.. types.Where(t => !t.IsStatutory)
            .Select(t => t.NameAr.Trim())
            .Where(name => name.Length is > 0 and <= NameMaxLength && name != Other
                // Neither a word of the system's nor the name a page prints for it: two rows would read alike and be two things.
                && !System.ContainsKey(name) && !System.Values.Contains(name, StringComparer.Ordinal))
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal),
            Other];

    /// <summary>
    /// The filter of the list: the offered types and the system's. A row written before the list existed may hold a type's code: it is found
    /// by its type's name.
    /// </summary>
    public static IReadOnlyList<DeductionTypeChoice> ForFilter(IReadOnlyCollection<DeductionType> types) =>
        [.. Offered(types).Select(name => new DeductionTypeChoice(name, name,
                [name, .. types.Where(t => t.NameAr.Trim() == name && !System.ContainsKey(t.Code)).Select(t => t.Code).Distinct(StringComparer.Ordinal)])),
            .. System.Select(s => new DeductionTypeChoice(s.Key, s.Value, [s.Key]))];

    /// <summary>How a page prints a stored type: the system's by its name, an old code by its type's name, anything else as it was written.</summary>
    public static string NameOf(string? stored, IEnumerable<DeductionType> types) =>
        string.IsNullOrWhiteSpace(stored) ? "—"
        : System.TryGetValue(stored, out var name) ? name
        : types.FirstOrDefault(t => string.Equals(t.Code, stored, StringComparison.OrdinalIgnoreCase))?.NameAr ?? stored;
}
