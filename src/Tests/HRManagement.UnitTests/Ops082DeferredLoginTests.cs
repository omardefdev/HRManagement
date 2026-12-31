using Auth.Directory.Domain.Entities;
using Auth.Directory.Infrastructure.Consumers;
using Auth.Directory.Infrastructure.Data;
using Auth.Directory.Infrastructure.Keycloak;
using Auth.Directory.Infrastructure.Services;
using HRManagement.MessageContracts.Commands;
using HRManagement.MessageContracts.Events;
using MassTransit;
using MassTransit.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace HRManagement.UnitTests;

/// <summary>The names of the imported logins, counted here: the sequence is the database's (Ops082ProvisionBatchPostgresTests).</summary>
internal sealed class Ops082ImportedNames : IImportedLoginNames
{
    private long _last = ImportedLoginNames.First - 1;

    public Task<string> NextAsync(CancellationToken ct) => Task.FromResult(ImportedLoginNames.Format(Interlocked.Increment(ref _last)));
}

/// <summary>
/// PLAN-82 (P-9): the login of an imported employee, over the consumers the service runs and a Keycloak in memory: deferred when his file asked
/// for no account, provisioned when it did, untouched by a second delivery, given back by a rehire in either order of its two events, and ended
/// by a separation without a Keycloak user.
/// </summary>
public sealed class Ops082DeferredLoginTests
{
    private const string FirstName = "e1000001";

    private sealed class Harness : IAsyncDisposable
    {
        private readonly ServiceProvider _provider;

        public Harness()
        {
            var configuration = Sep062FakeKeycloak.Configuration();
            var dbName = "ops082-login-" + Guid.NewGuid().ToString("N");
            _provider = new ServiceCollection()
                .AddLogging()
                .AddSingleton(configuration)
                .AddDbContext<AuthDirectoryDbContext>(o => o.UseInMemoryDatabase(dbName))
                .AddSingleton<IKeycloakUserProvisioningService>(_ => Kc.Client(configuration))
                .AddScoped<IIdentitySnapshotStore, IdentitySnapshotStore>()
                .AddScoped<IdentityLeaverService>()
                .AddScoped<IdentityLeaverReconciler>()
                .AddScoped<IdentityDriftQuery>()
                .AddScoped<IdentityProvisioningService>()
                .AddSingleton<IImportedLoginNames, Ops082ImportedNames>()
                .AddMassTransitTestHarness(x =>
                {
                    // How long a wait for a message lasts on a loaded machine; nothing here waits for silence.
                    x.SetTestTimeouts(TimeSpan.FromMinutes(1), TimeSpan.FromSeconds(30));
                    x.AddConsumer<EmployeeCreatedConsumer>();
                    x.AddConsumer<EmployeeStatusChangedConsumer>();
                    x.AddConsumer<IdentityProvisionRequestedConsumer, IdentityProvisionRequestedConsumerDefinition>();
                })
                .BuildServiceProvider(true);
            Bus = _provider.GetRequiredService<ITestHarness>();
        }

        public Sep062FakeKeycloak Kc { get; } = new();
        public ITestHarness Bus { get; }
        public Guid Employee { get; } = Guid.NewGuid();
        public Guid Agency { get; } = Guid.NewGuid();
        public Guid Unit { get; } = Guid.NewGuid();

        /// <summary>The event, taken whole: the consumers have finished with it when this returns.</summary>
        public async Task CreatedAsync(Guid? import, bool? provision, Guid? unit = null)
        {
            var id = NewId.NextGuid();
            await Bus.Bus.Publish<IEmployeeCreated>(new
            {
                EmployeeId = Employee,
                FullName = "سامر الأحمد",
                NationalId = "-",
                EmploymentType = "Permanent",
                PrimaryOrgUnitId = (Guid?)(unit ?? Unit),
                TenantId = (Guid?)Agency,
                ImportId = import,
                ProvisionIdentity = provision,
            }, c => c.MessageId = id);
            Assert.True(await Bus.GetConsumerHarness<EmployeeCreatedConsumer>().Consumed.Any<IEmployeeCreated>(m => m.Context.MessageId == id));
        }

