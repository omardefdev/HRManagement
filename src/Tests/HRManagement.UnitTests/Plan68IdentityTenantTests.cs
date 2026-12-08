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
            var user = new Sep062FakeKeycloak.User { Username = name };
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

        var realm = await rig.Services.GetRequiredService<IdentityDriftQuery>().RealmUsersWithoutTenantAsync();

        Assert.True(realm.Read, realm.Detail);
        Assert.Equal(5, realm.Examined);
        Assert.Equal(2, realm.ServiceAccounts);
        Assert.Equal(["platform-operator"], realm.PlatformAdmins);
        Assert.Equal(1, realm.OthersCount);
        Assert.Equal(["hand-made-user"], realm.Others);

        var report = await rig.Services.GetRequiredService<IdentityDriftQuery>().ReadAsync();
        Assert.Equal(realm.Others, report.RealmUsersWithoutTenant.Others);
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
