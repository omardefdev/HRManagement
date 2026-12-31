using System.Net;
using Auth.Directory.Domain.Entities;
using Auth.Directory.Infrastructure.Consumers;
using Auth.Directory.Infrastructure.Data;
using Auth.Directory.Infrastructure.Health;
using Auth.Directory.Infrastructure.Keycloak;
using Auth.Directory.Infrastructure.Services;
using HRManagement.MessageContracts.Commands;
using HRManagement.MessageContracts.Events;
using HRManagement.ServiceDefaults;
using MassTransit;
using MassTransit.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Logging.Abstractions;

namespace HRManagement.UnitTests;

/// <summary>
/// PLAN-62 (§2, P-6): a hire's Keycloak user — created or linked (a 409 by its name and its employee_id), given hr-employee, read back
/// (a lost attribute is a failure), the consumer that ends as a party does (its last attempt's Failed committed), the hire party on the
/// account, and the readiness check.
/// </summary>
public sealed class Sep062ProvisioningTests
{
    private static AuthUser NewLogin(Guid employee, Guid? tenant = null) => new()
    {
        Username = IdentityLeaverService.ProvisionedUsername(employee),
        Email = $"{employee:N}@directory.local",
        PasswordHash = "EXTERNAL_KEYCLOAK",
        EmployeeId = employee,
        TenantId = tenant ?? Guid.NewGuid(),
        IsActive = true
    };

    [Fact]
    public async Task A_new_hire_gets_a_linked_user_with_hr_employee_only_and_its_attributes_read_back()
    {
        using var rig = new Sep062IdentityLeaverServiceTests.Rig();
        var employee = Guid.NewGuid();
        var login = NewLogin(employee);

        Assert.True(await rig.Services.GetRequiredService<IdentityProvisioningService>().EnsureAsync(login, "موظف"));

        var user = Assert.Single(rig.Kc.Users);
        Assert.Equal(user.Id, login.KeycloakUserId);
        Assert.Equal(IdpProvisioningStatuses.Succeeded, login.IdpProvisioningStatus);
        Assert.NotNull(login.IdpProvisionedAt);
        Assert.Equal(["default-roles-hrmanagement", "hr-employee"], user.Roles.OrderBy(r => r, StringComparer.Ordinal));
        Assert.Equal(employee.ToString("D"), user.Attributes["employee_id"][0]);
        Assert.Equal(login.TenantId.ToString("D"), user.Attributes["tenant_id"][0]);
    }

    [Theory]
    [InlineData(false, false, false)]
    [InlineData(true, true, false)]
    [InlineData(true, false, true)]
    public async Task An_inactive_or_cut_off_login_is_never_provisioned(bool active, bool confirmedCutOff, bool ownedBySeparation)
    {
        using var rig = new Sep062IdentityLeaverServiceTests.Rig();
        var login = NewLogin(Guid.NewGuid());
        login.IsActive = active;
        login.IdpDisabledAt = confirmedCutOff ? DateTime.UtcNow : null;
        login.IdpDisabledBySeparationId = ownedBySeparation ? Guid.NewGuid() : null;

        var refused = await Assert.ThrowsAsync<IdentityLifecycleException>(() =>
            rig.Services.GetRequiredService<IdentityProvisioningService>().EnsureAsync(login, "موظف"));

        Assert.Contains(IdentityProvisioningService.InactiveOrCutOffMessage, refused.Message);
        Assert.Empty(rig.Kc.Users);
        Assert.Null(login.KeycloakUserId);
    }

    [Fact]
    public async Task A_replayed_hire_event_for_a_cut_off_login_provisions_nothing_and_records_no_failure()
    {
        await using var h = new HireHarness();
        await h.Bus.Start();
        var employee = Guid.NewGuid();
        h.Kc.Down = true;
        await h.Bus.Bus.Publish<IEmployeeCreated>(EmployeeCreated(employee));
        var failed = await h.WaitForStatusAsync(employee, IdpProvisioningStatuses.Failed);
        await h.CutOffAsync(failed.Id);

        h.Kc.Down = false;
        await h.Bus.Bus.Publish<IEmployeeCreated>(EmployeeCreated(employee));
        await h.Bus.InactivityTask;

        var login = await h.LoginOfAsync(employee);
        Assert.Equal(IdpProvisioningStatuses.Failed, login!.IdpProvisioningStatus);
        Assert.Empty(h.Kc.Users);
    }

