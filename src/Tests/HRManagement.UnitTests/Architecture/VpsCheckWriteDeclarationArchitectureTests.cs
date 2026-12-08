using HRManagement.TestSupport;

namespace HRManagement.UnitTests.Architecture;

/// <summary>
/// PLAN-68 (§6, D-68-6, P-9, AC-V1T-68h): every server check that writes on the demo server declares what it writes and where
/// (<c>[VpsWrites(kind, scope, tables)]</c>), and writes SQL into no table it did not declare. Read from the server-check files.
/// </summary>
public class VpsCheckWriteDeclarationArchitectureTests
{
    private const string PlantedPath = "testdata/qa/false-evidence/VpsUndeclaredWriteSample.cs.txt";

    [Fact]
    public void Every_server_check_that_writes_declares_it()
    {
        var files = VpsWriteDeclarationGuard.ServerCheckFiles(RepoPaths.Root).ToList();
        Assert.True(files.Count >= 29, $"only {files.Count} server-check files found");
        var checks = files.SelectMany(f => VpsWriteDeclarationGuard.Checks(Rel(f), global::System.IO.File.ReadAllText(f))).ToList();
        Assert.True(checks.Count >= 114, $"only {checks.Count} server checks found");

        var problems = files.SelectMany(f => VpsWriteDeclarationGuard.Problems(Rel(f), global::System.IO.File.ReadAllText(f))).ToList();
        Assert.True(problems.Count == 0, "A server check writes on the demo server without declaring it:\n" + string.Join('\n', problems));
    }

    [Fact]
    public void The_guard_is_red_on_a_planted_check_that_writes_undeclared()
    {
        var planted = global::System.IO.File.ReadAllText(Path.Combine(RepoPaths.Root, PlantedPath));
        var problems = VpsWriteDeclarationGuard.Problems("AcPlantedVpsChecks.cs", planted);

        Assert.Equal(2, problems.Count);
        Assert.Contains(problems, p => p.Contains("AC_PLANTED_vps_posts_and_declares_nothing writes (PostFormAsync)", StringComparison.Ordinal));
        Assert.Contains(problems, p => p.Contains("AC_PLANTED_vps_writes_a_table_it_did_not_declare writes the table IssuedCards", StringComparison.Ordinal));
        // The honest ones of the sample: a GET-only check and a rolled-back statement are not writes.
        Assert.DoesNotContain(problems, p => p.Contains("AC_PLANTED_vps_reads_only", StringComparison.Ordinal));
    }

    private static string Rel(string path) => Path.GetRelativePath(RepoPaths.Root, path).Replace('\\', '/');
}
