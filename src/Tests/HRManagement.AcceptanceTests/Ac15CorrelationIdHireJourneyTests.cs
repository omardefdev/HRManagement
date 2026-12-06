using System.Text.Json;
using HRManagement.E2E;

namespace HRManagement.AcceptanceTests;

/// <summary>
/// AC-15: one correlation id across the hire. PLAN-65: a real hire on the prod-like stack — the prod-like recruitment journey's own path
/// (requisition, approvals, a citizen's application, assessment, offer, acceptance, hire), its evidence under AC-15/journey — and then
/// the run's correlation id traced (scripts/acceptance-correlation-trace.ps1) through the gateway, HR.Core, HR.Contracts, Payroll and
/// Auth.Directory, each hop asserted here and their count with it.
/// </summary>
[RequiredAcceptance]
[Trait("Plan", "65")]
[Trait("Wave", "1")]
public class Ac15CorrelationIdHireJourneyTests
{
    private const string Ac = "AC-15";

    private static readonly string[] Hops =
    [
        "gateway-audit", "gateway-log", "hr-core-log", "hr-contracts-log", "payroll-log", "auth-directory-consumer-log", "auth-directory-side-effect"
    ];

    [SkippableFact]
    public async Task Hire_journey_preserves_correlation_id_across_hops()
    {
        AcceptanceEnv.RequireEnabled();
        var persona = AcceptanceHarness.RequirePersona("central-a");
        var (_, login) = await AcceptanceHarness.LoginAsync(persona);
        var recorder = new EvidenceRecorder(Ac, login) { ScenarioKey = "15" };
        recorder.WriteMetadata("AC-15 a real hire's correlation id in the gateway, HR.Core, HR.Contracts, Payroll and Auth.Directory", persona.Id);
        recorder.WriteScenarioSteps($"""
            1. The prod-like recruitment journey (RecruitmentToHireJourneyProdLikeE2ETests' path) hires a citizen; every request of the run
               carries one X-Correlation-ID. Its own evidence: AC-15/journey.
            2. scripts/acceptance-correlation-trace.ps1 -CorrelationId <the run's> -EmployeeId <the hire>: {string.Join(", ", Hops)}.
            3. Every hop is found, asserted one by one here (not the script's verdict), and their count equals the hops asked.
            """);

        var hire = await RecruitmentJourney.RunAsync($"{Ac}/journey", "journey", prodLike: true);
        var (exitCode, output) = await AcceptanceMessagingHelper.RunScriptAsync(
            "acceptance-correlation-trace.ps1",
            ("CorrelationId", hire.CorrelationId),
            ("EmployeeId", hire.EmployeeId),
            ("SinceMinutes", "20"),
            ("OutputPath", Path.Combine(recorder.Folder, "correlation-trace.json")));
        using var trace = AcceptanceMessagingHelper.TryParseJson(output);
        Assert.True(trace is not null, $"the trace printed no report (exit {exitCode}): {output}");

        var found = trace.RootElement.GetProperty("hops").EnumerateArray()
            .ToDictionary(h => h.GetProperty("name").GetString()!, h => h.GetProperty("found").GetBoolean());
        var authUsers = await V1Evidence.CountAsync("auth_directory_db", $"SELECT count(*) FROM \"AuthUsers\" WHERE \"EmployeeId\"='{hire.EmployeeId}';");
        var gatewayRows = await V1Evidence.CountAsync(V1Evidence.AuditDb, $"SELECT count(*) FROM gateway_audit_entries WHERE \"CorrelationId\"='{hire.CorrelationId}';");

        recorder.WriteAudit(new { source = "gateway_audit_db.gateway_audit_entries", correlationId = hire.CorrelationId, rows = gatewayRows });
        recorder.WriteScenarioDbChecks(new
        {
            hire.EmployeeId,
            hire.CorrelationId,
            hops = found,
            foundCount = found.Count(h => h.Value),
            asked = Hops.Length,
            authUsersOfTheHire = authUsers,
            gatewayAuditRows = gatewayRows,
            scriptExit = exitCode
        });

        foreach (var hop in Hops)
            Assert.True(found.TryGetValue(hop, out var ok) && ok, $"the correlation id of the hire does not reach the hop {hop}");
        Assert.Equal(Hops.Length, found.Count(h => h.Value));
        Assert.Equal(1, authUsers);
        Assert.True(gatewayRows >= 2, $"only {gatewayRows} gateway audit rows carry the run's correlation id");
        recorder.WriteResult("Pass");
    }
}
