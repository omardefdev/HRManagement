using System.Text.Json;
using System.Xml.Linq;
using HRManagement.E2E;
using HRManagement.TestSupport;

namespace HRManagement.AcceptanceTests;

/// <summary>
/// PLAN-65 (§3, AC-V1-65a/c/g): wave 1 closes on one honest run. In the group <c>final</c> of the prod-like stage, after every stage it
/// waits for (as <see cref="AcQa41AcceptanceBaselineTests"/>), it reads what this run left — its evidence folders, the test results of
/// the stages it can see, and the summary the one summarizer makes of them — and asserts:
/// <list type="bullet">
/// <item>a: every required class of the stages it sees passed, no folder of the run is Stale, Incomplete, Fail or Blocked, and each
/// folder's commit and service images are this run's (the stages it cannot see — pol49, leastpriv, meta — are the Acceptance job's
/// guard's, which reads every stage);</item>
/// <item>c: each stage the scope marks <c>repeat</c> (prodlike-v1) ran twice on one stack with the same results: the same tests passed in
/// both passes, and every scenario of the second pass's evidence has the first pass's status;</item>
/// <item>g: the thesis register's sync, asked in -WhatIf on this run's evidence, would write only capabilities whose evidence is a fresh
/// Pass that proves its claim.</item>
/// </list>
/// A local run (source local) proves the test, not the claim: the claim is the run of <c>main</c> (D-QA-20).
/// </summary>
[Trait("Plan", "65")]
[Trait("Wave", "1")]
[RequiredAcceptance]
public class AcV1Wave1ClosureTests
{
    private const string Ac = "AC-V1-65";

