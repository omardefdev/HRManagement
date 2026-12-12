using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace HRManagement.AcceptanceTests;

/// <summary>
/// PLAN-70 on the demo server (<c>VPS_SSH_HOST=hrm-vps</c>), with the AC-OPS-36 helpers.
/// <list type="bullet">
/// <item>AC-OPS-70a (read-only): the nightly backup's last catalog line is ok with a verified snapshot in the repository,
/// <c>restic check</c> finds no error, the container is healthy and the one rule (verify-backup-catalog.sh, the smoke's
/// backup-nightly) says OK. Its off-site part is its own check: Pass only when the owner named a provider (D-OPS-5),
/// otherwise blocked by name.</item>
/// <item>P-11 (read-only): every manual backup folder whose SHA256SUMS verify is its own snapshot tagged manual.</item>
/// <item>AC-OPS-70d and f (writes the drill's own project): the same-host drill — every database, the documents and the key
/// rings restored into <c>hrm-restore-drill</c> beside the demo, the reduced set of services the proof needs started, the
/// proof (scripts/ops070-drill-proof.sh: a sign-in through the drill's own edge, national numbers equal to the live
/// system's, documents by their hashes, the isolation), the recovery time and the data loss measured, and the project
/// removed without a trace. When the measurement says the demo's margin would be lost, it is blocked by D-70-3.</item>
/// </list>
/// Evidence holds counts, names and times, never a value of the server's .env.
/// </summary>
[Trait("Plan", "70")]
public partial class AcOps36VpsBootTests
{
    private const string DrillProject = "hrm-restore-drill";
    private const string DrillHome = "/opt/hrm/restore-drill";
    // The repository on the host (the restore mounts it read-only into its own reader) and inside hrm-backup (/backup).
    private const string Repository = "/opt/hrm/backups/restic/repository";
    private const string RepositoryInBackup = "/backup/repository";

    private static EvidenceRecorder Ops070Recorder(string key, string scenario)
    {
        var recorder = new EvidenceRecorder("vps", $"ops070-{key}-{Guid.NewGuid():N}",
            Path.Combine(AcceptanceHarness.RepoRoot, "artifacts", "plan70", "vps"))
        {
            ScenarioKey = key
        };
        recorder.WriteMetadata(scenario, "the server's operator (SSH)");
        AcceptanceGate.RequireEnabled(recorder);
        AcceptanceGate.RequireData(recorder, Remote, "خادم العرض غير محدد", "Set VPS_SSH_HOST=hrm-vps: this check runs against the demo server only.");
        return recorder;
    }

    /// <summary>restic inside hrm-backup (its key in its own environment), without a lock: a read of the repository.</summary>
    private static (int ExitCode, string Output) Restic(string args, int timeoutMs = 600_000) =>
        Sh($"docker exec hrm-backup restic -r {RepositoryInBackup} --no-cache --no-lock {args}", timeoutMs);

    private static JsonElement BackupVerdict()
    {
        var (_, output) = Sh("docker exec hrm-backup /opt/hrm-backup/verify-backup-catalog.sh --json");
        var line = output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Last(l => l.StartsWith('{'));
        return JsonDocument.Parse(line).RootElement.Clone();
    }

