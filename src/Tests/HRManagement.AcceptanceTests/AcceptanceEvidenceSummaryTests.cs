using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using HRManagement.TestSupport;

namespace HRManagement.AcceptanceTests;

/// <summary>
/// PLAN-41 AC-QA-41b/41d/41e/41g: the states of <c>scripts/acceptance-evidence-summarize.ps1</c> (the only generator) and the
/// failures of <c>scripts/acceptance-baseline-validate.ps1</c>, on fixture folders. Runs without the acceptance stack.
/// </summary>
[Trait("Plan", "41")]
[Trait("Wave", "1")]
[RequiredAcceptance]
public class AcceptanceEvidenceSummaryTests : IClassFixture<EvidenceFixture>
{
    private readonly EvidenceFixture _fixture;

    public AcceptanceEvidenceSummaryTests(EvidenceFixture fixture) => _fixture = fixture;

    [Theory]
    [InlineData("AC-T-FRESH", "Pass")]
    [InlineData("AC-T-WEAK", "Pass")]
    [InlineData("AC-T-OLD-TREE", "Stale")]
    [InlineData("AC-T-OLD-IMAGE", "Stale")]
    [InlineData("AC-T-DIRTY-IMAGE", "Stale")]
    [InlineData("AC-T-NO-IMAGES", "Stale")]
    [InlineData("AC-T-MIXED-TREE", "Stale")]
    [InlineData("AC-T-OLD-DATE", "Stale")]
    [InlineData("AC-T-LEGACY", "NotRun")]
    [InlineData("AC-T-NO-FOLDER", "NotRun")]
    [InlineData("AC-T-MISSING-FILE", "Incomplete")]
    [InlineData("AC-T-NO-RESULT", "Incomplete")]
    [InlineData("AC-T-NEGATIVE-FAILED", "Fail")]
    [InlineData("AC-T-BLOCKED", "Blocked")]
    public void Every_folder_gets_the_state_of_the_rules(string ac, string expected) =>
        Assert.Equal(expected, _fixture.Row(ac).GetProperty("status").GetString());

    [Fact]
    public void A_positive_never_hides_a_failed_negative()
    {
        var row = _fixture.Row("AC-T-NEGATIVE-FAILED");
        Assert.Equal(1, row.GetProperty("pass").GetInt32());
        Assert.Equal(1, row.GetProperty("fail").GetInt32());
    }

    [Fact]
    public void Totals_keep_passed_but_not_proving_apart_from_proven()
    {
        var totals = _fixture.Summary.RootElement.GetProperty("totals");
        Assert.Equal(1, totals.GetProperty("proven").GetInt32());
        Assert.Equal(1, totals.GetProperty("passedNotProving").GetInt32());
        Assert.Equal(6, totals.GetProperty("stale").GetInt32());
        Assert.Equal(2, totals.GetProperty("incomplete").GetInt32());
        Assert.Equal(1, totals.GetProperty("fail").GetInt32());
        Assert.Equal(1, totals.GetProperty("blocked").GetInt32());
    }

    [Fact]
    public void The_markdown_has_the_planned_columns_and_no_byte_order_mark()
    {
        var bytes = File.ReadAllBytes(Path.Combine(_fixture.Root, "summary.md"));
        Assert.False(bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF);
        var text = File.ReadAllText(Path.Combine(_fixture.Root, "summary.md"));
        Assert.Contains(
            "| AC | Status | Scenarios (P/F/B) | Contract | Profile | gitSha | Images | Recorded | Source/Run | Freshness | Proves claim | Owner plan |",
            text,
            StringComparison.Ordinal);
    }

