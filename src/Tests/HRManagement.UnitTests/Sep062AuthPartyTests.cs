using System.Net;
using Auth.Directory.Domain.Entities;
using Auth.Directory.Infrastructure.Consumers;
using Auth.Directory.Infrastructure.Data;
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

namespace HRManagement.UnitTests;

/// <summary>
/// PLAN-62 (P-5): the Auth.Directory separation party, its compensation and the two safety nets, with the real retry pipeline of the
/// MassTransit test harness over the fake Keycloak: the party acknowledges only a confirmed cut-off, faults once on a failure no retry
/// cures, and gives back only what its separation took; the safety nets test <c>IdpDisabledAt</c>, not the local flag, and leave a last
/// failure to the reconciliation with the logins inactive.
/// </summary>
public sealed class Sep062AuthPartyTests
{
    private sealed class Harness : IAsyncDisposable
    {
        private readonly ServiceProvider _provider;

        public Harness(bool enabled = true, bool required = true)
        {
            var configuration = Sep062FakeKeycloak.Configuration(enabled, required, new Dictionary<string, string?> { ["MassTransit:RetryCount"] = "1" });
            var dbName = "sep062-party-" + Guid.NewGuid().ToString("N");
            _provider = new ServiceCollection()
                .AddLogging()
                .AddSingleton(configuration)
                .AddDbContext<AuthDirectoryDbContext>(o => o.UseInMemoryDatabase(dbName))
                .AddSingleton<IKeycloakUserProvisioningService>(_ => Kc.Client(configuration))
                .AddScoped<IIdentitySnapshotStore, IdentitySnapshotStore>()
                .AddScoped<IdentityLeaverService>()
                .AddMassTransitTestHarness(x =>
                {
                    x.AddConsumer<SeparationPartyAckConsumer>();
                    x.AddConsumer<SeparationCompletedConsumer>();
                    x.AddConsumer<EmployeeStatusChangedConsumer>();
                    x.AddConfigureEndpointsCallback((_, _, cfg) => cfg.UseMessageRetry(r => r.Immediate(1)));
                })
                .BuildServiceProvider(true);
            Bus = _provider.GetRequiredService<ITestHarness>();
        }

        public Sep062FakeKeycloak Kc { get; } = new();
        public ITestHarness Bus { get; }

        public async Task<AuthUser> LoginAsync(Guid employeeId, string? keycloakUserId, bool active = true, string? username = null)
        {
            using var scope = _provider.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<AuthDirectoryDbContext>();
            var login = new AuthUser
            {
                Username = username ?? IdentityLeaverService.ProvisionedUsername(employeeId),
                Email = $"{employeeId:N}@directory.local",
                PasswordHash = "EXTERNAL_KEYCLOAK",
                EmployeeId = employeeId,
                KeycloakUserId = keycloakUserId,
                IsActive = active
            };
            db.AuthUsers.Add(login);
            await db.SaveChangesAsync();
            return login;
        }

        public async Task<AuthUser> ReadAsync(Guid id)
        {
            using var scope = _provider.CreateScope();
            return await scope.ServiceProvider.GetRequiredService<AuthDirectoryDbContext>().AuthUsers.AsNoTracking().SingleAsync(u => u.Id == id);
        }

        public async ValueTask DisposeAsync()
        {
            await Bus.Stop();
            await _provider.DisposeAsync();
        }
    }

    private static object Party(Guid separation, Guid employee, bool compensate = false) => new
    {
        SeparationRecordId = separation,
        EmployeeId = employee,
        Party = ProcessParties.AuthDirectory,
        SeparationType = "Termination",
        EffectiveDate = DateTime.UtcNow.Date,
        Compensate = compensate,
        TenantId = (Guid?)null
    };

    private static async Task<T> PublishedAsync<T>(ITestHarness bus, Func<T, bool> match) where T : class
    {
        for (var i = 0; i < 100; i++)
        {
            var found = bus.Published.Select<T>().Select(m => m.Context.Message).FirstOrDefault(match);
            if (found is not null)
                return found;
            await Task.Delay(50);
        }

        throw new Xunit.Sdk.XunitException($"{typeof(T).Name} was not published");
    }

