using HRManagement.ServiceDefaults;
using HRManagement.TestSupport;
using Microsoft.Extensions.Configuration;

namespace HRManagement.UnitTests;

/// <summary>
/// PLAN-68 (§2, D-68-2, P-5): in Production the gateway refuses to start unless it takes <c>X-Tenant-ID</c> from service accounts
/// only, naming the key; a module, and the gateway outside Production, are not held to it.
/// </summary>
public class ProductionConfigurationGuardTenantHeaderTests
{
    private static ProductionConfigurationReport Evaluate(string? value, string environment, bool gateway)
    {
        var values = new Dictionary<string, string?> { ["AllowedHosts"] = "*" };
        if (value is not null)
            values[TenantResolution.AcceptHeaderFromKey] = value;
        var options = new ProductionConfigurationGuardOptions();
        if (gateway)
            options.UseGatewayProofSigner();
        return ProductionConfigurationGuard.Evaluate(
            new ConfigurationBuilder().AddInMemoryCollection(values).Build(), new TestHostEnvironment(environment), options);
    }

    private static bool Refused(ProductionConfigurationReport report) =>
        report.Failures.Any(f => f.Key == TenantResolution.AcceptHeaderFromKey);

    [Theory]
    [InlineData("Services")]
    [InlineData("services")]
    [InlineData("Everyone")]
    public void The_gateway_in_production_refuses_any_value_but_service_accounts_only(string value)
    {
        var report = Evaluate(value, "Production", gateway: true);
        Assert.True(Refused(report));
        var failure = report.Failures.Single(f => f.Key == TenantResolution.AcceptHeaderFromKey);
        Assert.Contains("ServiceAccountsOnly", failure.ReasonEn, StringComparison.Ordinal);
        Assert.DoesNotContain(value, failure.ReasonEn, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("ServiceAccountsOnly")]
    [InlineData("serviceaccountsonly")]
    [InlineData(null)]
    public void The_gateway_in_production_starts_with_service_accounts_only_or_the_closed_default(string? value)
    {
        Assert.False(Refused(Evaluate(value, "Production", gateway: true)));
    }

    [Theory]
    [InlineData("Production")]
    [InlineData("Acceptance")]
    public void A_module_reads_the_header_of_the_gateway_and_is_not_held_to_it(string environment)
    {
        Assert.False(Refused(Evaluate("Services", environment, gateway: false)));
    }

    [Theory]
    [InlineData("Acceptance")]
    [InlineData("Staging")]
    [InlineData("Development")]
    public void Outside_production_the_gateway_may_run_the_inventory_value(string environment)
    {
        Assert.False(Refused(Evaluate("Services", environment, gateway: true)));
    }

    private sealed class TestHostEnvironment(string environmentName) : Microsoft.Extensions.Hosting.IHostEnvironment
    {
        public string EnvironmentName { get; set; } = environmentName;
        public string ApplicationName { get; set; } = "PLAN-68";
        public string ContentRootPath { get; set; } = AppContext.BaseDirectory;
        public Microsoft.Extensions.FileProviders.IFileProvider ContentRootFileProvider { get; set; } =
            new Microsoft.Extensions.FileProviders.NullFileProvider();
    }
}

/// <summary>PLAN-68 (P-5): the shipped settings: the gateway on ServiceAccountsOnly, every service on Services, the acceptance overlay mirrored.</summary>
public class TenantIdMiddlewareSettingsTests
{
    private static string? SettingOf(string appsettings)
    {
        var configuration = new ConfigurationBuilder().AddJsonFile(appsettings, optional: false).Build();
        return configuration[TenantResolution.AcceptHeaderFromKey];
    }

    [Fact]
    public void The_gateway_takes_the_header_from_service_accounts_only_in_every_environment()
    {
        Assert.Equal("ServiceAccountsOnly",
            SettingOf(Path.Combine(RepoPaths.Root, "src", "Gateway", "HRManagement.Gateway", "appsettings.json")));
        foreach (var file in Directory.EnumerateFiles(Path.Combine(RepoPaths.Root, "src", "Gateway", "HRManagement.Gateway"), "appsettings.*.json"))
        {
            var value = SettingOf(file);
            Assert.True(value is null || value == "ServiceAccountsOnly", $"{Path.GetFileName(file)} sets {value}");
        }
    }

    [Fact]
    public void Every_service_that_resolves_a_tenant_reads_the_gateways_header()
    {
        var programs = Directory.EnumerateFiles(Path.Combine(RepoPaths.Root, "src", "Services"), "Program.cs", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            .Where(f => global::System.IO.File.ReadAllText(f).Contains("UseHrTenantId", StringComparison.Ordinal))
            .ToList();
        Assert.Equal(14, programs.Count);
        foreach (var program in programs)
        {
            var settings = Path.Combine(Path.GetDirectoryName(program)!, "appsettings.json");
            Assert.True(global::System.IO.File.Exists(settings), $"{settings} is missing");
            Assert.Equal("Services", SettingOf(settings));
        }
    }

    [Fact]
    public void The_acceptance_gateway_mirrors_the_setting_and_only_the_inventory_changes_it()
    {
        var compose = global::System.IO.File.ReadAllText(Path.Combine(RepoPaths.Root, "docker-compose.acceptance.yml"));
        Assert.Contains("TenantResolution__AcceptHeaderFrom: ${HRM_GATEWAY_TENANT_HEADER_FROM:-ServiceAccountsOnly}", compose, StringComparison.Ordinal);
        foreach (var file in Directory.EnumerateFiles(RepoPaths.Root, "docker-compose*.yml"))
        {
            // Comments may explain the inventory; no setting line names the old behaviour.
            var text = string.Join('\n', global::System.IO.File.ReadAllLines(file).Where(l => !l.TrimStart().StartsWith('#')));
            Assert.DoesNotContain("TenantResolution__AcceptHeaderFrom: Services", text, StringComparison.Ordinal);
            Assert.DoesNotContain("HRM_GATEWAY_TENANT_HEADER_FROM=Services", text, StringComparison.Ordinal);
        }
    }
}