    [SkippableFact]
    public void AC_OPS_70_vps_the_nightly_backup_is_ok_verified_checked_and_healthy()
    {
        var r = Ops070Recorder("70a", "Demo server: the last backup run ok with a verified snapshot, restic check clean, hrm-backup healthy, backup-nightly OK");
        var health = Sh("docker inspect -f '{{.State.Health.Status}}' hrm-backup").Output.Trim();
        var verdict = BackupVerdict();
        var lastOk = verdict.GetProperty("lastOk");
        Assert.NotEqual(JsonValueKind.Null, lastOk.ValueKind);
        var snapshot = lastOk.GetProperty("snapshotId").GetString()!;
        var (listCode, list) = Restic("snapshots --json --tag verified");
        var verified = JsonDocument.Parse(list.Trim().Split('\n').Last(l => l.TrimStart().StartsWith('['))).RootElement.EnumerateArray().Select(s => s.GetProperty("id").GetString()).ToList();
        var (checkCode, check) = Restic("check", 1_800_000);
        var (sizeCode, size) = Sh($"docker exec hrm-backup du -sb {RepositoryInBackup}");
        r.WriteScenarioSteps("""
            1. docker inspect hrm-backup: its health (the image's HEALTHCHECK runs verify-backup-catalog.sh --health).
            2. verify-backup-catalog.sh --json inside the container: backup-nightly and the last ok run (the smoke reads the same rule).
            3. restic snapshots --tag verified: the last ok run's snapshot is there; restic check (no lock): no error.
            """);
        r.WriteScenarioDbChecks(new
        {
            health,
            nightly = verdict.GetProperty("nightly").GetProperty("status").GetString(),
            nightlyDetail = verdict.GetProperty("nightly").GetProperty("detail").GetString(),
            lastRun = verdict.GetProperty("lastRun").GetProperty("runId").GetString(),
            snapshot,
            verifiedSnapshots = verified.Count,
            checkExit = checkCode,
            checkSaid = Regex.Match(check, "no errors were found|error[^\n]*", RegexOptions.IgnoreCase).Value,
            repositoryBytes = sizeCode == 0 ? size.Split('\t')[0].Trim() : "unknown",
        });
        Assert.Equal("healthy", health);
        Assert.Equal("OK", verdict.GetProperty("nightly").GetProperty("status").GetString());
        Assert.Equal("ok", verdict.GetProperty("lastRun").GetProperty("status").GetString());
        Assert.True(listCode == 0, list);
        Assert.Contains(snapshot, verified);
        Assert.True(checkCode == 0 && check.Contains("no errors were found", StringComparison.Ordinal), check[^Math.Min(check.Length, 600)..]);
        r.WriteResult("Pass");
    }

    [SkippableFact]
    public void AC_OPS_70_vps_the_nightly_snapshot_is_copied_off_the_server()
    {
        var r = Ops070Recorder("70a-offsite", "Demo server: the last ok run's snapshot was copied to the off-site repository the owner named (D-OPS-5)");
        var verdict = BackupVerdict();
        var offsite = verdict.GetProperty("offsite");
        r.WriteScenarioDbChecks(new { status = offsite.GetProperty("status").GetString(), detail = offsite.GetProperty("detail").GetString() });
        AcceptanceGate.RequireData(r, offsite.GetProperty("status").GetString() != "NOT-CONFIGURED",
            "لم يسمِّ المالك مزوّد النسخة خارج الخادم (D-OPS-5)", "D-OPS-5: the owner has named no off-site provider; the off-site copy is off (offsite=not-configured), loudly.");
        Assert.Equal("OK", offsite.GetProperty("status").GetString());
        r.WriteResult("Pass");
    }

    [SkippableFact]
    public void AC_OPS_70_vps_every_verified_manual_backup_is_its_own_manual_snapshot()
    {
        var r = Ops070Recorder("70-manual", "Demo server: each /opt/hrm/backups/pre-* folder whose SHA256SUMS verify is a snapshot tagged manual (D-70-4, nothing deleted)");
        var folders = Sh("for d in /opt/hrm/backups/pre-*; do [ -d \"$d\" ] || continue; n=$(basename \"$d\"); " +
                         "if [ -f \"$d/SHA256SUMS\" ] && (cd \"$d\" && sha256sum --quiet -c SHA256SUMS >/dev/null 2>&1); then echo \"$n verified\"; else echo \"$n unverified\"; fi; done").Output
            .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(l => l.Split(' ')).ToDictionary(p => p[0], p => p[1]);
        var (code, list) = Restic("snapshots --json --tag manual");
        var snapshots = JsonDocument.Parse(list.Trim().Split('\n').Last(l => l.TrimStart().StartsWith('['))).RootElement.EnumerateArray()
            .Select(s => s.GetProperty("paths")[0].GetString()!).Select(p => p.TrimEnd('/').Split('/').Last()).ToHashSet(StringComparer.Ordinal);
        var missing = folders.Where(f => f.Value == "verified" && !snapshots.Contains(f.Key)).Select(f => f.Key).ToList();
        r.WriteScenarioDbChecks(new { folders = folders.Count, verified = folders.Count(f => f.Value == "verified"), manualSnapshots = snapshots.Count, missing, unverified = folders.Where(f => f.Value != "verified").Select(f => f.Key) });
        Assert.True(code == 0, list);
        Assert.True(missing.Count == 0, "verified manual backups without their snapshot: " + string.Join(", ", missing));
        Assert.NotEmpty(snapshots);
        r.WriteResult("Pass");
    }

