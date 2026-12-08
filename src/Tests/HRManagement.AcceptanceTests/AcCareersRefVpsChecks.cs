using System.Net;

namespace HRManagement.AcceptanceTests;

/// <summary>
/// FIX-CAREERS-REF on the demo server (<c>VPS_SSH_HOST=hrm-vps</c>), with the AC-OPS-36 helpers. An anonymous visitor takes an
/// antiforgery token from <c>/careers/track</c> and applies to a posting id that does not exist: HR.Core refuses before it writes
/// anything and reports «الإعلان غير متاح للتقديم» through its flash cookie (scoped to <c>/careers</c>). The message on the
/// <c>/careers</c> page the visitor lands on proves the cookie now crosses the gateway, as the candidate's reference number does on
/// the confirmation page; a second visit no longer shows it. A direct visit to <c>/careers/submitted</c> has no number: no empty
/// badge, the page says so, and it promises a message only when HR.Core has a candidate notification provider (read from the
/// container's <c>Notifications__Candidate__Provider</c>: the demo sets the provider there or not at all). No application is created:
/// none holds the visitor's test national id before or after, and every tenant's count is recorded. Evidence holds statuses, paths
/// and cookie names, never a value, and goes under <c>artifacts/fix-careers-ref/vps/</c> (never committed).
/// </summary>
[Trait("Plan", "FIX-CAREERS-REF")]
public partial class AcOps36VpsBootTests
{
    private const string UnavailablePostingMessage = "الإعلان غير متاح للتقديم";
    private const string ReferenceUnavailableMarker = "data-reference-unavailable";
    private const string MessagePromise = "فستصلك رسالة تتضمن الرقم المرجعي";

