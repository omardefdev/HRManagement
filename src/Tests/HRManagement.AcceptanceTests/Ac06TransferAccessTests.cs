using System.Net;
using HRManagement.ServiceDefaults;
using static HRManagement.AcceptanceTests.RecruitmentAcceptance;

namespace HRManagement.AcceptanceTests;

/// <summary>
/// AC-06: a transfer moves an employee's visibility. A seeded law50 employee of BR1 (a different one each run) is transferred to BR2
/// through HR.Movements — a-movements records and executes it, a-management-approver (another person) approves it — the saga publishes
/// ITransferExecuted and HR.Core moves him: br1-mgr loses him (403, PLAN-52) and br2-mgr gains him (200). PLAN-65: a real transfer,
/// every state read from the databases, and no SQL write: HR.Core has no screen that classifies the regime of an employee created on its
/// form (an UnclassifiedRegime exception opens only on a recruitment hire or the seed's backfill), so the class takes an employee the
/// seed already classified, never one of the fixed ids the other classes read, and none with an open transfer or a separation.
/// </summary>
[Trait("Plan", "65")]
[Trait("Wave", "1")]
[RequiredAcceptance]
public class Ac06TransferAccessTests
{
    private const string Ac = "AC-06";
    private const string MovementsDb = "hr_movements_db";
    // The saga's end on the request: ApprovalStatus.Executed, written by the movements consumer (SagaSupportConsumers).
    private static readonly string Executed = ((int)HRManagement.SharedKernel.Enums.ApprovalStatus.Executed).ToString(System.Globalization.CultureInfo.InvariantCulture);
    private static readonly TimeSpan SagaWindow = TimeSpan.FromMinutes(3);