    [Fact]
    public void Summarizer_keeps_the_scenario_log_of_the_recorder()
    {
        var root = EvidenceFixture.NewRoot();
        try
        {
            File.WriteAllText(Path.Combine(root, "summary.md"), "- **AC-T-FRESH**: Pass (`corr`)\n");
            EvidenceFixture.WriteOwnership(root);
            EvidenceFixture.Summarize(root);
            Assert.Contains("- **AC-T-FRESH**: Pass (`corr`)", File.ReadAllText(Path.Combine(root, "summary.md")), StringComparison.Ordinal);
        }
        finally
        {
            EvidenceFixture.Remove(root);
        }
    }

    [Fact]
    public void Validator_accepts_a_summary_that_matches_its_folders() =>
        Assert.Equal(0, _fixture.Validate().ExitCode);

    [Fact]
    public void Validator_refuses_a_local_summary_in_committed_mode()
    {
        var (exitCode, output) = _fixture.Validate("-Committed -SkipRunLookup");
        Assert.Equal(1, exitCode);
        Assert.Contains("source 'local'", output, StringComparison.Ordinal);
    }

    [Fact]
    public void Validator_accepts_a_ci_summary_of_the_current_code_in_committed_mode()
    {
        var root = EvidenceFixture.NewRoot();
        try
        {
            EvidenceFixture.WriteOwnership(root);
            EvidenceFixture.WriteFolder(root, "AC-T-FRESH", ciRunId: "1234");
            EvidenceFixture.Summarize(root, ciRunId: "1234");
            var (exitCode, output) = EvidenceFixture.Validate(root, "-Committed -SkipRunLookup");
            Assert.True(exitCode == 0, output);
        }
        finally
        {
            EvidenceFixture.Remove(root);
        }
    }

    [Fact]
    public void Validator_refuses_a_ci_summary_of_other_code_in_committed_mode()
    {
        var root = EvidenceFixture.NewRoot();
        try
        {
            EvidenceFixture.WriteOwnership(root);
            EvidenceFixture.WriteFolder(root, "AC-T-FRESH", ciRunId: "1234");
            EvidenceFixture.Summarize(root, ciRunId: "1234");
            var (exitCode, output) = EvidenceFixture.Validate(root, "-Committed -SkipRunLookup", new string('c', 64));
            Assert.Equal(1, exitCode);
            Assert.Contains("is for code tree", output, StringComparison.Ordinal);
        }
        finally
        {
            EvidenceFixture.Remove(root);
        }
    }

    // ------------------------------------------------------------------------- PLAN-68 (D-68-1, P-7, AC-V1T-68a): the run of record

    private const string RunOfRecord = "4242";

    /// <summary>A committed summary of one folder from <see cref="RunOfRecord"/>, run as the event, ref and inputs say; then validated.</summary>
    private static (int ExitCode, string Output) ValidateRun(
        string ciEvent, string ciRef, string? classes = null, string? simulateMissing = null, object? record = null,
        Action<string>? editFolder = null)
    {
        var root = EvidenceFixture.NewRoot();
        var recordPath = Path.Combine(Path.GetTempPath(), $"plan68-run-{Guid.NewGuid():N}.json");
        try
        {
            EvidenceFixture.WriteOwnership(root);
            EvidenceFixture.WriteFolder(root, "AC-T-FRESH", ciRunId: RunOfRecord);
            editFolder?.Invoke(Path.Combine(root, "AC-T-FRESH", "metadata.json"));
            EvidenceFixture.Summarize(root, RunOfRecord, ciEvent, ciRef, classes, simulateMissing);
            var extra = "-Committed -Repository plan68/fixture";
            if (record is null)
                extra += " -SkipRunLookup";
            else
            {
                File.WriteAllText(recordPath, JsonSerializer.Serialize(record));
                extra += $" -RunRecord \"{recordPath}\"";
            }
            return EvidenceFixture.Validate(root, extra);
        }
        finally
        {
            EvidenceFixture.Remove(root);
            File.Delete(recordPath);
        }
    }

