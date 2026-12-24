using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Nodes;
using HRManagement.TestSupport;

namespace HRManagement.AcceptanceTests;

/// <summary>
/// PLAN-68 (V1-T), AC-V1T-68a..h: wave 1's tail, on the prod-like stack. (a) a full green run on main is evidence of record, a narrowed
/// run and a run on another branch are refused by name, and a card that points to a pull request's test-merge evidence is refused by
/// the history rule; (b) the gateway takes X-Tenant-ID from a service account only; (c) no File.Storage link token in the audit or the
/// logs; (d) the acceptance scripts hold no SQL write; (e) the dated horizon holds; (f) pol049-validate is green; (g) one gitleaks rule
/// for the evidence's field names, a secret under another field still reported; (h) every server check that writes declares it.
/// </summary>
[Trait("Plan", "68")]
[RequiredAcceptance]
public sealed partial class AcV1T68WaveOneTailTests
{
    private const string Ac = "AC-V1T-68";

    /// <summary>The test-merge commit of PR #70's run 47919454105: GitHub's, never in main's history.</summary>
    private const string PullRequestTestMerge = "7a43823cddcd5652e676d7884a21652008607a61";

    private static EvidenceRecorder Start(string key, string scenario, string persona = "no persona (files, scripts and the stack's containers)")
    {
        var recorder = new EvidenceRecorder(Ac, Guid.NewGuid().ToString("D")) { ScenarioKey = key };
        recorder.WriteMetadata(scenario, persona);
        AcceptanceGate.RequireEnabled(recorder);
        return recorder;
    }

    private static string Script(params string[] parts) => Path.Combine([RepoPaths.Root, "scripts", .. parts]);

    // ------------------------------------------------------------------------------------------------ a

    /// <summary>A committed summary of one folder from a run, with the run's event, ref and inputs; validated offline.</summary>
    private static (int ExitCode, string Output) ValidateRun(string runId, string ev, string reference, string? classes = null, string? simulateMissing = null)
    {
        var root = EvidenceFixture.NewRoot();
        try
        {
            EvidenceFixture.WriteOwnership(root);
            EvidenceFixture.WriteFolder(root, "AC-T-FRESH", ciRunId: runId);
            EvidenceFixture.Summarize(root, runId, ev, reference, classes, simulateMissing);
            return EvidenceFixture.Validate(root, "-Committed -SkipRunLookup");
        }
        finally
        {
            EvidenceFixture.Remove(root);
        }
    }

