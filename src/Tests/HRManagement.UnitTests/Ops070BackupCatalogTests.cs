using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json;

namespace HRManagement.UnitTests;

/// <summary>
/// PLAN-70 (P-4, AC-OPS-70b): the one rule that says whether the nightly backup is healthy
/// (scripts/verify-backup-catalog.sh, called by the container's health check and the smoke), the catalog's lines
/// (scripts/lib/ops070-catalog.sh), the schedule loop's own "failed" line for a run that died without one
/// (scripts/ops070-backup-loop.sh), and the smoke's section 9 run verbatim against fixture catalogs.
/// </summary>
[Trait("Plan", "70")]
public sealed class Ops070BackupCatalogTests : IDisposable
{
    private static readonly DateTimeOffset Now = new(2026, 12, 11, 12, 0, 0, TimeSpan.Zero);
    private readonly string _dir = Directory.CreateTempSubdirectory("ops070-catalog-").FullName;

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private string Catalog => Path.Combine(_dir, "backup-catalog.jsonl");
    private string State => Path.Combine(_dir, "state.json");

    private static string Utc(DateTimeOffset t) => t.UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture);

    private static string Line(string status, DateTimeOffset finished, string offsite = "not-configured", string? step = null,
        string? reason = null, string? offsiteReason = null) =>
        JsonSerializer.Serialize(new Dictionary<string, object?>
        {
            ["schema"] = "ops070-catalog-1",
            ["runId"] = finished.UtcDateTime.ToString("yyyyMMddTHHmmssZ", CultureInfo.InvariantCulture),
            ["trigger"] = "schedule",
            ["startedUtc"] = Utc(finished.AddMinutes(-4)),
            ["finishedUtc"] = Utc(finished),
            ["status"] = status,
            ["failedStep"] = step ?? "",
            ["reason"] = reason ?? "",
            ["snapshotId"] = status == "ok" ? string.Concat(Enumerable.Repeat("4f1c2d3e", 8)) : "",
            ["databases"] = 18,
            ["volumes"] = 16,
            ["offsite"] = offsite,
            ["offsiteReason"] = offsiteReason ?? "",
            ["offsiteSnapshotId"] = offsite == "ok" ? "9a8b7c6d" : "",
            ["check"] = "not-run",
        });

    private void WriteCatalog(params string[] lines) => global::System.IO.File.WriteAllText(Catalog, string.Join("\n", lines) + "\n");

    private void WriteState(DateTimeOffset firstStart) =>
        global::System.IO.File.WriteAllText(State, JsonSerializer.Serialize(new { firstStartUtc = Utc(firstStart) }));

    private (int Code, string Output) Verify(params string[] extra)
    {
        var args = new List<string> { Path.Combine(RepoRoot, "scripts", "verify-backup-catalog.sh"), "--catalog", Catalog, "--state", State, "--now", Utc(Now) };
        args.AddRange(extra);
        return Bash(args, null, new Dictionary<string, string>());
    }

    [Fact]
    public void A_recent_ok_run_is_healthy_and_names_its_snapshot()
    {
        WriteState(Now.AddDays(-3));
        WriteCatalog(Line("ok", Now.AddDays(-1).AddHours(-1)), Line("ok", Now.AddHours(-2)));
        var (code, output) = Verify();
        Assert.Equal(0, code);
        Assert.Contains("backup-nightly: OK last ok run 20261211T100000Z 2h00m ago, snapshot 4f1c2d3e, 18 databases, 16 volumes", output);
        Assert.Contains("verify-backup-catalog: OK", output);
    }

    [Fact]
    public void An_ok_run_older_than_26_hours_fails_by_name()
    {
        WriteState(Now.AddDays(-5));
        WriteCatalog(Line("ok", Now.AddHours(-27)));
        var (code, output) = Verify();
        Assert.Equal(1, code);
        Assert.Contains("backup-nightly: FAIL the last ok run 20261210T090000Z finished 27h00m ago (max 26h)", output);
        Assert.Equal(1, Verify("--health").Code);
    }

    [Fact]
    public void The_26_hour_bound_holds_at_25_hours_and_can_be_set()
    {
        WriteState(Now.AddDays(-5));
        WriteCatalog(Line("ok", Now.AddHours(-25)));
        Assert.Equal(0, Verify().Code);
        Assert.Equal(1, Verify("--max-age-hours", "24").Code);
    }

    [Fact]
    public void A_failed_last_run_fails_even_after_an_earlier_ok_and_names_its_step_and_reason()
    {
        WriteState(Now.AddDays(-5));
        WriteCatalog(Line("ok", Now.AddHours(-26).AddMinutes(10)),
            Line("failed", Now.AddHours(-2), step: "stage", reason: "cannot connect to PostgreSQL as hrm_backup: FATAL:  password authentication failed for user \"hrm_backup\""));
        var (code, output) = Verify();
        Assert.Equal(1, code);
        Assert.Contains("backup-nightly: FAIL last run 20261211T100000Z failed at step stage: cannot connect to PostgreSQL as hrm_backup: FATAL:  password authentication failed for user \"hrm_backup\"", output);
        var (health, healthOutput) = Verify("--health");
        Assert.Equal(1, health);
        Assert.StartsWith("backup-nightly: FAIL", healthOutput.Trim());
    }

    [Fact]
    public void No_run_yet_within_the_first_day_is_not_a_failure()
    {
        WriteState(Now.AddHours(-3));
        var (code, output) = Verify();
        Assert.Equal(0, code);
        Assert.Contains("backup-nightly: NO-BACKUP-YET no backup yet: the service started 3h00m ago", output);
        Assert.Contains("backup-offsite: NONE no ok run yet", output);
    }

    [Fact]
    public void No_ok_run_after_the_first_day_fails()
    {
        WriteState(Now.AddHours(-30));
        Assert.Equal(1, Verify().Code);
        Assert.Contains("no backup ever succeeded since the service started", Verify().Output);
    }

    [Fact]
    public void Neither_a_catalog_nor_a_state_file_fails()
    {
        var (code, output) = Verify();
        Assert.Equal(1, code);
        Assert.Contains("the backup service never ran here", output);
    }

    [Fact]
    public void An_unreadable_last_line_fails()
    {
        WriteState(Now.AddDays(-2));
        WriteCatalog(Line("ok", Now.AddHours(-3)), "{\"status\":\"ok\",");
        var (code, output) = Verify();
        Assert.Equal(1, code);
        Assert.Contains("the catalog's last line cannot be read", output);
    }

    [Fact]
    public void An_off_site_copy_that_is_not_configured_warns_and_fails_only_when_required()
    {
        WriteState(Now.AddDays(-2));
        WriteCatalog(Line("ok", Now.AddHours(-1)));
        var (code, output) = Verify();
        Assert.Equal(0, code);
        Assert.Contains("backup-offsite: NOT-CONFIGURED no off-site repository is configured (BACKUP_OFFSITE_REPOSITORY; D-OPS-5", output);
        Assert.Equal(1, Verify("--require-offsite").Code);
        Assert.Equal(0, Verify("--health").Code);
    }

    [Fact]
    public void A_failed_off_site_copy_is_named_and_the_local_snapshot_stays_healthy()
    {
        WriteState(Now.AddDays(-2));
        WriteCatalog(Line("ok", Now.AddHours(-1), offsite: "failed", offsiteReason: "restic copy failed: permission denied"));
        var (code, output) = Verify();
        Assert.Equal(0, code);
        Assert.Contains("backup-offsite: FAILED the off-site copy of run 20261211T110000Z failed: restic copy failed: permission denied", output);
        Assert.Equal(1, Verify("--require-offsite").Code);
    }

    [Fact]
    public void The_json_verdict_carries_both_checks_and_the_last_lines()
    {
        WriteState(Now.AddDays(-2));
        WriteCatalog(Line("ok", Now.AddHours(-1), offsite: "ok"));
        var (code, output) = Verify("--json");
        Assert.Equal(0, code);
        using var doc = JsonDocument.Parse(output.Trim());
        Assert.Equal("OK", doc.RootElement.GetProperty("nightly").GetProperty("status").GetString());
        Assert.Equal("OK", doc.RootElement.GetProperty("offsite").GetProperty("status").GetString());
        Assert.Equal("ok", doc.RootElement.GetProperty("lastOk").GetProperty("status").GetString());
        Assert.Equal("ok", doc.RootElement.GetProperty("lastRun").GetProperty("status").GetString());
    }

    [Fact]
    public void A_catalog_line_is_one_json_object_and_masks_what_could_be_a_secret()
    {
        // The values are made at run time and reach bash through the environment (no secret-looking literal in the source).
        var value = "v" + Guid.NewGuid().ToString("N")[..12];
        var user = "u" + Guid.NewGuid().ToString("N")[..6];
        var script = $$"""
            set -euo pipefail
            source "{{Path.Combine(RepoRoot, "scripts", "lib", "ops070-catalog.sh")}}"
            export BACKUP_CATALOG_PATH="{{Catalog}}"
            ops070_catalog_append runId=r1 status=failed failedStep=stage databases:=3               reason="$(ops070_mask "connect failed: Host=postgresql;Password=$HRM_TEST_VALUE;Username=x and s3://$HRM_TEST_USER:$HRM_TEST_VALUE@host/b")"
            """;
        var (code, output) = Bash(["-s"], script, new Dictionary<string, string> { ["HRM_TEST_VALUE"] = value, ["HRM_TEST_USER"] = user });
        Assert.True(code == 0, output);
        var line = global::System.IO.File.ReadAllLines(Catalog).Single();
        using var doc = JsonDocument.Parse(line);
        Assert.Equal("ops070-catalog-1", doc.RootElement.GetProperty("schema").GetString());
        Assert.Equal(3, doc.RootElement.GetProperty("databases").GetInt32());
        var reason = doc.RootElement.GetProperty("reason").GetString()!;
        Assert.DoesNotContain(value, reason);
        Assert.DoesNotContain(user, reason);
        Assert.Contains("Password=***", reason);
        Assert.Contains("s3://***@host/b", reason);
    }

    [Fact]
    public void The_loop_records_a_failed_line_for_a_run_that_died_without_one()
    {
        var dead = Path.Combine(_dir, "dies.sh");
        global::System.IO.File.WriteAllText(dead, "#!/usr/bin/env bash\nexit 9\n");
        var env = new Dictionary<string, string>
        {
            ["BACKUP_DIR"] = _dir,
            ["BACKUP_SCRIPT"] = dead,
            ["BACKUP_SCHEDULE"] = "02:30",
        };
        var (code, output) = Bash([Path.Combine(RepoRoot, "scripts", "ops070-backup-loop.sh"), "--once"], null, env);
        Assert.Equal(9, code);
        Assert.Contains("FAILED (exit 9", output);
        using var doc = JsonDocument.Parse(global::System.IO.File.ReadAllLines(Catalog).Single());
        Assert.Equal("failed", doc.RootElement.GetProperty("status").GetString());
        Assert.Equal("run", doc.RootElement.GetProperty("failedStep").GetString());
        Assert.Contains("exited with code 9 without writing its catalog line", doc.RootElement.GetProperty("reason").GetString());
        Assert.True(global::System.IO.File.Exists(State), "the loop writes state.json at its first start");
        // The run's failure turns the health check red.
        Assert.Equal(1, Bash([Path.Combine(RepoRoot, "scripts", "verify-backup-catalog.sh"), "--catalog", Catalog, "--state", State, "--health"], null,
            new Dictionary<string, string>()).Code);
    }

    [Fact]
    public void The_loop_refuses_a_schedule_that_is_not_hh_mm()
    {
        var env = new Dictionary<string, string> { ["BACKUP_DIR"] = _dir, ["BACKUP_SCHEDULE"] = "2:30am" };
        var (code, output) = Bash([Path.Combine(RepoRoot, "scripts", "ops070-backup-loop.sh"), "--once"], null, env);
        Assert.Equal(2, code);
        Assert.Contains("BACKUP_SCHEDULE must be HH:MM", output);
    }

    public static TheoryData<string, string, string, string, string> SmokeCases => new()
    {
        // catalog kind, extra smoke flag, expected backup-nightly, expected backup-offsite, detail fragment
        { "ok", "", "Pass", "Warn", "last ok run" },
        { "failed-auth", "", "Fail", "Warn", "password authentication failed" },
        { "stale", "", "Fail", "Warn", "max 26h" },
        { "first-day", "", "Warn", "Warn", "no backup yet" },
        { "ok", "--require-offsite", "Pass", "Fail", "last ok run" },
        { "offsite-ok", "--require-offsite", "Pass", "Pass", "last ok run" },
    };

    /// <summary>AC-OPS-70b (the smoke's own code): section 9 of deploy/vps/smoke.sh, run as written, with docker answered by
    /// the real verify-backup-catalog.sh on a fixture catalog.</summary>
    [Theory]
    [MemberData(nameof(SmokeCases))]
    public void The_smoke_maps_the_catalog_to_backup_nightly_and_backup_offsite(string kind, string flag, string nightly, string offsite, string fragment)
    {
        switch (kind)
        {
            case "ok": WriteState(Now.AddDays(-3)); WriteCatalog(Line("ok", DateTimeOffset.UtcNow.AddHours(-2))); break;
            case "offsite-ok": WriteState(Now.AddDays(-3)); WriteCatalog(Line("ok", DateTimeOffset.UtcNow.AddHours(-2), offsite: "ok")); break;
            case "failed-auth":
                WriteState(Now.AddDays(-3));
                WriteCatalog(Line("failed", DateTimeOffset.UtcNow.AddHours(-1), step: "stage", reason: "cannot connect to PostgreSQL as hrm_backup: FATAL:  password authentication failed for user \"hrm_backup\""));
                break;
            case "stale": WriteState(Now.AddDays(-9)); WriteCatalog(Line("ok", DateTimeOffset.UtcNow.AddHours(-40))); break;
            case "first-day": WriteState(DateTimeOffset.UtcNow.AddHours(-1)); break;
        }

        var smoke = global::System.IO.File.ReadAllText(Path.Combine(RepoRoot, "deploy", "vps", "smoke.sh")).Replace("\r\n", "\n");
        var start = smoke.IndexOf("# 9. PLAN-70:", StringComparison.Ordinal);
        var end = smoke.IndexOf("pass=$(grep -c", StringComparison.Ordinal);
        Assert.True(start > 0 && end > start, "smoke.sh has no section 9 before its summary");
        var verify = Path.Combine(RepoRoot, "scripts", "verify-backup-catalog.sh");
        var results = Path.Combine(_dir, "results.txt");
        var script = new StringBuilder()
            .AppendLine("set -uo pipefail")
            .AppendLine($"REQUIRE_OFFSITE={(flag == "--require-offsite" ? 1 : 0)}")
            .AppendLine($"record() {{ printf '%s|%s|%s\\n' \"$1\" \"$2\" \"$3\" >> '{results}'; }}")
            .AppendLine("cid() { [ \"$1\" = hrm-backup ] && echo fake-hrm-backup; }")
            .AppendLine($"docker() {{ [ \"$1\" = exec ] && [ \"$2\" = fake-hrm-backup ] && [ \"$3\" = /opt/hrm-backup/verify-backup-catalog.sh ] || return 99; shift 3; bash '{verify}' --catalog '{Catalog}' --state '{State}' \"$@\"; }}")
            .AppendLine(smoke[start..end])
            .ToString();
        var (code, output) = Bash(["-s"], script, new Dictionary<string, string>());
        Assert.True(code == 0, output);
        var lines = global::System.IO.File.ReadAllLines(results).Select(l => l.Split('|', 3)).ToDictionary(p => p[0], p => (Status: p[1], Detail: p[2]));
        Assert.Equal(nightly, lines["backup-nightly"].Status);
        Assert.Equal(offsite, lines["backup-offsite"].Status);
        Assert.Contains(fragment, lines["backup-nightly"].Detail, StringComparison.Ordinal);
    }

    internal static (int Code, string Output) Bash(IEnumerable<string> args, string? stdin, IDictionary<string, string> env)
    {
        var psi = new ProcessStartInfo(BashPath())
        {
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        foreach (var a in args)
            psi.ArgumentList.Add(a);
        foreach (var (k, v) in env)
            psi.Environment[k] = v;
        using var p = Process.Start(psi)!;
        var stderr = p.StandardError.ReadToEndAsync();
        if (stdin is not null)
            p.StandardInput.Write(stdin.Replace("\r\n", "\n"));
        p.StandardInput.Close();
        var stdout = p.StandardOutput.ReadToEnd();
        Assert.True(p.WaitForExit(120_000), "bash did not finish in 120 s");
        return (p.ExitCode, stdout + stderr.Result);
    }

    private static string BashPath()
    {
        if (!OperatingSystem.IsWindows())
            return "bash";
        var psi = new ProcessStartInfo("git", "--exec-path") { RedirectStandardOutput = true, UseShellExecute = false };
        using var git = Process.Start(psi)!;
        var exec = git.StandardOutput.ReadToEnd().Trim();
        git.WaitForExit();
        var root = Directory.GetParent(exec)!.Parent!.Parent!.FullName;
        return Path.Combine(root, "bin", "bash.exe");
    }

    [Fact]
    public void A_long_lower_case_file_name_stays_named_and_a_generated_key_is_masked()
    {
        // Review of PLAN-70: "volumes/acceptance_data_protection.tar" (34 key-like characters) was masked as ***.tar.
        var hex = Convert.ToHexString(global::System.Security.Cryptography.RandomNumberGenerator.GetBytes(24)).ToLowerInvariant();
        var b64 = Convert.ToBase64String(global::System.Security.Cryptography.RandomNumberGenerator.GetBytes(33));
        var script = $$"""
            set -euo pipefail
            source "{{Path.Combine(RepoRoot, "scripts", "lib", "ops070-catalog.sh")}}"
            ops070_mask "verify: volumes/acceptance_data_protection.tar and volumes/gateway_dataprotection_keys.tar differ; $HRM_TEST_HEX $HRM_TEST_B64"
            """;
        var (code, output) = Bash(["-s"], script, new Dictionary<string, string> { ["HRM_TEST_HEX"] = hex, ["HRM_TEST_B64"] = b64 });
        Assert.True(code == 0, output);
        Assert.Contains("volumes/acceptance_data_protection.tar", output);
        Assert.Contains("volumes/gateway_dataprotection_keys.tar", output);
        Assert.DoesNotContain(hex, output);
        Assert.DoesNotContain(b64, output);
    }

    [Fact]
    public void The_restore_result_stays_one_json_object_when_a_fact_is_printed_over_several_lines()
    {
        // Review of PLAN-70: verify-restore.sh writes pretty JSON; fact() joined its lines with commas and broke the result.
        var restore = global::System.IO.File.ReadAllText(Path.Combine(RepoRoot, "scripts", "ops070-restore.sh"));
        var start = restore.IndexOf("json_escape() {", StringComparison.Ordinal);
        var end = restore.IndexOf("# ------------------------------------------------------------------------------------------------------------ the chain", StringComparison.Ordinal);
        Assert.True(start > 0 && end > start, "the result helpers of ops070-restore.sh were not found");
        var state = Path.Combine(_dir, "state");
        Directory.CreateDirectory(state);
        var result = Path.Combine(_dir, "restore-result.json");
        var script = "set -euo pipefail\n" +
                     $"STATE='{state}'; RESULT='{result}'; PROJECT=p; CHAIN=custom; DRILL=0\n" +
                     restore[start..end] + "\n" +
                     "fact snapshotId '\"abc\"'\n" +
                     "fact verification \"$(printf '{\\n  \"phase\": \"restored\",\\n  \"ok\": true,\\n  \"tables\": [\\n    1,\\n    2\\n  ]\\n}')\"\n" +
                     "record_step read ok 'first line'\n" +
                     "write_result true\n";
        var (code, output) = Bash(["-s"], script, new Dictionary<string, string>());
        Assert.True(code == 0, output);
        using var doc = JsonDocument.Parse(global::System.IO.File.ReadAllText(result));
        Assert.Equal("abc", doc.RootElement.GetProperty("snapshotId").GetString());
        Assert.True(doc.RootElement.GetProperty("verification").GetProperty("ok").GetBoolean());
        Assert.Equal(2, doc.RootElement.GetProperty("verification").GetProperty("tables").GetArrayLength());
        Assert.Equal("read", doc.RootElement.GetProperty("steps")[0].GetProperty("name").GetString());
    }

    [Fact]
    public void A_single_host_restore_names_the_registry_it_needs_before_reading_anything()
    {
        // The server's drill (P8): the reader image was chosen before the target .env existed and fell back to hr-backup:local.
        var (code, output) = Bash([Path.Combine(RepoRoot, "scripts", "ops070-restore.sh"), "--repository", Path.Combine(_dir, "no-repository"),
                "--project", "hrm-unit-images", "--target-env", Path.Combine(_dir, "target.env"), "--work-dir", Path.Combine(_dir, "work"),
                "--release-tag", "abcdef123456"], null,
            new Dictionary<string, string> { ["RESTIC_PASSWORD"] = "unit-test-key", ["HRM_IMAGE_REPO"] = "", ["IMAGE_TAG"] = "" });
        Assert.NotEqual(0, code);
        Assert.Contains("HRM_IMAGE_REPO", output);
        Assert.Contains("--backup-image", output);
        Assert.False(global::System.IO.File.Exists(Path.Combine(_dir, "target.env")));
    }

    internal static string RepoRoot
    {
        get
        {
            var dir = new DirectoryInfo(AppContext.BaseDirectory);
            while (dir is not null && !global::System.IO.File.Exists(Path.Combine(dir.FullName, "HRManagement.slnx")))
                dir = dir.Parent;
            return dir?.FullName ?? throw new DirectoryNotFoundException("repo root");
        }
    }
}