    /// <summary>GitHub's answers for a run: every stage job of the scope with the given conclusion (one may differ).</summary>
    private static object Record(
        string ev, string branch = "main", string conclusion = "success", bool onMain = true, string? odd = null,
        string oddConclusion = "skipped", string[]? annotations = null, bool acceptanceJob = true, bool annotationsReadable = true)
    {
        using var scope = JsonDocument.Parse(File.ReadAllText(Path.Combine(RepoPaths.Root, "tests", "acceptance", "ci-scope.json")));
        var jobs = scope.RootElement.GetProperty("stageJobs").EnumerateArray()
            .Select(j => j.GetProperty("name").GetString()!)
            .Select(n => new { name = $"Acceptance stage ({n})", conclusion = n == odd ? oddConclusion : "success" })
            .ToList();
        if (acceptanceJob)
            jobs.Add(new { name = "Acceptance", conclusion = "success" });
        var run = new { repository = new { full_name = "plan68/fixture" }, conclusion, @event = ev, head_branch = branch, head_sha = "0123abcd", run_attempt = 2 };
        return annotationsReadable
            ? new { run, jobs, onMain, annotations = annotations ?? [] }
            : (object)new { run, jobs, onMain, annotations = annotations ?? [], annotationsError = "HTTP 502" };
    }

    [Fact]
    public void A_run_whose_acceptance_job_is_missing_or_whose_annotations_cannot_be_read_is_refused_online()
    {
        // PLAN-68 review: an unread annotation list hid a narrowed run; now the scope must be readable to be accepted.
        var unread = ValidateRun("workflow_dispatch", "refs/heads/main", record: Record("workflow_dispatch", annotationsReadable: false));
        Assert.Equal(1, unread.ExitCode);
        Assert.Contains("annotations could not be read", unread.Output, StringComparison.Ordinal);
        var missing = ValidateRun("schedule", "refs/heads/main", record: Record("schedule", acceptanceJob: false));
        Assert.Equal(1, missing.ExitCode);
        Assert.Contains("no Acceptance job", missing.Output, StringComparison.Ordinal);
    }