        public async Task RehiredAsync()
        {
            await Bus.Bus.Publish<IEmployeeStatusChanged>(new { EmployeeId = Employee, OldStatus = "Terminated", NewStatus = "PendingActivation", TenantId = (Guid?)Agency });
            Assert.True(await Bus.GetConsumerHarness<EmployeeStatusChangedConsumer>().Consumed.Any<IEmployeeStatusChanged>());
        }

        public async Task<T> WithAsync<T>(Func<IServiceProvider, Task<T>> work)
        {
            await using var scope = _provider.CreateAsyncScope();
            return await work(scope.ServiceProvider);
        }

        public Task<AuthUser> LoginAsync() =>
            WithAsync(sp => sp.GetRequiredService<AuthDirectoryDbContext>().AuthUsers.AsNoTracking().SingleAsync(u => u.EmployeeId == Employee));

        public Task<int> SeparateAsync() => WithAsync(async sp =>
            (await sp.GetRequiredService<IdentityLeaverService>().CutOffAsync(Employee, Guid.NewGuid())).NoIdpUser);

        public Task<int> AddEntryAsync() => WithAsync(async sp =>
        {
            var db = sp.GetRequiredService<AuthDirectoryDbContext>();
            db.DirectoryEntries.Add(new DirectoryEntry { TenantId = Agency, EmployeeId = Employee, DisplayName = "سامر الأحمد", PrimaryOrgUnitId = Unit });
            return await db.SaveChangesAsync();
        });

        public async ValueTask DisposeAsync()
        {
            await Bus.Stop();
            await _provider.DisposeAsync();
        }
    }

    private static async Task<Harness> StartAsync()
    {
        var harness = new Harness();
        await harness.Bus.Start();
        return harness;
    }

    [Fact]
    public async Task An_import_that_asks_for_no_account_makes_a_deferred_login_and_calls_nobody()
    {
        await using var h = await StartAsync();
        var import = Guid.NewGuid();
        await h.CreatedAsync(import, false);
        var login = await h.LoginAsync();
        Assert.Equal((IdpProvisioningStatuses.Deferred, FirstName, true, (Guid?)h.Unit, h.Agency, null),
            (login.IdpProvisioningStatus, login.Username, login.IsActive, login.ScopeOrgUnitId, login.TenantId, login.KeycloakUserId));

        // The same event a second time: one login, its name kept, and still nobody asked.
        await h.CreatedAsync(import, false);
        Assert.Equal(login.Id, (await h.LoginAsync()).Id);
        Assert.Empty(h.Kc.Calls);

        // It is no drift and no failure: it is counted apart.
        var drift = await h.WithAsync(sp => sp.GetRequiredService<IdentityDriftQuery>().ReadAsync());
        Assert.Equal((1, 0), (drift.DeferredLogins, drift.FailedProvisionings.Count));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(null)]
    public async Task An_import_that_asks_for_the_account_or_says_nothing_gets_it_at_once_under_the_short_name(bool? provision)
    {
        await using var h = await StartAsync();
        await h.CreatedAsync(Guid.NewGuid(), provision);
        var login = await h.LoginAsync();
        var user = Assert.Single(h.Kc.Users);
        Assert.Equal((IdpProvisioningStatuses.Succeeded, FirstName, user.Id), (login.IdpProvisioningStatus, login.Username, login.KeycloakUserId));
        Assert.Equal((FirstName, h.Employee.ToString("D"), h.Agency.ToString("D"), h.Unit.ToString("D")),
            (user.Username, user.Attributes["employee_id"][0], user.Attributes["tenant_id"][0], user.Attributes["scope_org_unit_id"][0]));
        Assert.Null(user.Password);
    }

