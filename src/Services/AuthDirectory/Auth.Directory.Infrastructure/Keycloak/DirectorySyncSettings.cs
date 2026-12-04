using Microsoft.Extensions.Configuration;

namespace Auth.Directory.Infrastructure.Keycloak;

/// <summary>
/// PLAN-62: <c>Keycloak:DirectorySync</c>, read where it is used (the configuration can change between two messages in a test host).
/// <list type="bullet">
/// <item><c>Enabled</c>: the service writes to Keycloak.</item>
/// <item><c>Required</c> (D-IDA-5): Production and the prod-like stack. A disabled sync is then a failure — the parties fault, readiness is
/// red. Without it (Development, the lab stack, the E2E job) the parties fall back to the local account with an evidence that says so.</item>
/// <item><c>DefaultRealmRoles</c>: the roles of a hire's new user, each within <c>AllowedDefaultRoles</c> (checked at start-up).</item>
/// <item><c>ReconcileExcludedUsernames</c>: accounts the daily reconciliation never touches (the acceptance stack's intentionally
/// disabled personas).</item>
/// </list>
/// </summary>
public static class DirectorySyncSettings
{
    public const string Section = "Keycloak:DirectorySync";
    public static readonly string[] DefaultAllowedRoles = ["hr-employee"];

    public static bool Enabled(IConfiguration configuration) => configuration.GetValue($"{Section}:Enabled", false);

    public static bool Required(IConfiguration configuration) => configuration.GetValue($"{Section}:Required", false);

    public static string[] DefaultRealmRoles(IConfiguration configuration) =>
        configuration.GetSection($"{Section}:DefaultRealmRoles").Get<string[]>() is { Length: > 0 } roles ? roles : ["hr-employee"];

    public static string[] AllowedDefaultRoles(IConfiguration configuration) =>
        configuration.GetSection($"{Section}:AllowedDefaultRoles").Get<string[]>() is { Length: > 0 } roles ? roles : DefaultAllowedRoles;

    public static IReadOnlySet<string> ReconcileExcludedUsernames(IConfiguration configuration) =>
        new HashSet<string>(
            configuration.GetSection($"{Section}:ReconcileExcludedUsernames").Get<string[]>() ?? [],
            StringComparer.OrdinalIgnoreCase);

    /// <summary>The roles of <c>DefaultRealmRoles</c> that <c>AllowedDefaultRoles</c> does not allow; empty when the settings are valid.</summary>
    public static string[] DisallowedDefaultRoles(IConfiguration configuration)
    {
        var allowed = new HashSet<string>(AllowedDefaultRoles(configuration), StringComparer.OrdinalIgnoreCase);
        return DefaultRealmRoles(configuration).Where(r => !allowed.Contains(r)).ToArray();
    }

    /// <summary>Start-up check (PLAN-62 §2): a default role outside the allowed list stops the service.</summary>
    public static void ValidateDefaultRoles(IConfiguration configuration)
    {
        var refused = DisallowedDefaultRoles(configuration);
        if (refused.Length > 0)
        {
            throw new InvalidOperationException(
                $"{Section}:DefaultRealmRoles holds a role outside {Section}:AllowedDefaultRoles: {string.Join(", ", refused)}. " +
                "A hire's Keycloak user gets hr-employee only (D-IDA-5).");
        }
    }
}