    [Fact]
    public void A_committed_summary_that_names_no_event_is_refused_offline()
    {
        var result = ValidateRun("", "refs/heads/main");
        Assert.Equal(1, result.ExitCode);
        Assert.Contains("names no CI event", result.Output, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("workflow_dispatch")]
    [InlineData("schedule")]
    public void A_full_green_manual_or_nightly_run_on_main_is_evidence_of_record_offline_and_online(string ev)
    {
        var offline = ValidateRun(ev, "refs/heads/main");
        Assert.True(offline.ExitCode == 0, offline.Output);
        // Online, with a rerun inside the run (run_attempt 2): the last attempt of every stage job succeeded.
        var online = ValidateRun(ev, "refs/heads/main", record: Record(ev));
        Assert.True(online.ExitCode == 0, online.Output);
    }

    [Fact]
    public void A_narrowed_manual_run_is_refused_by_name()
    {
        var classes = ValidateRun("workflow_dispatch", "refs/heads/main", classes: "Ac01CentralHrAccessTests");
        Assert.Equal(1, classes.ExitCode);
        Assert.Contains("a narrowed manual run (classes 'Ac01CentralHrAccessTests'", classes.Output, StringComparison.Ordinal);

        var simulated = ValidateRun("workflow_dispatch", "refs/heads/main", simulateMissing: "Ac01CentralHrAccessTests.Some_scenario");
        Assert.Equal(1, simulated.ExitCode);
        Assert.Contains("a narrowed manual run", simulated.Output, StringComparison.Ordinal);
        Assert.Contains("simulate_missing 'Ac01CentralHrAccessTests.Some_scenario'", simulated.Output, StringComparison.Ordinal);
    }

    [Fact]
    public void A_manual_run_on_another_branch_is_refused_by_name()
    {
        var (exitCode, output) = ValidateRun("workflow_dispatch", "refs/heads/release/plan-68");
        Assert.Equal(1, exitCode);
        Assert.Contains("a manual run on refs/heads/release/plan-68, not on main", output, StringComparison.Ordinal);
    }

    [Fact]
    public void A_red_run_is_refused()
    {
        var (exitCode, output) = ValidateRun("workflow_dispatch", "refs/heads/main", record: Record("workflow_dispatch", conclusion: "failure"));
        Assert.Equal(1, exitCode);
        Assert.Contains("concluded 'failure'", output, StringComparison.Ordinal);
    }

    [Fact]
    public void A_summary_that_says_main_for_a_run_that_was_not_is_refused_online()
    {
        var (exitCode, output) = ValidateRun("workflow_dispatch", "refs/heads/main", record: Record("workflow_dispatch", branch: "release/plan-68"));
        Assert.Equal(1, exitCode);
        Assert.Contains("a manual run on release/plan-68, not on main", output, StringComparison.Ordinal);

        var offMain = ValidateRun("schedule", "refs/heads/main", record: Record("schedule", onMain: false));
        Assert.Equal(1, offMain.ExitCode);
        Assert.Contains("is not in main's history", offMain.Output, StringComparison.Ordinal);

        var otherEvent = ValidateRun("workflow_dispatch", "refs/heads/main", record: Record("schedule"));
        Assert.Equal(1, otherEvent.ExitCode);
        Assert.Contains("the summary says 'workflow_dispatch', the run is a 'schedule' run", otherEvent.Output, StringComparison.Ordinal);
    }

    [Fact]
    public void A_run_whose_stage_job_did_not_succeed_or_whose_merge_saw_a_narrowed_scope_is_refused_online()
    {
        var skipped = ValidateRun("workflow_dispatch", "refs/heads/main", record: Record("workflow_dispatch", odd: "prodlike-settlement"));
        Assert.Equal(1, skipped.ExitCode);
        Assert.Contains("stage job prodlike-settlement did not succeed (skipped)", skipped.Output, StringComparison.Ordinal);

        var narrowed = ValidateRun("workflow_dispatch", "refs/heads/main",
            record: Record("workflow_dispatch", annotations: ["Narrowed run: only Ac01CentralHrAccessTests (both). It says nothing about the other required classes."]));
        Assert.Equal(1, narrowed.ExitCode);
        Assert.Contains("a narrowed manual run (the Acceptance job says", narrowed.Output, StringComparison.Ordinal);
    }

    [Fact]
    public void A_folder_of_the_run_that_contradicts_its_summary_is_refused()
    {
        var (exitCode, output) = ValidateRun("workflow_dispatch", "refs/heads/main", editFolder: metadata =>
        {
            var meta = JsonNode.Parse(File.ReadAllText(metadata))!.AsObject();
            meta["ciRef"] = "refs/heads/main";
            meta["ciInputs"] = new JsonObject { ["classes"] = "Ac01CentralHrAccessTests", ["simulate_missing"] = "" };
            File.WriteAllText(metadata, meta.ToJsonString());
        });
        Assert.Equal(1, exitCode);
        Assert.Contains("a narrowed manual run (classes 'Ac01CentralHrAccessTests', simulate_missing '') (the folder AC-T-FRESH)", output, StringComparison.Ordinal);
    }

    [Fact]
    public void A_pull_request_run_stays_evidence_of_record_as_before()
    {
        var (exitCode, output) = ValidateRun("pull_request", "refs/pull/70/merge", record: Record("pull_request", branch: "release/plan-65-evidence"));
        Assert.True(exitCode == 0, output);
    }

    [Fact]
    public void Validator_refuses_evidence_without_an_owner()
    {
        var root = EvidenceFixture.NewRoot();
        try
        {
            EvidenceFixture.WriteOwnership(root);
            EvidenceFixture.WriteFolder(root, "AC-T-ORPHAN");
            EvidenceFixture.Summarize(root);
            var (exitCode, output) = EvidenceFixture.Validate(root);
            Assert.Equal(1, exitCode);
            Assert.Contains("AC-T-ORPHAN has evidence but no owner", output, StringComparison.Ordinal);
        }
        finally
        {
            EvidenceFixture.Remove(root);
        }
    }

    [Fact]
    public void Validator_refuses_a_summary_that_counts_an_incomplete_folder_as_a_pass()
    {
        var root = EvidenceFixture.NewRoot();
        try
        {
            EvidenceFixture.WriteOwnership(root);
            EvidenceFixture.WriteFolder(root, "AC-T-FRESH");
            File.Delete(Path.Combine(root, "AC-T-FRESH", "audit.json"));
            EvidenceFixture.Summarize(root);

            var path = Path.Combine(root, "summary.json");
            var summary = JsonNode.Parse(File.ReadAllText(path))!;
            var row = summary["rows"]!.AsArray().First(r => r!["ac"]!.GetValue<string>() == "AC-T-FRESH")!;
            row["status"] = "Pass";
            File.WriteAllText(path, summary.ToJsonString());

            var (exitCode, output) = EvidenceFixture.Validate(root);
            Assert.Equal(1, exitCode);
            Assert.Contains("the summary says Pass, the evidence says Incomplete", output, StringComparison.Ordinal);
        }
        finally
        {
            EvidenceFixture.Remove(root);
        }
    }

    [Fact]
    public void Validator_refuses_a_markdown_that_says_other_totals_than_the_evidence()
    {
        var root = EvidenceFixture.NewRoot();
        try
        {
            EvidenceFixture.WriteOwnership(root);
            EvidenceFixture.WriteFolder(root, "AC-T-WEAK");
            EvidenceFixture.Summarize(root);

            var path = Path.Combine(root, "summary.md");
            File.WriteAllText(path, File.ReadAllText(path).Replace("0 proven", "1 proven", StringComparison.Ordinal));

            var (exitCode, output) = EvidenceFixture.Validate(root);
            Assert.Equal(1, exitCode);
            Assert.Contains("summary.md does not carry the totals", output, StringComparison.Ordinal);
        }
        finally
        {
            EvidenceFixture.Remove(root);
        }
    }

    [Fact]
    public void Validator_refuses_a_total_that_counts_a_weak_pass_as_proven()
    {
        var root = EvidenceFixture.NewRoot();
        try
        {
            EvidenceFixture.WriteOwnership(root);
            EvidenceFixture.WriteFolder(root, "AC-T-WEAK");
            EvidenceFixture.Summarize(root);

            var path = Path.Combine(root, "summary.json");
            var summary = JsonNode.Parse(File.ReadAllText(path))!;
            summary["totals"]!["proven"] = 1;
            File.WriteAllText(path, summary.ToJsonString());

            var (exitCode, output) = EvidenceFixture.Validate(root);
            Assert.Equal(1, exitCode);
            Assert.Contains("Total 'proven'", output, StringComparison.Ordinal);
        }
        finally
        {
            EvidenceFixture.Remove(root);
        }
    }

    [Fact]
    public void The_code_tree_ignores_evidence_reports_and_docs_only()
    {
        var script = Path.Combine(RepoPaths.Root, "scripts", "acceptance-evidence-lib.ps1");
        var source = File.ReadAllText(script);
        Assert.Contains("(acceptance-evidence|reports|docs)/", source, StringComparison.Ordinal);
    }
}

/// <summary>One fixture folder per state, summarized once.</summary>
public sealed class EvidenceFixture : IDisposable
{
    public const string CodeTree = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";
    public const string SourceSha = "bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb";

