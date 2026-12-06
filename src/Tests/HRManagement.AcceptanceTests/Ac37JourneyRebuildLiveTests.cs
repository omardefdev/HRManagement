using System.Net;
using System.Text.Json;

namespace HRManagement.AcceptanceTests;

/// <summary>
/// AC-37: the platform administrator rebuilds the journey of a correlation id from the audit: the branch manager's scoped lookup is
/// in it with its answer. PLAN-65: the lookup's 200 asserted, its audit row read from gateway_audit_db by the correlation id, and that
/// row found in the journey by its id, path and status (no 404 gate hiding the audit queue's delay).
/// </summary>
[RequiredAcceptance]
[Trait("Plan", "65")]
[Trait("Wave", "1")]
public class Ac37JourneyRebuildLiveTests
{
    private const string Ac = "AC-37";
    private const string LookupPath = "/api/hr-core/api/lookup/employees";

    [SkippableFact]
    public async Task Platform_admin_rebuilds_journey_after_scoped_lookup()
    {
        AcceptanceEnv.RequireEnabled();
        var admin = AcceptanceHarness.RequirePersona("platform-admin");
        var br1 = AcceptanceHarness.RequirePersona("br1-mgr");
        var correlationId = Guid.NewGuid().ToString("D");
        var recorder = new EvidenceRecorder(Ac, correlationId) { ScenarioKey = "37" };
        recorder.WriteMetadata("AC-37 journey rebuild: br1-mgr's scoped lookup is in the rebuilt journey with its answer", admin.Id);
        recorder.WriteScenarioSteps("""
            1. br1-mgr's lookup of employees with a correlation id new for this run -> 200.
            2. gateway_audit_db.gateway_audit_entries: the row of that request (correlation id, path) once the audit queue wrote it.
            3. platform-admin: GET /api/platform/audit/journey/{correlationId} -> 200; its httpEvents hold that row by its id, with the
               lookup's path and status 200, and the journey names br1-mgr's tenant and scope.
            """);

        using var br1Http = await AcceptanceHarness.CreateAuthorizedClientAsync(br1, correlationId);
        var lookup = await br1Http.GetAsync("api/hr-core/api/lookup/employees?q=ACC&page=1&pageSize=5");
        recorder.CaptureHttp("br1-lookup", "GET", LookupPath, (int)lookup.StatusCode, null);
        Assert.Equal(HttpStatusCode.OK, lookup.StatusCode);

        var auditId = "";
        var started = DateTime.UtcNow;
        while (auditId.Length == 0 && DateTime.UtcNow - started < TimeSpan.FromSeconds(30))
        {
            auditId = await V1Evidence.TextAsync(V1Evidence.AuditDb,
                $"SELECT COALESCE((SELECT \"Id\"::text FROM gateway_audit_entries WHERE \"CorrelationId\"='{correlationId}' AND \"Path\"='{LookupPath}' ORDER BY \"Id\" LIMIT 1), '');");
            if (auditId.Length == 0)
                await Task.Delay(TimeSpan.FromSeconds(2));
        }
        Assert.True(auditId.Length > 0, "the lookup has no gateway audit row");

        using var adminHttp = await AcceptanceHarness.CreateAuthorizedClientAsync(admin, Guid.NewGuid().ToString("D"));
        var journey = await adminHttp.GetAsync($"api/platform/audit/journey/{correlationId}");
        var journeyBody = await journey.Content.ReadAsStringAsync();
        recorder.CaptureHttp("journey-rebuild", "GET", $"/api/platform/audit/journey/{correlationId}", (int)journey.StatusCode, journeyBody);
        Assert.Equal(HttpStatusCode.OK, journey.StatusCode);

        using var doc = JsonDocument.Parse(journeyBody);
        var events = doc.RootElement.GetProperty("httpEvents").EnumerateArray()
            .Select(e => new { id = e.GetProperty("id").GetInt64().ToString(System.Globalization.CultureInfo.InvariantCulture), path = e.GetProperty("path").GetString(), status = e.GetProperty("statusCode").GetInt32() })
            .ToList();
        var match = events.FirstOrDefault(e => e.id == auditId);
        var tenant = doc.RootElement.TryGetProperty("tenantId", out var t) && t.ValueKind == JsonValueKind.String ? t.GetString() : null;
        var scope = doc.RootElement.TryGetProperty("scopeOrgUnitId", out var sc) && sc.ValueKind == JsonValueKind.String ? sc.GetString() : null;

        recorder.WriteAudit(new { source = "gateway_audit_db.gateway_audit_entries", correlationId, auditId });
        recorder.WriteScenarioDbChecks(new { auditId, journeyEvents = events.Count, matched = match, tenant, scope });

        Assert.NotNull(match);
        Assert.Equal(LookupPath, match.path);
        Assert.Equal(200, match.status);
        Assert.Equal(HRManagement.ServiceDefaults.AcceptanceSeedIds.AgencyAId.ToString("D"), tenant);
        Assert.Equal(HRManagement.ServiceDefaults.AcceptanceSeedIds.Br1OrgUnitId.ToString("D"), scope);
        recorder.WriteResult("Pass");
    }
}
