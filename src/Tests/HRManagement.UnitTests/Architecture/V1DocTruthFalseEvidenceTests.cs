using System.Text.RegularExpressions;
using HRManagement.TestSupport;

namespace HRManagement.UnitTests.Architecture;

/// <summary>
/// PLAN-65 (§2, G-PAY-22, AC-V1-65f): a model that nothing uses is not evidence. The unused
/// <c>SharedKernel/Payroll/ArrearsLedgerEntry.cs</c> is gone and stays gone, and <c>docs/PAY_004_ARREARS.md</c> describes the entity
/// the payroll uses and promises no settlement the code does not make.
/// </summary>
public class V1DocTruthFalseEvidenceTests
{
    private const string Doc = "docs/PAY_004_ARREARS.md";

    [Fact]
    public void The_unused_arrears_model_is_deleted_and_nothing_refers_to_it()
    {
        Assert.False(global::System.IO.File.Exists(Path.Combine(RepoPaths.Root, "src", "Shared", "HRManagement.SharedKernel", "Payroll", "ArrearsLedgerEntry.cs")));

        var offenders = Directory.EnumerateFiles(Path.Combine(RepoPaths.Root, "src"), "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                        && !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                        && Path.GetFileName(f) != nameof(V1DocTruthFalseEvidenceTests) + ".cs")
            .Where(f => Regex.IsMatch(global::System.IO.File.ReadAllText(f), @"\bHRManagement\.SharedKernel\.Payroll\b"))
            .Select(f => Path.GetRelativePath(RepoPaths.Root, f))
            .ToList();
        Assert.True(offenders.Count == 0, "HRManagement.SharedKernel.Payroll is referred to:\n" + string.Join('\n', offenders));
        Assert.True(global::System.IO.File.Exists(Path.Combine(RepoPaths.Root, "src", "Services", "Payroll", "Payroll.Domain", "Entities", "ArrearsLedgerEntry.cs")));
    }

    [Fact]
    public void The_arrears_document_points_to_the_used_entity_and_claims_no_settlement()
    {
        var text = global::System.IO.File.ReadAllText(Path.Combine(RepoPaths.Root, Doc));

        Assert.Contains("Payroll.Domain/Entities/ArrearsLedgerEntry.cs", text, StringComparison.Ordinal);
        Assert.DoesNotContain("SharedKernel/Payroll/ArrearsLedgerEntry", text, StringComparison.Ordinal);
        // The fields of the deleted model are not described as the ledger's.
        Assert.DoesNotContain("`EntitledAmount`", text, StringComparison.Ordinal);
        Assert.DoesNotContain("PartiallySettled", text, StringComparison.Ordinal);
        // No «Done» without its live evidence, and the settlement that does not exist is said to be missing, not promised.
        Assert.DoesNotMatch(@"\*\*Status:\*\*\s*Done", text);
        Assert.Contains("ArrearsSettlementService.Settle", text, StringComparison.Ordinal);
        Assert.Contains("saves nothing", text, StringComparison.Ordinal);
    }
}