    private static readonly string[] ContractFiles =
        ["metadata.json", "steps.md", "before.json", "after.json", "audit.json", "db-checks.json", "timing.json", "result.json"];

    public EvidenceFixture()
    {
        Root = NewRoot();
        WriteOwnership(Root);
        WriteFolder(Root, "AC-T-FRESH");
        WriteFolder(Root, "AC-T-WEAK");
        WriteFolder(Root, "AC-T-OLD-TREE", codeTree: new string('9', 64));
        WriteFolder(Root, "AC-T-OLD-IMAGE", images: new Dictionary<string, string> { ["hr-core-web"] = new('d', 40) });
        WriteFolder(Root, "AC-T-DIRTY-IMAGE", images: new Dictionary<string, string> { ["hr-core-web"] = SourceSha + "-dirty" });
        WriteFolder(Root, "AC-T-NO-IMAGES", images: []);
        WriteFolder(Root, "AC-T-MIXED-TREE", scenarioTree: new string('9', 64));
        WriteFolder(Root, "AC-T-OLD-DATE", recordedAt: DateTime.UtcNow.AddDays(-31));
        WriteFolder(Root, "AC-T-LEGACY");
        WriteFolder(Root, "AC-T-MISSING-FILE");
        File.Delete(Path.Combine(Root, "AC-T-MISSING-FILE", "audit.json"));
        WriteFolder(Root, "AC-T-NO-RESULT");
        File.Delete(Path.Combine(Root, "AC-T-NO-RESULT", "result.json"));
        WriteFolder(Root, "AC-T-NEGATIVE-FAILED", scenarios: new Dictionary<string, string> { ["positive"] = "Pass", ["negative"] = "Fail" });
        WriteFolder(Root, "AC-T-BLOCKED", scenarios: new Dictionary<string, string> { ["only"] = "Blocked" });
        Summarize(Root);
        Summary = JsonDocument.Parse(File.ReadAllText(Path.Combine(Root, "summary.json")));
    }