    [Fact]
    public async Task A_hire_keeps_the_name_and_the_provisioning_it_always_had()
    {
        await using var h = await StartAsync();
        await h.CreatedAsync(null, null);
        var login = await h.LoginAsync();
        Assert.Equal((IdentityLeaverService.ProvisionedUsername(h.Employee), IdpProvisioningStatuses.Succeeded), (login.Username, login.IdpProvisioningStatus));
    }

    [Fact]
    public async Task A_hires_event_for_a_deferred_login_provisions_it_where_he_is_hired()
    {
        await using var h = await StartAsync();
        await h.CreatedAsync(Guid.NewGuid(), false);
        var unit = Guid.NewGuid();
        await h.CreatedAsync(null, null, unit);
        var login = await h.LoginAsync();
        Assert.Equal((IdpProvisioningStatuses.Succeeded, FirstName, (Guid?)unit), (login.IdpProvisioningStatus, login.Username, login.ScopeOrgUnitId));
        Assert.Equal(unit.ToString("D"), Assert.Single(h.Kc.Users).Attributes["scope_org_unit_id"][0]);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_deferred_login_that_left_is_provisioned_by_a_rehire_whichever_event_comes_first(bool hireFirst)
    {
        await using var h = await StartAsync();
        await h.AddEntryAsync();
        await h.CreatedAsync(Guid.NewGuid(), false);

        // The separation ends it here and finds no Keycloak user; the reconciliation has nothing to ask about him.
        Assert.Equal(1, await h.SeparateAsync());
        Assert.False((await h.LoginAsync()).IsActive);
        Assert.Empty(await h.WithAsync(sp => sp.GetRequiredService<IdentityLeaverReconciler>().NeedsAttentionAsync()));
        Assert.Empty(h.Kc.Users);

        if (hireFirst)
        {
            await h.CreatedAsync(null, null);
            Assert.Empty(h.Kc.Users);
        }

        await h.RehiredAsync();
        Assert.True(await h.Bus.Consumed.Any<IIdentityProvisionRequested>());
        if (!hireFirst)
            await h.CreatedAsync(null, null);
        var login = await h.LoginAsync();
        Assert.Equal((IdpProvisioningStatuses.Succeeded, true, FirstName), (login.IdpProvisioningStatus, login.IsActive, login.Username));
        Assert.Equal(login.KeycloakUserId, Assert.Single(h.Kc.Users).Id);
    }

    [Fact]
    public async Task A_user_who_carries_no_employee_is_taken_only_under_a_name_the_directory_makes()
    {
        using var rig = new Sep062IdentityLeaverServiceTests.Rig();
        var provisioning = rig.Services.GetRequiredService<IdentityProvisioningService>();
        // The realm dropped his attributes at the creation, before the answer was read: the name is his alone.
        var left = rig.Kc.Add(FirstName);
        var his = await rig.LoginAsync(Guid.NewGuid(), username: FirstName);
        his.TenantId = Guid.NewGuid();
        Assert.True(await provisioning.EnsureAsync(his));
        Assert.Equal(left.Id, his.KeycloakUserId);

        // The same user under a name anybody may have is somebody else.
        rig.Kc.Add("samer");
        var other = await rig.LoginAsync(Guid.NewGuid(), username: "samer");
        other.TenantId = Guid.NewGuid();
        await Assert.ThrowsAsync<IdentityLifecycleException>(() => provisioning.EnsureAsync(other));
        Assert.Null(other.KeycloakUserId);
    }

    [Theory]
    [InlineData("e1000001", true)]
    [InlineData("E1000001", true)]
    [InlineData("e10000010", true)]
    [InlineData("e100000", false)]
    [InlineData("e1000001x", false)]
    [InlineData("u_1000001", false)]
    [InlineData(null, false)]
    public void An_imported_name_is_an_e_and_seven_digits_or_more(string? name, bool one) => Assert.Equal(one, ImportedLoginNames.IsOne(name));
}
