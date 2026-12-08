using Auth.Directory.Domain.Entities;
using Auth.Directory.Infrastructure.Services;
using Microsoft.Extensions.DependencyInjection;

namespace HRManagement.UnitTests;

/// <summary>
/// PLAN-68 (P-5, D-68-2): no Keycloak user is provisioned for an employee's login without a tenant, and the identity drift report
/// counts the realm's users without a <c>tenant_id</c> attribute: service accounts and platform admins apart, anyone else by name.
/// </summary>
public sealed class Plan68IdentityTenantTests
{
    [Fact]
    public async Task A_login_without_a_tenant_is_never_provisioned_and_nothing_reaches_keycloak()
    {
        using var rig = new Sep062IdentityLeaverServiceTests.Rig();
        var employee = Guid.NewGuid();
        var login = new AuthUser
        {
            Username = IdentityLeaverService.ProvisionedUsername(employee),
            Email = $"{employee:N}@directory.local",
            PasswordHash = "EXTERNAL_KEYCLOAK",
            EmployeeId = employee,
            TenantId = Guid.Empty,
            IsActive = true
        };

        var refused = await Assert.ThrowsAsync<IdentityLifecycleException>(() =>
            rig.Services.GetRequiredService<IdentityProvisioningService>().EnsureAsync(login, "موظف"));

        Assert.Contains(IdentityProvisioningService.WithoutTenantMessage, refused.Message);
        Assert.Empty(rig.Kc.Users);
        Assert.Null(login.KeycloakUserId);
        Assert.DoesNotContain(rig.Kc.Calls, c => c.StartsWith("POST", StringComparison.Ordinal) && c.Contains("/users", StringComparison.Ordinal));
    }

    [Fact]
    public async Task The_drift_report_counts_the_realm_users_without_a_tenant_and_names_the_ones_that_matter()
    {
        using var rig = new Sep062IdentityLeaverServiceTests.Rig();
        Sep062FakeKeycloak.User User(string name, string? tenant, params string[] roles)
        {
            var user = new Sep062FakeKeycloak.User
            {
                Username = name,
                ServiceAccountClient = name.StartsWith("service-account-", StringComparison.Ordinal) ? "client-" + name : null
            };
            if (tenant is not null)
                user.Attributes["tenant_id"] = [tenant];
            user.Roles.AddRange(roles);
            rig.Kc.Users.Add(user);
            return user;
        }

        User("acc-central-a", Guid.NewGuid().ToString("D"), "hr-core");
        User("service-account-svc-payroll", null);
        User("service-account-svc-hr-core", null);
        User("platform-operator", null, "platform-admin");
        User("hand-made-user", null, "hr-core");
        // PLAN-68 review: a person named like a service account, without Keycloak's link, is listed like anyone else.
        rig.Kc.Users.Add(new Sep062FakeKeycloak.User { Username = "service-account-impostor" });

        var realm = await rig.Services.GetRequiredService<IdentityDriftQuery>().RealmUsersWithoutTenantAsync();

        Assert.True(realm.Read, realm.Detail);
        Assert.Equal(6, realm.Examined);
        Assert.Equal(2, realm.ServiceAccounts);
        Assert.Equal(["platform-operator"], realm.PlatformAdmins);
        Assert.Equal(2, realm.OthersCount);
        Assert.Equal(["hand-made-user", "service-account-impostor"], realm.Others);

        var report = await rig.Services.GetRequiredService<IdentityDriftQuery>().ReadAsync();
        Assert.Equal(realm.Others, report.RealmUsersWithoutTenant.Others);
    }

    [Fact]
    public async Task A_realm_whose_user_profile_hides_tenant_id_lists_no_one_and_says_why()
    {
        // PLAN-68 review: the demo realm's profile declared no tenant_id, so the admin API showed it for no user.
        using var rig = new Sep062IdentityLeaverServiceTests.Rig();
        rig.Kc.UserProfileJson = """{"attributes":[{"name":"username"},{"name":"email"}]}""";
        rig.Kc.Users.Add(new Sep062FakeKeycloak.User { Username = "a-person" });

        var realm = await rig.Services.GetRequiredService<IdentityDriftQuery>().RealmUsersWithoutTenantAsync();

        Assert.False(realm.Read);
        Assert.Equal(0, realm.OthersCount);
        Assert.Empty(realm.Others);
        Assert.Contains("hides tenant_id", realm.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_unreadable_user_profile_with_no_user_showing_tenant_id_lists_no_one()
    {
        using var rig = new Sep062IdentityLeaverServiceTests.Rig();
        rig.Kc.UserProfileStatus = System.Net.HttpStatusCode.Forbidden;
        rig.Kc.Users.Add(new Sep062FakeKeycloak.User { Username = "a-person" });

        var realm = await rig.Services.GetRequiredService<IdentityDriftQuery>().RealmUsersWithoutTenantAsync();

        Assert.False(realm.Read);
        Assert.Empty(realm.Others);

        // One user who shows tenant_id proves the attribute visible: the others are listed then.
        var shown = new Sep062FakeKeycloak.User { Username = "with-tenant" };
        shown.Attributes["tenant_id"] = [Guid.NewGuid().ToString("D")];
        rig.Kc.Users.Add(shown);
        realm = await rig.Services.GetRequiredService<IdentityDriftQuery>().RealmUsersWithoutTenantAsync();
        Assert.True(realm.Read, realm.Detail);
        Assert.Equal(["a-person"], realm.Others);
    }

    [Theory]
    [InlineData("""{"attributes":[{"name":"tenant_id","permissions":{"view":["admin"],"edit":["admin"]}}]}""", true)]
    [InlineData("""{"attributes":[{"name":"tenant_id","permissions":{"view":["user"],"edit":["admin"]}}]}""", true)]
    [InlineData("""{"attributes":[{"name":"tenant_id","permissions":{"view":["user"],"edit":["user"]}}]}""", false)]
    [InlineData("""{"attributes":[{"name":"email"}]}""", false)]
    [InlineData("""{"attributes":[{"name":"email"}],"unmanagedAttributePolicy":"ADMIN_VIEW"}""", true)]
    [InlineData("""{"attributes":[{"name":"email"}],"unmanagedAttributePolicy":"ADMIN_EDIT"}""", true)]
    public void The_admin_sees_an_attribute_the_profile_declares_for_it_or_lets_it_see(string profile, bool sees)
    {
        using var doc = System.Text.Json.JsonDocument.Parse(profile);
        Assert.Equal(sees, Auth.Directory.Infrastructure.Keycloak.KeycloakUserProvisioningService.AdminSees(doc.RootElement, "tenant_id"));
    }

    [Fact]
    public async Task The_realm_is_read_page_by_page_to_its_end()
    {
        using var rig = new Sep062IdentityLeaverServiceTests.Rig();
        for (var i = 0; i < IdentityDriftQuery.RealmPageSize + 3; i++)
            rig.Kc.Users.Add(new Sep062FakeKeycloak.User { Username = $"user-{i:D4}" });

        var realm = await rig.Services.GetRequiredService<IdentityDriftQuery>().RealmUsersWithoutTenantAsync();

        Assert.True(realm.Read);
        Assert.Equal(IdentityDriftQuery.RealmPageSize + 3, realm.Examined);
        Assert.Equal(IdentityDriftQuery.RealmPageSize + 3, realm.OthersCount);
        Assert.Null(realm.Detail);
    }
}
