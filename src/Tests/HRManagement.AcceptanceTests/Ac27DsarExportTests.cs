using Compliance.Domain.Enums;
using HRManagement.ServiceDefaults;

namespace HRManagement.AcceptanceTests;

/// <summary>
/// AC-27: a DSAR access request for an employee is fulfilled with a real package: every source collected, no national number in the
/// clear, a content hash, kept with the request. PLAN-65: the gates before any parsing, and the stored request read from compliance_db.
/// </summary>
[Trait("Plan", "65")]
[Trait("Wave", "1")]
[RequiredAcceptance]
public class Ac27DsarExportTests
{
    [SkippableFact]
    public async Task Fulfill_produces_masked_package_without_raw_national_id()
    {
        AcceptanceEnv.RequireEnabled();
        var officer = AcceptanceHarness.RequirePersona("a-compliance");
        var (_, correlationId) = await AcceptanceHarness.LoginAsync(officer);
        var recorder = new EvidenceRecorder("AC-27", correlationId) { ScenarioKey = "27" };
        recorder.WriteMetadata("AC-27 DSAR access for an employee: fulfilled, masked, hashed, stored (PRV-002 / GOV-001)", officer.Id);
        recorder.WriteScenarioSteps("""
            Persona a-compliance. A new DSAR access request for the BR1 employee (one per run): create (201), in progress, fulfill, package.
            The package: every source collected, a content hash, no eleven-digit number. compliance_db.DsarRequests: Fulfilled, CompletedAt set,
            the stored package holding that hash and no eleven-digit number.
            """);
        using var http = await AcceptanceHarness.CreateAuthorizedClientAsync(officer, correlationId);

        var outcome = await V1Dsar.FulfillAsync(recorder,
            http,
            new { requestType = DsarRequestType.Access, subjectEmployeeId = AcceptanceSeedIds.EmpBr1Id, notes = "AC-27 acceptance" },
            "مصدر بيانات الموظف لطلبات الوصول غير متاح في بيئة القبول", "The employee DSAR sources are unavailable in the acceptance stack.");
        File.WriteAllText(Path.Combine(recorder.Folder, "package.json"), outcome.PackageJson);

        recorder.WriteAudit(new { source = "compliance_db.DsarRequests", outcome.DsarId, exporter = officer.Id, outcome.PackageHash, stored = outcome.Stored });
        recorder.WriteScenarioDbChecks(new
        {
            outcome.DsarId,
            outcome.Sources,
            outcome.SourcesCollected,
            elevenDigitsInPackage = V1Dsar.HasElevenDigits(outcome.PackageJson),
            stored = outcome.Stored
        });

        Assert.False(V1Dsar.HasElevenDigits(outcome.PackageJson));
        Assert.False(string.IsNullOrWhiteSpace(outcome.PackageHash));
        Assert.True(outcome.Sources > 0);
        Assert.Equal(outcome.Sources, outcome.SourcesCollected);
        Assert.Equal(V1Dsar.StoredFulfilled, outcome.Stored);
        recorder.WriteResult("Pass");
    }
}
