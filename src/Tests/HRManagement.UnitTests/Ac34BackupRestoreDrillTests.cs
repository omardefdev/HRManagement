using System.Text.Json;

namespace HRManagement.UnitTests;

/// <summary>
/// AC-34 (PLAN-70): the live backup-and-restore drill is wired into CI. Its script, the backup and the restore it runs, and the
/// relationship checks exist; AC-34 and AC-OPS-70 are required in the prodlike-restore stage and AC-34 is no longer kept out
/// of CI; its owner is PLAN-70 and its test proves the claim; the old five-database dump (acceptance-backup-restore.ps1) is gone.
/// </summary>
public class Ac34BackupRestoreDrillTests
{
    private static string Root => Ops070BackupCatalogTests.RepoRoot;

    [Fact]
    public void The_drill_and_what_it_runs_exist_and_the_old_dump_is_gone()
    {
        foreach (var file in new[]
                 {
                     "scripts/ci/acceptance-restore-drill.ps1", "scripts/ops070-backup.sh", "scripts/ops070-restore.sh",
                     "scripts/verify-restore.sh", "scripts/verify-restore-relationships.sql", "scripts/sql/ops070-catalog-fingerprint.sql",
                     "scripts/ops070-catalog-fingerprint.sh",
                     "docker-compose.acceptance-restore.yml",
                     "docker-compose.acceptance-restore-drill.yml",
                 })
            Assert.True(global::System.IO.File.Exists(Path.Combine(Root, file)), $"{file} is missing");
        Assert.False(global::System.IO.File.Exists(Path.Combine(Root, "scripts", "acceptance-backup-restore.ps1")));
        Assert.False(global::System.IO.File.Exists(Path.Combine(Root, "docker-compose.dr-drill.yml")));
    }

    [Fact]
    public void AC_34_is_a_required_drill_of_its_own_stage_and_proves_its_claim()
    {
        using var scope = JsonDocument.Parse(global::System.IO.File.ReadAllText(Path.Combine(Root, "tests", "acceptance", "ci-scope.json")));
        var prodLike = scope.RootElement.GetProperty("prodLike").EnumerateArray().ToList();
        foreach (var name in new[] { "Ac34BackupRestoreLiveTests", "AcOps70BackupRestoreTests" })
        {
            var entry = Assert.Single(prodLike, e => e.GetProperty("class").GetString() == name);
            Assert.True(entry.GetProperty("required").GetBoolean());
            Assert.Equal("restore", entry.GetProperty("group").GetString());
        }

        Assert.DoesNotContain(scope.RootElement.GetProperty("excluded").EnumerateArray(), e => e.GetProperty("class").GetString()!.StartsWith("Ac34BackupRestoreLiveTests", StringComparison.Ordinal));
        var stage = Assert.Single(scope.RootElement.GetProperty("order").EnumerateArray(), o => o.GetProperty("group").GetString() == "restore");
        Assert.Equal("restore", stage.GetProperty("drill").GetString());
        Assert.Equal("prodlike", stage.GetProperty("stack").GetString());
        var final = Assert.Single(scope.RootElement.GetProperty("stageJobs").EnumerateArray(), j => j.GetProperty("name").GetString() == "prodlike-final");
        Assert.Contains("prodlike-restore", final.GetProperty("waitFor").EnumerateArray().Select(w => w.GetString()));

        using var owners = JsonDocument.Parse(global::System.IO.File.ReadAllText(Path.Combine(Root, "tests", "acceptance", "ac-ownership.json")));
        var ac34 = owners.RootElement.GetProperty("acs").GetProperty("AC-34");
        Assert.Equal("PLAN-70", ac34.GetProperty("ownerPlan").GetString());
        Assert.True(ac34.GetProperty("provesClaim").GetBoolean());
        Assert.False(ac34.GetProperty("legacyContractOnly").GetBoolean());
        Assert.True(owners.RootElement.GetProperty("acs").TryGetProperty("AC-OPS-70", out _));
    }

