using System.Text.Json;
using HRManagement.TestSupport;

namespace HRManagement.UnitTests.Architecture;

/// <summary>
/// PLAN-65 (§4, D-V1-1, D-V1-2, D-V1-5, AC-V1-65e): <c>scripts/v1-doc-truth-validate.ps1</c> holds the documents to the evidence. On the
/// planted documents of <c>testdata/qa/doc-truth/</c>: a «Done» card without its three lines and a UAT pack claiming «ReadyForSign-off»
/// without a signature fail it (exit 1); a «Done» card with its live evidence, its CI run and its signature, a «Blocked» card with its
/// reason and a «Template» pack pass. The repository's own scope passes, and the scope only grows.
/// </summary>
public class V1DocTruthValidatorTests
{
    private const string Script = "scripts/v1-doc-truth-validate.ps1";
    private const string Fixtures = "testdata/qa/doc-truth";

    /// <summary>The first content of docs/qa/v1-card-scope.json (PLAN-65): it may grow, never shrink.</summary>
    private static readonly string[] FirstCards = ["QA-002", "QA-003", "QA-004", "FUN-001", "FUN-002", "FUN-003", "FUN-004", "FUN-005", "FUN-006", "WF-001", "WF-002", "IAM-001", "IAM-002", "IAM-003", "IAM-004", "PROD-001", "PAY-001", "PAY-003", "PAY-004", "FRD-001", "SYR-005", "SYR-006", "DOM-001", "INT-001", "INT-003", "DEP-001", "SEC-001", "SEC-004", "OPS-001", "OPS-002", "OPS-003", "OPS-004", "OPS-005", "OBS-001", "OBS-002", "NFR-001", "NFR-002"];

    private static readonly string[] FirstDocuments =
    [
        "docs/FUN_001_VERIFICATION.md",
        "docs/FUN_002_VERIFICATION.md",
        "docs/FUN_003_VERIFICATION.md",
        "docs/FUN_004_VERIFICATION.md",
        "docs/FUN_005_VERIFICATION.md",
        "docs/FUN_006_VERIFICATION.md",
        "docs/QA_COVERAGE_VERIFICATION.md",
        "docs/QA_E2E_VERIFICATION.md",
        "docs/completion-backlog/05-TRACEABILITY.md",
        "docs/WF_002_WORK_INBOX.md",
        "docs/PROD_001_VERIFICATION.md",
        "docs/PROD_001_ROLLBACK.md",
        "docs/PROD_001_FOUR_EYES_PUBLISH.md",
        "docs/FUN_005_JOURNEY_MATRIX.md",
        "docs/POLICY_DOMAIN_REGISTRY.md",
        "docs/POLICY_ENGINE_UAT.md",
        "docs/THESIS_GRADUATION_CURRENT.md",
        "docs/SERVICE_TRUST_INVENTORY.md",
        "docs/HIRE_RBAC_MATRIX.md",
        "docs/PAY_001_APPROVAL_BYPASS.md",
        "docs/PAYROLL_RUN_RESUME.md",
        "docs/PAY_004_ARREARS.md",
        "docs/FRD_001_FRAUD.md",
        "docs/acceptance-plans/PLAN-10-payroll-money.md",
        "docs/FUN_002_JOURNEY_MATRIX.md",
        "docs/RELEASE_READINESS_STAGING.md",
        "docs/NETWORK_MATRIX.md",
        "docs/THESIS_CAPABILITY_TRUTH_REGISTER_CURRENT.md",
        "docs/ARC_001_UAT_PACK.md",
        "docs/ARC_002_UAT_PACK.md",
        "docs/EXT_001_UAT_PACK.md",
        "docs/EXT_002_UAT_PACK.md",
        "docs/EXT_003_UAT_PACK.md",
        "docs/EXT_004_UAT_PACK.md",
        "docs/EXT_005_UAT_PACK.md",
        "docs/EXT_006_UAT_PACK.md",
        "docs/EXT_007_UAT_PACK.md",
        "docs/FUN_001_UAT_PACK.md",
        "docs/FUN_002_UAT_PACK.md",
        "docs/FUN_003_UAT_PACK.md",
        "docs/FUN_004_UAT_PACK.md",
        "docs/FUN_005_UAT_PACK.md",
        "docs/FUN_006_UAT_PACK.md",
        "docs/MIG_001_UAT_PACK.md",
        "docs/MIG_002_UAT_PACK.md",
        "docs/MIG_003_UAT_PACK.md",
        "docs/MIG_004_UAT_PACK.md",
        "docs/MIG_005_UAT_PACK.md",
        "docs/MIG_006_UAT_PACK.md",
        "docs/MIG_007_UAT_PACK.md",
        "docs/PROD_001_UAT_PACK.md",
        "docs/PROD_002_UAT_PACK.md",
        "docs/PROD_003_UAT_PACK.md",
        "docs/PROD_004_UAT_PACK.md",
        "docs/PROD_005_UAT_PACK.md",
        "docs/PROD_006_UAT_PACK.md",
        "docs/PROD_007_UAT_PACK.md",
        "docs/REL_001_UAT_PACK.md",
        "docs/REL_002_UAT_PACK.md",
        "docs/REL_003_UAT_PACK.md",
        "docs/SOV_001_UAT_PACK.md",
        "docs/SOV_002_UAT_PACK.md",
        "docs/SOV_003_UAT_PACK.md",
        "docs/SOV_004_UAT_PACK.md",
        "docs/SOV_005_UAT_PACK.md",
        "docs/SOV_006_UAT_PACK.md",
        "docs/SOV_007_UAT_PACK.md",
        "docs/STR_001_UAT_PACK.md",
        "docs/STR_002_UAT_PACK.md",
        "docs/STR_003_UAT_PACK.md",
        "docs/STR_004_UAT_PACK.md",
        "docs/STR_005_UAT_PACK.md",
        "docs/STR_006_UAT_PACK.md",
        "docs/STR_007_UAT_PACK.md"
    ];