    [Fact]
    public async Task The_party_acknowledges_the_confirmed_cut_off_and_its_compensation_gives_back_only_its_logins()
    {
        await using var h = new Harness();
        await h.Bus.Start();
        var employee = Guid.NewGuid();
        var separation = Guid.NewGuid();
        var user = h.Kc.Add(IdentityLeaverService.ProvisionedUsername(employee), employee, true, "hr-employee");
        var login = await h.LoginAsync(employee, user.Id);
        var secured = h.Kc.Add("secured", employee, false, "hr-admin");
        await h.LoginAsync(employee, secured.Id, active: false, username: "secured");

        await h.Bus.Bus.Publish<IExecuteSeparationParty>(Party(separation, employee));
        var done = await PublishedAsync<ISeparationPartyCompleted>(h.Bus, m => m.SeparationRecordId == separation);
        Assert.Equal("auth:idp-disabled:1;auth:already-disabled:1", done.EvidenceRef);
        Assert.False(user.Enabled);
        Assert.NotNull((await h.ReadAsync(login.Id)).IdpDisabledAt);

        await h.Bus.Bus.Publish<IExecuteSeparationParty>(Party(separation, employee, compensate: true));
        var undone = await PublishedAsync<ISeparationPartyCompleted>(h.Bus, m => m.SeparationRecordId == separation && m.EvidenceRef != done.EvidenceRef);
        Assert.Equal("auth:idp-restored:1", undone.EvidenceRef);
        Assert.True(user.Enabled);
        Assert.False(secured.Enabled);
    }

    [Fact]
    public async Task A_refused_admin_client_faults_once_and_acknowledges_nothing()
    {
        await using var h = new Harness();
        await h.Bus.Start();
        var employee = Guid.NewGuid();
        var separation = Guid.NewGuid();
        var user = h.Kc.Add(IdentityLeaverService.ProvisionedUsername(employee), employee, true, "hr-employee");
        var login = await h.LoginAsync(employee, user.Id);
        h.Kc.FailWith["/role-mappings/realm"] = HttpStatusCode.Forbidden;

        await h.Bus.Bus.Publish<IExecuteSeparationParty>(Party(separation, employee));
        var fault = await PublishedAsync<ISeparationPartyFaulted>(h.Bus, m => m.SeparationRecordId == separation);
        Assert.Contains("directory-sync", fault.Reason);
        Assert.False(await h.Bus.Published.Any<ISeparationPartyCompleted>(m => m.Context.Message.SeparationRecordId == separation));
        Assert.Single(h.Bus.Published.Select<ISeparationPartyFaulted>(), m => m.Context.Message.SeparationRecordId == separation);
        Assert.Null((await h.ReadAsync(login.Id)).IdpDisabledAt);
    }

    [Fact]
    public async Task Keycloak_down_is_retried_and_the_last_attempt_faults_with_its_cause()
    {
        await using var h = new Harness();
        await h.Bus.Start();
        var employee = Guid.NewGuid();
        var separation = Guid.NewGuid();
        var user = h.Kc.Add(IdentityLeaverService.ProvisionedUsername(employee), employee, true, "hr-employee");
        await h.LoginAsync(employee, user.Id);
        h.Kc.Down = true;

        await h.Bus.Bus.Publish<IExecuteSeparationParty>(Party(separation, employee));
        var fault = await PublishedAsync<ISeparationPartyFaulted>(h.Bus, m => m.SeparationRecordId == separation);
        Assert.Contains("لم يُجب Keycloak", fault.Reason);
        Assert.True(h.Kc.Calls.Count(c => c.Contains("openid-connect/token")) >= 2);
    }

