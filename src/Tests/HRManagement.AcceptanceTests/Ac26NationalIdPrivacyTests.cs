using System.Net;
using System.Text.Json;
using HRManagement.E2E;
using HRManagement.ServiceDefaults;
using HRManagement.SharedKernel;
using static HRManagement.AcceptanceTests.RecruitmentAcceptance;

namespace HRManagement.AcceptanceTests;

/// <summary>
/// AC-26: the national number is searched by its hash, kept protected at rest, shown in full to HR and masked to a branch manager — on
/// the search and on the employee's details page — and the PII scan finds no number in the clear. PLAN-65: the real details page
/// (not the search again), the stored value and hash read from hr_core_db, and each check of the scan asserted here.
/// </summary>
[Trait("Plan", "65")]
[Trait("Wave", "1")]
[RequiredAcceptance]
public class Ac26NationalIdPrivacyTests
{
    private const string Ac = "AC-26";

    [SkippableFact]
    public async Task Hash_search_and_role_based_display()
    {
        AcceptanceEnv.RequireEnabled();
        var s = await StartAsync(Ac, "26", "AC-26 national number: hash search, protected at rest, full for HR and masked for a branch manager on the search and the details; the PII scan",
            "central-a", "br1-mgr");
        var employee = AcceptanceSeedIds.EmpBr1Id;
        var number = AcceptanceSeedIds.NationalIdBr1;
        var hash = NationalIdSearch.ComputeHash(number);
        var masked = PiiMask.NationalId(number);
        s.Steps("""
            The BR1 employee of the seed.
            1. hr_core_db: his stored number is protected (CfDJ8... at rest) and his NationalIdHash equals the hash of his number.
            2. central-a: the search by hash and the details page show the number in full.
            3. br1-mgr (his branch): the search by hash and the details page show the masked number, never the full one.
            4. scripts/ac026-scan-pii.ps1: every check of its report passes.
            """);

        var stored = await V1Evidence.TextAsync(V1Evidence.CoreDb,
            $"SELECT left(\"NationalId\", 5) || '|' || COALESCE(\"NationalIdHash\", '') FROM \"Employees\" WHERE \"Id\"='{employee:D}';");

        var (centralSearch, centralSearchBody) = await s["central-a"].GetWithStatusAsync("search-central", $"api/hr-core/api/employees/by-national-id-hash?hash={hash}");
        var centralDetails = await s["central-a"].GetAsync("details-central", $"ui/hr-core/Employees/Details/{employee:D}");
        var (branchSearch, branchSearchBody) = await s["br1-mgr"].GetWithStatusAsync("search-branch", $"api/hr-core/api/employees/by-national-id-hash?hash={hash}");
        var branchDetails = await s["br1-mgr"].GetAsync("details-branch", $"ui/hr-core/Employees/Details/{employee:D}");
        var centralShown = Displayed(centralSearchBody);
        var branchShown = Displayed(branchSearchBody);

        Environment.SetEnvironmentVariable("BASE_URL", E2eEnv.BaseUrl.TrimEnd('/'));
        var (exitCode, scriptOutput) = await AcceptanceMessagingHelper.RunScriptAsync("ac026-scan-pii.ps1");
        using var scan = AcceptanceMessagingHelper.TryParseJson(scriptOutput);
        Assert.True(scan is not null, $"the PII scan printed no report (exit {exitCode})");
        var checks = scan.RootElement.GetProperty("checks").EnumerateArray()
            .Select(c => new { name = c.GetProperty("name").GetString(), passed = c.GetProperty("passed").GetBoolean() }).ToList();

        var parts = stored.Split('|');
        s.Checks(new
        {
            storedPrefix = parts[0],
            storedHashMatches = parts[1] == hash,
            central = new { search = (int)centralSearch, searchShowsFull = centralShown == number, detailsShowFull = centralDetails.Contains(number, StringComparison.Ordinal) },
            branchManager = new
            {
                search = (int)branchSearch,
                searchShowsMasked = branchShown == masked,
                detailsShowMasked = branchDetails.Contains(masked, StringComparison.Ordinal),
                fullAnywhere = branchSearchBody.Contains(number, StringComparison.Ordinal) || branchDetails.Contains(number, StringComparison.Ordinal)
            },
            scan = checks,
            scanExit = exitCode
        });

        Assert.Equal("CfDJ8", parts[0]);
        Assert.Equal(hash, parts[1]);
        Assert.Equal(HttpStatusCode.OK, centralSearch);
        Assert.Equal(number, centralShown);
        Assert.Contains(number, centralDetails, StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.OK, branchSearch);
        Assert.Equal(masked, branchShown);
        Assert.Contains(masked, branchDetails, StringComparison.Ordinal);
        Assert.DoesNotContain(number, branchSearchBody, StringComparison.Ordinal);
        Assert.DoesNotContain(number, branchDetails, StringComparison.Ordinal);
        Assert.NotEmpty(checks);
        Assert.All(checks, c => Assert.True(c.passed, $"PII scan check failed: {c.name}"));
        Assert.Equal(0, exitCode);
        s.Recorder.WriteResult("Pass");
    }

    private static string? Displayed(string json)
    {
        using var doc = JsonDocument.Parse(json);
        return doc.RootElement.GetProperty("displayNationalId").GetString();
    }
}
