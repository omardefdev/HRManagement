using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace HRManagement.AcceptanceTests;

/// <summary>
/// AC-07: onboarding an agency from its manifest is idempotent: the first apply makes the tenant and its org tree, the second changes
/// nothing. PLAN-65: a pack and an agency unique to each run (the example manifest, renamed in memory), and the tree, the tenant and
/// the recorded application counted in hr_core_db, never taken from the file.
/// </summary>
[RequiredAcceptance]
[Trait("Plan", "65")]
[Trait("Wave", "1")]
public class Ac07AgencyOnboardingTests
{
    private const string Ac = "AC-07";
    private const string ApplyUrl = "api/hr-core/api/onboarding/agencies/apply";

    [SkippableFact]
    public async Task Apply_twice_is_idempotent_with_org_tree()
    {
        AcceptanceEnv.RequireEnabled();
        var persona = AcceptanceHarness.RequirePersona("platform-admin");
        var (_, correlationId) = await AcceptanceHarness.LoginAsync(persona);
        var recorder = new EvidenceRecorder(Ac, correlationId) { ScenarioKey = "07" };
        recorder.WriteMetadata("AC-07 agency onboarding: a dry run, a first apply that makes the tenant and its tree, a second that changes nothing", persona.Id);

        var manifestPath = Path.Combine(AcceptanceHarness.RepoRoot, "seed-packs", "examples", "agency-acceptance-test.json");
        Assert.True(File.Exists(manifestPath));
        var manifest = JsonNode.Parse(await File.ReadAllTextAsync(manifestPath))!.AsObject();
        var suffix = V1Evidence.RunTag("x")[2..];
        var agencyId = $"agency-ac07-{suffix}";
        var packId = $"onb-ac07-{suffix}-v1";
        manifest["agencyId"] = agencyId;
        manifest["packId"] = packId;
        manifest["releaseDigest"] = $"sha256:{packId}";
        manifest["rollbackRef"] = $"rollback/{packId}";
        var body = manifest.ToJsonString();
        var tenantCode = agencyId.ToUpperInvariant();
        recorder.WriteScenarioSteps($"""
            Persona platform-admin. The example manifest (seed-packs/examples/agency-acceptance-test.json) renamed for this run:
            agency {agencyId}, pack {packId}.
            1. POST {ApplyUrl}?dryRun=true -> 200, and hr_core_db holds no tenant {tenantCode}.
            2. POST {ApplyUrl} -> 200, alreadyApplied false: hr_core_db holds the tenant, one recorded application of the pack, and its org units.
            3. POST {ApplyUrl} again -> 200, alreadyApplied true: the same tenant, still one application and the same units (no duplicate).
            """);

        using var http = await AcceptanceHarness.CreateAuthorizedClientAsync(persona, correlationId);

        var (dryStatus, dryBody) = await PostAsync(http, recorder, "apply-dry-run", $"{ApplyUrl}?dryRun=true", body);
        var tenantsAfterDryRun = await V1Evidence.CountAsync(V1Evidence.CoreDb, $"SELECT count(*) FROM \"Tenants\" WHERE \"Code\"='{tenantCode}';");

        var (firstStatus, firstBody) = await PostAsync(http, recorder, "apply-1", ApplyUrl, body);
        Assert.Equal(HttpStatusCode.OK, firstStatus);
        using var first = JsonDocument.Parse(firstBody);
        var tenantId = first.RootElement.GetProperty("tenantId").GetString()!;
        var afterFirst = await CountsAsync(tenantCode, tenantId, packId);

        var (secondStatus, secondBody) = await PostAsync(http, recorder, "apply-2", ApplyUrl, body);
        Assert.Equal(HttpStatusCode.OK, secondStatus);
        using var second = JsonDocument.Parse(secondBody);
        var afterSecond = await CountsAsync(tenantCode, tenantId, packId);
        var manifestUnits = manifest["orgStructure"]!["units"]!.AsArray().Count;

        recorder.WriteAfter(new
        {
            dryRun = (int)dryStatus,
            firstAlreadyApplied = first.RootElement.GetProperty("alreadyApplied").GetBoolean(),
            secondAlreadyApplied = second.RootElement.GetProperty("alreadyApplied").GetBoolean(),
            secondSteps = second.RootElement.GetProperty("steps").EnumerateArray().Select(x => x.GetString()).ToArray(),
            tenantId,
            secondTenantId = second.RootElement.GetProperty("tenantId").GetString()
        });
        recorder.WriteScenarioDbChecks(new { source = "hr_core_db (Tenants, OrgUnits, SeedPackApplications)", tenantsAfterDryRun, afterFirst, afterSecond, manifestUnits });

        Assert.Equal(HttpStatusCode.OK, dryStatus);
        Assert.Equal(0, tenantsAfterDryRun);
        Assert.False(first.RootElement.GetProperty("alreadyApplied").GetBoolean());
        Assert.True(second.RootElement.GetProperty("alreadyApplied").GetBoolean());
        Assert.Equal(tenantId, second.RootElement.GetProperty("tenantId").GetString());
        Assert.Equal(1, afterFirst.Tenants);
        Assert.Equal(1, afterFirst.Applications);
        Assert.Equal(manifestUnits, afterFirst.OrgUnits);
        Assert.Equal(afterFirst, afterSecond);
        using (var dry = JsonDocument.Parse(dryBody))
            Assert.True(dry.RootElement.GetProperty("dryRun").GetBoolean());
        recorder.WriteResult("Pass");
    }

    private sealed record Counts(long Tenants, long Applications, long OrgUnits);

    private static async Task<Counts> CountsAsync(string tenantCode, string tenantId, string packId) => new(
        await V1Evidence.CountAsync(V1Evidence.CoreDb, $"SELECT count(*) FROM \"Tenants\" WHERE \"Code\"='{tenantCode}';"),
        await V1Evidence.CountAsync(V1Evidence.CoreDb, $"SELECT count(*) FROM \"SeedPackApplications\" WHERE \"TenantId\"='{tenantId}' AND \"PackId\"='{packId}';"),
        await V1Evidence.CountAsync(V1Evidence.CoreDb, $"SELECT count(*) FROM \"OrgUnits\" WHERE \"TenantId\"='{tenantId}';"));

    private static async Task<(HttpStatusCode Status, string Body)> PostAsync(HttpClient http, EvidenceRecorder recorder, string step, string url, string json)
    {
        using var content = new StringContent(json, System.Text.Encoding.UTF8, "application/json");
        var response = await http.PostAsync(url, content);
        var text = await response.Content.ReadAsStringAsync();
        object? evidence;
        try { evidence = JsonSerializer.Deserialize<object>(text); }
        catch (JsonException) { evidence = text; }
        recorder.CaptureHttp(step, "POST", "/" + url, (int)response.StatusCode, evidence);
        return (response.StatusCode, text);
    }
}
