using System.Text.Json;

namespace Compliance.Infrastructure.Legal;

/// <summary>One source of the SYR-001 legislation register as Compliance reads it: its id, its status and its certified text's hash.</summary>
public sealed record LegislationSourceEntry(string LegalSourceId, string Status, string? CertifiedTextHash, string TitleAr)
{
    public bool IsActive => string.Equals(Status, "active", StringComparison.OrdinalIgnoreCase);
}

/// <summary>
/// PLAN-76 (P-5): the SYR-001 legislation register as HR.Core seeds it (<c>docs/syr/legislation-register.json</c>, shipped with this service as
/// <c>seed-packs/syr001-legislation-v1/register.json</c>), read once at start. HR.Core's table is seeded from the same file and nothing else
/// writes a source's <c>certifiedTextHash</c>, so the file is the register's answer; no legal value is copied into code.
/// </summary>
public interface ILegislationRegister
{
    LegislationSourceEntry? Find(string? legalSourceId);

    /// <summary>PLAN-85 (P-7): the sources in force, by title: what a sanction's form offers and accepts.</summary>
    IReadOnlyList<LegislationSourceEntry> Active();
}

public sealed class LegislationRegisterPack : ILegislationRegister
{
    public const string ContentRelativePath = "seed-packs/syr001-legislation-v1/register.json";

    private readonly IReadOnlyDictionary<string, LegislationSourceEntry> _sources;

    public LegislationRegisterPack(IReadOnlyDictionary<string, LegislationSourceEntry> sources) => _sources = sources;

    public LegislationSourceEntry? Find(string? legalSourceId) =>
        !string.IsNullOrWhiteSpace(legalSourceId) && _sources.TryGetValue(legalSourceId.Trim(), out var entry) ? entry : null;

    public IReadOnlyList<LegislationSourceEntry> Active() =>
        [.. _sources.Values.Where(s => s.IsActive).OrderBy(s => s.TitleAr, StringComparer.Ordinal)];

    /// <summary>The shipped copy, else (in a source tree: tests, development) the repository's file found walking up; none → an error at start.</summary>
    public static LegislationRegisterPack Load(string? baseDirectory = null)
    {
        var start = baseDirectory ?? AppContext.BaseDirectory;
        foreach (var path in Candidates(start))
        {
            if (File.Exists(path))
                return Parse(File.ReadAllText(path));
        }

        throw new FileNotFoundException("SYR-001 legislation register not found (seed-packs/syr001-legislation-v1/register.json).", ContentRelativePath);
    }

    public static LegislationRegisterPack Parse(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var sources = new Dictionary<string, LegislationSourceEntry>(StringComparer.Ordinal);
        if (doc.RootElement.TryGetProperty("register", out var register) && register.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in register.EnumerateArray())
            {
                var id = Text(item, "legalSourceId");
                if (string.IsNullOrWhiteSpace(id))
                    continue;
                sources[id.Trim()] = new LegislationSourceEntry(id.Trim(), Text(item, "status") ?? "", Text(item, "certifiedTextHash"), Text(item, "titleAr") ?? id);
            }
        }

        return new LegislationRegisterPack(sources);
    }

    private static string? Text(JsonElement item, string name) =>
        item.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static IEnumerable<string> Candidates(string start)
    {
        yield return Path.Combine(start, "seed-packs", "syr001-legislation-v1", "register.json");
        var dir = start;
        for (var i = 0; i < 8; i++)
        {
            yield return Path.Combine(dir, "docs", "syr", "legislation-register.json");
            var parent = Directory.GetParent(dir);
            if (parent is null)
                break;
            dir = parent.FullName;
        }
    }
}