    [Fact]
    public void The_job_runs_the_drill_between_the_two_halves_and_no_test_class_deletes_a_volume()
    {
        var job = global::System.IO.File.ReadAllText(Path.Combine(Root, "scripts", "ci", "acceptance-job.ps1"));
        var before = job.IndexOf("$drillClass.Before_", StringComparison.Ordinal);
        var drill = job.IndexOf("(Join-Path $PSScriptRoot \"acceptance-restore-drill.ps1\")", StringComparison.Ordinal);
        var after = job.IndexOf("$drillClass.After_", StringComparison.Ordinal);
        Assert.True(before > 0 && drill > before && after > drill, "the job must run Before, the drill, then After");
        // The only "down" of the drill class is its own second projects' removal (never the stack under test); AC-34's has none.
        var tests = Path.Combine(Root, "src", "Tests", "HRManagement.AcceptanceTests");
        var drillClass = global::System.IO.File.ReadAllText(Path.Combine(tests, "AcOps70BackupRestoreTests.cs"));
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(drillClass, "\"down\""));
        Assert.DoesNotMatch(@"RemoveProjectAsync\(\s*Project\b", drillClass);
        Assert.Matches(@"const string project = ""hrm-ops070-e"";", drillClass);
        Assert.Matches(@"const string project = ""hrm-ops070-f"";", drillClass);
        Assert.DoesNotContain("\"down\"", global::System.IO.File.ReadAllText(Path.Combine(tests, "Ac34BackupRestoreLiveTests.cs")));

        var drillScript = global::System.IO.File.ReadAllText(Path.Combine(Root, "scripts", "ci", "acceptance-restore-drill.ps1"));
        Assert.Contains("\"down\", \"--volumes\", \"--remove-orphans\"", drillScript);
        Assert.Contains("--repository \"${DrillDir}/offsite/repository\"", drillScript);
        Assert.Contains("measured_restore_seconds", drillScript);
        // AC-34 reads the seconds as integers; PowerShell writes a rounded double as 384.0 (run 5 of the local drill, P6).
        Assert.Contains("$measured = [int][math]::Round(", drillScript);
        Assert.Contains("$extra.snapshotAgeSeconds = [int][math]::Round(", drillScript);
        // P-7: the catalog read before the backup equals the one after the restore, as hrm_backup (never the administrator),
        // through the ops tool (an acceptance script reads no .sql file, AcceptanceScriptSqlWriteTests).
        Assert.Contains("scripts/ops070-catalog-fingerprint.sh", drillScript);
        Assert.True(drillScript.IndexOf("Read-CatalogFingerprint -Label \"before\"", StringComparison.Ordinal)
                    < drillScript.IndexOf("/opt/hrm-backup/ops070-backup.sh", StringComparison.Ordinal), "the fingerprint must be read before the backup");
        Assert.DoesNotContain("POSTGRES_USER", drillScript);
        var fingerprint = global::System.IO.File.ReadAllText(Path.Combine(Root, "scripts", "ops070-catalog-fingerprint.sh"));
        Assert.Equal(2, System.Text.RegularExpressions.Regex.Matches(fingerprint, "psql -X -At -v ON_ERROR_STOP=1 -U hrm_backup ").Count);
        Assert.DoesNotContain("POSTGRES_USER", fingerprint);
    }

    [Fact]
    public void Every_library_function_the_drill_calls_is_defined_in_what_it_dot_sources()
    {
        // Run 2 of the local drill (P6): the drill called Write-AcceptanceJsonFile without loading acceptance-stage-lib.ps1, so a
        // failed drill wrote no drill-result.json and AC-34 read "Blocked" instead of the failure.
        var drill = global::System.IO.File.ReadAllText(Path.Combine(Root, "scripts", "ci", "acceptance-restore-drill.ps1"));
        var sourced = System.Text.RegularExpressions.Regex.Matches(drill, @"^\. \(Join-Path .*""(?<f>[\w-]+\.ps1)""\)\s*$", System.Text.RegularExpressions.RegexOptions.Multiline)
            .Select(m => m.Groups["f"].Value).ToList();
        var defined = string.Join("\n", sourced.Select(f => new[] { Path.Combine(Root, "scripts", f), Path.Combine(Root, "scripts", "ci", f) }
            .First(global::System.IO.File.Exists)).Select(global::System.IO.File.ReadAllText)) + "\n" + drill;
        var called = System.Text.RegularExpressions.Regex.Matches(drill, @"\b(?:Import|Get|Write|Read|Invoke|Test|Add|Set)-(?:Acceptance|Hrm)\w+")
            .Select(m => m.Value).Distinct().ToList();
        Assert.NotEmpty(called);
        Assert.All(called, f => Assert.Matches($@"function {f}\b", defined));
    }
}
