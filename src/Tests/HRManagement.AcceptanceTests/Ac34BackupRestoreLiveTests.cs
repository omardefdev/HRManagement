using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace HRManagement.AcceptanceTests;

/// <summary>
/// AC-34 (PLAN-70): the live backup-and-restore drill of the prodlike-restore stage. The stage runs the Before half of
/// AcOps70BackupRestoreTests, then scripts/ci/acceptance-restore-drill.ps1 (the real hrm-backup into a repository and its
/// off-site copy, the whole project down with every volume deleted, scripts/ops070-restore.sh from the off-site copy into the
/// same project, readiness, the first sign-in), then this class. It reads the result the drill wrote in THIS stage and refuses
/// one that is missing, of another run or commit, older than the stage, or written by anything but the drill; then it reads
/// the restored system itself: every database of the cluster, a national number in full, a document with its stored SHA-256.
/// </summary>
[Trait("Plan", "70")]
[RequiredAcceptance]
public class Ac34BackupRestoreLiveTests
{
    private const string Ac = "AC-34";
    private const string Writer = "scripts/ci/acceptance-restore-drill.ps1";
    private static readonly string[] DrillSteps = ["backup", "loss", "restore", "ready", "sign-in", "catalog", "counts"];
    private static readonly string[] RestoreSteps = ["read", "env", "volumes", "databases", "bootstrap", "start", "verify"];

    /// <summary>The stage's own limit (ci.yml, the acceptance-stage matrix): the drill must restore well inside it.</summary>
    private static int StageBoundSeconds()
    {
        var ci = global::System.IO.File.ReadAllText(Path.Combine(AcceptanceHarness.RepoRoot, ".github", "workflows", "ci.yml")).Replace("\r\n", "\n");
        var m = Regex.Match(ci, @"- name: prodlike-restore\n\s+stages: prodLike:restore\n\s+timeout: \d+\n\s+stage_timeout: (?<t>\d+)");
        Assert.True(m.Success, "ci.yml has no prodlike-restore stage");
        return int.Parse(m.Groups["t"].Value, CultureInfo.InvariantCulture) * 60;
    }