    [SkippableFact]
    public void Ac68a_a_full_run_on_main_is_evidence_of_record_and_a_narrowed_run_another_branch_or_a_test_merge_is_refused()
    {
        var s = Start("68a",
            "AC-V1T-68a: the evidence rule (D-68-1). A full manual and a nightly run on main pass the committed-mode validator offline; this " +
            "run's own event, ref and inputs give the verdict the rule says; negative: a narrowed run and a manual run on another branch are " +
            "refused by name, and a Done card whose evidence comes from a pull request's test-merge commit is refused by the history rule");
        s.WriteScenarioSteps("""
            1. scripts/acceptance-baseline-validate.ps1 -Committed -SkipRunLookup on fixture summaries of a workflow_dispatch and a schedule
               run on refs/heads/main with empty inputs: PASS.
            2. The same with this run's own GITHUB_EVENT_NAME, GITHUB_REF and inputs: the verdict the rule gives (PASS for a pull request,
               a push, or a full run on main; refused otherwise).
            3. Negative: classes set -> "a narrowed manual run"; simulate_missing set -> "a narrowed manual run"; a manual run on
               refs/heads/release/plan-68 -> "a manual run on refs/heads/release/plan-68, not on main".
            4. Negative: scripts/v1-doc-truth-validate.ps1 with history on, a Done card whose folder's sourceSha is the test-merge commit
               7a43823c of PR #70's run -> refused, "is not in the history of".
            """);

        var manual = ValidateRun("4242", "workflow_dispatch", "refs/heads/main");
        var nightly = ValidateRun("4243", "schedule", "refs/heads/main");
        var ownEvent = Environment.GetEnvironmentVariable("GITHUB_EVENT_NAME") is { Length: > 0 } e ? e : "pull_request";
        var ownRef = Environment.GetEnvironmentVariable("GITHUB_REF") is { Length: > 0 } r ? r : "refs/pull/0/merge";
        var ownClasses = Environment.GetEnvironmentVariable("ACCEPTANCE_CLASSES");
        var ownSimulated = Environment.GetEnvironmentVariable("ACCEPTANCE_SIMULATE_MISSING");
        var own = ValidateRun("4244", ownEvent, ownRef, ownClasses, ownSimulated);
        var ownExpected = ownEvent is "pull_request" or "push"
            || (ownRef == "refs/heads/main" && string.IsNullOrWhiteSpace(ownClasses) && string.IsNullOrWhiteSpace(ownSimulated));
        var narrowed = ValidateRun("4245", "workflow_dispatch", "refs/heads/main", classes: "Ac01CentralHrAccessTests");
        var simulated = ValidateRun("4246", "workflow_dispatch", "refs/heads/main", simulateMissing: "Ac01CentralHrAccessTests.X");
        var branch = ValidateRun("4247", "workflow_dispatch", "refs/heads/release/plan-68");

        var history = TestMergeCardAsync();

        s.WriteScenarioDbChecks(new
        {
            manualOnMain = manual.ExitCode,
            nightlyOnMain = nightly.ExitCode,
            thisRun = new { ownEvent, ownRef, narrowed = !string.IsNullOrWhiteSpace(ownClasses) || !string.IsNullOrWhiteSpace(ownSimulated), exitCode = own.ExitCode, accepted = ownExpected },
            narrowedRefused = narrowed.Output.Contains("a narrowed manual run (classes 'Ac01CentralHrAccessTests'", StringComparison.Ordinal),
            simulatedRefused = simulated.Output.Contains("a narrowed manual run", StringComparison.Ordinal),
            otherBranchRefused = branch.Output.Contains("a manual run on refs/heads/release/plan-68, not on main", StringComparison.Ordinal),
            testMergeCard = new { history.ExitCode, refusedByHistory = history.Output.Contains($"commit {PullRequestTestMerge} is not in the history of", StringComparison.Ordinal) }
        });

        Assert.True(manual.ExitCode == 0, manual.Output);
        Assert.True(nightly.ExitCode == 0, nightly.Output);
        Assert.True((own.ExitCode == 0) == ownExpected, own.Output);
        Assert.Equal(1, narrowed.ExitCode);
        Assert.Contains("a narrowed manual run (classes 'Ac01CentralHrAccessTests'", narrowed.Output, StringComparison.Ordinal);
        Assert.Equal(1, simulated.ExitCode);
        Assert.Contains("a narrowed manual run", simulated.Output, StringComparison.Ordinal);
        Assert.Equal(1, branch.ExitCode);
        Assert.Contains("a manual run on refs/heads/release/plan-68, not on main", branch.Output, StringComparison.Ordinal);
        Assert.Equal(1, history.ExitCode);
        Assert.Contains($"commit {PullRequestTestMerge} is not in the history of", history.Output, StringComparison.Ordinal);
        s.WriteResult("Pass");
    }

    /// <summary>The doc-truth fixtures' Done card, its evidence folder's commit set to PR #70's test merge; validated with history on.</summary>
    private static (int ExitCode, string Output) TestMergeCardAsync()
    {
        var evidence = Path.Combine(Path.GetTempPath(), "v1t68-doc-truth-" + Guid.NewGuid().ToString("N"));
        try
        {
            CopyDirectory(Path.Combine(RepoPaths.Root, "testdata", "qa", "doc-truth", "evidence"), evidence);
            foreach (var metadata in Directory.EnumerateFiles(evidence, "metadata.json", SearchOption.AllDirectories))
            {
                var node = JsonNode.Parse(File.ReadAllText(metadata))!.AsObject();
                node["sourceSha"] = PullRequestTestMerge;
                File.WriteAllText(metadata, node.ToJsonString());
            }
            var (exit, stdout, stderr) = RepoScriptRunner.RunScript(Script("v1-doc-truth-validate.ps1"),
                $"-Scope testdata/qa/doc-truth/scope-pass.json -DocsDir testdata/qa/doc-truth/pass/docs -EvidenceDir \"{evidence}\" -SkipRunLookup", 240_000);
            return (exit, stdout + stderr);
        }
        finally
        {
            if (Directory.Exists(evidence))
                Directory.Delete(evidence, recursive: true);
        }
    }

