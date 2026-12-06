using System.Net;
using HRManagement.ServiceDefaults;
using static HRManagement.AcceptanceTests.RecruitmentAcceptance;

namespace HRManagement.AcceptanceTests;

/// <summary>
/// AC-03: the BR1 manager asking for a BR2 employee by a direct link and through the API is refused — 403 as PLAN-52 decided — with
/// nothing leaked in the lookup, the details, the list or the export, and the attempt is recorded with its reason (PLAN-65: the
/// gateway's audit row read from gateway_audit_db, never written by the test).
/// </summary>
[RequiredAcceptance]
[Trait("Plan", "65")]
[Trait("Wave", "1")]
public class Ac03SiblingAccessDeniedTests
{
    private const string Ac = "AC-03";

    [SkippableFact]
    public async Task Br1_manager_denied_sibling_employee_via_api()
    {
        AcceptanceEnv.RequireEnabled();
        var s = await StartAsync(Ac, "03", "AC-03 sibling denial: 403 on lookup, details and the BR2 export; nothing listed; the attempt audited with its reason", "br1-mgr");
        var br1Mgr = s["br1-mgr"];
        var sibling = AcceptanceSeedIds.EmpBr2Id;
        var siblingName = await V1Evidence.EmployeeNameAsync(sibling);
        s.Steps("""
            Persona br1-mgr (agency A, scope BR1); the sibling is the BR2 employee.
            1. Lookup API and details page of the sibling -> 403 (PLAN-52: an out-of-scope id of the same tenant is Forbid), no field of his in the answer.
            2. The list filtered by BR2 and searched by his name shows nobody of BR2; the CSV export holds none of BR2's employees.
            3. The Excel export asked for BR2 (orgUnitId) -> 403.
            4. gateway_audit_db: the row of the lookup -> 403, decision forbidden, tenant A, scope BR1, reason org-scope-denied, resource
               Employee and the sibling's id.
            """);

        var br2Employees = await V1Evidence.SubtreeEmployeesAsync(AcceptanceSeedIds.AgencyAId, AcceptanceSeedIds.Br2OrgUnitId);
        Assert.Contains(sibling, br2Employees);

        var (lookup, lookupBody) = await br1Mgr.GetWithStatusAsync("lookup-sibling", $"api/hr-core/api/lookup/employees/{sibling:D}");
        var (details, detailsBody) = await br1Mgr.GetWithStatusAsync("details-sibling", $"ui/hr-core/Employees/Details/{sibling:D}");
        var filtered = await br1Mgr.GetAsync("list-br2", $"ui/hr-core/Employees?OrgUnitId={AcceptanceSeedIds.Br2OrgUnitId:D}");
        var searched = await br1Mgr.GetAsync("list-by-name", $"ui/hr-core/Employees?SearchTerm={Uri.EscapeDataString(siblingName)}");
        var (excel, _) = await br1Mgr.PostWithStatusAsync("export-excel-br2", "ui/hr-core/Reports/ExportEmployeesExcel", "ui/hr-core/Reports",
            [new("orgUnitId", AcceptanceSeedIds.Br2OrgUnitId.ToString("D"))]);
        var (exportStatus, exported) = await V1Evidence.ExportEmployeesAsync(br1Mgr, "export-csv");
        var listedBr2 = br2Employees.Where(id => V1Evidence.ListsEmployee(filtered, id) || V1Evidence.ListsEmployee(searched, id)).ToList();
        var exportedBr2 = exported.Intersect(br2Employees).ToList();
        var audit = await V1Evidence.GatewayAuditAsync(s.Recorder.CorrelationId, $"/lookup/employees/{sibling:D}", 403);

        s.Recorder.WriteAfter(new
        {
            lookup = (int)lookup,
            details = (int)details,
            excelBr2 = (int)excel,
            csv = (int)exportStatus,
            leakedInAnswers = lookupBody.Contains(siblingName, StringComparison.Ordinal) || detailsBody.Contains(siblingName, StringComparison.Ordinal),
            listedBr2,
            exportedBr2
        });
        s.Recorder.WriteAudit(new { source = "gateway_audit_db.gateway_audit_entries", row = audit });
        s.Recorder.WriteDbChecks(new { br2Employees = br2Employees.Count, listedBr2 = listedBr2.Count, exportedBr2 = exportedBr2.Count, auditRow = audit.Count > 0 });

        Assert.Equal(HttpStatusCode.Forbidden, lookup);
        Assert.Equal(HttpStatusCode.Forbidden, details);
        Assert.Equal(HttpStatusCode.Forbidden, excel);
        Assert.Equal(HttpStatusCode.OK, exportStatus);
        Assert.DoesNotContain(siblingName, lookupBody, StringComparison.Ordinal);
        Assert.DoesNotContain(siblingName, detailsBody, StringComparison.Ordinal);
        Assert.Empty(listedBr2);
        Assert.Empty(exportedBr2);

        Assert.True(audit.Count > 0, "no gateway audit row for the refused lookup");
        Assert.Equal("403", audit["status"]);
        Assert.Equal("forbidden", audit["decision"]);
        Assert.Equal(AcceptanceSeedIds.AgencyAId.ToString("D"), audit["tenantId"]);
        Assert.Equal(AcceptanceSeedIds.Br1OrgUnitId.ToString("D"), audit["scopeOrgUnitId"]);
        Assert.Equal("org-scope-denied", audit["reason"]);
        Assert.Equal("Employee", audit["resourceType"]);
        Assert.Equal(sibling.ToString("D"), audit["resourceId"]);
        s.Recorder.WriteResult("Pass");
    }
}
