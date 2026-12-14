using System.Diagnostics;
using System.Globalization;
using HRManagement.E2E;

namespace HRManagement.AcceptanceTests;

/// <summary>
/// PLAN-72 (P-9, P-12) on the demo server (<c>VPS_SSH_HOST=hrm-vps</c>) after the deploy, with the AC-OPS-36 helpers. Read-only but one:
/// migration MOV072 is recorded with its index and its three constraints, no employee has two open transfers, and the read-only report of
/// the requests the old gate held runs (its counts recorded). The one check that writes records a transfer request, marked «PLAN-72 server
/// check», for an employee of the demo who has an executed transfer and no open movement: its details page shows no conflict from the old
/// transfer; it is approved when the demo lets it be, and cancelled by its creator. When the demo has no employee with an executed transfer
/// the check says so and stops there (nothing is written). Evidence under <c>artifacts/plan72/vps</c>, never committed.
/// </summary>
[Trait("Plan", "72")]
[Trait("Wave", "2")]
public partial class AcOps36VpsBootTests
{
    private const string Mov72Marker = "PLAN-72 server check";
    private const string Mov72Approver = "e2e-checker-mgmt";
    private const string Mov72Creator = "e2e-movements-ops";
    private static readonly string Mov72Out = Path.Combine(AcceptanceHarness.RepoRoot, "artifacts", "plan72", "vps");

    private static EvidenceRecorder StartMov72(string key, string scenario)
    {
        var recorder = new EvidenceRecorder("vps", $"mov72-{key}-{Guid.NewGuid():N}", Mov72Out) { ScenarioKey = key };
        recorder.WriteMetadata(scenario, "demo users on the server (password read into memory only)");
        AcceptanceGate.RequireEnabled(recorder);
        AcceptanceGate.RequireData(recorder, Remote, "خادم العرض غير محدد", "Set VPS_SSH_HOST=hrm-vps: this check is for the demo server.");
        return recorder;
    }

    [SkippableFact]
    public void AC_MOV_72_vps_the_migration_its_index_and_constraints_are_in_place_and_no_employee_has_two_open_transfers()
    {
        var recorder = StartMov72("migration", "Demo server: MOV072 is recorded, the one-open-transfer index and the three period constraints exist, btree_gist is installed, no employee has two open transfers");
        var migration = Sql("hr_movements_db", "select count(*) from \"__EFMigrationsHistory\" where \"MigrationId\" like '%MOV072_OneOpenTransfer'").Single();
        var index = Sql("hr_movements_db", "select count(*) from pg_indexes where indexname = 'UX_TransferRequests_OneOpenPerEmployee' and indexdef like '%UNIQUE%'").Single();
        var constraints = Sql("hr_movements_db", "select count(*) from pg_constraint where contype = 'x' and conname in ('EX_SecondmentRequests_OpenPeriodPerEmployee', 'EX_LoanAssignmentRequests_OpenPeriodPerEmployee', 'EX_DelegationRequests_OpenPeriodPerEmployee')").Single();
        var extension = Sql("hr_movements_db", "select count(*) from pg_extension where extname = 'btree_gist'").Single();
        var twoOpen = Sql("hr_movements_db", "select count(*) from (select \"TenantId\", \"EmployeeId\" from \"TransferRequests\" where \"Status\" = 1 and not \"IsCancelled\" group by 1, 2 having count(*) > 1) x").Single();
        recorder.WriteScenarioDbChecks(new { migration, index, constraints, extension, employeesWithTwoOpenTransfers = twoOpen });
        Assert.Equal(["1", "1", "3", "1", "0"], [migration, index, constraints, extension, twoOpen]);
        recorder.WriteResult("Pass");
    }