    [SkippableFact]
    public async Task Backup_every_volume_lost_restore_from_the_off_site_copy_and_the_system_answers()
    {
        AcceptanceEnv.RequireEnabled();
        var recorder = new EvidenceRecorder(Ac, Guid.NewGuid().ToString("D"));
        recorder.WriteMetadata("AC-34 live drill: backup, every volume deleted, restore in one command from the off-site copy, the system answers", "platform-operator (lab)");
        var resultPath = Environment.GetEnvironmentVariable("ACCEPTANCE_RESTORE_DRILL_RESULT");
        AcceptanceGate.RequireData(recorder, !string.IsNullOrEmpty(resultPath) && global::System.IO.File.Exists(resultPath),
            "لا توجد نتيجة لتمرين الاستعادة في هذه المرحلة", "No drill-result.json of this stage (scripts/ci/acceptance-job.ps1, the prodlike-restore stage, writes it).");
        recorder.WriteSteps("""
            1. Before: AcOps70BackupRestoreTests makes an employee with a national number and two agencies' documents through the product.
            2. Backup: hrm-backup (the release image and script) into a repository on the runner's disk, copied to a second one (the off-site copy).
            3. Loss: the whole project down with every volume deleted; no volume or container of it left; its .env.acceptance removed.
            4. Restore: scripts/ops070-restore.sh from the off-site copy into the same project; readiness; the first sign-in.
            5. This class: the drill's own result (this run, this commit, this stage, the drill as its writer), then the restored system read directly.
            """);

        using var document = JsonDocument.Parse(await global::System.IO.File.ReadAllTextAsync(resultPath!));
        var result = document.RootElement;
        recorder.WriteAfter(result.Clone());

        // The result is this stage's, written by the drill.
        Assert.Equal("ops070-drill-1", result.GetProperty("schema").GetString());
        Assert.Equal(Writer, result.GetProperty("writer").GetString());
        Assert.Equal(Environment.GetEnvironmentVariable("ACCEPTANCE_RESTORE_DRILL_RUN_ID"), result.GetProperty("runId").GetString());
        var sha = Environment.GetEnvironmentVariable("ACCEPTANCE_SOURCE_SHA");
        if (!string.IsNullOrEmpty(sha))
            Assert.Equal(sha, result.GetProperty("sourceSha").GetString());
        var stageStarted = DateTime.Parse(Environment.GetEnvironmentVariable("ACCEPTANCE_RESTORE_DRILL_STARTED_UTC")!, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal);
        var finished = DateTime.Parse(result.GetProperty("finishedUtc").GetString()!, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal);
        Assert.True(finished >= stageStarted && finished <= DateTime.UtcNow.AddMinutes(1), $"the result was written at {finished:o}, outside this stage (from {stageStarted:o})");
        Assert.True(result.GetProperty("ok").GetBoolean(), "the drill says it failed: " + result.GetProperty("steps").ToString());
        var steps = result.GetProperty("steps").EnumerateArray().ToDictionary(s => s.GetProperty("name").GetString()!, s => s);
        foreach (var step in DrillSteps)
            Assert.True(steps.TryGetValue(step, out var s) && s.GetProperty("status").GetString() == "ok", $"the drill's step {step} is not ok");

        // The backup: a verified snapshot and its off-site copy; the restore came from that copy.
        var catalog = result.GetProperty("checks").GetProperty("backupCatalogLine");
        Assert.Equal("ok", catalog.GetProperty("status").GetString());
        Assert.Equal("ok", catalog.GetProperty("offsite").GetString());
        var restore = result.GetProperty("restoreResult");
        Assert.Equal("ops070-restore-1", restore.GetProperty("schema").GetString());
        Assert.True(restore.GetProperty("ok").GetBoolean());
        Assert.Equal(catalog.GetProperty("offsiteSnapshotId").GetString(), restore.GetProperty("snapshotId").GetString());
        var restoreSteps = restore.GetProperty("steps").EnumerateArray().ToDictionary(s => s.GetProperty("name").GetString()!, s => s.GetProperty("status").GetString());
        Assert.All(RestoreSteps, s => Assert.Equal("ok", restoreSteps.GetValueOrDefault(s)));

        // The loss was real.
        var loss = result.GetProperty("checks").GetProperty("loss");
        Assert.Equal(0, loss.GetProperty("volumesLeft").GetInt32());
        Assert.Equal(0, loss.GetProperty("containersLeft").GetInt32());

        // The catalog came back exactly (P-7): roles and their attributes, memberships, every owner and ACL, row security and
        // FORCE, every policy and function, read as hrm_backup before the backup and after the sign-in, equal line for line.
        var fingerprint = result.GetProperty("checks").GetProperty("catalogFingerprint");
        Assert.True(fingerprint.GetProperty("equal").GetBoolean(), "the catalog differs: " + fingerprint.GetProperty("differences"));
        Assert.Equal(fingerprint.GetProperty("sha256Before").GetString(), fingerprint.GetProperty("sha256After").GetString());
        Assert.True(fingerprint.GetProperty("roles").GetInt32() > 10, "too few roles in the fingerprint");
        Assert.True(fingerprint.GetProperty("policies").GetInt32() > 0, "no row-security policy in the fingerprint");
        Assert.True(fingerprint.GetProperty("forcedRelations").GetInt32() > 0, "no relation with FORCE ROW LEVEL SECURITY in the fingerprint");

        // The counts of scripts/acceptance-verify.ps1 just before the backup and on the restored system: equal, no new failed check (P-12).
        var seeded = result.GetProperty("checks").GetProperty("seededCounts");
        Assert.True(seeded.GetProperty("equal").GetBoolean(), "the seeded counts differ: " + seeded.GetProperty("differences"));
        Assert.True(seeded.GetProperty("compared").GetInt32() > 40, "too few seeded counts compared");
        Assert.Equal(0, seeded.GetProperty("newFailures").GetArrayLength());

        // Every database of the cluster, each table's count equal to the manifest's, row security and the roles' connections.
        var databases = restore.GetProperty("manifest").GetProperty("databases").GetInt32();
        Assert.Equal(catalog.GetProperty("databases").GetInt32(), databases);
        Assert.Equal(databases, restore.GetProperty("databasesRestored").GetInt32());
        Assert.Equal(databases, result.GetProperty("databasesRestored").GetInt32());
        var onCluster = await V1Evidence.TextAsync("postgres", "SELECT count(*) FROM pg_database WHERE NOT datistemplate AND datallowconn");
        Assert.Equal(databases.ToString(CultureInfo.InvariantCulture), onCluster.Trim());
        var counts = restore.GetProperty("countsAfterRestore");
        Assert.True(counts.GetProperty("ok").GetBoolean());
        Assert.Equal(0, counts.GetProperty("countMismatches").GetArrayLength());
        Assert.True(counts.GetProperty("tablesCompared").GetInt32() > 100, "too few tables compared");
        var verification = restore.GetProperty("verification");
        Assert.True(verification.GetProperty("ok").GetBoolean());
        Assert.Equal(0, verification.GetProperty("rlsProblems").GetArrayLength());
        Assert.All(verification.GetProperty("relationships").GetProperty("references").EnumerateArray(), r => Assert.Equal(0, r.GetProperty("orphans").GetInt32()));
        Assert.All(verification.GetProperty("connections").EnumerateArray(), c => Assert.True(c.GetProperty("expected").GetBoolean(), $"connection of {c.GetProperty("role")} to {c.GetProperty("db")}"));
        Assert.Equal(2, restore.GetProperty("volumesRestored").GetInt32());

        // The time: from the restore command's start to the first successful sign-in.
        var measured = result.GetProperty("measured_restore_seconds").GetInt32();
        Assert.InRange(measured, 1, StageBoundSeconds());
        Assert.InRange(result.GetProperty("snapshotAgeSeconds").GetInt32(), 0, 24 * 3600);

        // The restored system itself: the drill's employee and agency A's document, through the product.
        var before = Path.Combine(Path.GetDirectoryName(resultPath)!, "before.json");
        AcceptanceGate.RequireData(recorder, global::System.IO.File.Exists(before), "لا توجد بيانات ما قبل النسخ", "before.json of this drill is missing (the Before half did not run).");
        using var state = JsonDocument.Parse(await global::System.IO.File.ReadAllTextAsync(before));
        var employeeId = state.RootElement.GetProperty("EmployeeId").GetString()!;
        var nationalId = state.RootElement.GetProperty("NationalId").GetString()!;
        var (browser, _) = await AcOps39KeycloakDataProtectionTests.BrowserSignInAsync(AcceptanceHarness.RequirePersona("central-a"), "/ui/hr-core/");
        var page = await browser.GetAsync($"{AcOps39KeycloakDataProtectionTests.Gateway}/ui/hr-core/Employees/Details/{employeeId}");
        var html = await page.Content.ReadAsStringAsync();
        Assert.True(page.IsSuccessStatusCode, $"the employee's page answered {(int)page.StatusCode}");
        Assert.Contains(nationalId, html);
        var fileA = state.RootElement.GetProperty("FileA").GetString()!;
        var stored = (await V1Evidence.TextAsync("file_storage_db", $"SELECT COALESCE(\"Sha256\", '') FROM \"Files\" WHERE \"Id\" = '{fileA}'")).Trim();
        Assert.Equal(state.RootElement.GetProperty("FileASha256").GetString(), stored);

        recorder.WriteDbChecks(new
        {
            databasesOnCluster = onCluster.Trim(),
            databasesRestored = databases,
            tablesCompared = counts.GetProperty("tablesCompared").GetInt32(),
            measuredRestoreSeconds = measured,
            stageBoundSeconds = StageBoundSeconds(),
            snapshotAgeSeconds = result.GetProperty("snapshotAgeSeconds").GetInt32(),
            employeePage = (int)page.StatusCode,
            nationalIdShownInFull = html.Contains(nationalId, StringComparison.Ordinal),
            fileAStoredSha256 = stored,
            catalogFingerprint = new
            {
                lines = fingerprint.GetProperty("linesAfter").GetInt32(),
                roles = fingerprint.GetProperty("roles").GetInt32(),
                policies = fingerprint.GetProperty("policies").GetInt32(),
                forcedRelations = fingerprint.GetProperty("forcedRelations").GetInt32(),
                sha256 = fingerprint.GetProperty("sha256After").GetString(),
            },
        });
        recorder.RecordTiming("measured_restore_seconds", measured);
        recorder.WriteResult("Pass");
    }
}
