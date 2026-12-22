using System.Text.Json;
using System.Text.Json.Serialization;

namespace HRManagement.SharedKernel.Legal;

/// <summary>
/// PLAN-76 (P-4, P-5): the service regimes of the SYR-003 pack (<c>regimes[]</c>): each regime's id and Arabic name. Compliance keeps one
/// catalogue of sanctions per agency and regime of this list, and seeds its lab catalogue for each of them. Read from
/// <see cref="ServiceRegimePack"/>, as the other readers are.
/// </summary>
public static class ServiceRegimeListRules
{
    public sealed record RegimeEntry(string LegalRegimeId, string NameAr);

    private sealed class RegimesPack
    {
        [JsonPropertyName("regimes")]
        public List<RegimeDto> Regimes { get; set; } = [];
    }

    private sealed class RegimeDto
    {
        [JsonPropertyName("legal_regime_id")]
        public string LegalRegimeId { get; set; } = "";

        [JsonPropertyName("name")]
        public string Name { get; set; } = "";
    }

    private static readonly Lazy<IReadOnlyList<RegimeEntry>> All = new(() => Parse(ServiceRegimePack.CurrentJson));

    /// <summary>Every regime of the pack, in its order; empty when there is no pack (the readiness check fails then).</summary>
    public static IReadOnlyList<RegimeEntry> Regimes() => All.Value;

    public static bool IsKnown(string? regimeId) =>
        !string.IsNullOrWhiteSpace(regimeId) && All.Value.Any(r => string.Equals(r.LegalRegimeId, regimeId, StringComparison.Ordinal));

    public static string NameOf(string? regimeId) =>
        All.Value.FirstOrDefault(r => string.Equals(r.LegalRegimeId, regimeId, StringComparison.Ordinal))?.NameAr ?? regimeId ?? "—";

    internal static IReadOnlyList<RegimeEntry> Parse(string? json)
    {
        if (json is null)
            return [];
        var pack = JsonSerializer.Deserialize<RegimesPack>(json, new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
        return pack?.Regimes
                   .Where(r => !string.IsNullOrWhiteSpace(r.LegalRegimeId))
                   .Select(r => new RegimeEntry(r.LegalRegimeId.Trim(), string.IsNullOrWhiteSpace(r.Name) ? r.LegalRegimeId.Trim() : r.Name.Trim()))
                   .ToList()
               ?? [];
    }
}
