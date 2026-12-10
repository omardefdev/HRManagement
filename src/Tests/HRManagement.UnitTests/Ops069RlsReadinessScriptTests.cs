using System.Text.Json;
using HRManagement.TestSupport;

namespace HRManagement.UnitTests;

/// <summary>
/// PLAN-69 (P-14): the verdict of <c>scripts/ops069-rls-readiness.ps1</c> on recorded inputs (testdata/ops069/readiness). Ready only
/// with no row of an empty or unknown agency in a table under row-level security, every tenant table protected, no unnamed policy,
/// no SECURITY DEFINER function and no privileged role; the inbox's empty-agency receipts are the one named technical exception.
/// </summary>
public sealed class Ops069RlsReadinessScriptTests
{
    private static readonly string Script = Path.Combine(RepoPaths.Root, "scripts", "ops069-rls-readiness.ps1");

    [Theory]
    [InlineData("ready", 0, null)]
    [InlineData("receipts-exception", 0, null)]
    [InlineData("unknown-agency", 1, "NOT READY: unknown-agency-rows hr_core_db.Employees rows whose agency is not in hr_core_db.Tenants count=3")]
    [InlineData("empty-agency", 1, "NOT READY: empty-agency-rows hr_core_db.Employees rows with an empty agency count=2")]
    [InlineData("unprotected", 1, "NOT READY: unprotected-table payroll_db.PayrollRuns")]
    [InlineData("privileged-role", 1, "NOT READY: privileged-role payroll_app")]
    // PLAN-69 (review): tenant_isolation's predicate, a named read on a table it does not belong to, and a psql error each stop it.
    [InlineData("weak-policy", 1, "NOT READY: weak-policy payroll_db.PayrollRuns")]
    [InlineData("misplaced-policy", 1, "NOT READY: misplaced-policy payroll_db.PayrollRuns careers_public_read on a table it does not belong to")]
    [InlineData("read-error", 1, "NOT READY: read-error recorded:read-error.txt psql:<stdin>:12: ERROR:  permission denied for table Employees")]
    public void The_verdict_names_each_problem_with_its_table_and_count(string input, int expectedExit, string? expectedLine)
    {
        var outFile = Path.Combine(Path.GetTempPath(), $"ops069-readiness-{input}-{Guid.NewGuid():N}.json");
        try
        {
            var (exit, stdout, stderr) = RepoScriptRunner.RunScript(
                Script, $"-RecordedInput testdata/ops069/readiness/{input}.txt -OutFile \"{outFile}\"");
            Assert.True(exit == expectedExit, $"{input}: exit {exit}\n{stdout}\n{stderr}");
            if (expectedLine is not null)
                Assert.Contains(expectedLine, stdout, StringComparison.Ordinal);
            using var report = JsonDocument.Parse(global::System.IO.File.ReadAllText(outFile));
            Assert.Equal(expectedExit == 0, report.RootElement.GetProperty("ready").GetBoolean());
            Assert.Equal(2, report.RootElement.GetProperty("agencies").GetArrayLength());
        }
        finally
        {
            if (global::System.IO.File.Exists(outFile))
                global::System.IO.File.Delete(outFile);
        }
    }

    [Fact]
    public void The_inbox_receipts_with_an_empty_agency_are_counted_and_never_a_stop()
    {
        var (exit, stdout, _) = RepoScriptRunner.RunScript(Script, "-RecordedInput testdata/ops069/readiness/receipts-exception.txt");
        Assert.Equal(0, exit);
        Assert.Contains("TECHNICAL EXCEPTION: payroll_db.IntegrationMessageReceipts empty-agency rows=7", stdout, StringComparison.Ordinal);
    }

    [Fact]
    public void A_privileged_role_an_unnamed_policy_and_a_security_definer_function_are_each_named()
    {
        var (_, stdout, _) = RepoScriptRunner.RunScript(Script, "-RecordedInput testdata/ops069/readiness/privileged-role.txt");
        Assert.Contains("NOT READY: unnamed-policy payroll_db.PayrollRuns policy open_read", stdout, StringComparison.Ordinal);
        Assert.Contains("NOT READY: security-definer payroll_db:public.read_all", stdout, StringComparison.Ordinal);
        Assert.Contains("NOT READY: 3 problem(s).", stdout, StringComparison.Ordinal);
    }

    [Fact]
    public void The_script_is_ascii_and_never_prints_an_env_value()
    {
        var text = global::System.IO.File.ReadAllText(Script);
        Assert.DoesNotContain(text, c => c > 0x7F);
        Assert.DoesNotContain("/opt/hrm/shared/.env", text, StringComparison.Ordinal);
        Assert.DoesNotContain("PGPASSWORD", text, StringComparison.Ordinal);
    }
}
