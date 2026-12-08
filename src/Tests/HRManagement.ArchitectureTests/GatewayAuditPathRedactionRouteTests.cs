using System.Text.RegularExpressions;
using HRManagement.ServiceDefaults;

namespace HRManagement.ArchitectureTests;

/// <summary>
/// PLAN-68 (§3, D-68-3, P-6): the general test over the route table. Every route of every service (and of the gateway) whose template
/// holds a segment that reads as a secret — a <c>{token}</c>, a <c>{code}</c> and their kin — is either under a prefix the gateway and
/// the logs redact (<see cref="PathSegmentRedactor.DefaultPrefixes"/>), or a named exception here with its reason: a value that grants
/// nothing by itself. A new route with such a segment fails until it is classified.
/// </summary>
public sealed class GatewayAuditPathRedactionRouteTests
{
    private static readonly Regex Parameter = new(@"\{(?<name>[A-Za-z_][A-Za-z0-9_]*)(?::[^}]*)?\??\}", RegexOptions.Compiled);

    private static readonly string[] SecretLike = ["token", "code", "secret", "signature", "otp", "key", "hash", "nonce"];

    /// <summary>Routes with such a segment whose value grants nothing by itself: "service: template" and the reason.</summary>
    public static readonly IReadOnlyDictionary<string, string> NamedExceptions = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["hr-core: api/lookup/reference-data/{kind}/{code}"] =
            "A reference-data catalog code (a gazetted or seeded code list); public within the tenant, it opens nothing.",
        ["hr-core: api/internal/dsar-subjects/candidates/by-hash/{hash}"] =
            "The SHA-256 of a national number, read by Compliance directly under the service policy DsarSubjectRead; an internal route " +
            "the gateway never forwards for a user, and a hash that admits to nothing.",
        ["payroll: api/internal/pay-grades/{gradeCode}"] =
            "A pay grade's code, read by HR.Core directly under a service policy; it opens nothing.",
        ["gateway: Home/ErrorStatus/{code:int}"] =
            "An HTTP status code for the gateway's error page.",
    };

    private static bool IsSecretLike(string name) =>
        SecretLike.Any(s => name.Equals(s, StringComparison.OrdinalIgnoreCase) || name.EndsWith(s, StringComparison.OrdinalIgnoreCase));

    private static IEnumerable<(string Key, string Template)> SecretRoutes() =>
        ActionCatalog.Actions
            .SelectMany(a => a.RouteTemplates.Select(t => (a.Service, Template: t.TrimStart('~', '/'))))
            .Where(r => Parameter.Matches(r.Template).Any(m => IsSecretLike(m.Groups["name"].Value)))
            .Select(r => ($"{r.Service}: {r.Template}", r.Template))
            .Distinct();

    /// <summary>Under a redacted prefix: the template up to its first secret-like segment is a prefix the redactor covers.</summary>
    private static bool UnderRedactedPrefix(string template)
    {
        var first = Parameter.Matches(template).First(m => IsSecretLike(m.Groups["name"].Value));
        var before = "/" + template[..first.Index];
        return PathSegmentRedactor.DefaultPrefixes.Any(p => string.Equals(before, p, StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Every_route_with_a_secret_segment_is_redacted_or_a_named_exception()
    {
        var routes = SecretRoutes().ToList();
        Assert.NotEmpty(routes);
        var unclassified = routes
            .Where(r => !UnderRedactedPrefix(r.Template) && !NamedExceptions.ContainsKey(r.Key))
            .Select(r => r.Key)
            .ToList();
        Assert.True(unclassified.Count == 0,
            "A route carries a segment that reads as a secret and is neither under a redacted prefix (GatewayAudit:RedactedPathSegments) " +
            "nor a named exception with its reason:\n" + string.Join('\n', unclassified));
    }

    [Fact]
    public void The_file_link_is_under_the_redacted_prefix_and_every_exception_still_exists()
    {
        var routes = SecretRoutes().ToList();
        Assert.Contains(routes, r => r.Key == "file-storage: api/files/links/{token}" && UnderRedactedPrefix(r.Template));
        foreach (var exception in NamedExceptions)
        {
            Assert.False(string.IsNullOrWhiteSpace(exception.Value));
            Assert.Contains(routes, r => r.Key == exception.Key);
        }
    }

    [Fact]
    public void A_planted_route_with_a_token_fails_until_it_is_classified()
    {
        const string planted = "api/portal/invites/{inviteToken}";
        Assert.Matches(Parameter, planted);
        Assert.True(IsSecretLike("inviteToken"));
        Assert.False(UnderRedactedPrefix(planted));
        Assert.DoesNotContain("hr-core: " + planted, NamedExceptions.Keys);
    }
}