    [SkippableFact]
    public async Task Transfer_moves_employee_visibility_between_branch_managers()
    {
        AcceptanceEnv.RequireEnabled();
        var s = await StartAsync(Ac, "06", "AC-06 a real BR1 -> BR2 transfer: br1-mgr loses the employee, br2-mgr gains him",
            "br1-mgr", "br2-mgr", "a-movements", "a-management-approver");
        var toUnit = AcceptanceSeedIds.Br2OrgUnitId;
        var tag = V1Evidence.RunTag("AC-06");
        s.Steps("""
            1. hr_core_db: a seeded employee of BR1's subtree, active, classified law50, not one of the seed's fixed ids, with no
               open movement the gate meets (hr_movements_db: a transfer approved and not executed; a secondment, loan or delegation
               approved or active whose last day is today or later) and no open separation record (hr_contracts_db), at random among
               them: a different one each run.
            2. Before: br1-mgr's lookup of him -> 200, br2-mgr's -> 403.
            3. a-movements records a transfer BR1 -> BR2 effective today; a-management-approver approves it (another person); a-movements
               executes it.
            4. hr_movements_db: the request Executed and its saga Completed (ITransferExecuted); hr_core_db: his unit is BR2's, his old
               employment record closed and a new one open.
            5. After: br1-mgr's lookup -> 403, br2-mgr's -> 200.
            """);

        var (employee, fromUnit) = await PickEmployeeAsync();

        var (br1Before, _) = await s["br1-mgr"].GetWithStatusAsync("before-br1", $"api/hr-core/api/lookup/employees/{employee:D}");
        var (br2Before, _) = await s["br2-mgr"].GetWithStatusAsync("before-br2", $"api/hr-core/api/lookup/employees/{employee:D}");
        var recordsBefore = await V1Evidence.TextAsync(V1Evidence.CoreDb,
            $"SELECT count(*)::text || '|' || count(*) FILTER (WHERE \"EndDate\" IS NULL)::text FROM \"EmploymentRecords\" WHERE \"EmployeeId\"='{employee:D}';");
        s.Recorder.WriteBefore(new { employee, unit = await UnitAsync(employee), br1Manager = (int)br1Before, br2Manager = (int)br2Before, employmentRecords = recordsBefore });
        Assert.Equal(HttpStatusCode.OK, br1Before);
        Assert.Equal(HttpStatusCode.Forbidden, br2Before);

        var today = DateTime.UtcNow.Date.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        await s["a-movements"].PostAsync("create", "ui/hr-movements/TransferRequests/Create", "ui/hr-movements/TransferRequests/Create",
        [
            new("EmployeeId", employee.ToString("D")), new("FromOrgUnitId", fromUnit.ToString("D")), new("ToOrgUnitId", toUnit.ToString("D")),
            new("RequestDate", today), new("EffectiveDate", today), new("Reason", tag)
        ]);
        var transfer = await V1Evidence.TextAsync(MovementsDb, $"SELECT COALESCE((SELECT \"Id\"::text FROM \"TransferRequests\" WHERE \"Reason\"='{tag}'), '');");
        Assert.True(Guid.TryParse(transfer, out _), "the transfer was not recorded");
        await s["a-management-approver"].PostAsync("approve", $"ui/hr-movements/TransferRequests/Approve/{transfer}", $"ui/hr-movements/TransferRequests/Details/{transfer}", []);
        var executePage = await s["a-movements"].PostAsync("execute", $"ui/hr-movements/TransferRequests/Execute/{transfer}", $"ui/hr-movements/TransferRequests/Details/{transfer}", []);
        // The execute commits its transition in the request: a refused one (a gate's message on the details page) leaves the request
        // Approved and starts no saga. Say which gate at once instead of waiting out the saga window.
        var statusAfterExecute = await V1Evidence.TextAsync(MovementsDb, $"SELECT COALESCE((SELECT \"Status\"::text FROM \"TransferRequests\" WHERE \"Id\"='{transfer}'), '');");
        if (statusAfterExecute != Executed)
        {
            var alert = System.Text.RegularExpressions.Regex.Match(executePage, @"alert-(?:danger|warning)[^>]*>\s*<i[^>]*></i>\s*([^<]+)<");
            var refusal = alert.Success ? alert.Groups[1].Value.Trim() : "no alert on the details page";
            s.Checks(new { employee, transfer, statusAfterExecute, executeRefusal = refusal });
            Assert.Fail($"The execute of transfer {transfer} was refused (status {statusAfterExecute}): {refusal}");
        }

        var saga = await UntilAsync("the transfer saga's end", () => V1Evidence.TextAsync(MovementsDb,
            "SELECT COALESCE((SELECT \"CurrentState\" || '|' || \"CompletedParties\" || '|' || COALESCE(\"LastFaultParty\",'') " +
            $"FROM \"TransferSagaStates\" WHERE \"TransferRequestId\"='{transfer}' LIMIT 1), '');"),
            state => state.Split('|')[0] is "Completed" or "AwaitingIntervention" or "Cancelled", SagaWindow);
        var unitAfter = await UntilAsync("his unit in HR.Core", () => UnitAsync(employee), unit => unit == toUnit.ToString("D"), TimeSpan.FromMinutes(1));
        var request = await V1Evidence.TextAsync(MovementsDb,
            $"SELECT \"Status\"::text || '|' || COALESCE(\"UpdatedAt\"::text,'') || '|' || COALESCE(\"ApprovedBy\"::text,'') || '|' || COALESCE(\"RequestedBy\"::text,'') FROM \"TransferRequests\" WHERE \"Id\"='{transfer}';");
        var recordsAfter = await V1Evidence.TextAsync(V1Evidence.CoreDb,
            $"SELECT count(*)::text || '|' || count(*) FILTER (WHERE \"EndDate\" IS NULL)::text || '|' || COALESCE(max(\"OrgUnitId\"::text) FILTER (WHERE \"EndDate\" IS NULL), '') FROM \"EmploymentRecords\" WHERE \"EmployeeId\"='{employee:D}';");

        var (br1After, _) = await s["br1-mgr"].GetWithStatusAsync("after-br1", $"api/hr-core/api/lookup/employees/{employee:D}");
        var (br2After, br2Body) = await s["br2-mgr"].GetWithStatusAsync("after-br2", $"api/hr-core/api/lookup/employees/{employee:D}");

        var parts = request.Split('|');
        s.Checks(new
        {
            employee,
            transfer,
            request = new { status = parts[0], executed = parts[0] == Executed, updatedAt = parts[1], approvedBy = parts[2], requestedBy = parts[3] },
            saga,
            unitBefore = fromUnit,
            unitAfter,
            employmentRecordsBefore = recordsBefore,
            employmentRecordsAfter = recordsAfter,
            br1Manager = new { before = (int)br1Before, after = (int)br1After },
            br2Manager = new { before = (int)br2Before, after = (int)br2After }
        });

        Assert.Equal("Completed", saga.Split('|')[0]);
        Assert.Equal(toUnit.ToString("D"), unitAfter);
        Assert.Equal(Executed, parts[0]);
        Assert.NotEqual(parts[2], parts[3]);
        var after = recordsAfter.Split('|');
        Assert.Equal(int.Parse(recordsBefore.Split('|')[0], System.Globalization.CultureInfo.InvariantCulture) + 1, int.Parse(after[0], System.Globalization.CultureInfo.InvariantCulture));
        Assert.Equal("1", after[1]);
        Assert.Equal(HttpStatusCode.Forbidden, br1After);
        Assert.Equal(HttpStatusCode.OK, br2After);
        Assert.Contains(employee.ToString("D"), br2Body, StringComparison.OrdinalIgnoreCase);
        s.Recorder.WriteResult("Pass");
    }


