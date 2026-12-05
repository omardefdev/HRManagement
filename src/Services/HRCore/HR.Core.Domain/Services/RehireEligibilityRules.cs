using HR.Core.Domain.Enums;

namespace HR.Core.Domain.Services;

/// <summary>
/// PLAN-63 (§4, D-SEP-7): a completed separation's type gives the leaver's rehire eligibility. Resignation, retirement, end of contract
/// and a medical end: eligible. Termination, a judicial or a disciplinary end: a review (a reason, and an <c>hr-management-approver</c> who
/// is not the hirer). Death: never. <c>Separation:Rehire:EligibilityByType</c> may change a type's value; an unknown type needs a review.
/// </summary>
public static class RehireEligibilityRules
{
    public const string SettingsSection = "Separation:Rehire:EligibilityByType";

    public static IReadOnlyDictionary<string, RehireEligibility> Defaults { get; } =
        new Dictionary<string, RehireEligibility>(StringComparer.OrdinalIgnoreCase)
        {
            ["Resignation"] = RehireEligibility.Eligible,
            ["Retirement"] = RehireEligibility.Eligible,
            ["EndOfContract"] = RehireEligibility.Eligible,
            ["Medical"] = RehireEligibility.Eligible,
            ["Termination"] = RehireEligibility.RequiresReview,
            ["Judicial"] = RehireEligibility.RequiresReview,
            ["Disciplinary"] = RehireEligibility.RequiresReview,
            ["Death"] = RehireEligibility.Ineligible
        };

    /// <summary>The eligibility of <paramref name="separationType"/>: the setting's value, else the default, else a review.</summary>
    public static RehireEligibility For(string? separationType, IReadOnlyDictionary<string, string>? configured = null)
    {
        var type = separationType?.Trim() ?? string.Empty;
        if (configured is not null
            && configured.FirstOrDefault(kv => string.Equals(kv.Key, type, StringComparison.OrdinalIgnoreCase)) is { Value: { } value }
            && Enum.TryParse<RehireEligibility>(value, ignoreCase: true, out var set))
            return set;
        // Death is never set otherwise (its status is Deceased, which no rehire leaves).
        return Defaults.TryGetValue(type, out var known) ? known : RehireEligibility.RequiresReview;
    }
}
