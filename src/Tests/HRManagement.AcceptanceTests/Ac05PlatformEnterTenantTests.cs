using System.Net;
using HRManagement.ServiceDefaults;

namespace HRManagement.AcceptanceTests;

/// <summary>
/// AC-05: the platform administrator enters one agency only with a reason; the session lets him read that agency's records; the entry
/// and the exit are audited with the reason, the agency and the user; leaving the session ends the access, and a tenant header sent
/// without a session does not open it. A user of an agency cannot enter one (PLAN-65: two scenarios, two keys; every value read from
/// the system).
/// </summary>
[Trait("Plan", "65")]
[Trait("Wave", "1")]
[RequiredAcceptance]
public class Ac05PlatformEnterTenantTests
{
    private const string Ac = "AC-05";
    private const string EnterEvent = "PlatformEnterTenant";
    private const string ExitEvent = "PlatformExitTenant";

    [SkippableFact]
    public async Task Platform_admin_enters_tenant_with_reason_then_can_query()
    {
        AcceptanceEnv.RequireEnabled();
        var persona = AcceptanceHarness.RequirePersona("platform-admin");
        var (_, correlationId) = await AcceptanceHarness.LoginAsync(persona);
        var recorder = new EvidenceRecorder(Ac, correlationId) { ScenarioKey = "05a" };
        recorder.WriteMetadata("AC-05a enter one agency with a reason, read it, exit; audited", persona.Id);
        recorder.WriteScenarioSteps("""
            Persona platform-admin (the platform tenant).
            1. Enter agency A with a blank reason -> 400.
            2. Enter agency A with a reason unique to this run -> 200; inside the session the lookup of a BR1 employee of agency A -> 200.
            3. Exit -> 200; the same lookup -> 404 (the session is gone); the same lookup with an X-Tenant-ID header of agency A and no
               session -> 404 (no silent entry without a reason).
            4. gateway_audit_db.security_audit_events: PlatformEnterTenant with this correlation id, the user, agency A and the reason;
               PlatformExitTenant with agency A.
            """);
        var reason = V1Evidence.RunTag("AC-05 audit review");
        var employee = AcceptanceSeedIds.EmpBr1Id;
        using var http = await AcceptanceHarness.CreateAuthorizedClientAsync(persona, correlationId);

        var blank = await AcceptanceHarness.EnterTenantAsync(http, AcceptanceSeedIds.AgencyAId, "  ");
        recorder.CaptureHttp("enter-no-reason", "POST", "/api/platform/enter-tenant", (int)blank.StatusCode, await blank.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.BadRequest, blank.StatusCode);

        HttpStatusCode inside;
        string insideBody;
        var enter = await AcceptanceHarness.EnterTenantAsync(http, AcceptanceSeedIds.AgencyAId, reason);
        recorder.CaptureHttp("enter-with-reason", "POST", "/api/platform/enter-tenant", (int)enter.StatusCode, await enter.Content.ReadAsStringAsync());
        try
        {
            Assert.Equal(HttpStatusCode.OK, enter.StatusCode);
            var lookup = await http.GetAsync($"api/hr-core/api/lookup/employees/{employee:D}");
            inside = lookup.StatusCode;
            insideBody = await lookup.Content.ReadAsStringAsync();
            recorder.CaptureHttp("lookup-inside-the-session", "GET", $"/api/hr-core/api/lookup/employees/{employee:D}", (int)inside, insideBody);
        }
        finally
        {
            var exit = await AcceptanceHarness.ExitTenantAsync(http);
            recorder.CaptureHttp("exit-tenant", "POST", "/api/platform/exit-tenant", (int)exit.StatusCode, await exit.Content.ReadAsStringAsync());
            Assert.Equal(HttpStatusCode.OK, exit.StatusCode);
        }

        var after = await http.GetAsync($"api/hr-core/api/lookup/employees/{employee:D}");
        recorder.CaptureHttp("lookup-after-exit", "GET", $"/api/hr-core/api/lookup/employees/{employee:D}", (int)after.StatusCode, await after.Content.ReadAsStringAsync());
        using var forged = new HttpRequestMessage(HttpMethod.Get, $"api/hr-core/api/lookup/employees/{employee:D}");
        forged.Headers.Add("X-Tenant-ID", AcceptanceSeedIds.AgencyAId.ToString("D"));
        var header = await http.SendAsync(forged);
        recorder.CaptureHttp("lookup-with-a-tenant-header-and-no-session", "GET", $"/api/hr-core/api/lookup/employees/{employee:D}", (int)header.StatusCode, await header.Content.ReadAsStringAsync());

        var enterRow = await AuditEventAsync(correlationId, EnterEvent);
        var exitRow = await AuditEventAsync(correlationId, ExitEvent);
        recorder.WriteAudit(new { source = "gateway_audit_db.security_audit_events", enter = enterRow, exit = exitRow });
        recorder.WriteScenarioDbChecks(new
        {
            blankReason = (int)blank.StatusCode,
            insideTheSession = (int)inside,
            afterExit = (int)after.StatusCode,
            tenantHeaderWithoutSession = (int)header.StatusCode,
            enterAudited = enterRow,
            exitAudited = exitRow
        });

        Assert.Equal(HttpStatusCode.OK, inside);
        Assert.Contains(employee.ToString("D"), insideBody, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(HttpStatusCode.NotFound, after.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, header.StatusCode);
        Assert.Equal(AcceptanceSeedIds.AgencyAId.ToString("D"), enterRow.GetValueOrDefault("tenantId"));
        Assert.Contains(reason, enterRow.GetValueOrDefault("detail") ?? "", StringComparison.Ordinal);
        Assert.False(string.IsNullOrEmpty(enterRow.GetValueOrDefault("actor")));
        Assert.Equal(AcceptanceSeedIds.AgencyAId.ToString("D"), exitRow.GetValueOrDefault("tenantId"));
        recorder.WriteResult("Pass");
    }

    [SkippableFact]
    public async Task Tenant_user_cannot_call_enter_tenant()
    {
        AcceptanceEnv.RequireEnabled();
        var persona = AcceptanceHarness.RequirePersona("br1-mgr");
        var (_, correlationId) = await AcceptanceHarness.LoginAsync(persona);
        var recorder = new EvidenceRecorder(Ac, correlationId) { ScenarioKey = "05b" };
        recorder.WriteMetadata("AC-05b a user of an agency cannot enter one", persona.Id);
        recorder.WriteScenarioSteps("""
            Persona br1-mgr (agency A). POST /api/platform/enter-tenant for agency B -> 403 (policy PlatformOperator), and no
            PlatformEnterTenant row for this correlation id in gateway_audit_db.security_audit_events.
            """);

        using var http = await AcceptanceHarness.CreateAuthorizedClientAsync(persona, correlationId);
        var resp = await AcceptanceHarness.EnterTenantAsync(http, AcceptanceSeedIds.AgencyBId, V1Evidence.RunTag("AC-05b"));
        recorder.CaptureHttp("tenant-user-enter", "POST", "/api/platform/enter-tenant", (int)resp.StatusCode, await resp.Content.ReadAsStringAsync());
        var entries = await V1Evidence.CountAsync(V1Evidence.AuditDb,
            $"SELECT count(*) FROM security_audit_events WHERE \"CorrelationId\"='{correlationId}' AND \"EventType\"='{EnterEvent}';");
        recorder.WriteScenarioDbChecks(new { status = (int)resp.StatusCode, enterEventsOfThisRequest = entries });

        Assert.Equal(HttpStatusCode.Forbidden, resp.StatusCode);
        Assert.Equal(0, entries);
        recorder.WriteResult("Pass");
    }

    /// <summary>The security audit event of a type for a correlation id (the writer is asynchronous: within 30 s).</summary>
    private static async Task<Dictionary<string, string>> AuditEventAsync(string correlationId, string eventType)
    {
        var started = DateTime.UtcNow;
        while (true)
        {
            var row = await V1Evidence.TextAsync(V1Evidence.AuditDb,
                "SELECT COALESCE((SELECT COALESCE(\"ActorSub\",'') || '|' || COALESCE(\"TenantId\"::text,'') || '|' || COALESCE(\"DetailJson\",'') " +
                $"FROM security_audit_events WHERE \"CorrelationId\"='{correlationId}' AND \"EventType\"='{eventType}' ORDER BY \"Id\" DESC LIMIT 1), '');");
            if (row.Length > 0)
            {
                var p = row.Split('|', 3);
                return new Dictionary<string, string> { ["actor"] = p[0], ["tenantId"] = p[1], ["detail"] = p[2] };
            }
            if (DateTime.UtcNow - started > TimeSpan.FromSeconds(30))
                return new Dictionary<string, string>();
            await Task.Delay(TimeSpan.FromSeconds(2));
        }
    }
}
