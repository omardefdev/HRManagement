using Compliance.Domain.Enums;

namespace HRManagement.AcceptanceTests;

/// <summary>
/// HCM-006: a DSAR access request for a candidate (the seeded citizen application AC-1-000001) is fulfilled through Compliance's
/// collector with a masked package: no national number, no code challenge values (PLAN-30 K2), a content hash, kept with the request.
/// PLAN-65 (the shape of AC-27): the gates before any parsing, and the stored request read from compliance_db.
/// </summary>
[RequiredAcceptance]
[Trait("Plan", "65")]
[Trait("Wave", "1")]
public class AcHcm06CandidateDsarTests
{
    [SkippableFact]
    public async Task Candidate_fulfill_produces_masked_package_without_raw_national_id()
    {
        AcceptanceEnv.RequireEnabled();
        var officer = AcceptanceHarness.RequirePersona("a-compliance");
        var (_, correlationId) = await AcceptanceHarness.LoginAsync(officer);
        var recorder = new EvidenceRecorder("HCM-06-DSAR", correlationId) { ScenarioKey = "06" };
        recorder.WriteMetadata("HCM-006 candidate DSAR: fulfilled, masked, hashed, stored", officer.Id);
        recorder.WriteScenarioSteps("""
            Persona a-compliance. A new DSAR access request for the candidate AC-1-000001 (one per run): create, in progress, fulfill, package.
            The package: a content hash, no eleven-digit number, no codeHmac or requestIp (PLAN-30 K2). compliance_db.DsarRequests: Fulfilled,
            CompletedAt set, the stored package holding that hash and no eleven-digit number.
            """);
        using var http = await AcceptanceHarness.CreateAuthorizedClientAsync(officer, correlationId);

        var outcome = await V1Dsar.FulfillAsync(recorder,
            http,
            new { requestType = DsarRequestType.Access, subjectNationalId = "AC-1-000001", notes = "HCM-006 candidate DSAR" },
            "مصدر بيانات المرشح في خدمة HR.Core لطلبات الوصول غير متاح في بيئة القبول", "HR.Core candidate DSAR source unavailable in acceptance stack.");
        File.WriteAllText(Path.Combine(recorder.Folder, "candidate-package.json"), outcome.PackageJson);

        recorder.WriteScenarioDbChecks(new
        {
            outcome.DsarId,
            outcome.PackageHash,
            elevenDigitsInPackage = V1Dsar.HasElevenDigits(outcome.PackageJson),
            codeChallengeValues = outcome.PackageJson.Contains("codeHmac", StringComparison.OrdinalIgnoreCase)
                || outcome.PackageJson.Contains("requestIp", StringComparison.OrdinalIgnoreCase),
            stored = outcome.Stored
        });

        Assert.False(V1Dsar.HasElevenDigits(outcome.PackageJson));
        Assert.DoesNotContain("codeHmac", outcome.PackageJson, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("requestIp", outcome.PackageJson, StringComparison.OrdinalIgnoreCase);
        Assert.False(string.IsNullOrWhiteSpace(outcome.PackageHash));
        Assert.Equal(V1Dsar.StoredFulfilled, outcome.Stored);
        recorder.WriteResult("Pass");
    }
}