    [Fact]
    public async Task A_disabled_sync_where_it_is_required_faults_the_party()
    {
        await using var h = new Harness(enabled: false, required: true);
        await h.Bus.Start();
        var employee = Guid.NewGuid();
        var separation = Guid.NewGuid();
        await h.LoginAsync(employee, null);

        await h.Bus.Bus.Publish<IExecuteSeparationParty>(Party(separation, employee));
        var fault = await PublishedAsync<ISeparationPartyFaulted>(h.Bus, m => m.SeparationRecordId == separation);
        Assert.Contains("المزامنة مع Keycloak معطّلة", fault.Reason);
    }

    [Fact]
    public async Task The_separation_safety_net_tests_the_confirmation_not_the_local_flag()
    {
        await using var h = new Harness();
        await h.Bus.Start();
        var employee = Guid.NewGuid();
        var user = h.Kc.Add(IdentityLeaverService.ProvisionedUsername(employee), employee, true, "hr-employee");
        // The local flag was cleared (as the old party did) but Keycloak was never told: the safety net must still cut off.
        var login = await h.LoginAsync(employee, user.Id, active: false);

        await h.Bus.Bus.Publish<ISeparationCompleted>(new
        {
            EmployeeId = employee,
            SeparationType = "Termination",
            EffectiveDate = DateTime.UtcNow.Date,
            OccurredAt = DateTime.UtcNow,
            SeparationRecordId = (Guid?)Guid.NewGuid(),
            SchemaVersion = 3
        });
        Assert.True(await h.Bus.Consumed.Any<ISeparationCompleted>());
        for (var i = 0; i < 100 && user.Enabled; i++)
            await Task.Delay(50);
        Assert.False(user.Enabled);
        Assert.NotNull((await h.ReadAsync(login.Id)).IdpDisabledAt);
    }

    [Fact]
    public async Task A_safety_net_failure_on_its_last_attempt_keeps_the_login_inactive_unconfirmed_and_is_not_rethrown()
    {
        await using var h = new Harness();
        await h.Bus.Start();
        var employee = Guid.NewGuid();
        var user = h.Kc.Add(IdentityLeaverService.ProvisionedUsername(employee), employee, true, "hr-employee");
        var login = await h.LoginAsync(employee, user.Id);
        h.Kc.FailWith["/role-mappings/realm"] = HttpStatusCode.Forbidden;

        await h.Bus.Bus.Publish<IEmployeeStatusChanged>(new { EmployeeId = employee, OldStatus = "Active", NewStatus = "Suspended" });
        Assert.True(await h.Bus.Consumed.Any<IEmployeeStatusChanged>());
        Assert.False(await h.Bus.Published.Any<Fault<IEmployeeStatusChanged>>());
        AuthUser saved;
        var waited = 0;
        do
        {
            await Task.Delay(50);
            saved = await h.ReadAsync(login.Id);
        }
        while (saved.IsActive && ++waited < 100);
        Assert.False(saved.IsActive);
        Assert.Null(saved.IdpDisabledAt);
        Assert.True(user.Enabled);
    }

    [Fact]
    public async Task A_status_back_to_active_never_gives_back_a_login_a_separation_took()
    {
        await using var h = new Harness();
        await h.Bus.Start();
        var employee = Guid.NewGuid();
        var separation = Guid.NewGuid();
        var user = h.Kc.Add(IdentityLeaverService.ProvisionedUsername(employee), employee, true, "hr-employee");
        var login = await h.LoginAsync(employee, user.Id);
        await h.Bus.Bus.Publish<IExecuteSeparationParty>(Party(separation, employee));
        await PublishedAsync<ISeparationPartyCompleted>(h.Bus, m => m.SeparationRecordId == separation);

        await h.Bus.Bus.Publish<IEmployeeStatusChanged>(new { EmployeeId = employee, OldStatus = "Terminated", NewStatus = "Active" });
        Assert.True(await h.Bus.Consumed.Any<IEmployeeStatusChanged>());
        await Task.Delay(300);
        Assert.False(user.Enabled);
        Assert.False((await h.ReadAsync(login.Id)).IsActive);
    }
}
