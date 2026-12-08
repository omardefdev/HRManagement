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

    [Fact]
    public void No_server_check_or_demo_tool_runs_a_command_inside_the_demo_keycloak_container()
    {
        var files = VpsWriteDeclarationGuard.ServerCheckFiles(RepoPaths.Root)
            .Concat(Directory.EnumerateFiles(Path.Combine(RepoPaths.Root, "src", "Tests", "HRManagement.AcceptanceTests", "DemoTools"), "*.cs"))
            .ToList();
        var problems = files.SelectMany(f => VpsWriteDeclarationGuard.KeycloakExecs(Rel(f), global::System.IO.File.ReadAllText(f))).ToList();
        Assert.True(problems.Count == 0, "Run kcadm through VpsKeycloakAdmin and read Keycloak's environment with docker inspect:\n" + string.Join('\n', problems));
    }

    [Fact]
    public void The_keycloak_rule_names_an_exec_into_keycloak_and_not_one_into_postgresql()
    {
        const string sample = """
            var (a, _) = Sh($"docker exec -i {kc} sh -c {Q("kcadm.sh get realms")}");
            KEYCLOAK_ADMIN=$(docker exec "$kc" printenv KEYCLOAK_ADMIN) \
            "KEYCLOAK_ADMIN=$(docker exec hrm-keycloak printenv KEYCLOAK_ADMIN) " +
            var (b, _) = Sh($"docker exec -i {pg} sh -c {Q("psql -X -h postgresql -U keycloak -d hr_core_db")}");
            var c = $"docker inspect -f '{{{{.Config.Image}}}}' {kc}";
            """;

        var found = VpsWriteDeclarationGuard.KeycloakExecs("Sample.cs", sample);

        Assert.Equal(["Sample.cs:1", "Sample.cs:2", "Sample.cs:3"], found.Select(f => f.Split(' ')[0]).ToArray());
    }

    [Fact]
    public void A_statement_split_across_lines_and_a_kcadm_write_verb_are_writes()
    {
        const string body = """
                Sql("payroll_db", "update \"EmployeePayProfiles\" " +
                    "set \"BaseSalary\" = 1 where false");
                Sh($"kc=x\n" + VpsKeycloakAdmin.Script("set-password -r hrmanagement --username someone --new-password x"));
            """;

        Assert.Equal(["EmployeePayProfiles"], VpsWriteDeclarationGuard.SqlWrites(body));
        Assert.Contains(VpsWriteDeclarationGuard.Writes(body), w => w.Contains("set-password", StringComparison.Ordinal));
    }

    private static string Rel(string path) => Path.GetRelativePath(RepoPaths.Root, path).Replace('\\', '/');
}
