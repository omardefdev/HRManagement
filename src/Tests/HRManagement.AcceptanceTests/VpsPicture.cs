namespace HRManagement.AcceptanceTests;

/// <summary>
/// PLAN-68 (§6, D-68-6, P-9): the stored values the server checks compare with (<c>PAY059_VPS_*</c>, <c>SEP060_VPS_*</c> and the
/// others), taken by one tool, <c>scripts/vps/refresh-picture.ps1 -Baseline -DeployTag</c>, before the deploy (a picture taken after it
/// would compare the server with itself); never filled by hand. A variable set in the environment still wins; otherwise the value comes from the tool's file
/// (<c>VPS_PICTURE_FILE</c>, by default <c>artifacts/vps/picture.env</c>: <c>KEY=VALUE</c> lines, git-ignored).
/// </summary>
public static class VpsPicture
{
    public const string FileVariable = "VPS_PICTURE_FILE";

    public static string DefaultFile => Path.Combine(AcceptanceHarness.RepoRoot, "artifacts", "vps", "picture.env");

    private static readonly Lazy<IReadOnlyDictionary<string, string>> FromFile = new(Read);

    /// <summary>The environment's value of <paramref name="name"/>, or the picture file's, or null.</summary>
    public static string? Value(string name) =>
        Environment.GetEnvironmentVariable(name) is { Length: > 0 } set
            ? set
            : FromFile.Value.TryGetValue(name, out var stored) && stored.Length > 0 ? stored : null;

    public static IReadOnlyDictionary<string, string> Parse(IEnumerable<string> lines)
    {
        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var line in lines)
        {
            var trimmed = line.Trim();
            if (trimmed.Length == 0 || trimmed.StartsWith('#'))
                continue;
            var at = trimmed.IndexOf('=', StringComparison.Ordinal);
            if (at <= 0)
                continue;
            values[trimmed[..at].Trim()] = trimmed[(at + 1)..];
        }
        return values;
    }

    private static IReadOnlyDictionary<string, string> Read()
    {
        var path = Environment.GetEnvironmentVariable(FileVariable) is { Length: > 0 } set ? set : DefaultFile;
        return File.Exists(path) ? Parse(File.ReadAllLines(path)) : new Dictionary<string, string>();
    }
}