    [Fact]
    public async Task A_409_is_linked_by_its_name_only_when_the_user_carries_the_employee()
    {
        using var rig = new Sep062IdentityLeaverServiceTests.Rig();
        var provisioning = rig.Services.GetRequiredService<IdentityProvisioningService>();
        var employee = Guid.NewGuid();
        var tenant = Guid.NewGuid();
        var existing = rig.Kc.Add(IdentityLeaverService.ProvisionedUsername(employee), employee, true);
        existing.Attributes["tenant_id"] = [tenant.ToString("D")];
        var login = NewLogin(employee, tenant);
        Assert.True(await provisioning.EnsureAsync(login));
        Assert.Equal(existing.Id, login.KeycloakUserId);
        Assert.Single(rig.Kc.Users);

        // Another person's user under a name the login uses: never linked.
        var other = Guid.NewGuid();
        rig.Kc.Add("shared-name", Guid.NewGuid(), true);
        var stranger = NewLogin(other);
        stranger.Username = "shared-name";
        var failure = await Assert.ThrowsAsync<IdentityLifecycleException>(() => provisioning.EnsureAsync(stranger));
        Assert.Contains("لا يحمل معرّف هذا الموظف", failure.Message);
        Assert.Null(stranger.KeycloakUserId);
    }

    [Fact]
    public async Task A_lost_attribute_is_a_failed_provisioning_never_a_success()
    {
        using var rig = new Sep062IdentityLeaverServiceTests.Rig();
        rig.Kc.DroppedAttributes.Add("tenant_id");
        var login = NewLogin(Guid.NewGuid());
        login.Username = "not-the-provisioned-name";

        var failure = await Assert.ThrowsAsync<IdentityLifecycleException>(
            () => rig.Services.GetRequiredService<IdentityProvisioningService>().EnsureAsync(login));
        Assert.Contains("tenant_id", failure.Message);
        Assert.Null(login.KeycloakUserId);
        Assert.NotEqual(IdpProvisioningStatuses.Succeeded, login.IdpProvisioningStatus);
    }

    [Fact]
    public async Task A_provisioned_name_whose_attributes_were_dropped_gets_them_written_once_and_read_back()
    {
        using var rig = new Sep062IdentityLeaverServiceTests.Rig();
        rig.Kc.DroppedAttributes.Add("tenant_id");
        var login = NewLogin(Guid.NewGuid());

        Assert.True(await rig.Services.GetRequiredService<IdentityProvisioningService>().EnsureAsync(login));
        Assert.Equal(login.TenantId.ToString("D"), Assert.Single(rig.Kc.Users).Attributes["tenant_id"][0]);
    }

    [Fact]
    public async Task Without_a_required_sync_the_login_stays_pending_and_with_it_the_disabled_sync_is_a_failure()
    {
        var login = NewLogin(Guid.NewGuid());
        using (var optional = new Sep062IdentityLeaverServiceTests.Rig(enabled: false, required: false))
        {
            Assert.False(await optional.Services.GetRequiredService<IdentityProvisioningService>().EnsureAsync(login));
            Assert.Equal(IdpProvisioningStatuses.Pending, login.IdpProvisioningStatus);
            Assert.Empty(optional.Kc.Calls);
        }

        using var required = new Sep062IdentityLeaverServiceTests.Rig(enabled: false, required: true);
        var failure = await Assert.ThrowsAsync<IdentityLifecycleException>(
            () => required.Services.GetRequiredService<IdentityProvisioningService>().EnsureAsync(NewLogin(Guid.NewGuid())));
        Assert.Contains("المزامنة مع Keycloak معطّلة", failure.Message);
    }

    private sealed class HireHarness : IAsyncDisposable
    {
        private readonly ServiceProvider _provider;

        public HireHarness(bool enabled = true, bool required = true)
        {
            var configuration = Sep062FakeKeycloak.Configuration(enabled, required, new Dictionary<string, string?> { ["MassTransit:RetryCount"] = "1" });
            var dbName = "sep062-hire-" + Guid.NewGuid().ToString("N");
            _provider = new ServiceCollection()
                .AddLogging()
                .AddSingleton(configuration)
                .AddDbContext<AuthDirectoryDbContext>(o => o.UseInMemoryDatabase(dbName))
                .AddSingleton<IKeycloakUserProvisioningService>(_ => Kc.Client(configuration))
                .AddScoped<IdentityProvisioningService>()
                .AddSingleton<IImportedLoginNames, Ops082ImportedNames>()
                .AddMassTransitTestHarness(x =>
                {
                    x.AddConsumer<EmployeeCreatedConsumer>();
                    x.AddConsumer<HirePartyAckConsumer>();
                    x.AddConfigureEndpointsCallback((_, _, cfg) => cfg.UseMessageRetry(r => r.Immediate(1)));
                })
                .BuildServiceProvider(true);
            Bus = _provider.GetRequiredService<ITestHarness>();
        }

