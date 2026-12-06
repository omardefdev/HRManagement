using Payroll.Domain.Entities;

namespace Payroll.Domain.Services.EndOfService;

/// <summary>PLAN-64 (§2): a type's own rule wins over the regime's <c>*</c>; none is none.</summary>
public static class EosRuleResolver
{
    public static EosRule? Resolve(IEnumerable<EosRule> rules, string serviceRegime, string separationType)
    {
        var ofRegime = rules.Where(r => string.Equals(r.RegimeCode, serviceRegime, StringComparison.Ordinal)).ToList();
        return ofRegime.FirstOrDefault(r => string.Equals(r.SeparationTypeCode, separationType, StringComparison.OrdinalIgnoreCase))
               ?? ofRegime.FirstOrDefault(r => r.IsWildcard);
    }
}