    private static (int Exit, string Output) Run(string arguments)
    {
        var (exit, stdout, stderr) = RepoScriptRunner.RunScript(Path.Combine(RepoPaths.Root, Script), arguments);
        return (exit, stdout + stderr);
    }

    [Fact]
    public void A_done_card_without_its_lines_and_an_unsigned_pack_fail()
    {
        var (exit, output) = Run($"-Scope {Fixtures}/scope-fail.json -DocsDir {Fixtures}/fail/docs -EvidenceDir {Fixtures}/evidence -SkipRunLookup -SkipHistory");

        Assert.Equal(1, exit);
        Assert.Contains("ZZ-001", output, StringComparison.Ordinal);
        Assert.Contains("no live evidence line", output, StringComparison.Ordinal);
        Assert.Contains("no signature line", output, StringComparison.Ordinal);
        Assert.Contains("unsigned signature table", output, StringComparison.Ordinal);
        Assert.Contains("claims ReadyForSign-off without a signature", output, StringComparison.Ordinal);
        // A Done card whose folder failed, and a signature with no name and role.
        Assert.Contains("ZZ-004", output, StringComparison.Ordinal);
        Assert.Contains("AC-FIXTURE-FAIL: not Pass (Fail)", output, StringComparison.Ordinal);
        Assert.Contains("the signature names no person, role and date", output, StringComparison.Ordinal);
        // A Done card whose evidence is not one of its ACs, and a run line that is not the run that recorded the folder.
        Assert.Contains("not one of the card's ACs (AC-OTHER)", output, StringComparison.Ordinal);
        Assert.Contains("CI run 999999999999: the evidence was recorded by run 123456789012", output, StringComparison.Ordinal);
        // A claim in a list item and in a table row.
        Assert.Contains("FIXTURE_CLAIMS.md:3: claims ReadyForSign-off", output, StringComparison.Ordinal);
        Assert.Contains("FIXTURE_CLAIMS.md:7: claims ReadyForSign-off", output, StringComparison.Ordinal);
    }

    [Fact]
    public void A_done_cards_evidence_must_come_from_mains_history()
    {
        // The pass set with the history check on: the fixture folder's commit (zeros) is in no history.
        var (exit, output) = Run($"-Scope {Fixtures}/scope-pass.json -DocsDir {Fixtures}/pass/docs -EvidenceDir {Fixtures}/evidence -SkipRunLookup");

        Assert.Equal(1, exit);
        Assert.Contains("commit 0000000000000000000000000000000000000000 is not in the history of", output, StringComparison.Ordinal);
    }

    [Fact]
    public void A_done_card_with_its_three_lines_a_blocked_card_with_its_reason_and_a_template_pack_pass()
    {
        var (exit, output) = Run($"-Scope {Fixtures}/scope-pass.json -DocsDir {Fixtures}/pass/docs -EvidenceDir {Fixtures}/evidence -SkipRunLookup -SkipHistory");

        Assert.True(exit == 0, output);
        Assert.Contains("v1-doc-truth-validate: PASS", output, StringComparison.Ordinal);
    }

    [Fact]
    public void The_repository_scope_passes()
    {
        var (exit, output) = Run("-SkipRunLookup");

        Assert.True(exit == 0, output);
    }

    [Fact]
    public void The_scope_only_grows()
    {
        using var scope = JsonDocument.Parse(global::System.IO.File.ReadAllText(Path.Combine(RepoPaths.Root, "docs", "qa", "v1-card-scope.json")));
        var cards = scope.RootElement.GetProperty("cards").EnumerateArray().Select(c => c.GetProperty("id").GetString()!).ToHashSet(StringComparer.Ordinal);
        var documents = scope.RootElement.GetProperty("documents").EnumerateArray().Select(d => d.GetProperty("path").GetString()!).ToHashSet(StringComparer.Ordinal);

        Assert.All(FirstCards, c => Assert.Contains(c, cards));
        Assert.All(FirstDocuments, d => Assert.Contains(d, documents));
        Assert.All(documents, d => Assert.True(global::System.IO.File.Exists(Path.Combine(RepoPaths.Root, d)), $"{d} is missing"));
    }
}
