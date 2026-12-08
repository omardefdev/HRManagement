using HRManagement.TestSupport;

namespace HRManagement.UnitTests;

/// <summary>
/// PLAN-68 (P-8, AC-V1T-68f): <c>scripts/pol049-validate.ps1</c> reads the catalog in its shape after PLAN-67 (each descriptor's Arabic
/// name) and is green on the repository; a domain planted in the catalog without its registry row fails, named.
/// </summary>
public class Pol049ValidateScriptTests
{
    private static string Script => Path.Combine(RepoPaths.Root, "scripts", "pol049-validate.ps1");

    [Fact]
    public void The_validator_is_green_on_the_repository()
    {
        var (exit, stdout, stderr) = RepoScriptRunner.RunScript(Script, "-SkipTests", 240_000);
        Assert.True(exit == 0, stdout + stderr);
        Assert.Contains("pol049-validate: PASS (governed 5, out of scope 15", stdout, StringComparison.Ordinal);
    }

    [Fact]
    public void A_domain_planted_in_the_catalog_without_its_registry_row_fails_by_name()
    {
        var temp = Path.Combine(Path.GetTempPath(), "pol049-planted-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(temp);
        try
        {
            var policy = Path.Combine(RepoPaths.Root, "src", "Shared", "HRManagement.SharedKernel", "Policy");
            var domains = global::System.IO.File.ReadAllText(Path.Combine(policy, "PolicyDomains.cs"));
            var last = domains.LastIndexOf('}');
            domains = domains[..last].TrimEnd() + "\n    public const string PlantedDomain = \"Planted.Domain\";\n}\n";
            var catalog = global::System.IO.File.ReadAllText(Path.Combine(policy, "PolicyDomainCatalog.cs"));
            const string anchor = "OutOfScope(PolicyDomains.AssetsProcurement";
            Assert.Contains(anchor, catalog, StringComparison.Ordinal);
            catalog = catalog.Replace(anchor, "OutOfScope(PolicyDomains.PlantedDomain, \"planted\", HrCoreService, \"planted reason\"),\n        " + anchor,
                StringComparison.Ordinal);
            global::System.IO.File.WriteAllText(Path.Combine(temp, "PolicyDomains.cs"), domains);
            global::System.IO.File.WriteAllText(Path.Combine(temp, "PolicyDomainCatalog.cs"), catalog);

            var (exit, stdout, stderr) = RepoScriptRunner.RunScript(Script,
                $"-SkipTests -DomainsPath \"{Path.Combine(temp, "PolicyDomains.cs")}\" -CatalogPath \"{Path.Combine(temp, "PolicyDomainCatalog.cs")}\"",
                240_000);

            Assert.Equal(1, exit);
            Assert.Contains("FAIL: POLICY_DOMAIN_REGISTRY.md: the out-of-scope row of Planted.Domain differs from the catalog", stdout, StringComparison.Ordinal);
            Assert.Contains("PolicyDomains.cs holds 21 domain constants, expected 20", stdout, StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(temp, recursive: true);
        }
    }
}
