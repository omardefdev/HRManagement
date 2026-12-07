using System.Net;
using HRManagement.ServiceDefaults;
using static HRManagement.AcceptanceTests.RecruitmentAcceptance;

namespace HRManagement.AcceptanceTests;

/// <summary>
/// AC-01: a central user of agency A sees the employees of both branches of A — in the lookup, the list, the details and the
/// export — and nothing of agency B (PLAN-65: every value read from the system; the export compared with hr_core_db's rows).
/// </summary>
[Trait("Plan", "65")]
[Trait("Wave", "1")]
[RequiredAcceptance]
public class Ac01CentralTenantIsolationTests
{
    private const string Ac = "AC-01";

    [SkippableFact]
    public async Task Central_user_sees_agency_a_employees_not_agency_b()
    {
        AcceptanceEnv.RequireEnabled();
        var s = await StartAsync(Ac, "01", "AC-01 central tenant isolation: lookup, list, details and export of agency A only", "central-a");
        var central = s["central-a"];
        var tenantA = AcceptanceSeedIds.AgencyAId;
        var br1 = AcceptanceSeedIds.EmpBr1Id;
        var br2 = AcceptanceSeedIds.EmpBr2Id;
        var foreign = AcceptanceSeedIds.EmpBId;
        s.Steps("""
            Persona central-a (agency A, no branch scope).
            1. hr_core_db: the tenant of the BR1, BR2 and agency-B employees (the 404 below is the tenant wall, not a missing row).
            2. Lookup and details of the BR1 and BR2 employees -> 200; the list searched by each name shows them.
            3. The employee export: its ids equal agency A's employees in hr_core_db.
            Negative: the agency-B employee -> lookup 404, details 404, absent from the list searched by name and from the export.
            """);

        var tenants = new Dictionary<string, string>
        {
            ["br1"] = await V1Evidence.EmployeeTenantAsync(br1),
            ["br2"] = await V1Evidence.EmployeeTenantAsync(br2),
            ["foreign"] = await V1Evidence.EmployeeTenantAsync(foreign)
        };
        Assert.Equal(tenantA.ToString("D"), tenants["br1"]);
        Assert.Equal(tenantA.ToString("D"), tenants["br2"]);
        Assert.Equal(AcceptanceSeedIds.AgencyBId.ToString("D"), tenants["foreign"]);
        s.Recorder.WriteBefore(new { tenants });

        var answers = new Dictionary<string, int>();
        foreach (var (name, id) in new[] { ("br1", br1), ("br2", br2) })
        {
            var (lookup, lookupBody) = await central.GetWithStatusAsync($"lookup-{name}", $"api/hr-core/api/lookup/employees/{id:D}");
            Assert.Equal(HttpStatusCode.OK, lookup);
            Assert.Contains(id.ToString("D"), lookupBody, StringComparison.OrdinalIgnoreCase);
            var (details, _) = await central.GetWithStatusAsync($"details-{name}", $"ui/hr-core/Employees/Details/{id:D}");
            Assert.Equal(HttpStatusCode.OK, details);
            var list = await central.GetAsync($"list-{name}", $"ui/hr-core/Employees?SearchTerm={Uri.EscapeDataString(await V1Evidence.EmployeeNameAsync(id))}");
            Assert.True(V1Evidence.ListsEmployee(list, id), $"the list searched by the {name} employee's name does not show him");
            answers[$"lookup-{name}"] = (int)lookup;
            answers[$"details-{name}"] = (int)details;
        }

        var (foreignLookup, _) = await central.GetWithStatusAsync("lookup-agency-b", $"api/hr-core/api/lookup/employees/{foreign:D}");
        var (foreignDetails, _) = await central.GetWithStatusAsync("details-agency-b", $"ui/hr-core/Employees/Details/{foreign:D}");
        var foreignList = await central.GetAsync("list-agency-b", $"ui/hr-core/Employees?SearchTerm={Uri.EscapeDataString(await V1Evidence.EmployeeNameAsync(foreign))}");
        answers["lookup-agency-b"] = (int)foreignLookup;
        answers["details-agency-b"] = (int)foreignDetails;
        Assert.Equal(HttpStatusCode.NotFound, foreignLookup);
        Assert.Equal(HttpStatusCode.NotFound, foreignDetails);
        Assert.False(V1Evidence.ListsEmployee(foreignList, foreign), "the agency-B employee is listed to agency A");

        var expected = await V1Evidence.TenantEmployeesAsync(tenantA);
        var (exportStatus, exported) = await V1Evidence.ExportEmployeesAsync(central, "export");
        Assert.Equal(HttpStatusCode.OK, exportStatus);
        var missing = expected.Except(exported).ToList();
        var extra = exported.Except(expected).ToList();

        s.Recorder.WriteAfter(new { answers, exportStatus = (int)exportStatus, exportedRows = exported.Count, foreignInExport = exported.Contains(foreign) });
        s.Recorder.WriteAudit(new
        {
            source = "gateway_audit_db.gateway_audit_entries",
            foreignLookup = await V1Evidence.GatewayAuditAsync(s.Recorder.CorrelationId, $"/lookup/employees/{foreign:D}", 404)
        });
        s.Recorder.WriteDbChecks(new
        {
            source = "hr_core_db.Employees",
            tenants,
            agencyAEmployees = expected.Count,
            exportedRows = exported.Count,
            missingFromExport = missing,
            foreignTenantRowsInExport = extra
        });

        Assert.Empty(missing);
        Assert.Empty(extra);
        Assert.DoesNotContain(foreign, exported);
        s.Recorder.WriteResult("Pass");
    }
}
