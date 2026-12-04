using Auth.Directory.Infrastructure.Keycloak;
using Microsoft.Extensions.Configuration;

namespace HRManagement.UnitTests;

/// <summary>PLAN-62 (§2, D-IDA-5): a hire's default realm role is hr-employee only; a role outside the allowed list stops the service.</summary>
public sealed class Sep062DefaultRoleValidationTests
{
    private static IConfiguration Settings(params (string Key, string Value)[] values) =>
        new ConfigurationBuilder().AddInMemoryCollection(values.Select(v => new KeyValuePair<string, string?>(v.Key, v.Value))).Build();

    [Fact]
    public void The_shipped_settings_give_a_hire_hr_employee_only()
    {
        var path = Path.Combine(HRManagement.TestSupport.RepoPaths.Root, "src", "Services", "AuthDirectory", "Auth.Directory.Web", "appsettings.json");
        var configuration = new ConfigurationBuilder().AddJsonFile(path).Build();
        Assert.Equal(["hr-employee"], DirectorySyncSettings.DefaultRealmRoles(configuration));
        Assert.Equal(["hr-employee"], DirectorySyncSettings.AllowedDefaultRoles(configuration));
        DirectorySyncSettings.ValidateDefaultRoles(configuration);
    }

    [Fact]
    public void A_default_role_outside_the_allowed_list_stops_the_start()
    {
        var configuration = Settings(("Keycloak:DirectorySync:DefaultRealmRoles:0", "hr-employee"), ("Keycloak:DirectorySync:DefaultRealmRoles:1", "hr-core"));
        var failure = Assert.Throws<InvalidOperationException>(() => DirectorySyncSettings.ValidateDefaultRoles(configuration));
        Assert.Contains("hr-core", failure.Message);
    }

    [Fact]
    public void An_allowed_list_set_by_the_operator_is_honoured_and_the_defaults_apply_when_nothing_is_set()
    {
        DirectorySyncSettings.ValidateDefaultRoles(Settings(
            ("Keycloak:DirectorySync:DefaultRealmRoles:0", "hr-employee"),
            ("Keycloak:DirectorySync:AllowedDefaultRoles:0", "hr-employee"),
            ("Keycloak:DirectorySync:AllowedDefaultRoles:1", "ess-user")));
        var empty = Settings();
        Assert.Equal(["hr-employee"], DirectorySyncSettings.DefaultRealmRoles(empty));
        DirectorySyncSettings.ValidateDefaultRoles(empty);
    }

    [Fact]
    public void Production_requires_the_sync_and_the_prod_like_stack_mirrors_it()
    {
        var root = HRManagement.TestSupport.RepoPaths.Root;
        var production = new ConfigurationBuilder()
            .AddJsonFile(Path.Combine(root, "src", "Services", "AuthDirectory", "Auth.Directory.Web", "appsettings.json"))
            .AddJsonFile(Path.Combine(root, "src", "Services", "AuthDirectory", "Auth.Directory.Web", "appsettings.Production.json"))
            .Build();
        Assert.True(DirectorySyncSettings.Enabled(production));
        Assert.True(DirectorySyncSettings.Required(production));
        Assert.Equal("directory-sync", production["Keycloak:DirectorySync:AdminClientId"]);

        var prodLike = System.IO.File.ReadAllText(Path.Combine(root, "docker-compose.acceptance-prodlike.yml"));
        Assert.Contains("Keycloak__DirectorySync__Enabled: \"true\"", prodLike);
        Assert.Contains("Keycloak__DirectorySync__Required: \"true\"", prodLike);
        Assert.Contains("Keycloak__DirectorySync__AdminClientId: \"directory-sync\"", prodLike);
    }
}
