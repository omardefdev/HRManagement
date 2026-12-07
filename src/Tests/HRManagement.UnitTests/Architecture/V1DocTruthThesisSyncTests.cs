using System.Text;
using System.Text.Json;
using HRManagement.TestSupport;

namespace HRManagement.UnitTests.Architecture;

/// <summary>
/// PLAN-65 (§4 rule 3, AC-V1-65g): <c>scripts/sync-thesis-capability-verification.ps1</c> writes a capability's row only from a fresh
/// Pass that proves its claim, as PLAN-41's summary computes it. Planted evidence in a temporary folder: a fresh proving Pass writes its
/// capability; a Stale folder, a Pass that does not prove its claim and a Fail write nothing; an AC that never ran does not block.
/// </summary>
public class V1DocTruthThesisSyncTests : IDisposable
{
    private const string Tree = "1111111111111111111111111111111111111111111111111111111111111111";
    private const string Sha = "2222222222222222222222222222222222222222";
    private static readonly string NotVerified = "منفذ ولم يكتمل التحقق";
    private static readonly string Verified = "منفذ ومتحقق";

    private readonly string _root = Path.Combine(Path.GetTempPath(), "v1-thesis-sync-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_root))
            Directory.Delete(_root, recursive: true);
    }

    [Fact]
    public void Only_a_fresh_pass_that_proves_its_claim_writes_a_capability()
    {
        var evidence = Path.Combine(_root, "evidence");
        Folder(evidence, "AC-01", "Pass", Tree);          // CAP-TEN-01: fresh, proves -> written
        Folder(evidence, "AC-26", "Pass", "stale-tree");  // CAP-PRV-01: Stale -> not written
        Folder(evidence, "AC-09", "Pass", Tree);          // CAP-POL-02: a Pass that does not prove its claim -> not written
        Folder(evidence, "AC-28", "Fail", Tree);          // CAP-FILE-01: Fail -> not written
        Folder(evidence, "AC-13", "Pass", Tree);          // CAP-COD-01: fresh, proves -> written
        Folder(evidence, "AC-21", "Pass", Tree);          // CAP-PAY-01 with AC-23 Stale -> not written (every AC with evidence counts)
        Folder(evidence, "AC-23", "Pass", "stale-tree");

        var ownership = Path.Combine(_root, "ownership.json");
        var acs = new Dictionary<string, object>();
        for (var n = 1; n <= 37; n++)
            acs[$"AC-{n:D2}"] = new { ownerPlan = "PLAN-65", provesClaim = n != 9, legacyContractOnly = false, reason = "fixture" };
        global::System.IO.File.WriteAllText(ownership, JsonSerializer.Serialize(new { card = "fixture", description = "fixture", acs }));

        var register = Path.Combine(_root, "register.md");
        var caps = new[] { "CAP-TEN-01", "CAP-PRV-01", "CAP-POL-02", "CAP-FILE-01", "CAP-COD-01", "CAP-PAY-01" };
        global::System.IO.File.WriteAllText(register, "| Id | Name | State |\n|---|---|---|\n" + string.Concat(caps.Select(c => $"| {c} | x | {NotVerified} |\n")),
            new UTF8Encoding(false));
        var report = Path.Combine(_root, "report.json");

        var (exit, stdout, stderr) = RepoScriptRunner.RunScript(
            Path.Combine(RepoPaths.Root, "scripts", "sync-thesis-capability-verification.ps1"),
            $"-EvidenceDir \"{evidence}\" -Ownership \"{ownership}\" -RegisterPath \"{register}\" -CodeTree {Tree} -ReportPath \"{report}\" -Apply");
        Assert.True(exit == 0, stdout + stderr);

        var written = global::System.IO.File.ReadAllText(register).Split('\n').Where(l => l.Contains(Verified, StringComparison.Ordinal)).Select(l => l.Split('|')[1].Trim()).ToList();
        Assert.Equal(["CAP-TEN-01", "CAP-COD-01"], written);
        using var doc = JsonDocument.Parse(global::System.IO.File.ReadAllText(report));
        Assert.Equal(["CAP-TEN-01", "CAP-COD-01"], doc.RootElement.GetProperty("wouldWrite").EnumerateArray().Select(w => w.GetString()!).ToArray());
    }

    [Fact]
    public void WhatIf_writes_nothing()
    {
        var evidence = Path.Combine(_root, "evidence");
        Folder(evidence, "AC-01", "Pass", Tree);
        var register = Path.Combine(_root, "register.md");
        global::System.IO.File.WriteAllText(register, $"| CAP-TEN-01 | x | {NotVerified} |\n", new UTF8Encoding(false));
        var before = global::System.IO.File.ReadAllText(register);

        var (exit, stdout, stderr) = RepoScriptRunner.RunScript(
            Path.Combine(RepoPaths.Root, "scripts", "sync-thesis-capability-verification.ps1"),
            $"-EvidenceDir \"{evidence}\" -RegisterPath \"{register}\" -CodeTree {Tree} -WhatIf");

        Assert.True(exit == 0, stdout + stderr);
        Assert.Equal(before, global::System.IO.File.ReadAllText(register));
    }

    /// <summary>A folder with the eight contract files; fresh when <paramref name="tree"/> is the run's code tree.</summary>
    private static void Folder(string evidence, string ac, string status, string tree)
    {
        var folder = Path.Combine(evidence, ac);
        Directory.CreateDirectory(folder);
        var now = DateTime.UtcNow.ToString("o");
        global::System.IO.File.WriteAllText(Path.Combine(folder, "metadata.json"), JsonSerializer.Serialize(new
        {
            scenario = ac,
            profile = "prodlike",
            sourceSha = Sha,
            codeTree = tree,
            imageRevisions = new Dictionary<string, string> { ["hr-core-web"] = Sha },
            source = "local",
            capturedAtUtc = now
        }));
        global::System.IO.File.WriteAllText(Path.Combine(folder, "result.json"), JsonSerializer.Serialize(new
        {
            status,
            scenarios = new Dictionary<string, object> { ["s"] = new { status, codeTree = tree, recordedAtUtc = now } }
        }));
        foreach (var name in new[] { "steps.md", "before.json", "after.json", "audit.json", "db-checks.json", "timing.json" })
            global::System.IO.File.WriteAllText(Path.Combine(folder, name), name.EndsWith(".md", StringComparison.Ordinal) ? "fixture" : "{}");
    }
}
