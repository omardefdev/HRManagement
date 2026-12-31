using HRManagement.SharedKernel.Tenancy;
using HRManagement.TestSupport;

namespace HRManagement.UnitTests;

/// <summary>
/// PLAN-82 (P-12): <c>scripts/ops082-first-agency.ps1</c> — its list of what is ready on recorded inputs, and what its text promises: read-only
/// queries as the services' own roles, the three keys alone, a question before any change.
/// </summary>
public sealed class Ops082FirstAgencyScriptTests
{
    private static readonly string Script = Path.Combine(RepoPaths.Root, "scripts", "ops082-first-agency.ps1");
    private static string Text => global::System.IO.File.ReadAllText(Script);

    private static (int Exit, string Output) Check(string input)
    {
        var (exit, stdout, stderr) = RepoScriptRunner.RunScript(Script, $"-CheckOnly -RecordedInput testdata/ops082/first-agency/{input}.txt");
        return (exit, stdout + stderr);
    }

    [Fact]
    public void A_ready_agency_has_no_gap()
    {
        var (exit, output) = Check("ready");
        Assert.True(exit == 0, output);
        Assert.DoesNotContain("ناقص", output, StringComparison.Ordinal);
        Assert.Contains("جهة الاختبار", output, StringComparison.Ordinal);
    }

    [Fact]
    public void A_new_server_hears_what_is_missing_and_on_which_page_it_is_made()
    {
        var (exit, output) = Check("new-server");
        Assert.True(exit == 1, output);
        foreach (var page in new[] { "استيراد البيانات الأولية", "جداول الرواتب", "الأطر القانونية للرواتب", "دليل الوظائف", "استثناءات نظام الخدمة" })
            Assert.Contains(page, output, StringComparison.Ordinal);
        Assert.Contains("الناقص: 6", output, StringComparison.Ordinal);
    }

    [Fact]
    public void Each_database_is_read_as_its_service_inside_the_default_agency_and_never_written()
    {
        var text = Text;
        Assert.Contains($"$agency = \"{TenantDefaults.DefaultTenantId:D}\"", text, StringComparison.Ordinal);
        foreach (var (database, role) in new[] { ("hr_core_db", "hr_core_app"), ("payroll_db", "payroll_app"), ("hr_contracts_db", "hr_contracts_app") })
            Assert.Contains($"\\connect {database}\nSET default_transaction_read_only = on;\nSET ROLE {role};\nSET app.current_tenant = '$agency';",
                text.ReplaceLineEndings("\n"), StringComparison.Ordinal);
        foreach (var write in new[] { "INSERT ", "UPDATE ", "DELETE ", "ALTER ", "TRUNCATE ", "COMMIT" })
            Assert.DoesNotContain(write, text, StringComparison.Ordinal);
    }

    [Fact]
    public void It_asks_before_it_changes_three_keys_and_runs_under_the_powershell_that_runs_it()
    {
        var text = Text;
        Assert.True(text.IndexOf("Read-Host", StringComparison.Ordinal) < text.IndexOf("& ssh -o BatchMode=yes $SshHost \"mkdir", StringComparison.Ordinal));
        Assert.DoesNotContain("StrictHostKeyChecking", text, StringComparison.Ordinal);
        foreach (var script in new[] { text, global::System.IO.File.ReadAllText(Path.Combine(RepoPaths.Root, "scripts", "deploy-organization.ps1")) })
            Assert.DoesNotContain("& powershell", script, StringComparison.Ordinal);
    }
}