    public string Root { get; }

    public JsonDocument Summary { get; }

    public JsonElement Row(string ac) =>
        Summary.RootElement.GetProperty("rows").EnumerateArray().First(r => r.GetProperty("ac").GetString() == ac);

    public (int ExitCode, string Output) Validate(string extra = "") => Validate(Root, extra);

    public static string NewRoot()
    {
        var root = Path.Combine(Path.GetTempPath(), "hr-acceptance-evidence-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        return root;
    }

    public static void Remove(string root)
    {
        if (Directory.Exists(root))
            Directory.Delete(root, recursive: true);
        File.Delete(OwnershipPath(root));
    }

    public static void WriteOwnership(string root)
    {
        var acs = new JsonObject();
        foreach (var number in Enumerable.Range(1, 37))
            acs[$"AC-{number:D2}"] = Owner(true, false);
        foreach (var ac in new[]
                 {
                     "AC-T-FRESH", "AC-T-OLD-TREE", "AC-T-OLD-IMAGE", "AC-T-DIRTY-IMAGE", "AC-T-NO-IMAGES", "AC-T-MIXED-TREE",
                     "AC-T-OLD-DATE", "AC-T-NO-FOLDER", "AC-T-MISSING-FILE", "AC-T-NO-RESULT", "AC-T-NEGATIVE-FAILED", "AC-T-BLOCKED"
                 })
            acs[ac] = Owner(true, false);
        acs["AC-T-WEAK"] = Owner(false, false);
        acs["AC-T-LEGACY"] = Owner(false, true);
        File.WriteAllText(OwnershipPath(root), new JsonObject { ["acs"] = acs }.ToJsonString());
    }

    public static void WriteFolder(
        string root,
        string ac,
        string codeTree = CodeTree,
        Dictionary<string, string>? images = null,
        string? scenarioTree = null,
        DateTime? recordedAt = null,
        Dictionary<string, string>? scenarios = null,
        string? ciRunId = null)
    {
        var folder = Path.Combine(root, ac);
        Directory.CreateDirectory(folder);
        foreach (var file in ContractFiles)
            File.WriteAllText(Path.Combine(folder, file), "{}");

        var at = (recordedAt ?? DateTime.UtcNow).ToString("o", CultureInfo.InvariantCulture);
        var revisions = new JsonObject();
        foreach (var image in images ?? new Dictionary<string, string> { ["hr-core-web"] = SourceSha, ["hr-gateway"] = SourceSha })
            revisions[image.Key] = image.Value;
        File.WriteAllText(Path.Combine(folder, "metadata.json"), new JsonObject
        {
            ["capturedAtUtc"] = at,
            ["profile"] = "lab",
            ["sourceSha"] = SourceSha,
            ["codeTree"] = codeTree,
            ["imageRevisions"] = revisions,
            ["source"] = ciRunId is null ? "local" : "ci",
            ["ciRunId"] = ciRunId
        }.ToJsonString());

        var map = new JsonObject();
        foreach (var scenario in scenarios ?? new Dictionary<string, string> { ["only"] = "Pass" })
        {
            map[scenario.Key] = new JsonObject
            {
                ["status"] = scenario.Value,
                ["recordedAtUtc"] = at,
                ["codeTree"] = scenarioTree ?? codeTree
            };
        }

        File.WriteAllText(Path.Combine(folder, "result.json"), new JsonObject
        {
            ["scenarios"] = map,
            ["status"] = EvidenceRecorder.AggregateStatus((scenarios ?? new Dictionary<string, string> { ["only"] = "Pass" }).Values),
            ["recordedAtUtc"] = at
        }.ToJsonString());
    }

    /// <summary>
    /// Runs the script as a run of that CI id, or as a local run: the runner's own variables never leak in. PLAN-68: a CI run is a pull
    /// request's unless the event, the ref and the inputs say otherwise.
    /// </summary>
    public static void Summarize(
        string root, string? ciRunId = null, string ciEvent = "pull_request", string ciRef = "refs/pull/1/merge",
        string? classes = null, string? simulateMissing = null)
    {
        var values = new Dictionary<string, string?>
        {
            ["GITHUB_RUN_ID"] = ciRunId,
            ["GITHUB_EVENT_NAME"] = ciRunId is null ? null : ciEvent,
            ["GITHUB_REF"] = ciRunId is null ? null : ciRef,
            ["ACCEPTANCE_CLASSES"] = classes,
            ["ACCEPTANCE_SIMULATE_MISSING"] = simulateMissing
        };
        var saved = values.Keys.ToDictionary(k => k, Environment.GetEnvironmentVariable);
        foreach (var (name, value) in values)
            Environment.SetEnvironmentVariable(name, value);
        try
        {
            var script = Path.Combine(RepoPaths.Root, "scripts", "acceptance-evidence-summarize.ps1");
            var (exitCode, stdout, stderr) = RepoScriptRunner.RunScript(
                script, $"-EvidenceDir \"{root}\" -Ownership \"{OwnershipPath(root)}\" -CodeTree {CodeTree}");
            Assert.True(exitCode == 0, stdout + stderr);
        }
        finally
        {
            foreach (var (name, value) in saved)
                Environment.SetEnvironmentVariable(name, value);
        }
    }

    public static (int ExitCode, string Output) Validate(string root, string extra = "", string codeTree = CodeTree)
    {
        var script = Path.Combine(RepoPaths.Root, "scripts", "acceptance-baseline-validate.ps1");
        var (exitCode, stdout, stderr) = RepoScriptRunner.RunScript(
            script, $"-EvidenceDir \"{root}\" -Ownership \"{OwnershipPath(root)}\" -CodeTree {codeTree} {extra}");
        return (exitCode, stdout + stderr);
    }

    public void Dispose()
    {
        Summary.Dispose();
        Remove(Root);
    }

    private static string OwnershipPath(string root) => Path.Combine(root, "..", Path.GetFileName(root) + "-ownership.json");

    private static JsonObject Owner(bool proves, bool legacy) => new()
    {
        ["ownerPlan"] = "PLAN-41",
        ["provesClaim"] = proves,
        ["reason"] = "fixture",
        ["legacyContractOnly"] = legacy
    };
}
