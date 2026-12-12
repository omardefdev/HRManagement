using System.Globalization;
using HRManagement.SharedKernel.Tenancy;

namespace HRManagement.AcceptanceTests;

/// <summary>
/// PLAN-71 (P-11, P-14) on the demo server (<c>VPS_SSH_HOST=hrm-vps</c>) after the deploy, read-only (psql reads; nothing is written):
/// every employee in service of the demo's agency has an annual balance of the current year (and of the next one inside the opening
/// window); every balance equals its ledger lines (the reconciliation counts zero), and the migration wrote its predicted Opening and Debit
/// lines; the year-opening job's record holds the agency's completed openings. Evidence under <c>artifacts/plan71/vps</c>, never
/// committed. The predictions, in the environment: <c>LVA071_VPS_OPENING</c> (the migration's Opening lines, P0: 425) and
/// <c>LVA071_VPS_DEBIT</c> (its Debit lines, P0: 401).
/// </summary>
[Trait("Plan", "71")]
[Trait("Wave", "2")]
public partial class AcOps36VpsBootTests
{
    private static readonly string Lva71Out = Path.Combine(AcceptanceHarness.RepoRoot, "artifacts", "plan71", "vps");
    private static readonly string Lva71Agency = TenantDefaults.DefaultTenantId.ToString("D");

    private static EvidenceRecorder StartLva71(string key, string scenario)
    {
        var recorder = new EvidenceRecorder("vps", $"lva71-{key}-{Guid.NewGuid():N}", Lva71Out) { ScenarioKey = key };
        recorder.WriteMetadata(scenario, "psql reads only");
        AcceptanceGate.RequireEnabled(recorder);
        AcceptanceGate.RequireData(recorder, Remote, "خادم العرض غير محدد", "Set VPS_SSH_HOST=hrm-vps: this check is for the demo server.");
        return recorder;
    }

    /// <summary>The leave year's today: the calendar day in Damascus (UTC+3).</summary>
    private static DateOnly Lva71Today => DateOnly.FromDateTime(DateTime.UtcNow.AddHours(3));

    private static IReadOnlyList<int> Lva71OpenYears =>
        Lva71Today >= new DateOnly(Lva71Today.Year + 1, 1, 1).AddDays(-31) ? [Lva71Today.Year, Lva71Today.Year + 1] : [Lva71Today.Year];

    [SkippableFact]
    public void AC_LVA_71_vps_every_employee_in_service_has_an_annual_balance_of_each_open_year()
    {
        var recorder = StartLva71("balances", "Demo server: every employee in service of the demo's agency has an annual balance of the current year and, inside the window, of the next");
        var inService = Sql("hr_core_db",
                $"select \"Id\" from \"Employees\" where \"TenantId\" = '{Lva71Agency}' and \"CurrentStatus\" in (0, 1, 4, 5)")
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var missing = new Dictionary<int, int>();
        foreach (var year in Lva71OpenYears)
        {
            var withBalance = Sql("hr_contracts_db",
                    $"select \"EmployeeId\" from \"LeaveBalances\" where \"TenantId\" = '{Lva71Agency}' and \"LeaveType\" = 'Annual' and \"Year\" = {year.ToString(CultureInfo.InvariantCulture)}")
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
            missing[year] = inService.Count(id => !withBalance.Contains(id));
        }

        recorder.WriteScenarioDbChecks(new { inService = inService.Count, openYears = Lva71OpenYears, missing });
        Assert.NotEmpty(inService);
        Assert.All(missing, m => Assert.True(m.Value == 0, $"{m.Value} employee(s) in service have no annual {m.Key} balance."));
        recorder.WriteResult("Pass");
    }

    [SkippableFact]
    public void AC_LVA_71_vps_every_balance_equals_its_lines_and_the_migration_wrote_its_predicted_lines()
    {
        var recorder = StartLva71("ledger", "Demo server: no balance differs from its ledger lines; the migration's Opening and Debit lines as P0 predicted");
        var differences = Sql("hr_contracts_db",
            "select count(*) from \"LeaveBalances\" b where b.\"TotalEntitlement\" <> coalesce((select sum(e.\"Days\") from \"LeaveBalanceEntries\" e " +
            "where e.\"LeaveBalanceId\" = b.\"Id\" and e.\"Side\" = 'Entitlement'), 0) or b.\"Used\" <> coalesce((select sum(e.\"Days\") from \"LeaveBalanceEntries\" e " +
            "where e.\"LeaveBalanceId\" = b.\"Id\" and e.\"Side\" = 'Used'), 0)").Single();
        var migration = Sql("hr_contracts_db",
            "select count(*) filter (where \"Kind\" = 'Opening') || '|' || count(*) filter (where \"Kind\" = 'Debit') from \"LeaveBalanceEntries\" " +
            "where \"Source\" = 'Migration' and \"SourceRef\" = 'LVA071-migration'").Single().Split('|');
        var predicted = (VpsPicture.Value("LVA071_VPS_OPENING") is { Length: > 0 } o ? o : "425", VpsPicture.Value("LVA071_VPS_DEBIT") is { Length: > 0 } d ? d : "401");
        var forced = Sql("hr_contracts_db",
            "select string_agg(relname || ':' || relforcerowsecurity::text, ',' order by relname) from pg_class where relname in " +
            "('LeaveBalanceEntries', 'LeaveYearRuns', 'LeaveBalanceAdjustments', 'LeaveOpeningImports', 'LeaveRequestRepairs')").Single();
        recorder.WriteScenarioDbChecks(new { differences, migrationOpening = migration[0], migrationDebit = migration[1], predicted, forced });

        Assert.Equal("0", differences);
        Assert.Equal((predicted.Item1, predicted.Item2), (migration[0], migration[1]));
        Assert.All(forced.Split(','), f => Assert.EndsWith(":true", f, StringComparison.Ordinal));
        recorder.WriteResult("Pass");
    }

    [SkippableFact]
    public void AC_LVA_71_vps_the_year_opening_jobs_record_holds_the_agencys_completed_openings()
    {
        var recorder = StartLva71("runs", "Demo server: the year-opening job's record holds a completed opening of each open year for the demo's agency");
        var runs = Sql("hr_contracts_db",
                $"select \"Year\" || '|' || \"Step\" || '|' || \"Outcome\" || '|' || \"Made\" || '|' || \"Refused\" || '|' || coalesce(\"ActorId\"::text, 'job') " +
                $"from \"LeaveYearRuns\" where \"TenantId\" = '{Lva71Agency}' order by \"StartedAt\"")
            .ToList();
        recorder.WriteScenarioDbChecks(new { runs });
        foreach (var year in Lva71OpenYears)
        {
            var y = year.ToString(CultureInfo.InvariantCulture);
            Assert.Contains(runs, r => r.StartsWith($"{y}|Opening|Completed|", StringComparison.Ordinal));
        }

        recorder.WriteResult("Pass");
    }
}