    /// <summary>
    /// The subject of this run: a seeded employee of BR1's subtree (his own unit, from his open record), active, classified law50, not one
    /// of AcceptanceSeedIds' fixed ids, with no open transfer and no separation; random among them, so the class repeats on one stack.
    /// </summary>
    private static async Task<(Guid Employee, Guid Unit)> PickEmployeeAsync()
    {
        var fixedIds = string.Join(",", typeof(AcceptanceSeedIds).GetFields(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static)
            .Where(f => f.FieldType == typeof(Guid)).Select(f => $"'{(Guid)f.GetValue(null)!:D}'"));
        var candidates = await V1Evidence.TextAsync(V1Evidence.CoreDb,
            "SELECT COALESCE(string_agg(x.id || ':' || x.unit, ','), '') FROM (SELECT e.\"Id\"::text AS id, e.\"PrimaryOrgUnitId\"::text AS unit " +
            "FROM \"Employees\" e JOIN \"OrgUnits\" o ON o.\"Id\" = e.\"PrimaryOrgUnitId\" " +
            "JOIN \"EmploymentRecords\" r ON r.\"EmployeeId\" = e.\"Id\" AND r.\"EndDate\" IS NULL AND r.\"OrgUnitId\" = e.\"PrimaryOrgUnitId\" " +
            $"WHERE e.\"TenantId\"='{AcceptanceSeedIds.AgencyAId:D}' AND e.\"CurrentStatus\" = 0 AND lower(r.\"Status\") = 'active' AND r.\"LegalRegimeId\" = 'law50' " +
            "AND o.\"MaterializedPath\" LIKE (SELECT COALESCE(NULLIF(\"MaterializedPath\", ''), '/' || \"Id\"::text || '/') FROM \"OrgUnits\" " +
            $"WHERE \"Id\"='{AcceptanceSeedIds.Br1OrgUnitId:D}') || '%' AND e.\"Id\"::text NOT IN ({fixedIds}) ORDER BY random() LIMIT 40) x;");
        // PLAN-72 (P-11): the old execute gate counted any other transfer approved or executed, and any secondment or loan approved or
        // active, with no dates (main's run 48665817885 met it), so this pick left out every employee with a movement. The new gate
        // refuses only an open movement the transfer meets (D-72-1, D-72-2): a transfer approved and not executed, or a secondment, loan
        // or delegation approved or active whose last day is on or after today (the transfer's effective date); and an open separation
        // record or a status that stops a movement (D-72-3; the pick takes active employees only). The pick leaves out exactly those
        // and nothing more: an employee with an executed transfer, a closed or past temporary movement, or a pending request stays a
        // candidate, so a conflict the new gate would raise wrongly is not hidden. The check after the execute still names any refusal.
        var today = DateTime.UtcNow.Date.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        var moving = await V1Evidence.IdsAsync(MovementsDb,
            "SELECT COALESCE(string_agg(DISTINCT x.id, ','), '') FROM (" +
            "SELECT \"EmployeeId\"::text AS id FROM \"TransferRequests\" WHERE NOT \"IsCancelled\" AND \"Status\" = 1 " +
            $"UNION SELECT \"EmployeeId\"::text FROM \"SecondmentRequests\" WHERE NOT \"IsCancelled\" AND \"Status\" IN (1, 2) AND \"EndDate\" >= '{today}' " +
            $"UNION SELECT \"EmployeeId\"::text FROM \"LoanAssignmentRequests\" WHERE NOT \"IsCancelled\" AND \"Status\" IN (1, 2) AND \"EndDate\" >= '{today}' " +
            $"UNION SELECT \"EmployeeId\"::text FROM \"DelegationRequests\" WHERE NOT \"IsCancelled\" AND \"Status\" IN (1, 2) AND \"EndDate\" >= '{today}') x;");
        var leaving = await V1Evidence.IdsAsync("hr_contracts_db",
            "SELECT COALESCE(string_agg(DISTINCT \"EmployeeId\"::text, ','), '') FROM \"SeparationRecords\" " +
            "WHERE \"Status\" IN ('Draft', 'PendingApproval', 'Approved', 'Executing', 'AwaitingIntervention', 'Compensating');");
        var pick = candidates.Split(',', StringSplitOptions.RemoveEmptyEntries)
            .Select(c => c.Split(':'))
            .Select(p => (Employee: Guid.Parse(p[0]), Unit: Guid.Parse(p[1])))
            .FirstOrDefault(c => !moving.Contains(c.Employee) && !leaving.Contains(c.Employee));
        Assert.True(pick.Employee != Guid.Empty, "no seeded law50 employee of BR1 is free to transfer");
        return pick;
    }

    private static Task<string> UnitAsync(Guid employee) =>
        V1Evidence.TextAsync(V1Evidence.CoreDb, $"SELECT COALESCE((SELECT \"PrimaryOrgUnitId\"::text FROM \"Employees\" WHERE \"Id\"='{employee:D}'), '');");


    private static async Task<T> UntilAsync<T>(string what, Func<Task<T>> read, Func<T, bool> done, TimeSpan window)
    {
        var started = DateTime.UtcNow;
        while (true)
        {
            var value = await read();
            if (done(value) || DateTime.UtcNow - started > window)
                return value;
            await Task.Delay(TimeSpan.FromSeconds(3));
        }
    }
}
