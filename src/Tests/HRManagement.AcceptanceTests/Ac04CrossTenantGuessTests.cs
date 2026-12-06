using System.Net;
using HRManagement.ServiceDefaults;
using static HRManagement.AcceptanceTests.RecruitmentAcceptance;

namespace HRManagement.AcceptanceTests;

/// <summary>
/// AC-04: an id of another agency's employee, guessed, is refused at every layer: the service (lookup and details), the query (the
/// list and the export of the agency hold no row of it) and the row security of hr_core_db (read as hr_core_app under agency A's
/// tenant: zero rows). One persona per case: central-a (no branch scope) meets 404, the tenant filter; br1-mgr meets 403, the
/// scope filter that finds no such key (PLAN-52). PLAN-65: every value read from the system.
/// </summary>
[RequiredAcceptance]
[Trait("Plan", "65")]
[Trait("Wave", "1")]
public class Ac04CrossTenantGuessTests
{
    private const string Ac = "AC-04";

    [SkippableFact]
    public async Task Tenant_a_user_cannot_guess_tenant_b_employee()
    {
        AcceptanceEnv.RequireEnabled();
        var s = await StartAsync(Ac, "04", "AC-04 cross-tenant guess: 404 for central-a, 403 for br1-mgr, absent from list and export, zero rows under row security",
            "central-a", "br1-mgr");
        var guessed = AcceptanceSeedIds.EmpBId;
        var guessedName = await V1Evidence.EmployeeNameAsync(guessed);
        s.Steps("""
            The guessed id is agency B's employee (hr_core_db says so).
            1. central-a: lookup -> 404, details -> 404 (the tenant filter: the row is not in agency A's view); the list searched by the name and
               the export hold no row of it.
            2. br1-mgr: lookup -> 403 (the scope filter finds no key of his; PLAN-52).
            3. Row security: as hr_core_app with app.current_tenant = agency A, SELECT of the id -> 0 rows; with agency B -> 1.
            """);

        var tenant = await V1Evidence.EmployeeTenantAsync(guessed);
        Assert.Equal(AcceptanceSeedIds.AgencyBId.ToString("D"), tenant);

        var (centralLookup, centralLookupBody) = await s["central-a"].GetWithStatusAsync("lookup-central", $"api/hr-core/api/lookup/employees/{guessed:D}");
        var (centralDetails, _) = await s["central-a"].GetWithStatusAsync("details-central", $"ui/hr-core/Employees/Details/{guessed:D}");
        var searched = await s["central-a"].GetAsync("list-central", $"ui/hr-core/Employees?SearchTerm={Uri.EscapeDataString(guessedName)}");
        var (exportStatus, exported) = await V1Evidence.ExportEmployeesAsync(s["central-a"], "export-central");
        var (branchLookup, branchLookupBody) = await s["br1-mgr"].GetWithStatusAsync("lookup-branch", $"api/hr-core/api/lookup/employees/{guessed:D}");

        var asAgencyA = await V1Evidence.AsTenantAsync(V1Evidence.CoreDb, "hr_core_app", AcceptanceSeedIds.AgencyAId,
            $"SELECT count(*) FROM \"Employees\" WHERE \"Id\"='{guessed:D}';");
        var asAgencyB = await V1Evidence.AsTenantAsync(V1Evidence.CoreDb, "hr_core_app", AcceptanceSeedIds.AgencyBId,
            $"SELECT count(*) FROM \"Employees\" WHERE \"Id\"='{guessed:D}';");

        s.Recorder.WriteAfter(new
        {
            central = new { lookup = (int)centralLookup, details = (int)centralDetails, listed = V1Evidence.ListsEmployee(searched, guessed), export = (int)exportStatus, inExport = exported.Contains(guessed) },
            branchManager = new { lookup = (int)branchLookup }
        });
        s.Recorder.WriteDbChecks(new { tenantOfTheGuessedRow = tenant, rowsAsHrCoreAppUnderAgencyA = asAgencyA, rowsAsHrCoreAppUnderAgencyB = asAgencyB });

        Assert.Equal(HttpStatusCode.NotFound, centralLookup);
        Assert.Equal(HttpStatusCode.NotFound, centralDetails);
        Assert.False(V1Evidence.ListsEmployee(searched, guessed));
        Assert.Equal(HttpStatusCode.OK, exportStatus);
        Assert.DoesNotContain(guessed, exported);
        Assert.Equal(HttpStatusCode.Forbidden, branchLookup);
        Assert.DoesNotContain(guessedName, centralLookupBody + branchLookupBody, StringComparison.Ordinal);
        Assert.Equal("0", asAgencyA);
        Assert.Equal("1", asAgencyB);
        s.Recorder.WriteResult("Pass");
    }
}
