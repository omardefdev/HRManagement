using System.Text.RegularExpressions;
using HRManagement.TestSupport;

namespace HRManagement.UnitTests;

/// <summary>
/// PLAN-82 (P-13): <c>Employee.NationalId</c> holds protected text, so a comparison with a number never finds anybody: two places compared it so
/// for months, and one took the number from an address. HR.Core finds an employee by <c>NationalIdHash</c>.
/// </summary>
public sealed partial class Ops082NumberInClearTests
{
    /// <summary>Applications of the recruitment keep their number in a column of their own, with its own rule and its own readers.</summary>
    private static readonly string[] ApplicationsOnly =
    [
        "PublicCareersController.cs",
        "RecruitmentApplicationIntakeService.cs",
        "CandidateOtpService.cs",
        "UnifiedIntakeService.cs",
    ];

    [Fact]
    public void No_query_of_HR_Core_compares_an_employees_number_in_clear()
    {
        var root = Path.Combine(RepoPaths.Root, "src", "Services", "HRCore");
        var found = Directory.EnumerateFiles(root, "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}") && !f.Contains("Migrations"))
            .Where(f => !ApplicationsOnly.Contains(Path.GetFileName(f)))
            .SelectMany(f => System.IO.File.ReadLines(f).Select((line, index) => (File: Path.GetFileName(f), Line: index + 1, Text: line)))
            .Where(l => Compared().IsMatch(l.Text))
            .Select(l => $"{l.File}:{l.Line}");

        Assert.Empty(found);
    }

    [Theory]
    [InlineData("db.Employees.AnyAsync(e => e.NationalId == \"x\", ct)", true)]
    [InlineData("db.Employees.Where(e => numbers.Contains(e.NationalId))", true)]
    [InlineData("db.Employees.Where(e => e.NationalId.StartsWith(term))", true)]
    [InlineData("db.Employees.Where(e => e.NationalIdHash == hash)", false)]
    [InlineData("NationalId = vm.NationalId,", false)]
    public void The_guard_sees_a_comparison(string line, bool compared) => Assert.Equal(compared, Compared().IsMatch(line));

    [GeneratedRegex(@"\.NationalId!?\s*(==|!=)|(==|!=)\s*\w+\.NationalId\b(?!Hash)|\.Contains\(\w+\.NationalId!?\)|\.NationalId!?\.(StartsWith|Contains|EndsWith|Equals)\(")]
    private static partial Regex Compared();
}