    [SkippableFact]
    public async Task AC_MOV_72_vps_the_report_of_held_requests_runs_and_writes_nothing()
    {
        var recorder = StartMov72("report", "Demo server: scripts/mov072-blocked-report.ps1 runs as hrm_backup (read-only) and records how many requests the old gate held, how many the new rules free, and how many stay in conflict");
        var before = Sql("hr_movements_db", "select md5(coalesce(string_agg(\"Id\"::text || \"Status\" || \"IsCancelled\", ',' order by \"Id\"), '')) from \"TransferRequests\"").Single();
        Directory.CreateDirectory(Mov72Out);
        var start = new ProcessStartInfo("pwsh", ["-NoProfile", "-ExecutionPolicy", "Bypass", "-File", Path.Combine(AcceptanceHarness.RepoRoot, "scripts", "mov072-blocked-report.ps1"),
            "-Target", "hrm-vps", "-SshHost", SshHost ?? "hrm-vps", "-OutDir", Mov72Out])
        { RedirectStandardOutput = true, RedirectStandardError = true, WorkingDirectory = AcceptanceHarness.RepoRoot };
        using var script = Process.Start(start)!;
        var output = await script.StandardOutput.ReadToEndAsync();
        var error = await script.StandardError.ReadToEndAsync();
        await script.WaitForExitAsync();
        var after = Sql("hr_movements_db", "select md5(coalesce(string_agg(\"Id\"::text || \"Status\" || \"IsCancelled\", ',' order by \"Id\"), '')) from \"TransferRequests\"").Single();
        var summary = output.Split('\n').FirstOrDefault(l => l.StartsWith("PLAN-72 report of held requests", StringComparison.Ordinal)) ?? "";
        recorder.WriteScenarioDbChecks(new { exit = script.ExitCode, summary, lines = output.Split('\n').Where(l => l.Length > 0).ToList(), error, before, after });
        Assert.True(script.ExitCode == 0, error);
        Assert.Contains("read as hrm_backup|false", summary, StringComparison.Ordinal);
        Assert.Equal(before, after);
        recorder.WriteResult("Pass");
    }

