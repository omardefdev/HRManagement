using System.Text.RegularExpressions;
using HRManagement.TestSupport;

namespace HRManagement.UnitTests.Architecture;

/// <summary>
/// PLAN-69 (P-9): nothing in an acceptance test or an acceptance script connects as the database administrator. Their reads go
/// through hrm_backup, their writes (a scenario's arrangement, a fixture) through the database's migrator. The test reads the
/// acceptance project and <c>scripts/acceptance-*.ps1</c> for the administrator's name (<c>hrm_ci</c>) and for <c>POSTGRES_USER</c>.
/// The server checks (<c>*Vps*.cs</c>) read the demo server through SSH as its operator and keep doing so (P-13).
/// </summary>
public class Ops069AdministratorAccessArchitectureTests
{
    private static readonly Regex Administrator = new(@"\bhrm_ci\b|POSTGRES_USER", RegexOptions.Compiled);

    public static IEnumerable<string> AdministratorUses(string relative, string text) =>
        text.Split('\n')
            .Select((line, i) => (line, i))
            .Where(l => Administrator.IsMatch(l.line))
            .Select(l => $"{relative}:{l.i + 1}: {l.line.Trim()}");

    private static bool IsServerCheck(string path) => Path.GetFileName(path).Contains("Vps", StringComparison.Ordinal);

    [Fact]
    public void No_acceptance_test_or_script_names_the_administrator()
    {
        var root = RepoPaths.Root;
        var sep = Path.DirectorySeparatorChar;
        var tests = Directory.EnumerateFiles(Path.Combine(root, "src", "Tests", "HRManagement.AcceptanceTests"), "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{sep}obj{sep}", StringComparison.Ordinal) && !f.Contains($"{sep}bin{sep}", StringComparison.Ordinal))
            .Where(f => !IsServerCheck(f));
        var scripts = Directory.EnumerateFiles(Path.Combine(root, "scripts"), "acceptance-*.ps1", SearchOption.TopDirectoryOnly);
        var found = tests.Concat(scripts)
            .SelectMany(f => AdministratorUses(Path.GetRelativePath(root, f).Replace('\\', '/'), global::System.IO.File.ReadAllText(f)))
            .ToList();
        Assert.True(found.Count == 0,
            "An acceptance test or script names the database administrator: read through hrm_backup " +
            "(AcceptanceMessagingHelper.RunAcceptancePsqlAsync), write through the database's migrator:\n" + string.Join('\n', found));
    }

    [Theory]
    [InlineData("\"psql\", \"-U\", \"hrm_ci\", \"-d\", database")]
    [InlineData("$out = psql -U $env:POSTGRES_USER -d hr_core_db")]
    public void A_planted_administrator_use_is_reported_by_file_and_line(string planted)
    {
        var found = AdministratorUses("scripts/acceptance-planted.ps1", "# header\n" + planted + "\n").ToList();
        Assert.Single(found);
        Assert.StartsWith("scripts/acceptance-planted.ps1:2:", found[0], StringComparison.Ordinal);
        Assert.Empty(AdministratorUses("scripts/acceptance-planted.ps1", "psql -U hrm_backup -d hr_core_db\n"));
    }
}