        public Sep062FakeKeycloak Kc { get; } = new();
        public ITestHarness Bus { get; }

        public async Task<AuthUser?> LoginOfAsync(Guid employee)
        {
            using var scope = _provider.CreateScope();
            return await scope.ServiceProvider.GetRequiredService<AuthDirectoryDbContext>().AuthUsers.AsNoTracking()
                .FirstOrDefaultAsync(u => u.EmployeeId == employee);
        }

        /// <summary>The login cut off as a separation leaves it (inactive, confirmed), written as the cut-off writes it.</summary>
        public async Task CutOffAsync(Guid loginId)
        {
            using var scope = _provider.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<AuthDirectoryDbContext>();
            var login = await db.AuthUsers.SingleAsync(u => u.Id == loginId);
            login.IsActive = false;
            login.IdpDisabledAt = DateTime.UtcNow;
            login.IdpDisabledBySeparationId = Guid.NewGuid();
            await db.SaveChangesAsync();
        }

        public async Task<string?> HireAcknowledgementAsync(Guid loginId)
        {
            using var scope = _provider.CreateScope();
            return await scope.ServiceProvider.GetRequiredService<AuthDirectoryDbContext>().AuthAuditLogs.AsNoTracking()
                .Where(a => a.Action == "HirePartyAcknowledged" && a.EntityId == loginId)
                .Select(a => a.Details).SingleOrDefaultAsync();
        }

        public async Task<AuthUser> WaitForStatusAsync(Guid employee, string status)
        {
            for (var i = 0; i < 100; i++)
            {
                var login = await LoginOfAsync(employee);
                if (login?.IdpProvisioningStatus == status)
                    return login;
                await Task.Delay(50);
            }

            throw new Xunit.Sdk.XunitException($"the login never reached {status}");
        }

        public async ValueTask DisposeAsync()
        {
            await Bus.Stop();
            await _provider.DisposeAsync();
        }
    }

    private static object EmployeeCreated(Guid employee) => new
    {
        EmployeeId = employee,
        FullName = "موظف جديد",
        NationalId = "-",
        EmploymentType = "FullTime",
        TenantId = (Guid?)Guid.NewGuid()
    };

    private static object HireParty(Guid transaction, Guid employee) => new
    {
        ServiceTransactionId = transaction,
        EmployeeId = employee,
        Party = ProcessParties.AuthDirectory,
        Compensate = false,
        TenantId = (Guid?)null
    };

    [Fact]
    public async Task Keycloak_down_at_the_hire_saves_Failed_on_the_last_attempt_and_the_hire_party_faults_until_a_retry_succeeds()
    {
        await using var h = new HireHarness();
        await h.Bus.Start();
        var employee = Guid.NewGuid();
        h.Kc.Down = true;

        await h.Bus.Bus.Publish<IEmployeeCreated>(EmployeeCreated(employee));
        var failed = await h.WaitForStatusAsync(employee, IdpProvisioningStatuses.Failed);
        Assert.Contains("لم يُجب Keycloak", failed.IdpProvisioningError);
        Assert.False(await h.Bus.Published.Any<Fault<IEmployeeCreated>>());

        var transaction = Guid.NewGuid();
        await h.Bus.Bus.Publish<IExecuteHireParty>(HireParty(transaction, employee));
        for (var i = 0; i < 100 && !await h.Bus.Published.Any<IHirePartyFaulted>(m => m.Context.Message.ServiceTransactionId == transaction); i++)
            await Task.Delay(50);
        Assert.True(await h.Bus.Published.Any<IHirePartyFaulted>(m => m.Context.Message.ServiceTransactionId == transaction));
        Assert.False(await h.Bus.Published.Any<IHirePartyCompleted>(m => m.Context.Message.ServiceTransactionId == transaction));
    }

    [Fact]
    public async Task A_provisioned_hire_acknowledges_with_its_keycloak_id_and_a_redelivery_continues_until_succeeded()
    {
        await using var h = new HireHarness();
        await h.Bus.Start();
        var employee = Guid.NewGuid();
        h.Kc.FailWith["/role-mappings/realm"] = HttpStatusCode.ServiceUnavailable;
        await h.Bus.Bus.Publish<IEmployeeCreated>(EmployeeCreated(employee));
        await h.WaitForStatusAsync(employee, IdpProvisioningStatuses.Failed);

        // A later delivery (an event replayed) continues: no early exit on an existing login.
        h.Kc.FailWith.Clear();
        await h.Bus.Bus.Publish<IEmployeeCreated>(EmployeeCreated(employee));
        var login = await h.WaitForStatusAsync(employee, IdpProvisioningStatuses.Succeeded);
        Assert.Single(h.Kc.Users);

        var transaction = Guid.NewGuid();
        await h.Bus.Bus.Publish<IExecuteHireParty>(HireParty(transaction, employee));
        IHirePartyCompleted? done = null;
        for (var i = 0; i < 100 && done is null; i++)
        {
            done = h.Bus.Published.Select<IHirePartyCompleted>().Select(m => m.Context.Message)
                .FirstOrDefault(m => m.ServiceTransactionId == transaction);
            if (done is null)
                await Task.Delay(50);
        }

        Assert.Equal($"auth:kc:{login.KeycloakUserId}", done?.EvidenceRef);
        // The hire saga keeps only the party's name: the evidence stays beside the login, with the transaction.
        Assert.Equal($"auth:kc:{login.KeycloakUserId} transaction={transaction:D}", await h.HireAcknowledgementAsync(login.Id));
    }

