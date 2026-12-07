using System.Net;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using HRManagement.ServiceDefaults;
using static HRManagement.AcceptanceTests.RecruitmentAcceptance;

namespace HRManagement.AcceptanceTests;

/// <summary>
/// AC-06: a transfer moves an employee's visibility. A new employee of BR1 (made for this run on HR.Core's form) is transferred to BR2
/// through HR.Movements — a-movements records and executes it, a-management-approver (another person) approves it — the saga publishes
/// ITransferExecuted and HR.Core moves him: br1-mgr loses him (403, PLAN-52) and br2-mgr gains him (200). PLAN-65: a real transfer,
/// every state read from the databases.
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
        var tenantA = AcceptanceSeedIds.AgencyAId.ToString("D");
        var fromUnit = AcceptanceSeedIds.Br1D1OrgUnitId;
        var toUnit = AcceptanceSeedIds.Br2OrgUnitId;
        var tag = V1Evidence.RunTag("AC-06");
        s.Steps("""
            1. central-a creates an employee in BR1's department on HR.Core's form (a name unique to the run), classified law50 as the
               payroll classes' stated precondition (the movement validates the employee's regime).
            2. Before: br1-mgr's lookup of him -> 200, br2-mgr's -> 403.
            3. a-movements records a transfer BR1 -> BR2 effective today; a-management-approver approves it (another person); a-movements
               executes it.
            4. hr_movements_db: the request Executed and its saga Completed (ITransferExecuted); hr_core_db: his unit is BR2's, his old
               employment record closed and a new one open.
            5. After: br1-mgr's lookup -> 403, br2-mgr's -> 200.
            """);

        var employee = await CreateEmployeeAsync(s, fromUnit, tag);
        var classified = await AcceptancePayrollRegime.ClassifyEmployeeRecordAsync(tenantA, employee, "law50");
        Assert.Equal(1, classified);
        await UntilAsync("the employee's directory user", () => V1Evidence.CountAsync("auth_directory_db",
            $"SELECT count(*) FROM \"AuthUsers\" WHERE \"EmployeeId\"='{employee:D}';"), n => n == 1, TimeSpan.FromMinutes(1));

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
        await s["a-movements"].PostAsync("execute", $"ui/hr-movements/TransferRequests/Execute/{transfer}", $"ui/hr-movements/TransferRequests/Details/{transfer}", []);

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

    private static Task<string> UnitAsync(Guid employee) =>
        V1Evidence.TextAsync(V1Evidence.CoreDb, $"SELECT COALESCE((SELECT \"PrimaryOrgUnitId\"::text FROM \"Employees\" WHERE \"Id\"='{employee:D}'), '');");

    /// <summary>An employee of this run on HR.Core's form (central-a): letters only in the name (an approval title refuses a long number).</summary>
    private static async Task<Guid> CreateEmployeeAsync(RecruitmentSession s, Guid unit, string tag)
    {
        using var central = await ScreenSession.OpenAsync("central-a", s.Recorder);
        var nationalId = "97" + string.Concat(Enumerable.Range(0, 9).Select(_ => RandomNumberGenerator.GetInt32(0, 10).ToString(System.Globalization.CultureInfo.InvariantCulture)));
        var created = await central.PostAsync("create-employee", "ui/hr-core/Employees/Create", "ui/hr-core/Employees/Create",
            new Dictionary<string, string>
            {
                ["NationalId"] = nationalId,
                ["FirstName"] = "منقول",
                ["MiddleName"] = "قبول",
                ["LastName"] = tag,
                ["BirthDate"] = "1990-03-15",
                ["Gender"] = "Male",
                ["MaritalStatus"] = "Single",
                ["PrimaryOrgUnitId"] = unit.ToString("D"),
                ["HireDate"] = DateTime.UtcNow.Date.AddMonths(-3).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture)
            });
        var id = Regex.Match(created.Location ?? "", @"/Employees/Details/([0-9a-fA-F-]{36})");
        Assert.True(id.Success, $"Employees/Create did not redirect to the new employee: {(int)created.Status} {created.Alerts}");
        return Guid.Parse(id.Groups[1].Value);
    }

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
