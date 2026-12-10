using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using HRManagement.ServiceDefaults;
using HRManagement.ServiceDefaults.Tenancy;

namespace HRManagement.AcceptanceTests;

/// <summary>
/// AC-08: a record left on the platform tenant by the migration is quarantined, every operation on it is refused until the resolution
/// assigns it a tenant, and then it works. PLAN-65: the orphan is new for each run (its INSERT is the named allowance of
/// tests/acceptance/sql-write-allowlist.json: no API makes such a record on purpose; no UPDATE resets anything), and the reconciliation's
/// state before and after is read from hr_core_db and the quarantine API and asserted here, not taken from the script's exit code.
/// </summary>
[Trait("Plan", "65")]
[Trait("Wave", "1")]
[RequiredAcceptance]
public class Ac08QuarantineReconciliationTests
{
    private const string Ac = "AC-08";
    private const string PlatformTenant = "00000000-0000-4000-8000-000000000001";

    [SkippableFact]
    public async Task Quarantined_employee_blocked_then_resolved()
    {
        AcceptanceEnv.RequireEnabled();
        var admin = AcceptanceHarness.RequirePersona("platform-admin");
        var central = AcceptanceHarness.RequirePersona("central-a");
        var (_, correlationId) = await AcceptanceHarness.LoginAsync(admin);
        var recorder = new EvidenceRecorder(Ac, correlationId) { ScenarioKey = "08" };
        recorder.WriteMetadata("AC-08 quarantine: a pre-migration orphan quarantined, its operations refused, resolved to agency A, then allowed", admin.Id);
        recorder.WriteScenarioSteps("""
            1. scripts/acceptance-quarantine-flow.ps1 seeds a new orphan employee on the platform tenant (the named fixture
               AC-08-pre-migration-orphan through scripts/acceptance-apply-fixture.ps1, its name and hash in the evidence), runs
               assign-tenants.ps1 and reconcile-tenants.ps1, and names the employee and his quarantine entry.
            2. Before: hr_core_db -> the employee on the platform tenant, his entry open (no ResolvedAt); the quarantine API lists it.
            3. central-a's PATCH of the employee -> 409 with the quarantine error code.
            4. platform-admin resolves the entry (AssignTenant, agency A) -> 200.
            5. After: hr_core_db -> the entry resolved (Resolution AssignTenant, AssignedTenantId = agency A, ResolvedAt set) and the employee
               in agency A; the API no longer lists it; central-a's PATCH -> 200.
            """);

        Environment.SetEnvironmentVariable("BASE_URL", HRManagement.E2E.E2eEnv.BaseUrl.TrimEnd('/'));
        var (scriptExit, scriptOutput) = await AcceptanceMessagingHelper.RunScriptAsync("acceptance-quarantine-flow.ps1");
        Assert.True(scriptExit == 0, scriptOutput);
        using var report = AcceptanceMessagingHelper.TryParseJson(scriptOutput);
        Assert.NotNull(report);
        var employee = Guid.Parse(report.RootElement.GetProperty("EmployeeId").GetString()!);
        var entry = Guid.Parse(report.RootElement.GetProperty("QuarantineEntryId").GetString()!);
        var fixture = AcceptanceFixtureEvidence.Expect(report.RootElement.GetProperty("Fixture"), "AC-08-pre-migration-orphan");

        var before = await StateAsync(employee, entry);
        // PLAN-69: the resolution (a write the plan changed) validates an antiforgery token.
        using var adminHttp = await AcceptanceHarness.CreateQuarantineClientAsync(admin, correlationId);
        var listedBefore = await ListedAsync(adminHttp, recorder, "list-before", entry);
        recorder.WriteBefore(new { employee, entry, state = before, listedBefore });

        using var centralHttp = await AcceptanceHarness.CreateAuthorizedClientAsync(central, Guid.NewGuid().ToString("D"));
        var blocked = await centralHttp.PatchAsJsonAsync($"api/hr-core/api/employees/{employee:D}", new { notes = "blocked attempt" });
        var blockedBody = await blocked.Content.ReadAsStringAsync();
        recorder.CaptureHttp("patch-quarantined", "PATCH", $"/api/hr-core/api/employees/{employee:D}", (int)blocked.StatusCode, blockedBody);

        var resolve = await adminHttp.PostAsJsonAsync($"api/hr-core/api/tenant-quarantine/{entry:D}/resolve",
            new { resolution = "AssignTenant", assignedTenantId = AcceptanceSeedIds.AgencyAId, reason = Reason });
        recorder.CaptureHttp("resolve", "POST", $"/api/hr-core/api/tenant-quarantine/{entry:D}/resolve", (int)resolve.StatusCode, await resolve.Content.ReadAsStringAsync());

        var after = await StateAsync(employee, entry);
        var listedAfter = await ListedAsync(adminHttp, recorder, "list-after", entry);
        var allowed = await centralHttp.PatchAsJsonAsync($"api/hr-core/api/employees/{employee:D}", new { notes = "after resolve" });
        recorder.CaptureHttp("patch-resolved", "PATCH", $"/api/hr-core/api/employees/{employee:D}", (int)allowed.StatusCode, null);

        recorder.WriteAfter(new { state = after, listedAfter, blocked = (int)blocked.StatusCode, resolve = (int)resolve.StatusCode, allowed = (int)allowed.StatusCode });
        recorder.WriteScenarioDbChecks(new { source = "hr_core_db (Employees, TenantQuarantineEntries)", before, after, fixture });

        Assert.Equal($"{PlatformTenant}|open|", before);
        Assert.True(listedBefore, "the quarantine API does not list the open entry");
        Assert.Equal(HttpStatusCode.Conflict, blocked.StatusCode);
        Assert.Contains(QuarantinedRecordException.ErrorCode, blockedBody, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(HttpStatusCode.OK, resolve.StatusCode);
        // The entry keeps the decision and its reason (TenantQuarantineController: "AssignTenant: <reason>").
        Assert.Equal($"{AcceptanceSeedIds.AgencyAId:D}|resolved|AssignTenant: {Reason}|{AcceptanceSeedIds.AgencyAId:D}", after);
        Assert.False(listedAfter, "the quarantine API still lists the resolved entry");
        Assert.Equal(HttpStatusCode.OK, allowed.StatusCode);
        recorder.WriteResult("Pass");
    }

    private const string Reason = "AC-08 acceptance reconciliation";

    /// <summary>The employee's tenant and his entry's state: "tenant|open|" or "tenant|resolved|resolution|assigned tenant".</summary>
    private static Task<string> StateAsync(Guid employee, Guid entry) =>
        V1Evidence.TextAsync(V1Evidence.CoreDb,
            $"SELECT (SELECT \"TenantId\"::text FROM \"Employees\" WHERE \"Id\"='{employee:D}') || '|' || " +
            "CASE WHEN q.\"ResolvedAt\" IS NULL THEN 'open|' ELSE 'resolved|' || COALESCE(q.\"Resolution\",'') || '|' || COALESCE(q.\"AssignedTenantId\"::text,'') END " +
            $"FROM \"TenantQuarantineEntries\" q WHERE q.\"Id\"='{entry:D}';");

    private static async Task<bool> ListedAsync(HttpClient http, EvidenceRecorder recorder, string step, Guid entry)
    {
        var response = await http.GetAsync("api/hr-core/api/tenant-quarantine?resolved=false");
        var body = await response.Content.ReadAsStringAsync();
        recorder.CaptureHttp(step, "GET", "/api/hr-core/api/tenant-quarantine?resolved=false", (int)response.StatusCode, JsonSerializer.Deserialize<object>(body));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return body.Contains(entry.ToString("D"), StringComparison.OrdinalIgnoreCase);
    }
}