    [Fact]
    public async Task The_hire_party_falls_back_to_the_local_login_where_the_sync_is_off_and_not_required()
    {
        await using var h = new HireHarness(enabled: false, required: false);
        await h.Bus.Start();
        var employee = Guid.NewGuid();
        await h.Bus.Bus.Publish<IEmployeeCreated>(EmployeeCreated(employee));
        await h.WaitForStatusAsync(employee, IdpProvisioningStatuses.Pending);

        var transaction = Guid.NewGuid();
        await h.Bus.Bus.Publish<IExecuteHireParty>(HireParty(transaction, employee));
        IHirePartyCompleted? done = null;
        for (var i = 0; i < 100 && done is null; i++)
        {
            done = h.Bus.Published.Select<IHirePartyCompleted>().Select(m => m.Context.Message)
                .FirstOrDefault(m => m.ServiceTransactionId == transaction);
            if (done is null)
                await Task.Delay(50);
        }

        Assert.Equal("auth:sync-off", done?.EvidenceRef);
        Assert.Empty(h.Kc.Calls);
        var local = await h.LoginOfAsync(employee);
        Assert.Equal($"auth:sync-off transaction={transaction:D}", await h.HireAcknowledgementAsync(local!.Id));
    }

    private static KeycloakDirectorySyncHealthCheck HealthCheck(Sep062FakeKeycloak kc, IConfiguration configuration)
    {
        var services = new ServiceCollection().AddSingleton<IKeycloakUserProvisioningService>(_ => kc.Client(configuration)).BuildServiceProvider();
        return new KeycloakDirectorySyncHealthCheck(configuration, services.GetRequiredService<IServiceScopeFactory>(),
            NullLogger<KeycloakDirectorySyncHealthCheck>.Instance);
    }

    [Fact]
    public async Task Readiness_is_red_when_a_required_sync_is_disabled_has_no_token_or_cannot_query_users()
    {
        var kc = new Sep062FakeKeycloak();
        var context = new HealthCheckContext();

        Assert.Equal(HealthStatus.Healthy, (await HealthCheck(kc, Sep062FakeKeycloak.Configuration(enabled: false, required: false)).CheckHealthAsync(context)).Status);

        var disabled = await HealthCheck(kc, Sep062FakeKeycloak.Configuration(enabled: false, required: true)).CheckHealthAsync(context);
        Assert.Equal(HealthStatus.Unhealthy, disabled.Status);
        Assert.Contains("disabled", disabled.Description);

        Assert.Equal(HealthStatus.Healthy, (await HealthCheck(kc, Sep062FakeKeycloak.Configuration()).CheckHealthAsync(context)).Status);

        kc.FailWith["openid-connect/token"] = HttpStatusCode.Unauthorized;
        var noToken = await HealthCheck(kc, Sep062FakeKeycloak.Configuration()).CheckHealthAsync(context);
        Assert.Equal(HealthStatus.Unhealthy, noToken.Status);
        Assert.Contains("no client token", noToken.Description);

        kc.FailWith.Clear();
        kc.FailWith["GET /admin/realms/hrmanagement/users?"] = HttpStatusCode.Forbidden;
        var refused = await HealthCheck(kc, Sep062FakeKeycloak.Configuration()).CheckHealthAsync(context);
        Assert.Equal(HealthStatus.Unhealthy, refused.Status);
        Assert.Contains("query-users", refused.Description);
    }

    [Fact]
    public async Task Readiness_keeps_its_answer_for_a_minute()
    {
        var kc = new Sep062FakeKeycloak();
        var check = HealthCheck(kc, Sep062FakeKeycloak.Configuration());
        await check.CheckHealthAsync(new HealthCheckContext());
        var calls = kc.Calls.Count;
        await check.CheckHealthAsync(new HealthCheckContext());
        Assert.Equal(calls, kc.Calls.Count);
    }
}