    [SkippableFact]
    [VpsWrites(VpsWriteKind.Data, "a transfer whose reason is PLAN-72 server check, cancelled by its creator", "hr_movements_db.TransferRequests", "hr_movements_db.TransferApprovals", "hr_movements_db.MovementChecklists")]
    public async Task AC_MOV_72_vps_an_employee_with_an_executed_transfer_gets_a_new_request_with_no_conflict_from_it()
    {
        var recorder = StartMov72("again", "Demo server: an employee with an executed transfer and no open movement gets a new transfer request; its page shows no conflict from the old one; approved when the demo lets it be, then cancelled by its creator");
        var day = DateTime.UtcNow.Date.AddDays(60).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var executed = Sql("hr_movements_db", "select distinct \"EmployeeId\"::text from \"TransferRequests\" where \"Status\" = 4 and not \"IsCancelled\"").ToList();
        var busy = Sql("hr_movements_db",
            "select distinct x.id from (select \"EmployeeId\"::text as id from \"TransferRequests\" where not \"IsCancelled\" and \"Status\" = 1 " +
            $"union select \"EmployeeId\"::text from \"SecondmentRequests\" where not \"IsCancelled\" and \"Status\" in (1, 2) and \"EndDate\" >= '{day}' " +
            $"union select \"EmployeeId\"::text from \"LoanAssignmentRequests\" where not \"IsCancelled\" and \"Status\" in (1, 2) and \"EndDate\" >= '{day}' " +
            $"union select \"EmployeeId\"::text from \"DelegationRequests\" where not \"IsCancelled\" and \"Status\" in (1, 2) and \"EndDate\" >= '{day}') x")
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        // An open separation record would refuse the request for its own reason (D-72-3) and hide what this check proves.
        var leaving = Sql("hr_contracts_db",
            "select distinct \"EmployeeId\"::text from \"SeparationRecords\" where \"Status\" in ('Draft', 'PendingApproval', 'Approved', 'Executing', 'AwaitingIntervention', 'Compensating')")
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var subject = executed.FirstOrDefault(e => !busy.Contains(e) && !leaving.Contains(e)
            && Sql("hr_core_db", $"select count(*) from \"Employees\" where \"Id\" = '{e}' and \"CurrentStatus\" = 0 and \"TenantId\" = '{HRManagement.SharedKernel.Tenancy.TenantDefaults.DefaultTenantId:D}'").Single() == "1");
        // Where it stops and why when the demo has no such employee: nothing is written (the gate records it as Blocked).
        recorder.WriteScenarioDbChecks(new { executedTransferEmployees = executed.Count, subject, stoppedAt = subject is null ? "choosing the employee" : null });
        AcceptanceGate.RequireData(recorder, subject is not null,
            "لا يوجد على خادم العرض موظف نشط له نقل منفّذ ولا حركة مفتوحة له",
            $"The demo has no active employee with an executed transfer and no open movement ({executed.Count} employees with an executed transfer): the check stops before writing.");

        var password = DemoPassword();
        var (approver, _) = await SignInAsync(Mov72Approver, password, "/ui/hr-movements/");
        var (creator, _) = await SignInAsync(Mov72Creator, password, "/ui/hr-movements/");
        using (approver)
        using (creator)
        {
            var units = Sql("hr_core_db", "select \"Id\" from \"OrgUnits\" order by \"Code\" limit 2");
            var reason = $"{Mov72Marker} {Guid.NewGuid():N}"[..44];
            var (create, createPath, _) = await PostFormAsync(creator, "/ui/hr-movements/TransferRequests/Create", new Dictionary<string, string>
            {
                ["__RequestVerificationToken"] = await TokenAsync(creator, "/ui/hr-movements/TransferRequests/Create"),
                ["EmployeeId"] = subject!,
                ["FromOrgUnitId"] = units[0],
                ["ToOrgUnitId"] = units[^1],
                ["RequestDate"] = DateTime.UtcNow.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                ["EffectiveDate"] = day,
                ["Reason"] = reason
            });
            Assert.True(create == 200, $"transfer create answered {create} at {createPath}");
            var transfer = Sql("hr_movements_db", $"select \"Id\" from \"TransferRequests\" where \"Reason\" = '{reason}'").Single();
            try
            {
                using var details = await approver.GetAsync($"https://{AppDomain}/ui/hr-movements/TransferRequests/Details/{transfer}");
                var page = System.Net.WebUtility.HtmlDecode(await details.Content.ReadAsStringAsync());
                var clear = page.Contains("data-movement-decision-panel=\"clear\"", StringComparison.Ordinal);
                var (approve, approvePath, _) = await PostFormAsync(approver, $"/ui/hr-movements/TransferRequests/Approve/{transfer}",
                    new Dictionary<string, string> { ["__RequestVerificationToken"] = await TokenAsync(approver, $"/ui/hr-movements/TransferRequests/Details/{transfer}") });
                var status = Sql("hr_movements_db", $"select \"Status\" from \"TransferRequests\" where \"Id\" = '{transfer}'").Single();
                recorder.WriteScenarioDbChecks(new
                {
                    employee = subject,
                    transfer,
                    executedBefore = Sql("hr_movements_db", $"select count(*) from \"TransferRequests\" where \"EmployeeId\" = '{subject}' and \"Status\" = 4").Single(),
                    panelClear = clear,
                    approve,
                    approvePath,
                    statusAfterApprove = status,
                    stoppedAt = status == "1" ? null : "the approval",
                    why = status == "1" ? null : "the demo refused the approval for a reason of its own data; the page's alert names it"
                });
                Assert.True(clear, "The new request's details page shows a conflict: the old executed transfer still blocks.");
            }
            finally
            {
                var (cancel, cancelPath, _) = await PostFormAsync(creator, $"/ui/hr-movements/TransferRequests/Cancel/{transfer}", new Dictionary<string, string>
                {
                    ["__RequestVerificationToken"] = await TokenAsync(creator, "/ui/hr-movements/TransferRequests/Create"),
                    ["reason"] = Mov72Marker
                });
                Assert.True(cancel == 200, $"transfer cancel answered {cancel} at {cancelPath}");
            }
        }

        recorder.WriteResult("Pass");
    }
}
