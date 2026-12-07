using System.Net;
using HRManagement.ServiceDefaults;
using static HRManagement.AcceptanceTests.RecruitmentAcceptance;

namespace HRManagement.AcceptanceTests;

/// <summary>
/// AC-02: the branch manager of BR1 sees BR1 and its department — in the lookup, the list, the details and the export — and not the
/// sibling branch BR2 (PLAN-65: the export compared with hr_core_db's BR1 subtree; one refusal as PLAN-52 decided, 403).
/// </summary>
[Trait("Plan", "65")]
[Trait("Wave", "1")]
[RequiredAcceptance]
public class Ac02BranchManagerScopeTests
{
    private const string Ac = "AC-02";

    [SkippableFact]
    public async Task Br1_manager_sees_branch1_employees_not_sibling_branch2()
    {
        AcceptanceEnv.RequireEnabled();
        var s = await StartAsync(Ac, "02", "AC-02 branch manager scope: BR1 and its department in lookup, list, details and export; BR2 refused", "br1-mgr");
        var br1Mgr = s["br1-mgr"];
        var tenantA = AcceptanceSeedIds.AgencyAId;
        s.Steps("""
            Persona br1-mgr (agency A, scope BR1).
            1. hr_core_db: the employees of BR1's subtree (the units whose materialized path starts with BR1's), as the scope resolver computes it.
            2. The BR1 and BR1-department employees: lookup 200, details 200, the list searched by name shows them.
            3. The employee export (Reports/ExportEmployeesCsv): its ids equal the BR1 subtree.
            Negative (AC-V1-65b): the BR2 employee's details -> 403 (PLAN-52), and no row of his in the export.
            """);

        var subtree = await V1Evidence.SubtreeEmployeesAsync(tenantA, AcceptanceSeedIds.Br1OrgUnitId);
        Assert.Contains(AcceptanceSeedIds.EmpBr1Id, subtree);
        Assert.Contains(AcceptanceSeedIds.EmpD1Id, subtree);
        Assert.DoesNotContain(AcceptanceSeedIds.EmpBr2Id, subtree);
        s.Recorder.WriteBefore(new { source = "hr_core_db (Employees x OrgUnits.MaterializedPath)", br1Subtree = subtree.Count });

        var answers = new Dictionary<string, int>();
        foreach (var (name, id) in new[] { ("br1", AcceptanceSeedIds.EmpBr1Id), ("br1-department", AcceptanceSeedIds.EmpD1Id) })
        {
            var (lookup, lookupBody) = await br1Mgr.GetWithStatusAsync($"lookup-{name}", $"api/hr-core/api/lookup/employees/{id:D}");
            Assert.Equal(HttpStatusCode.OK, lookup);
            Assert.Contains(id.ToString("D"), lookupBody, StringComparison.OrdinalIgnoreCase);
            var (details, _) = await br1Mgr.GetWithStatusAsync($"details-{name}", $"ui/hr-core/Employees/Details/{id:D}");
            Assert.Equal(HttpStatusCode.OK, details);
            var list = await br1Mgr.GetAsync($"list-{name}", $"ui/hr-core/Employees?SearchTerm={Uri.EscapeDataString(await V1Evidence.EmployeeNameAsync(id))}");
            Assert.True(V1Evidence.ListsEmployee(list, id), $"the list searched by the {name} employee's name does not show him");
            answers[$"lookup-{name}"] = (int)lookup;
            answers[$"details-{name}"] = (int)details;
        }

        var (siblingDetails, siblingBody) = await br1Mgr.GetWithStatusAsync("details-br2", $"ui/hr-core/Employees/Details/{AcceptanceSeedIds.EmpBr2Id:D}");
        answers["details-br2"] = (int)siblingDetails;
        var (exportStatus, exported) = await V1Evidence.ExportEmployeesAsync(br1Mgr, "export");
        Assert.Equal(HttpStatusCode.OK, exportStatus);
        var missing = subtree.Except(exported).ToList();
        var outside = exported.Except(subtree).ToList();

        s.Recorder.WriteAfter(new { answers, exportStatus = (int)exportStatus, exportedRows = exported.Count, siblingInExport = exported.Contains(AcceptanceSeedIds.EmpBr2Id) });
        s.Recorder.WriteDbChecks(new { br1Subtree = subtree.Count, exportedRows = exported.Count, missingFromExport = missing, outsideTheScopeInExport = outside });

        Assert.Equal(HttpStatusCode.Forbidden, siblingDetails);
        Assert.DoesNotContain(await V1Evidence.EmployeeNameAsync(AcceptanceSeedIds.EmpBr2Id), siblingBody, StringComparison.Ordinal);
        Assert.Empty(missing);
        Assert.Empty(outside);
        Assert.DoesNotContain(AcceptanceSeedIds.EmpBr2Id, exported);
        s.Recorder.WriteResult("Pass");
    }
}