    [SkippableFact]
    [VpsWrites(VpsWriteKind.Stack,
        "the Compose project hrm-restore-drill on the same host (its own containers, volumes and networks, its restored .env and work folder under /opt/hrm/restore-drill), all removed at the end; on the live project only the proof's sign-in of the same demo user (its session and the gateway's audit rows of a sign-in)",
        "containers.hrm-restore-drill")]
    public void AC_OPS_70_vps_the_same_host_drill_restores_proves_measures_and_leaves_nothing()
    {
        var r = Ops070Recorder("70d", "Demo server: a same-host drill (reduced set) restored from the newest verified snapshot, proved, measured and removed");
        var release = ReleaseDir();
        var tag = Path.GetFileName(release);

        // 1. Measure first: the demo's margin must stay (D-70-3).
        var measure = Sh("free -m | awk '/^Mem:/ {print $7}'; df -BG --output=avail / | tail -1 | tr -dc 0-9; echo; " +
                         "docker system df --format '{{.Type}} {{.Size}}' | head -3 | tr '\\n' ';'; echo; " +
                         "for n in $(docker network ls -q); do docker network inspect -f '{{range .IPAM.Config}}{{.Subnet}} {{end}}' $n; done | tr '\\n' ' '").Output
            .Split('\n');
        var availableMb = int.Parse(measure[0].Trim(), CultureInfo.InvariantCulture);
        var freeGb = int.Parse(measure[1].Trim(), CultureInfo.InvariantCulture);
        var subnets = measure.Length > 3 ? measure[3] : "";
        r.RecordTiming("availableMemoryMb", availableMb);
        r.RecordTiming("freeDiskGb", freeGb);
        AcceptanceGate.RequireData(r, availableMb >= 7000 && freeGb >= 20,
            "لا يتسع الخادم للتمرين بجانب العرض (D-70-3)",
            $"D-70-3: the drill would take the demo's margin (available memory {availableMb} MB, needs 7000; free disk {freeGb} GB, needs 20): a second server is the owner's item.");
        Assert.DoesNotContain("172.29.0.", subnets);

        var started = 0L;
        try
        {
            // 2. The restore in one command, detached (it outlives an SSH call); its key read on the server into its environment.
            var restore = $"cd {Q(release)} && mkdir -p {DrillHome} && chmod 700 {DrillHome} && (setsid nohup bash -c '" +
                          "export RESTIC_PASSWORD=\"$(awk -F= '\\''$1==\"RESTIC_PASSWORD\" {print substr($0, length($1)+2)}'\\'' /opt/hrm/shared/.env)\"; " +
                          // The running release's reader and migrator, from the registry the live .env names (not a secret).
                          "repo=\"$(awk -F= '\\''$1==\"HRM_IMAGE_REPO\" {print substr($0, length($1)+2)}'\\'' /opt/hrm/shared/.env)\"; " +
                          $"date +%s > {DrillHome}/started; bash scripts/ops070-restore.sh --drill --repository {Repository} --project {DrillProject} " +
                          $"--target-env {DrillHome}/.env --work-dir {DrillHome}/work --result {DrillHome}/restore-result.json --release-tag {tag} " +
                          $"--backup-image \"$repo/hr-backup:{tag}\" --migrate-image \"$repo/hr-migrate:{tag}\" " +
                          $"--services \"hr-gateway file-storage-web edge\" > {DrillHome}/restore.log 2>&1; echo $? > {DrillHome}/restore.done' > /dev/null 2>&1 < /dev/null &)";
            Assert.Equal(0, Sh(restore).ExitCode);
            var deadline = DateTime.UtcNow.AddMinutes(75);
            var done = "";
            while (DateTime.UtcNow < deadline && string.IsNullOrEmpty(done))
            {
                Thread.Sleep(TimeSpan.FromSeconds(60));
                done = Sh($"cat {DrillHome}/restore.done 2>/dev/null").Output.Trim();
            }

            started = long.Parse(Sh($"cat {DrillHome}/started").Output.Trim(), CultureInfo.InvariantCulture);
            var resultJson = Sh($"cat {DrillHome}/restore-result.json").Output.Trim();
            r.WriteAudit(new { restoreExit = done, restoreLogTail = Sh($"tail -12 {DrillHome}/restore.log").Output });
            Assert.True(done == "0", $"the drill's restore ended with '{done}': {Sh($"tail -5 {DrillHome}/restore.log").Output}");
            using var result = JsonDocument.Parse(resultJson);

            // 3. The proof, on the server (the drill's edge listens on the loopback only).
            var (proofCode, proofOut) = Sh($"cd {Q(release)} && bash scripts/ops070-drill-proof.sh --project {DrillProject} --env {DrillHome}/.env --live-env {Q(EnvFile)}", 1_800_000);
            var proofLine = proofOut.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).LastOrDefault(l => l.StartsWith('{'));
            Assert.True(proofLine is not null, $"the proof printed no result (exit {proofCode}): {proofOut[^Math.Min(proofOut.Length, 600)..]}");
            using var proof = JsonDocument.Parse(proofLine);
            Assert.True(proof.RootElement.TryGetProperty("signInFirstSuccessEpoch", out var signInElement), "the proof stopped: " + proofLine);
            var signIn = signInElement.GetInt64();
            var rto = signIn - started;
            var rpo = result.RootElement.GetProperty("snapshotAgeSecondsAtStart").GetInt64();
            var steps = result.RootElement.GetProperty("steps").EnumerateArray().ToDictionary(s => s.GetProperty("name").GetString()!, s => s.GetProperty("seconds").GetInt32());
            r.WriteScenarioSteps("""
                1. Measured first: the server's available memory and free disk keep the demo's margin; the drill's subnet is free.
                2. ops070-restore.sh --drill restores the newest verified snapshot into hrm-restore-drill on the same host: every database, the documents and the key rings, counted against the manifest; the services the proof needs (PostgreSQL, the drill's own RabbitMQ and Keycloak, the gateway, HR.Core, File.Storage, the edge on 127.0.0.1) start; the rest of the chain does not.
                3. scripts/ops070-drill-proof.sh on the server: a demo user signs in through the drill's own edge; employees' national numbers are those the same user sees on the live system, in full; documents match their recorded SHA-256 in storage and through the API; each broker has connections from its own project only; no notification was sent.
                4. RTO = the restore command's start to the first successful sign-in; RPO = the snapshot's age at that start.
                5. ops070-restore.sh --remove: the project, its volumes, networks, .env and work folder gone; the proof that nothing is left.
                """);
            r.WriteScenarioDbChecks(new
            {
                snapshot = result.RootElement.GetProperty("snapshotId").GetString(),
                databasesRestored = result.RootElement.GetProperty("databasesRestored").GetInt32(),
                volumesRestored = result.RootElement.GetProperty("volumesRestored").GetInt32(),
                rtoSeconds = rto,
                rpoSeconds = rpo,
                steps,
                proof = proof.RootElement.Clone(),
            });
            r.RecordTiming("rtoSeconds", rto);
            r.RecordTiming("rpoSeconds", rpo);
            Assert.True(result.RootElement.GetProperty("ok").GetBoolean());
            Assert.True(proof.RootElement.GetProperty("ok").GetBoolean(), proofLine);
            Assert.InRange(rto, 1, 4 * 3600);
            Assert.InRange(rpo, 0, 24 * 3600);
        }
        finally
        {
            // 4. Removal, always: never the live project (the script refuses it by name).
            // The drill's .env names its compose files: the home goes only after a removal that succeeded (or when nothing was
            // ever written), so a failed removal leaves what it needs for the next attempt, and the check fails.
            var removal = Sh($"cd {Q(release)} && if test -f {DrillHome}/.env; then bash scripts/ops070-restore.sh --remove --drill --project {DrillProject} --target-env {DrillHome}/.env --work-dir {DrillHome}/work && rm -rf {DrillHome}; else rm -rf {DrillHome}; fi; " +
                             $"docker ps -aq --filter label=com.docker.compose.project={DrillProject} | wc -l; docker volume ls -q | grep -c '^{DrillProject}_'; " +
                             $"docker network ls -q --filter label=com.docker.compose.project={DrillProject} | wc -l; test -e {DrillHome} && echo home-left || echo home-gone", 600_000);
            r.WriteAudit(new { removal = removal.Output.Trim(), startedEpoch = started });
            var tail = removal.Output.Trim().Split('\n').TakeLast(4).Select(l => l.Trim()).ToList();
            Assert.Equal(["0", "0", "0", "home-gone"], tail);
        }

        r.WriteResult("Pass");
    }
}