    [SkippableFact]
    [VpsWrites(VpsWriteKind.AuditOnly, "an anonymous application to a made-up posting, refused before any write", "gateway_audit_db.gateway_audit_entries")]
    public async Task AC_CAREERS_REF_vps_a_portal_refusal_reaches_the_visitor_through_the_gateway_and_nothing_is_written()
    {
        var recorder = new EvidenceRecorder("vps", $"careers-ref-{Guid.NewGuid():N}",
            Path.Combine(AcceptanceHarness.RepoRoot, "artifacts", "fix-careers-ref", "vps"))
        {
            ScenarioKey = "refusal"
        };
        recorder.WriteMetadata(
            "Demo server: an apply to an unknown posting lands on /careers with «الإعلان غير متاح للتقديم» (HR.Core's flash cookie crosses the gateway); /careers/submitted without a number says so; nothing written",
            "an anonymous visitor");
        AcceptanceGate.RequireEnabled(recorder);
        AcceptanceGate.RequireData(recorder, Remote, "خادم العرض غير محدد", "Set VPS_SSH_HOST=hrm-vps: this check runs against the demo server only.");
        var (edgeCode, edge) = Sh($"docker ps -q --filter label=com.docker.compose.project={Project} --filter label=com.docker.compose.service=edge");
        AcceptanceGate.RequireData(recorder, edgeCode == 0 && edge.Trim().Length > 0, "الخادم الواحد غير منشور", "The demo server's project hrm is not running.");

        // Superuser psql (row security does not hide rows from it). The visitor's own rows (by the test national id's hash) must stay
        // none; every tenant's count is recorded too (a real visitor may apply on the demo meanwhile).
        const string visitorNationalId = "00000000000";
        var visitorHash = HRManagement.SharedKernel.PiiMask.Sha256Hex(visitorNationalId);
        long Count(string where) => long.Parse(Sql("hr_core_db", $"select count(*) from \"CitizenApplications\"{where}").Single(), System.Globalization.CultureInfo.InvariantCulture);
        long CitizenApplications() => Count(string.Empty);
        long VisitorApplications() => Count($" where \"NationalIdHash\"='{visitorHash}'");
        var provider = Sh($"docker exec {ContainerOf("hr-core-web")} printenv Notifications__Candidate__Provider").Output.Trim();
        var promised = HRManagement.ServiceDefaults.Notifications.CandidateNotificationOptions.ParseProvider(provider)
            != HRManagement.ServiceDefaults.Notifications.CandidateNotificationProvider.None;
        var before = CitizenApplications();
        Assert.Equal(0, VisitorApplications());

        var cookies = new CookieContainer();
        using var client = NewClient(cookies);
        var token = await TokenAsync(client, "/careers/track");
        using var posted = await client.PostAsync($"https://{AppDomain}/careers/apply", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["PublicJobPostingId"] = Guid.NewGuid().ToString("D"),
            ["FullName"] = "زائر",
            ["NationalId"] = visitorNationalId,
            ["PrivacyConsent"] = "true",
            ["Website"] = string.Empty,
            ["__RequestVerificationToken"] = token
        }));
        var location = posted.Headers.Location?.OriginalString ?? string.Empty;
        var flash = posted.Headers.TryGetValues("Set-Cookie", out var setCookies)
            ? setCookies.FirstOrDefault(c => c.StartsWith(HRManagement.ServiceDefaults.GatewayUpstreamCookieForwarding.TempDataCookieName + "=", StringComparison.Ordinal))
            : null;
        Assert.Equal(HttpStatusCode.Redirect, posted.StatusCode);
        Assert.NotNull(flash);
        Assert.Contains("path=/careers", flash, StringComparison.OrdinalIgnoreCase);
        var landingUri = new Uri(new Uri($"https://{AppDomain}"), location);
        Assert.StartsWith("/careers", landingUri.AbsolutePath, StringComparison.Ordinal);

        using var landing = await client.GetAsync(landingUri);
        var landingHtml = WebUtility.HtmlDecode(await landing.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.OK, landing.StatusCode);
        Assert.Contains(UnavailablePostingMessage, landingHtml, StringComparison.Ordinal);
        // Read once: the landing ended the flash cookie, so the next visit shows no refusal.
        using var again = await client.GetAsync($"https://{AppDomain}/careers");
        var againHtml = WebUtility.HtmlDecode(await again.Content.ReadAsStringAsync());
        Assert.DoesNotContain(UnavailablePostingMessage, againHtml, StringComparison.Ordinal);

        using var confirmation = await client.GetAsync($"https://{AppDomain}/careers/submitted");
        var confirmationHtml = WebUtility.HtmlDecode(await confirmation.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.OK, confirmation.StatusCode);
        Assert.Contains(ReferenceUnavailableMarker, confirmationHtml, StringComparison.Ordinal);
        Assert.DoesNotContain("class=\"careers-badge\"", confirmationHtml, StringComparison.Ordinal);
        Assert.Equal(promised, confirmationHtml.Contains(MessagePromise, StringComparison.Ordinal));

        var after = CitizenApplications();
        Assert.Equal(0, VisitorApplications());
        var observed = new
        {
            apply = new { status = (int)posted.StatusCode, location = landingUri.AbsolutePath, flashCookie = "set, path=/careers" },
            landing = new
            {
                status = (int)landing.StatusCode,
                refusalShown = landingHtml.Contains(UnavailablePostingMessage, StringComparison.Ordinal),
                shownAgainOnTheNextVisit = againHtml.Contains(UnavailablePostingMessage, StringComparison.Ordinal)
            },
            confirmationWithoutNumber = new
            {
                status = (int)confirmation.StatusCode,
                emptyBadge = confirmationHtml.Contains("class=\"careers-badge\"", StringComparison.Ordinal),
                saysSo = confirmationHtml.Contains(ReferenceUnavailableMarker, StringComparison.Ordinal),
                messagePromised = promised
            },
            candidateNotificationProvider = provider.Length == 0 ? "None (not set)" : provider,
            citizenApplications = new { before, after, visitor = VisitorApplications() }
        };
        recorder.WriteAfter(observed);
        recorder.WriteDbChecks(new { citizenApplications = new { before, after, visitor = VisitorApplications() } });
        recorder.WriteResult("Pass");
    }
}