    private static EvidenceRecorder Start(string key, string scenario)
    {
        var recorder = new EvidenceRecorder(Ac, $"v1-{key}-{Guid.NewGuid():N}") { ScenarioKey = key };
        AcceptanceGate.RequireEnabled(recorder);
        recorder.WriteMetadata(scenario, "n/a");
        AcceptanceGate.RequireData(recorder, !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("ACCEPTANCE_EVIDENCE_DIR")),
            "يعمل هذا الصنف داخل وظيفة القبول فقط", "This class reads the folders of a run of scripts/ci/acceptance-job.ps1.");
        return recorder;
    }

    // ---------------------------------------------------------------- the run's layout

    private sealed record TestOutcome(string Class, string Test, string Outcome, string File);

    private static JsonDocument Scope() =>
        JsonDocument.Parse(File.ReadAllText(Path.Combine(RepoPaths.Root, "tests", "acceptance", "ci-scope.json")));

    /// <summary>The run's folder (evidence, TestResults) and, in a stage job, the folders of the stages it downloaded.</summary>
    private static List<string> RunFolders()
    {
        var runDir = Directory.GetParent(AcceptanceHarness.EvidenceRoot.TrimEnd('/', '\\'))!.FullName;
        var folders = new List<string> { runDir };
        var parent = Directory.GetParent(runDir);
        if (parent is not null && parent.Name == "stages")
            folders.AddRange(parent.GetDirectories().Select(d => d.FullName).Where(d => d != runDir));
        return folders;
    }

    /// <summary>The stages whose results this test can see: in a stage job, the stages the folders say they ran; in one run, those before final.</summary>
    private static HashSet<string> VisibleStages(JsonElement scope)
    {
        var runDir = RunFolders()[0];
        var parent = Directory.GetParent(runDir);
        if (parent is not null && parent.Name == "stages")
        {
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var folder in RunFolders().Skip(1))
            {
                var stageFile = Path.Combine(folder, "stage.json");
                if (!File.Exists(stageFile))
                    continue;
                using var stage = JsonDocument.Parse(File.ReadAllText(stageFile));
                foreach (var s in stage.RootElement.GetProperty("stages").EnumerateArray())
                    seen.Add(s.GetString()!);
            }
            return seen;
        }

        var order = scope.GetProperty("order").EnumerateArray().Select(e => $"{e.GetProperty("part").GetString()}:{e.GetProperty("group").GetString()}").ToList();
        return order.Take(order.IndexOf("prodLike:final")).ToHashSet(StringComparer.Ordinal);
    }

    private static List<TestOutcome> Outcomes(bool repeat)
    {
        var results = new List<TestOutcome>();
        foreach (var folder in RunFolders())
        {
            var trxDir = Path.Combine(folder, "TestResults");
            if (!Directory.Exists(trxDir))
                continue;
            foreach (var file in Directory.EnumerateFiles(trxDir, "*.trx"))
            {
                if (Path.GetFileNameWithoutExtension(file).EndsWith("-repeat", StringComparison.Ordinal) != repeat)
                    continue;
                var doc = XDocument.Load(file);
                XNamespace ns = doc.Root!.Name.Namespace;
                var classOf = doc.Descendants(ns + "UnitTest").ToDictionary(
                    u => (string)u.Attribute("id")!,
                    u => ((string)u.Element(ns + "TestMethod")!.Attribute("className")!).Split('.', '+').Last());
                results.AddRange(doc.Descendants(ns + "UnitTestResult").Select(r => new TestOutcome(
                    classOf.GetValueOrDefault((string)r.Attribute("testId")!, "?"),
                    (string)r.Attribute("testName")!,
                    (string)r.Attribute("outcome")!,
                    Path.GetFileName(file))));
            }
        }
        return results;
    }

    private static List<(string Class, string Stage)> RequiredClasses(JsonElement scope) =>
        new[] { "lab", "prodLike" }
            .SelectMany(part => scope.GetProperty(part).EnumerateArray()
                .Where(e => e.GetProperty("required").GetBoolean())
                .Select(e => (e.GetProperty("class").GetString()!, $"{part}:{e.GetProperty("group").GetString()}")))
            .ToList();

    /// <summary>The ACs of the final group itself, written in the same run as this test.</summary>
    private static readonly HashSet<string> FinalGroupAcs = new(StringComparer.Ordinal) { "AC-V1-65", "AC-QA-41" };

    private static JsonDocument Summarize()
    {
        var run = AcceptanceRunContext.Current;
        var root = AcceptanceHarness.EvidenceRoot;
        var (exit, stdout, stderr) = RepoScriptRunner.RunScript(
            Path.Combine(RepoPaths.Root, "scripts", "acceptance-evidence-summarize.ps1"), $"-EvidenceDir \"{root}\" -Head {run.SourceSha}");
        Assert.True(exit == 0, stdout + stderr);
        return JsonDocument.Parse(File.ReadAllText(Path.Combine(root, "summary.json")));
    }

    // ---------------------------------------------------------------- a

    [SkippableFact]
    public void V1_65a_every_required_class_passed_and_the_evidence_is_this_runs()
    {
        var r = Start("a", "AC-V1-65a: every required class of the stages this stage sees passed; the run's evidence is fresh, of this commit and its images");
        var run = AcceptanceRunContext.Current;
        using var scopeDoc = Scope();
        var scope = scopeDoc.RootElement;
        var visible = VisibleStages(scope);
        var outcomes = Outcomes(repeat: false);
        AcceptanceGate.RequireData(r, outcomes.Count > 0, "لا نتائج اختبارات لهذا التشغيل", "No test result of this run is visible to the final stage.");

        var required = RequiredClasses(scope).Where(c => c.Stage != "prodLike:final").ToList();
        var checkedHere = required.Where(c => visible.Contains(c.Stage)).ToList();
        var notPassed = checkedHere
            .Select(c => (c.Class, Results: outcomes.Where(o => o.Class == c.Class).ToList()))
            .Where(c => c.Results.Count == 0 || c.Results.Any(o => o.Outcome != "Passed"))
            .Select(c => c.Results.Count == 0 ? $"{c.Class}: did not run" : $"{c.Class}: {string.Join(", ", c.Results.Where(o => o.Outcome != "Passed").Select(o => $"{o.Test} {o.Outcome}"))}")
            .ToList();
        var guardOnly = required.Where(c => !visible.Contains(c.Stage)).Select(c => $"{c.Class} ({c.Stage})").ToList();

        using var summary = Summarize();
        var rows = summary.RootElement.GetProperty("rows").EnumerateArray().ToList();
        // The final group's own folders (this class's and AC-QA-41's) are being written while this test reads the run: the guard
        // judges them after the run, as every other folder.
        var bad = rows.Where(row => !FinalGroupAcs.Contains(row.GetProperty("ac").GetString() ?? ""))
            .Where(row => row.GetProperty("status").GetString() is "Stale" or "Incomplete" or "Fail" or "Blocked")
            .Select(row => $"{row.GetProperty("ac").GetString()}: {row.GetProperty("status").GetString()}").ToList();
        var shortSha = run.SourceSha is { Length: >= 12 } sha ? sha[..12] : run.SourceSha ?? "";
        var images = rows.Where(row => row.GetProperty("status").GetString() == "Pass")
            .Select(row => (Ac: row.GetProperty("ac").GetString(), Sha: row.GetProperty("sourceSha").GetString(), Images: row.GetProperty("images").GetString()))
            .Where(row => row.Sha != run.SourceSha || row.Images is null || !row.Images.EndsWith($" x {shortSha}", StringComparison.Ordinal))
            .Select(row => $"{row.Ac}: commit {row.Sha}, images {row.Images}").ToList();

        r.WriteScenarioSteps("""
            1. The required classes of ci-scope.json whose stage this stage can see (its own folder and the stage folders it downloaded, or the
               stages before final in one run): every test of each in the TestResults passed.
            2. The one summarizer on this run's evidence: no AC Stale, Incomplete, Fail or Blocked; every Pass of this run's commit, its
               images built from that commit (summary.md "N x <sha>").
            3. The required classes of the stages it cannot see (after final, or not waited for) are named: the Acceptance job's guard reads them.
            Negative: a required scenario that fails or is blocked makes the guard red and the summary names it with its owner
            (ACCEPTANCE_SIMULATE_MISSING, PLAN-41's negative, and AC-QA-41a).
            """);
        r.WriteScenarioDbChecks(new
        {
            run.Source,
            run.SourceSha,
            visible = visible.Order(StringComparer.Ordinal).ToList(),
            requiredCheckedHere = checkedHere.Count,
            notPassed,
            checkedByTheGuardOnly = guardOnly,
            totals = JsonSerializer.Deserialize<object>(summary.RootElement.GetProperty("totals").GetRawText()),
            notFresh = bad,
            notThisCommit = images
        });

        Assert.Empty(notPassed);
        Assert.Empty(bad);
        Assert.Empty(images);
        r.WriteResult("Pass");
    }

    // ---------------------------------------------------------------- c

    [SkippableFact]
    public void V1_65c_the_repeated_stages_passed_twice_on_one_stack_with_the_same_results()
    {
        var r = Start("c", "AC-V1-65c: the stages marked repeat ran twice on one stack: the same tests passed, the same scenario statuses");
        using var scopeDoc = Scope();
        var scope = scopeDoc.RootElement;
        var repeated = scope.GetProperty("stageJobs").EnumerateArray()
            .Where(j => j.TryGetProperty("repeat", out var rep) && rep.GetBoolean())
            .SelectMany(j => j.GetProperty("stages").EnumerateArray().Select(s => s.GetString()!))
            .ToHashSet(StringComparer.Ordinal);
        var visible = VisibleStages(scope);
        AcceptanceGate.RequireData(r, repeated.Overlaps(visible), "مرحلة التكرار غير مرئية لهذه المرحلة",
            $"No stage marked repeat ({string.Join(", ", repeated)}) is visible to the final stage.");

        var classes = RequiredClasses(scope).Where(c => repeated.Contains(c.Stage) && visible.Contains(c.Stage)).Select(c => c.Class).ToHashSet(StringComparer.Ordinal);
        var first = Outcomes(repeat: false).Where(o => classes.Contains(o.Class)).ToList();
        var second = Outcomes(repeat: true).Where(o => classes.Contains(o.Class)).ToList();
        var differences = first.Select(o => (o.Class, o.Test, First: o.Outcome, Second: second.FirstOrDefault(s => s.Class == o.Class && s.Test == o.Test)?.Outcome ?? "missing"))
            .Concat(second.Where(s => !first.Any(f => f.Class == s.Class && f.Test == s.Test)).Select(s => (s.Class, s.Test, First: "missing", Second: s.Outcome)))
            .Where(d => d.First != "Passed" || d.Second != "Passed")
            .Select(d => $"{d.Class}.{d.Test}: {d.First} then {d.Second}")
            .ToList();
        var missingClasses = classes.Where(c => !first.Any(o => o.Class == c) || !second.Any(o => o.Class == c)).ToList();

        // The evidence of the second pass, under repeat/<part>-<group>/ of the folder of the stage that repeated (this run's own
        // evidence in one run; a downloaded stage's acceptance-evidence/ in a stage job), against that folder's first pass of the AC.
        var compared = new List<string>();
        var evidenceDifferences = new List<string>();
        foreach (var folder in RunFolders())
        {
            var root = folder == RunFolders()[0] ? AcceptanceHarness.EvidenceRoot : Path.Combine(folder, "acceptance-evidence");
            var repeatRoot = Path.Combine(root, "repeat");
            if (!Directory.Exists(repeatRoot))
                continue;
            foreach (var resultFile in Directory.EnumerateFiles(repeatRoot, "result.json", SearchOption.AllDirectories))
            {
                var relative = Path.GetRelativePath(repeatRoot, Path.GetDirectoryName(resultFile)!).Replace('\\', '/').Split('/');
                // repeat/<part>-<group>/: only the stages marked repeat (prodLike-v1 for prodLike:v1), as for the test results.
                var dash = relative[0].IndexOf('-', StringComparison.Ordinal);
                if (dash < 0 || !repeated.Contains(relative[0][..dash] + ":" + relative[0][(dash + 1)..]))
                    continue;
                var acFolder = string.Join('/', relative.Skip(1));
                var firstFile = Path.Combine(root, acFolder, "result.json");
                compared.Add(acFolder);
                var secondStatuses = Statuses(resultFile);
                var firstStatuses = File.Exists(firstFile) ? Statuses(firstFile) : new Dictionary<string, string>();
                foreach (var (scenario, status) in secondStatuses)
                {
                    var before = firstStatuses.GetValueOrDefault(scenario, "missing");
                    if (status != "Pass" || before != status)
                        evidenceDifferences.Add($"{acFolder}/{scenario}: {before} then {status}");
                }
            }
        }

        r.WriteScenarioSteps("""
            1. stageJobs[] entries with "repeat": true (prodlike-v1): their required classes.
            2. Their TestResults: every test of the first pass (<stage>.trx) passed, and passed again in the second (<stage>-repeat.trx), run on
               the same stack without a reset (scripts/ci/acceptance-job.ps1, -Repeat).
            3. Their evidence: every scenario of repeat/<part>-<group>/<AC>/result.json is Pass, as in the first pass's <AC>/result.json.
            """);
        r.WriteScenarioDbChecks(new
        {
            repeatedStages = repeated.Order(StringComparer.Ordinal).ToList(),
            classes = classes.Order(StringComparer.Ordinal).ToList(),
            firstPassTests = first.Count,
            secondPassTests = second.Count,
            differences,
            missingClasses,
            evidenceCompared = compared,
            evidenceDifferences
        });

        Assert.NotEmpty(classes);
        Assert.Empty(missingClasses);
        Assert.Empty(differences);
        Assert.NotEmpty(compared);
        Assert.Empty(evidenceDifferences);
        r.WriteResult("Pass");
    }

    private static Dictionary<string, string> Statuses(string resultFile)
    {
        using var doc = JsonDocument.Parse(File.ReadAllText(resultFile));
        if (!doc.RootElement.TryGetProperty("scenarios", out var scenarios))
            return new Dictionary<string, string> { ["(folder)"] = doc.RootElement.GetProperty("status").GetString() ?? "" };
        return scenarios.EnumerateObject().ToDictionary(s => s.Name, s => s.Value.GetProperty("status").GetString() ?? "");
    }

    // ---------------------------------------------------------------- g

    [SkippableFact]
    public void V1_65g_the_thesis_register_would_be_written_only_from_fresh_passes_that_prove_their_claim()
    {
        var r = Start("g", "AC-V1-65g: the thesis register's sync, in -WhatIf on this run's evidence, writes only from fresh Pass evidence that proves its claim");
        var run = AcceptanceRunContext.Current;
        var root = AcceptanceHarness.EvidenceRoot;
        var report = Path.Combine(r.Folder, "thesis-sync.json");
        var (exit, stdout, stderr) = RepoScriptRunner.RunScript(
            Path.Combine(RepoPaths.Root, "scripts", "sync-thesis-capability-verification.ps1"),
            $"-EvidenceDir \"{root}\" -Head {run.SourceSha} -WhatIf -ReportPath \"{report}\"");
        Assert.True(exit == 0, stdout + stderr);

        using var summary = Summarize();
        var rows = summary.RootElement.GetProperty("rows").EnumerateArray()
            .ToDictionary(row => row.GetProperty("ac").GetString()!, row => (Status: row.GetProperty("status").GetString(), Fresh: row.GetProperty("freshness").GetString(), Proves: row.GetProperty("provesClaim").GetBoolean()));
        using var sync = JsonDocument.Parse(File.ReadAllText(report));
        var writes = sync.RootElement.GetProperty("wouldWrite").EnumerateArray().Select(w => w.GetString()!).ToList();
        var capabilities = sync.RootElement.GetProperty("capabilities").EnumerateArray()
            .ToDictionary(c => c.GetProperty("capability").GetString()!, c => c.GetProperty("acs").EnumerateArray().Select(a => a.GetProperty("ac").GetString()!).ToList());
        var unsupported = writes
            .Select(cap => (cap, acs: capabilities[cap].Where(ac => rows.TryGetValue(ac, out var row) && row.Status != "NotRun").ToList()))
            .Where(c => c.acs.Count == 0 || c.acs.Any(ac => !(rows[ac].Status == "Pass" && rows[ac].Fresh == "fresh" && rows[ac].Proves)))
            .Select(c => $"{c.cap}: {string.Join(", ", c.acs.Select(ac => $"{ac} {rows[ac].Status}/{rows[ac].Fresh}/proves={rows[ac].Proves}"))}")
            .ToList();

        r.WriteScenarioSteps("""
            1. scripts/sync-thesis-capability-verification.ps1 -WhatIf on this run's evidence (-Head = the run's commit): what -Apply would write.
            2. Each capability it would write: every AC of it that has evidence is, in the one summarizer's rows of this run, a Pass, fresh, that
               proves its claim; at least one such AC.
            Negative: V1DocTruthThesisSyncTests — a Stale folder, a Pass that does not prove its claim, a Fail: their capability is not written.
            """);
        r.WriteScenarioDbChecks(new { wouldWrite = writes, unsupported, report = "thesis-sync.json" });

        Assert.Empty(unsupported);
        r.WriteResult("Pass");
    }
}
