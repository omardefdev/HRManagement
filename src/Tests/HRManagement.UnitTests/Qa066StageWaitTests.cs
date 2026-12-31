using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using HRManagement.TestSupport;

namespace HRManagement.UnitTests;

/// <summary>
/// PLAN-66, PR #89: a stage that reads what another job of the run leaves waits by its own limit, not by a count of looks. The functions
/// of acceptance-job.ps1 run here as they are, taken out of the script, on a clock and a GitHub of the test: a call of gh takes half a
/// second, as it did there, a sleep moves the clock, and an artifact or the end of a job shows once its second has passed.
/// </summary>
public sealed class Qa066StageWaitTests : IDisposable
{
    private const int Minute = 60;
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "qa066-wait-" + Guid.NewGuid().ToString("N"));

    public Qa066StageWaitTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        if (Directory.Exists(_dir))
            Directory.Delete(_dir, recursive: true);
    }

    private static string RepoFile(params string[] parts) =>
        System.IO.File.ReadAllText(Path.Combine([RepoPaths.Root, .. parts])).Replace("\r\n", "\n");

    private sealed record Run(string[] Failures, string[] Downloads, string Error, int Seconds, int Sleeps, string Output);

    /// <param name="call">The call under test.</param>
    /// <param name="artifacts">The second after which each artifact is there; -1: from the start.</param>
    /// <param name="ended">The second after which each job is over.</param>
    /// <param name="limit">stage_timeout of the waiting stage, as ci.yml hands it over.</param>
    /// <param name="unanswered">The calls of gh, from 1, that GitHub does not answer.</param>
    private Run Wait(string call, Dictionary<string, int> artifacts, Dictionary<string, int> ended, string limit = "150", params int[] unanswered)
    {
        static string Table(Dictionary<string, int> values) =>
            "@{" + string.Join("; ", values.Select(v => $"'{v.Key}' = {v.Value.ToString(CultureInfo.InvariantCulture)}")) + "}";
        var report = Path.Combine(_dir, "report.json");
        var wrapper = Path.Combine(_dir, "wait.ps1");
        System.IO.File.WriteAllText(wrapper, $$"""
            param([string]$RepoRoot)
            $ErrorActionPreference = "Stop"
            $env:GITHUB_REPOSITORY = "owner/repo"
            $env:GITHUB_RUN_ID = "1"
            $env:ACCEPTANCE_STAGE_TIMEOUT_MINUTES = "{{limit}}"
            # Names of their own: a function called from the script sees the script's variables.
            $script:runArtifacts = {{Table(artifacts)}}
            $script:runEnded = {{Table(ended)}}
            $unanswered = @({{string.Join(",", unanswered)}})
            $startedUtc = New-Object System.DateTime(2026, 12, 29, 2, 0, 0, [System.DateTimeKind]::Utc)
            $script:now = $startedUtc
            $script:calls = 0
            $script:sleeps = 0
            $script:downloads = @()
            function Get-Date { return $script:now }
            function Start-Sleep { param([int]$Seconds) $script:sleeps++; $script:now = $script:now.AddSeconds($Seconds) }
            function gh {
                $script:calls++
                $second = ($script:now - $startedUtc).TotalSeconds
                $script:now = $script:now.AddMilliseconds(500)
                $global:LASTEXITCODE = 0
                if ($script:calls -in $unanswered) { $global:LASTEXITCODE = 1; return }
                if ($args[0] -eq "run") { $script:downloads += [string]$args[[array]::IndexOf($args, "--name") + 1]; return }
                $table = if ([string]$args[1] -like "*/artifacts*") { $script:runArtifacts } else { $script:runEnded }
                $table.Keys | Where-Object { $table[$_] -lt $second }
            }
            function Measure-Step { param([string]$Name, [scriptblock]$Body) & $Body }

            . (Join-Path $RepoRoot "scripts/ci/acceptance-stage-lib.ps1")
            $job = [System.Management.Automation.Language.Parser]::ParseFile((Join-Path $RepoRoot "scripts/ci/acceptance-job.ps1"), [ref]$null, [ref]$null)
            foreach ($name in @("Get-StageResults", "Get-CiJobResults")) {
                $function = $job.Find({ param($node) $node -is [System.Management.Automation.Language.FunctionDefinitionAst] -and $node.Name -eq $name }, $true)
                . ([scriptblock]::Create($function.Extent.Text))
            }
            $inCi = $true
            $stagesDir = Join-Path $PSScriptRoot "stages"
            $jobFailures = New-Object System.Collections.Generic.List[string]
            $failure = ""
            try { {{call}} } catch { $failure = $_.Exception.Message }
            $report = [ordered]@{
                failures = @($jobFailures.ToArray())
                downloads = @($script:downloads)
                error = $failure
                seconds = [int]($script:now - $startedUtc).TotalSeconds
                sleeps = $script:sleeps
            }
            [System.IO.File]::WriteAllText('{{report}}', (ConvertTo-Json $report))
            exit 0
            """);
        var (exit, stdout, stderr) = RepoScriptRunner.RunScript(wrapper);
        Assert.True(exit == 0, stdout + stderr);
        using var json = JsonDocument.Parse(System.IO.File.ReadAllText(report));
        var root = json.RootElement;
        return new Run(
            root.GetProperty("failures").EnumerateArray().Select(f => f.GetString()!).ToArray(),
            root.GetProperty("downloads").EnumerateArray().Select(d => d.GetString()!).ToArray(),
            root.GetProperty("error").GetString()!,
            root.GetProperty("seconds").GetInt32(),
            root.GetProperty("sleeps").GetInt32(),
            stdout);
    }

    /// <summary>PR #89, run 52429045034: lab-main ended at minute 25, prodlike's folder came at minute 88, and the wait had just ended.</summary>
    [Fact]
    public void A_stage_that_takes_longer_than_an_hour_is_waited_for()
    {
        var run = Wait("Get-StageResults -Names @('lab-main', 'prodlike')",
            new() { ["acceptance-stage-lab-main"] = 25 * Minute, ["acceptance-stage-prodlike"] = 88 * Minute },
            new() { ["Acceptance stage (lab-main)"] = 25 * Minute + 5, ["Acceptance stage (prodlike)"] = 88 * Minute + 5 });
        Assert.Empty(run.Failures);
        Assert.Equal(["acceptance-stage-lab-main", "acceptance-stage-prodlike"], run.Downloads);
        Assert.InRange(run.Seconds, 88 * Minute, 89 * Minute);
    }

    [Theory]
    [InlineData("150", 145)]
    [InlineData("200", 195)]
    public void The_limit_of_the_waiting_stage_ends_the_wait_once_for_all_the_names(string limit, int minute)
    {
        var run = Wait("Get-StageResults -Names @('lab-main', 'prodlike')", [], [], limit);
        Assert.Equal(
            ["Stage lab-main was still running when this stage had to stop waiting for it.", "Stage prodlike was still running when this stage had to stop waiting for it."],
            run.Failures);
        Assert.InRange(run.Seconds, minute * Minute, (minute + 1) * Minute);
    }

    [Fact]
    public void A_stage_that_ended_without_a_result_stops_the_wait()
    {
        var run = Wait("Get-StageResults -Names @('prodlike')", [], new() { ["Acceptance stage (prodlike)"] = 30 * Minute });
        Assert.Equal(["Stage prodlike left no result."], run.Failures);
        Assert.InRange(run.Seconds, 30 * Minute, 31 * Minute);
    }

    /// <summary>The first look is at second 0 and the jobs are read half a second later: the folder and the end of the job came in between.</summary>
    [Fact]
    public void An_upload_that_lands_between_the_two_looks_is_not_missed()
    {
        var run = Wait("Get-StageResults -Names @('prodlike')",
            new() { ["acceptance-stage-prodlike"] = 0 }, new() { ["Acceptance stage (prodlike)"] = 0 });
        Assert.Empty(run.Failures);
        Assert.Equal(["acceptance-stage-prodlike"], run.Downloads);
        Assert.Equal(0, run.Sleeps);
    }

    [Fact]
    public void A_last_look_that_GitHub_did_not_answer_does_not_end_the_wait()
    {
        var run = Wait("Get-StageResults -Names @('prodlike')",
            new() { ["acceptance-stage-prodlike"] = 0 }, new() { ["Acceptance stage (prodlike)"] = 0 }, "150", 3);
        Assert.Empty(run.Failures);
        Assert.Equal(["acceptance-stage-prodlike"], run.Downloads);
        Assert.Equal(1, run.Sleeps);
    }

    /// <summary>The merge runs after every stage job, in a job without a stage's limit, and its own script names what is missing.</summary>
    [Fact]
    public void The_merge_looks_once_and_does_not_wait()
    {
        var run = Wait("Get-StageResults -Names @('lab-main', 'prodlike') -NoWait -Optional",
            new() { ["acceptance-stage-prodlike"] = -1 }, [], limit: "");
        Assert.Equal("", run.Error);
        Assert.Empty(run.Failures);
        Assert.Equal(["acceptance-stage-prodlike"], run.Downloads);
        Assert.Equal(0, run.Sleeps);
    }

    [Fact]
    public void A_wait_without_the_limit_of_its_stage_fails_at_once()
    {
        var run = Wait("Get-StageResults -Names @('prodlike')", [], [], limit: "");
        Assert.Contains("ACCEPTANCE_STAGE_TIMEOUT_MINUTES", run.Error, StringComparison.Ordinal);
        Assert.Equal(0, run.Sleeps);
    }

    /// <summary>AC-QA-34 needs time after the wait: the wait for the CI job keeps 20 minutes of meta's limit.</summary>
    [Fact]
    public void The_wait_for_the_CI_job_follows_the_same_rule()
    {
        var late = Wait("Get-CiJobResults", [], [], "85");
        Assert.Contains("The CI job was still running", late.Output, StringComparison.Ordinal);
        Assert.InRange(late.Seconds, 65 * Minute, 66 * Minute);

        var ended = Wait("Get-CiJobResults", [], new() { ["CI"] = 10 * Minute }, "85");
        Assert.Contains("The CI job left no test-results artifact", ended.Output, StringComparison.Ordinal);
        Assert.InRange(ended.Seconds, 10 * Minute, 11 * Minute);
    }

    // ---------------------------------------------------------------- the limits of ci.yml

    [Fact]
    public void The_workflow_hands_each_stage_its_limit()
    {
        var step = RepoFile(".github", "workflows", "ci.yml").Split("- name: Run the stage\n")[1].Split("\n      - name:")[0];
        Assert.Contains("timeout-minutes: ${{ matrix.stage_timeout }}\n", step, StringComparison.Ordinal);
        Assert.Contains("ACCEPTANCE_STAGE_TIMEOUT_MINUTES: ${{ matrix.stage_timeout }}\n", step, StringComparison.Ordinal);
    }

    /// <summary>A stage that waits for others must be able to wait as long as the slowest of them may take: raise one limit, raise both.</summary>
    [Fact]
    public void A_waiting_stage_can_wait_as_long_as_each_stage_it_waits_for_may_run()
    {
        var limits = Regex.Matches(RepoFile(".github", "workflows", "ci.yml"), @"- name: ([a-z0-9-]+)\n\s+stages: [^\n]+\n\s+timeout: \d+\n\s+stage_timeout: (\d+)")
            .ToDictionary(m => m.Groups[1].Value, m => int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture));
        var wait = RepoFile("scripts", "ci", "acceptance-job.ps1").Split("function Get-StageResults {")[1].Split("\nfunction ")[0];
        var reserve = int.Parse(Regex.Match(wait, @"-ReserveMinutes (\d+)").Groups[1].Value, CultureInfo.InvariantCulture);

        using var scope = JsonDocument.Parse(RepoFile("tests", "acceptance", "ci-scope.json"));
        var waiting = scope.RootElement.GetProperty("stageJobs").EnumerateArray().Where(j => j.TryGetProperty("waitFor", out _)).ToList();
        Assert.NotEmpty(waiting);
        foreach (var job in waiting)
        {
            var name = job.GetProperty("name").GetString()!;
            Assert.All(job.GetProperty("waitFor").EnumerateArray().Select(n => n.GetString()!), other => Assert.True(
                limits[name] - reserve >= limits[other],
                $"{name} stops waiting at minute {limits[name] - reserve}, and {other} may run for {limits[other]}"));
        }
    }
}