    private static void CopyDirectory(string source, string target)
    {
        Directory.CreateDirectory(target);
        foreach (var file in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories))
        {
            var to = Path.Combine(target, Path.GetRelativePath(source, file));
            Directory.CreateDirectory(Path.GetDirectoryName(to)!);
            File.Copy(file, to);
        }
    }

    // ------------------------------------------------------------------------------------------------ d

    [SkippableFact]
    public void Ac68d_the_acceptance_scripts_hold_no_sql_write_and_the_fixtures_are_listed_with_their_hash()
    {
        var s = Start("68d",
            "AC-V1T-68d: the SQL guard (D-68-4) with no open allowance; the two fixtures listed with their SHA-256 and refused when unlisted; " +
            "negative: an INSERT planted in a scenario script outside the fixtures folder is named with its line");
        s.WriteScenarioSteps("""
            1. Every scripts/**/acceptance-*.ps1 read by the guard (comments out, here-strings in): no write but into a temporary table the
               same SQL text created; tests/acceptance/sql-write-allowlist.json has no Open entry.
            2. tests/acceptance/fixtures/index.json: AC-08-pre-migration-orphan and AC-19-read-model-drift with the SHA-256 of their files;
               scripts/acceptance-apply-fixture.ps1 -CheckOnly accepts each with its variables' names, refuses a fixture it does not list.
            3. Negative: testdata/qa/false-evidence/acceptance-planted-sql-insert.ps1.txt -> four writes named, the INSERT at line 10.
            """);
        var allowed = AcceptanceSqlWriteGuard.ReadAllowlist(Path.Combine(RepoPaths.Root, "tests", "acceptance", "sql-write-allowlist.json"));
        var writes = AcceptanceSqlWriteGuard.ScriptFiles()
            .SelectMany(f => AcceptanceSqlWriteGuard.FindSqlWrites(AcceptanceSqlWriteGuard.Relative(f), File.ReadAllText(f)))
            .ToList();
        var unlisted = AcceptanceSqlWriteGuard.Unlisted(writes, allowed);
        var tempWrites = writes.Count(w => w.IntoOwnTempTable);

        using var index = JsonDocument.Parse(File.ReadAllText(Path.Combine(RepoPaths.Root, "tests", "acceptance", "fixtures", "index.json")));
        var fixtures = index.RootElement.GetProperty("fixtures").EnumerateArray()
            .Select(f => new
            {
                name = f.GetProperty("name").GetString()!,
                sha256 = f.GetProperty("sha256").GetString()!,
                onDisk = AcceptanceSqlWriteGuard.FixtureSha(Path.Combine(RepoPaths.Root, f.GetProperty("file").GetString()!))
            })
            .ToList();
        var (unknownExit, unknownOut, unknownErr) = RepoScriptRunner.RunScript(Script("acceptance-apply-fixture.ps1"), "-Fixture AC-99-not-listed -CheckOnly", 120_000);

        var planted = AcceptanceSqlWriteGuard.FindSqlWrites("scripts/acceptance-planted-sql-insert.ps1",
            File.ReadAllText(Path.Combine(RepoPaths.Root, "testdata", "qa", "false-evidence", "acceptance-planted-sql-insert.ps1.txt")));
        var plantedUnlisted = AcceptanceSqlWriteGuard.Unlisted(planted, allowed);

        s.WriteScenarioDbChecks(new
        {
            scripts = AcceptanceSqlWriteGuard.ScriptFiles().Count(),
            writesFound = writes.Count,
            intoOwnTemporaryTables = tempWrites,
            unlisted,
            openAllowances = allowed.Count(a => a.IsOpen),
            closedAllowances = allowed.Count(a => !a.IsOpen),
            fixtures,
            unlistedFixture = new { exit = unknownExit, refused = (unknownOut + unknownErr).Contains("'AC-99-not-listed' is not a fixture of", StringComparison.Ordinal) },
            plantedNamed = plantedUnlisted
        });

        Assert.Empty(unlisted);
        Assert.Equal(0, allowed.Count(a => a.IsOpen));
        Assert.Equal(2, tempWrites);
        // PLAN-69 adds AC-OPS-69h's two (the planted row of an unknown agency and its removal), PLAN-71 AC-LVA-71h's one (requests without a
        // transaction of their own), PLAN-75 AC-ER-75's one (a notified decision aged past its appeal window), PLAN-76 AC-ER-76's one (a
        // sanction's dates moved back), PLAN-77 AC-IDA-77's one (an urgent report moved back), PLAN-78 AC-TBH-78's one (an emergency override
        // moved back), indexed and hashed like these.
        Assert.Equal(["AC-08-pre-migration-orphan", "AC-19-read-model-drift", "AC-ER-75-notification-aged", "AC-ER-76-sanction-aged", "AC-IDA-77-report-aged", "AC-LVA-71-approved-without-transaction",
                "AC-OPS-69-unknown-agency-row", "AC-OPS-69-unknown-agency-row-remove", "AC-TBH-78-override-aged"],
            fixtures.Select(f => f.name).Order(StringComparer.Ordinal));
        Assert.All(fixtures, f => Assert.Equal(f.sha256, f.onDisk));
        Assert.NotEqual(0, unknownExit);
        Assert.Contains("'AC-99-not-listed' is not a fixture of", unknownOut + unknownErr, StringComparison.Ordinal);
        Assert.Equal(4, plantedUnlisted.Count);
        Assert.Contains(plantedUnlisted, u => u.StartsWith("scripts/acceptance-planted-sql-insert.ps1:10 INSERT:", StringComparison.Ordinal));
        s.WriteResult("Pass");
    }

    // ------------------------------------------------------------------------------------------------ e

    [SkippableFact]
    public void Ac68e_the_dated_horizon_holds_on_the_days_this_plan_closed_and_a_planted_item_fails_by_its_id()
    {
        var s = Start("68e",
            "AC-V1T-68e: scripts/qa/dated-obligations-check.ps1 -AsOfDate 2027-01-22 shows no failure of QA-ACCEPTANCE-SQL-WRITES, and 2026-12-30 " +
            "none of QA-COVERAGE-TEMPORARY-FLOORS; negative: a planted registry with an item due in 5 days fails, naming it");
        s.WriteScenarioSteps("""
            1. The script on the repository's registry as of 2027-01-22 and of 2026-12-30: no FAIL line of the two closed obligations.
            2. Negative: the planted registry testdata/qa/dated-obligations/fail-5.json (one item due 5 days after 2026-11-01) as of that
               day -> exit 1 and the item's id, TEST-fail-5, in the failure.
            """);
        var outDir = Path.Combine(Path.GetTempPath(), "v1t68-obligations-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(outDir);
        try
        {
            var (_, jan, janErr) = RepoScriptRunner.RunScript(Script("qa", "dated-obligations-check.ps1"), $"-AsOfDate 2027-01-22 -OutFile \"{Path.Combine(outDir, "jan.json")}\"", 120_000);
            var (_, dec, decErr) = RepoScriptRunner.RunScript(Script("qa", "dated-obligations-check.ps1"), $"-AsOfDate 2026-12-30 -OutFile \"{Path.Combine(outDir, "dec.json")}\"", 120_000);
            var sqlFailing = (jan + janErr).Split('\n').Count(l => l.StartsWith("FAIL", StringComparison.Ordinal) && l.Contains("QA-ACCEPTANCE-SQL-WRITES", StringComparison.Ordinal));
            var floorFailing = (dec + decErr).Split('\n').Count(l => l.StartsWith("FAIL", StringComparison.Ordinal) && l.Contains("QA-COVERAGE-TEMPORARY-FLOORS", StringComparison.Ordinal));

            // The repository's planted registry: one item due five days after 2026-11-01 (DatedObligationsTests' fixture).
            var (plantedExit, plantedOut, plantedErr) = RepoScriptRunner.RunScript(Script("qa", "dated-obligations-check.ps1"),
                $"-AsOfDate 2026-11-01 -Registry testdata/qa/dated-obligations/fail-5.json -OutFile \"{Path.Combine(outDir, "planted.json")}\"", 120_000);

            s.WriteScenarioDbChecks(new
            {
                asOf20270122SqlWritesFailing = sqlFailing,
                asOf20261230CoverageFloorFailing = floorFailing,
                planted = new { exit = plantedExit, named = (plantedOut + plantedErr).Contains("TEST-fail-5", StringComparison.Ordinal) }
            });

            Assert.Equal(0, sqlFailing);
            Assert.Equal(0, floorFailing);
            Assert.Equal(1, plantedExit);
            Assert.Contains("TEST-fail-5", plantedOut + plantedErr, StringComparison.Ordinal);
            s.WriteResult("Pass");
        }
        finally
        {
            Directory.Delete(outDir, recursive: true);
        }
    }

    // ------------------------------------------------------------------------------------------------ f

    [SkippableFact]
    public void Ac68f_pol049_validate_is_green_and_a_planted_domain_fails_by_name()
    {
        var s = Start("68f",
            "AC-V1T-68f: scripts/pol049-validate.ps1 -SkipTests PASS on the repository (its CI step); negative: a domain planted in copies of the " +
            "catalog and its constants, with no registry row, fails naming the domain");
        s.WriteScenarioSteps("""
            1. pol049-validate.ps1 -SkipTests: PASS (governed 5, out of scope 15).
            2. Negative: copies of PolicyDomains.cs and PolicyDomainCatalog.cs with Planted.Domain added (a constant and an OutOfScope entry),
               passed by -DomainsPath and -CatalogPath: FAIL, the out-of-scope row of Planted.Domain named.
            """);
        var (greenExit, green, greenErr) = RepoScriptRunner.RunScript(Script("pol049-validate.ps1"), "-SkipTests", 240_000);
        var temp = Path.Combine(Path.GetTempPath(), "v1t68-pol049-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(temp);
        try
        {
            PlantDomain(temp);
            var (plantedExit, planted, plantedErr) = RepoScriptRunner.RunScript(Script("pol049-validate.ps1"),
                $"-SkipTests -DomainsPath \"{Path.Combine(temp, "PolicyDomains.cs")}\" -CatalogPath \"{Path.Combine(temp, "PolicyDomainCatalog.cs")}\"", 240_000);
            var named = (planted + plantedErr).Contains("Planted.Domain", StringComparison.Ordinal);
            s.WriteScenarioDbChecks(new
            {
                repository = new { exit = greenExit, line = green.Split('\n').FirstOrDefault(l => l.StartsWith("pol049-validate:", StringComparison.Ordinal)) },
                planted = new { exit = plantedExit, named }
            });

            Assert.True(greenExit == 0, green + greenErr);
            Assert.Contains("pol049-validate: PASS (governed 5, out of scope 15", green, StringComparison.Ordinal);
            Assert.Equal(1, plantedExit);
            Assert.True(named, planted + plantedErr);
            s.WriteResult("Pass");
        }
        finally
        {
            Directory.Delete(temp, recursive: true);
        }
    }

    /// <summary>
    /// Copies of PolicyDomains.cs and PolicyDomainCatalog.cs into <paramref name="folder"/>, with Planted.Domain added: a constant and an
    /// out-of-scope entry, no registry row. Kept out of the test method: the architecture scan counts its braces.
    /// </summary>
    private static void PlantDomain(string folder)
    {
        var policy = Path.Combine(RepoPaths.Root, "src", "Shared", "HRManagement.SharedKernel", "Policy");
        var domains = File.ReadAllText(Path.Combine(policy, "PolicyDomains.cs"));
        domains = domains[..domains.LastIndexOf('}')].TrimEnd() + "\n    public const string PlantedDomain = \"Planted.Domain\";\n}\n";
        const string anchor = "OutOfScope(PolicyDomains.AssetsProcurement";
        var catalog = File.ReadAllText(Path.Combine(policy, "PolicyDomainCatalog.cs"))
            .Replace(anchor, "OutOfScope(PolicyDomains.PlantedDomain, \"planted\", HrCoreService, \"planted reason\"),\n        " + anchor, StringComparison.Ordinal);
        File.WriteAllText(Path.Combine(folder, "PolicyDomains.cs"), domains);
        File.WriteAllText(Path.Combine(folder, "PolicyDomainCatalog.cs"), catalog);
    }

    // ------------------------------------------------------------------------------------------------ g

    /// <summary>The pinned gitleaks image (docs/qa/tool-pins.json).</summary>
    private static string GitleaksImage()
    {
        using var pins = JsonDocument.Parse(File.ReadAllText(Path.Combine(RepoPaths.Root, "docs", "qa", "tool-pins.json")));
        return pins.RootElement.GetProperty("tools").GetProperty("gitleaks").GetProperty("ref").GetString()!;
    }

    /// <summary>
    /// A scratch git repository holding the evidence files given, scanned as CI scans (git mode) with the repository's configuration:
    /// the number of findings. Git mode, because gitleaks 8.28 skips a path-allowlisted file wholesale in --no-git mode, whatever the
    /// line rule (measured in PLAN-68); every gate of the repository scans git history.
    /// </summary>
    private static int GitleaksFindings(string scratch)
    {
        File.Copy(Path.Combine(RepoPaths.Root, ".gitleaks.toml"), Path.Combine(scratch, ".gitleaks.toml"), overwrite: true);
        foreach (var command in new[] { "init -q", "add -A", "-c user.email=v1t68@test -c user.name=v1t68 commit -qm evidence" })
            Assert.Equal(0, Run("git", command, scratch).Exit);
        var (exit, output) = Run("docker",
            $"run --rm -e GIT_CONFIG_COUNT=1 -e GIT_CONFIG_KEY_0=safe.directory -e GIT_CONFIG_VALUE_0=* -v \"{scratch}:/repo\" {GitleaksImage()} " +
            "detect --source /repo --config /repo/.gitleaks.toml --redact --no-banner --no-color --exit-code 1 --report-format json --report-path /repo/.report.json",
            scratch);
        Assert.True(exit is 0 or 1, output);
        using var report = JsonDocument.Parse(File.ReadAllText(Path.Combine(scratch, ".report.json")));
        return report.RootElement.GetArrayLength();
    }

    private static (int Exit, string Output) Run(string file, string arguments, string workingDirectory)
    {
        var psi = new ProcessStartInfo(file, arguments)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            WorkingDirectory = workingDirectory
        };
        using var process = Process.Start(psi)!;
        var stdout = process.StandardOutput.ReadToEndAsync();
        var stderr = process.StandardError.ReadToEndAsync();
        if (!process.WaitForExit(TimeSpan.FromMinutes(4)))
        {
            process.Kill(entireProcessTree: true);
            return (-1, "timed out");
        }
        return (process.ExitCode, stdout.Result + stderr.Result);
    }

    [SkippableFact]
    public void Ac68g_one_gitleaks_rule_serves_the_evidence_and_a_secret_under_another_field_is_reported()
    {
        var s = Start("68g",
            "AC-V1T-68g: the pinned gitleaks with the repository's configuration on the committed evidence: zero findings (the one rule of " +
            "P-8); negative: a secret-shaped value put together at run time, in a temporary folder, under a field that is not on the rule's " +
            "list (and a listed field with a value that is not a GUID) -> reported. Nothing of it is in the repository");
        s.WriteScenarioSteps("""
            1. acceptance-evidence/ copied into a scratch git repository under the system's temp folder, scanned in git mode with the
               pinned image and .gitleaks.toml: 0 findings.
            2. Negative: a scratch repository with acceptance-evidence/AC-X/db-checks.json holding a random 32-character value under
               "apiKey" and under "keycloakUserId", and a GUID under "keycloakUserId": 2 findings (the GUID line stays allowed).
            """);
        var evidenceScratch = Path.Combine(Path.GetTempPath(), "v1t68-gitleaks-evidence-" + Guid.NewGuid().ToString("N"));
        var plantedScratch = Path.Combine(Path.GetTempPath(), "v1t68-gitleaks-planted-" + Guid.NewGuid().ToString("N"));
        try
        {
            CopyDirectory(Path.Combine(RepoPaths.Root, "acceptance-evidence"), Path.Combine(evidenceScratch, "acceptance-evidence"));
            var onTheEvidence = GitleaksFindings(evidenceScratch);

            Directory.CreateDirectory(Path.Combine(plantedScratch, "acceptance-evidence", "AC-X"));
            var value = Convert.ToBase64String(System.Security.Cryptography.RandomNumberGenerator.GetBytes(24)).Replace("+", "x").Replace("/", "y").TrimEnd('=');
            File.WriteAllText(Path.Combine(plantedScratch, "acceptance-evidence", "AC-X", "db-checks.json"),
                "{\n  \"apiKey\": \"" + value + "\",\n  \"keycloakUserId\": \"" + value + "\",\n  \"keycloakUserId\": \"" + Guid.NewGuid().ToString("D") + "\"\n}\n");
            var onThePlanted = GitleaksFindings(plantedScratch);

            s.WriteScenarioDbChecks(new { evidenceFindings = onTheEvidence, plantedFindings = onThePlanted, plantedLines = 3 });
            Assert.Equal(0, onTheEvidence);
            Assert.Equal(2, onThePlanted);
            s.WriteResult("Pass");
        }
        finally
        {
            foreach (var dir in new[] { evidenceScratch, plantedScratch })
                if (Directory.Exists(dir))
                    Directory.Delete(dir, recursive: true);
        }
    }

    // ------------------------------------------------------------------------------------------------ h

    [SkippableFact]
    public void Ac68h_every_server_check_that_writes_declares_it_and_a_planted_undeclared_write_is_named()
    {
        var s = Start("68h",
            "AC-V1T-68h (the repository's half; the demo's half is the server checks run twice by scripts/vps/refresh-picture.ps1 -Compare): " +
            "every server check that writes on the demo declares its kind, scope and tables; negative: a planted check that posts without a " +
            "declaration, and one that writes a table it did not declare, are named");
        s.WriteScenarioSteps("""
            1. The server-check files (src/Tests/HRManagement.AcceptanceTests/*Vps*.cs) read by VpsWriteDeclarationGuard: no check writes
               (HTTP write, form click, SQL write, stack change) without [VpsWrites]; no SQL write into an undeclared table.
            2. Negative: testdata/qa/false-evidence/VpsUndeclaredWriteSample.cs.txt -> the two planted checks named, the read-only one not.
            """);
        var files = VpsWriteDeclarationGuard.ServerCheckFiles(RepoPaths.Root).ToList();
        var checks = files.SelectMany(f => VpsWriteDeclarationGuard.Checks(Path.GetFileName(f), File.ReadAllText(f))).ToList();
        var declared = checks.Count(c => VpsWriteDeclarationGuard.DeclarationOf(c) is not null);
        var problems = files.SelectMany(f => VpsWriteDeclarationGuard.Problems(Path.GetFileName(f), File.ReadAllText(f))).ToList();
        var planted = VpsWriteDeclarationGuard.Problems("AcPlantedVpsChecks.cs",
            File.ReadAllText(Path.Combine(RepoPaths.Root, "testdata", "qa", "false-evidence", "VpsUndeclaredWriteSample.cs.txt")));

        s.WriteScenarioDbChecks(new { files = files.Count, checks = checks.Count, declared, problems, planted });
        Assert.Empty(problems);
        Assert.True(declared >= 53, $"{declared} declarations");
        Assert.Equal(2, planted.Count);
        Assert.Contains(planted, p => p.Contains("writes the table IssuedCards", StringComparison.Ordinal));
        s.WriteResult("Pass");
    }
}
