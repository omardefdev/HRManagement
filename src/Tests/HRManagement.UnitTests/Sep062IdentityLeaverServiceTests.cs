using System.Diagnostics.Metrics;
using System.Net;
using System.Text.Json;
using Auth.Directory.Domain.Entities;
using Auth.Directory.Infrastructure.Data;
using Auth.Directory.Infrastructure.Keycloak;
using Auth.Directory.Infrastructure.Services;
using HRManagement.ServiceDefaults.Messaging;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace HRManagement.UnitTests;

/// <summary>
/// PLAN-62 (§1, P-4, P-5): the leaver's cut-off in Keycloak with the real client over a fake Keycloak admin API (HTTP level): the order of
/// its steps, the snapshot committed before Keycloak is touched and reused by a retry, the confirmation, the failures and whether a retry
/// may cure them, the link by name and attribute, the compensation limited to what one separation took, and the reconciliation.
/// </summary>
public sealed class Sep062IdentityLeaverServiceTests
{
    internal sealed class Rig : IDisposable
    {
        private readonly ServiceProvider _root;
        private readonly IServiceScope _scope;

        public Rig(bool enabled = true, bool required = true, IDictionary<string, string?>? extra = null)
        {
            Configuration = Sep062FakeKeycloak.Configuration(enabled, required, extra);
            var dbName = "sep062-" + Guid.NewGuid().ToString("N");
            var services = new ServiceCollection()
                .AddLogging()
                .AddSingleton(Configuration)
                .AddDbContext<AuthDirectoryDbContext>(o => o.UseInMemoryDatabase(dbName))
                .AddSingleton<IKeycloakUserProvisioningService>(_ => Kc.Client(Configuration))
                .AddScoped<IIdentitySnapshotStore, IdentitySnapshotStore>()
                .AddScoped<IdentityLeaverService>()
                .AddScoped<IdentityLeaverReconciler>()
                .AddScoped<IdentityDriftQuery>()
                .AddScoped<IdentityProvisioningService>();
            _root = services.BuildServiceProvider();
            _scope = _root.CreateScope();
        }

        public Sep062FakeKeycloak Kc { get; } = new();
        public IConfiguration Configuration { get; }
        public IServiceProvider Services => _scope.ServiceProvider;
        public AuthDirectoryDbContext Db => Services.GetRequiredService<AuthDirectoryDbContext>();
        public IdentityLeaverService Leaver => Services.GetRequiredService<IdentityLeaverService>();

        /// <summary>What is committed: a new scope, a new context.</summary>
        public async Task<AuthUser> CommittedAsync(Guid id)
        {
            using var scope = _root.CreateScope();
            return await scope.ServiceProvider.GetRequiredService<AuthDirectoryDbContext>().AuthUsers.AsNoTracking().SingleAsync(u => u.Id == id);
        }

        public async Task<AuthUser> LoginAsync(Guid employeeId, string? keycloakUserId = null, bool active = true, string? username = null)
        {
            var login = new AuthUser
            {
                Username = username ?? IdentityLeaverService.ProvisionedUsername(employeeId),
                Email = $"{employeeId:N}@directory.local",
                PasswordHash = "EXTERNAL_KEYCLOAK",
                EmployeeId = employeeId,
                KeycloakUserId = keycloakUserId,
                IsActive = active
            };
            Db.AuthUsers.Add(login);
            await Db.SaveChangesAsync();
            return login;
        }

        public void Dispose()
        {
            _scope.Dispose();
            _root.Dispose();
        }
    }

    private static string[] Roles(AuthUser login) => JsonSerializer.Deserialize<string[]>(login.IdpRemovedRolesJson!)!;

    [Fact]
    public async Task The_cut_off_takes_the_roles_disables_the_user_ends_every_session_and_saves_only_after_Keycloak_confirms()
    {
        using var rig = new Rig();
        var employee = Guid.NewGuid();
        var separation = Guid.NewGuid();
        var user = rig.Kc.Add(IdentityLeaverService.ProvisionedUsername(employee), employee, true, "hr-employee", "payroll", "offline_access");
        user.Sessions = 2;
        user.OfflineClients.Add("hr-gateway-client");
        var login = await rig.LoginAsync(employee, user.Id);

        var result = await rig.Leaver.CutOffAsync(employee, separation);

        Assert.Equal("auth:idp-disabled:1", result.Evidence);
        Assert.False(user.Enabled);
        Assert.Equal(["default-roles-hrmanagement"], user.Roles);
        Assert.Equal(0, user.Sessions);
        Assert.Empty(user.OfflineClients);
        Assert.Equal("employee_id", Assert.Single(user.Attributes).Key);

        var saved = await rig.CommittedAsync(login.Id);
        Assert.False(saved.IsActive);
        Assert.NotNull(saved.IdpDisabledAt);
        Assert.Equal(separation, saved.IdpDisabledBySeparationId);
        Assert.Equal(["hr-employee", "offline_access", "payroll"], Roles(saved));

        // The order: snapshot read → roles removed → disabled → logout → grants revoked → confirmed (user read, sessions counted).
        var order = rig.Kc.Calls.Select(c => c.Split(' ')[0] + " " + c.Split('/').Last().Split('?')[0]).ToList();
        var removed = order.IndexOf("DELETE realm");
        var disabled = order.FindIndex(c => c.StartsWith("PUT ", StringComparison.Ordinal));
        var logout = order.IndexOf("POST logout");
        var revoked = order.IndexOf("DELETE hr-gateway-client");
        var sessions = order.LastIndexOf("GET sessions");
        Assert.True(removed < disabled && disabled < logout && logout < revoked && revoked < sessions, string.Join(" | ", order));
    }

    [Fact]
    public async Task The_snapshot_is_committed_before_Keycloak_is_touched_and_a_retry_reuses_it_never_overwrites_it()
    {
        using var rig = new Rig();
        var employee = Guid.NewGuid();
        var separation = Guid.NewGuid();
        var user = rig.Kc.Add(IdentityLeaverService.ProvisionedUsername(employee), employee, true, "hr-employee", "hr-admin");
        var login = await rig.LoginAsync(employee, user.Id);

        // The disable fails (5xx) after the roles were removed: transient, nothing confirmed — but the snapshot is already committed.
        rig.Kc.FailWith[$"PUT /admin/realms/hrmanagement/users/{user.Id}"] = HttpStatusCode.ServiceUnavailable;
        var failure = await Assert.ThrowsAsync<IdentityProviderUnavailableException>(() => rig.Leaver.CutOffAsync(employee, separation));
        Assert.True(MessagingFaults.IsTransient(failure));
        Assert.StartsWith("تعذّر تعطيل حساب الدخول في Keycloak", failure.Message);

        var afterFailure = await rig.CommittedAsync(login.Id);
        Assert.Equal(["hr-admin", "hr-employee"], Roles(afterFailure));
        Assert.Equal(separation, afterFailure.IdpDisabledBySeparationId);
        Assert.Null(afterFailure.IdpDisabledAt);
        Assert.True(afterFailure.IsActive);
        Assert.Equal(["default-roles-hrmanagement"], user.Roles);

        // The retry finds no role left to take, and keeps the first snapshot.
        rig.Kc.FailWith.Clear();
        var again = await rig.Leaver.CutOffAsync(employee, separation);
        Assert.Equal("auth:idp-disabled:1", again.Evidence);
        var done = await rig.CommittedAsync(login.Id);
        Assert.Equal(["hr-admin", "hr-employee"], Roles(done));
        Assert.NotNull(done.IdpDisabledAt);
        Assert.False(user.Enabled);
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized)]
    [InlineData(HttpStatusCode.Forbidden)]
    public async Task A_refused_admin_client_is_not_transient_and_names_its_cause(HttpStatusCode status)
    {
        using var rig = new Rig();
        var employee = Guid.NewGuid();
        var user = rig.Kc.Add(IdentityLeaverService.ProvisionedUsername(employee), employee, true, "hr-employee");
        await rig.LoginAsync(employee, user.Id);
        rig.Kc.FailWith["/role-mappings/realm"] = status;

        var failure = await Assert.ThrowsAsync<IdentityLifecycleException>(() => rig.Leaver.CutOffAsync(employee, Guid.NewGuid()));
        Assert.False(MessagingFaults.IsTransient(failure));
        Assert.Contains("directory-sync", failure.Message);
        Assert.True(user.Enabled);
    }

    [Fact]
    public async Task A_refused_token_is_not_transient()
    {
        using var rig = new Rig();
        var employee = Guid.NewGuid();
        var user = rig.Kc.Add(IdentityLeaverService.ProvisionedUsername(employee), employee, true, "hr-employee");
        await rig.LoginAsync(employee, user.Id);
        rig.Kc.FailWith["openid-connect/token"] = HttpStatusCode.Unauthorized;

        var failure = await Assert.ThrowsAsync<IdentityLifecycleException>(() => rig.Leaver.CutOffAsync(employee, Guid.NewGuid()));
        Assert.Contains("directory-sync", failure.Message);
    }

    [Fact]
    public async Task Keycloak_down_is_transient()
    {
        using var rig = new Rig();
        var employee = Guid.NewGuid();
        var user = rig.Kc.Add(IdentityLeaverService.ProvisionedUsername(employee), employee, true, "hr-employee");
        var login = await rig.LoginAsync(employee, user.Id);
        rig.Kc.Down = true;

        var failure = await Assert.ThrowsAsync<IdentityProviderUnavailableException>(() => rig.Leaver.CutOffAsync(employee, Guid.NewGuid()));
        Assert.True(MessagingFaults.IsTransient(failure));
        Assert.Contains("لم يُجب Keycloak", failure.Message);
        Assert.True((await rig.CommittedAsync(login.Id)).IsActive);
    }

    [Fact]
    public async Task A_user_that_stays_enabled_is_never_acknowledged()
    {
        using var rig = new Rig();
        var employee = Guid.NewGuid();
        var user = rig.Kc.Add(IdentityLeaverService.ProvisionedUsername(employee), employee, true, "hr-employee");
        var login = await rig.LoginAsync(employee, user.Id);
        rig.Kc.IgnoreDisable = true;

        var failure = await Assert.ThrowsAsync<IdentityLifecycleException>(() => rig.Leaver.CutOffAsync(employee, Guid.NewGuid()));
        Assert.Contains("بقي المستخدم مفعّلاً", failure.Message);
        Assert.Null((await rig.CommittedAsync(login.Id)).IdpDisabledAt);
    }

    [Fact]
    public async Task A_disabled_sync_faults_where_it_is_required_and_falls_back_to_the_local_login_where_it_is_not()
    {
        var employee = Guid.NewGuid();
        using (var required = new Rig(enabled: false, required: true))
        {
            await required.LoginAsync(employee);
            var failure = await Assert.ThrowsAsync<IdentityLifecycleException>(() => required.Leaver.CutOffAsync(employee, Guid.NewGuid()));
            Assert.Contains("المزامنة مع Keycloak معطّلة", failure.Message);
            Assert.Empty(required.Kc.Calls);
        }

        using var optional = new Rig(enabled: false, required: false);
        var separation = Guid.NewGuid();
        var login = await optional.LoginAsync(employee);
        var result = await optional.Leaver.CutOffAsync(employee, separation);
        Assert.Equal("auth:local-only:1", result.Evidence);
        var saved = await optional.CommittedAsync(login.Id);
        Assert.False(saved.IsActive);
        Assert.Equal(separation, saved.IdpDisabledBySeparationId);
        Assert.Empty(optional.Kc.Calls);
    }

    [Fact]
    public async Task A_login_with_no_link_is_linked_by_its_own_username_only_when_the_user_carries_the_employee()
    {
        using var rig = new Rig();
        var employee = Guid.NewGuid();
        var user = rig.Kc.Add(IdentityLeaverService.ProvisionedUsername(employee), employee, true, "hr-employee");
        var login = await rig.LoginAsync(employee);

        Assert.Equal("auth:idp-disabled:1", (await rig.Leaver.CutOffAsync(employee, Guid.NewGuid())).Evidence);
        Assert.Equal(user.Id, (await rig.CommittedAsync(login.Id)).KeycloakUserId);
        Assert.False(user.Enabled);

        // A user of that name that carries another employee (or none) is never taken: left enabled, listed, the login deactivated.
        var other = Guid.NewGuid();
        var stranger = rig.Kc.Add(IdentityLeaverService.ProvisionedUsername(other), Guid.NewGuid(), true, "hr-employee");
        var otherLogin = await rig.LoginAsync(other);
        var result = await rig.Leaver.CutOffAsync(other, Guid.NewGuid());
        Assert.Equal("auth:idp-disabled:0;auth:unlinked:1", result.Evidence);
        Assert.True(stranger.Enabled);
        Assert.Contains("hr-employee", stranger.Roles);
        var saved = await rig.CommittedAsync(otherLogin.Id);
        Assert.False(saved.IsActive);
        Assert.Null(saved.KeycloakUserId);
        Assert.Null(saved.IdpDisabledAt);
    }

    [Fact]
    public async Task An_already_disabled_user_is_left_as_it_is_and_a_login_with_no_user_is_deactivated_and_listed()
    {
        using var rig = new Rig();
        var employee = Guid.NewGuid();
        var separation = Guid.NewGuid();
        var disabled = rig.Kc.Add("sec-disabled", employee, false, "hr-employee");
        var secured = await rig.LoginAsync(employee, disabled.Id, active: false, username: "sec-disabled");
        var noUser = await rig.LoginAsync(employee, username: "emp-without-user");

        var result = await rig.Leaver.CutOffAsync(employee, separation);

        Assert.Equal("auth:idp-disabled:0;auth:already-disabled:1;auth:no-idp-user:1", result.Evidence);
        Assert.Contains("hr-employee", disabled.Roles);
        var savedSecured = await rig.CommittedAsync(secured.Id);
        Assert.Null(savedSecured.IdpRemovedRolesJson);
        Assert.Null(savedSecured.IdpDisabledBySeparationId);
        // Confirmed disabled (by Keycloak's own reading), owned by no separation: the reconciliation watches it from now on.
        Assert.False(savedSecured.IsActive);
        Assert.NotNull(savedSecured.IdpDisabledAt);
        Assert.False(disabled.Enabled);
        var savedNoUser = await rig.CommittedAsync(noUser.Id);
        Assert.False(savedNoUser.IsActive);
        Assert.Equal(separation, savedNoUser.IdpDisabledBySeparationId);
        Assert.Null(savedNoUser.IdpDisabledAt);
    }

    [Fact]
    public async Task The_drift_report_lists_confirmed_and_never_cut_off_leavers_enabled_in_Keycloak()
    {
        using var rig = new Rig();
        var confirmedEnabled = rig.Kc.Add("confirmed-enabled", Guid.NewGuid(), true, "hr-employee");
        var confirmedLogin = await rig.LoginAsync(Guid.NewGuid(), confirmedEnabled.Id, active: false, username: "confirmed-enabled");
        var neverCutOff = rig.Kc.Add("never-cut-off", Guid.NewGuid(), true, "hr-employee");
        await rig.LoginAsync(Guid.NewGuid(), neverCutOff.Id, active: false, username: "never-cut-off");
        var stillDisabled = rig.Kc.Add("still-disabled", Guid.NewGuid(), false);
        var stillDisabledLogin = await rig.LoginAsync(Guid.NewGuid(), stillDisabled.Id, active: false, username: "still-disabled");
        var working = rig.Kc.Add("working", Guid.NewGuid(), true, "hr-employee");
        await rig.LoginAsync(Guid.NewGuid(), working.Id, username: "working");
        foreach (var login in await rig.Db.AuthUsers.Where(u => u.Id == confirmedLogin.Id || u.Id == stillDisabledLogin.Id).ToListAsync())
            login.IdpDisabledAt = DateTime.UtcNow;
        await rig.Db.SaveChangesAsync();

        var report = await rig.Services.GetRequiredService<IdentityDriftQuery>().ReadAsync();

        Assert.Equal(["confirmed-enabled", "never-cut-off"], report.LeaversEnabledInKeycloak.Select(l => l.Username).Order(StringComparer.Ordinal));
        Assert.Equal("مفعّل في Keycloak", report.LeaversEnabledInKeycloak.Single(l => l.Username == "confirmed-enabled").Detail);
        Assert.Contains("لم يُقطع وصوله بعد", report.LeaversEnabledInKeycloak.Single(l => l.Username == "never-cut-off").Detail);
    }

    [Fact]
    public async Task No_login_and_no_provisioned_user_is_no_account()
    {
        using var rig = new Rig();
        var result = await rig.Leaver.CutOffAsync(Guid.NewGuid(), Guid.NewGuid());
        Assert.Equal("auth:no-account", result.Evidence);
    }

    [Fact]
    public async Task The_cut_off_is_idempotent()
    {
        using var rig = new Rig();
        var employee = Guid.NewGuid();
        var separation = Guid.NewGuid();
        var user = rig.Kc.Add(IdentityLeaverService.ProvisionedUsername(employee), employee, true, "hr-employee");
        await rig.LoginAsync(employee, user.Id);
        await rig.Leaver.CutOffAsync(employee, separation);
        rig.Kc.Calls.Clear();

        var again = await rig.Leaver.CutOffAsync(employee, separation);

        Assert.Equal("auth:idp-disabled:1", again.Evidence);
        Assert.DoesNotContain(rig.Kc.Calls, c => !c.StartsWith("GET ", StringComparison.Ordinal) && !c.Contains("openid-connect/token"));
    }

    [Fact]
    public async Task The_compensation_gives_back_only_what_its_separation_took_with_the_roles_exactly()
    {
        using var rig = new Rig();
        var employee = Guid.NewGuid();
        var separation = Guid.NewGuid();
        var user = rig.Kc.Add(IdentityLeaverService.ProvisionedUsername(employee), employee, true, "hr-employee", "payroll");
        user.Attributes["tenant_id"] = [Guid.NewGuid().ToString("D")];
        var login = await rig.LoginAsync(employee, user.Id);
        var secured = rig.Kc.Add("secured", employee, false, "hr-admin");
        var securedLogin = await rig.LoginAsync(employee, secured.Id, active: false, username: "secured");
        await rig.Leaver.CutOffAsync(employee, separation);

        // Another separation's compensation gives back nothing.
        Assert.Equal(0, await rig.Leaver.RestoreAsync(employee, Guid.NewGuid()));
        Assert.False(user.Enabled);

        Assert.Equal(1, await rig.Leaver.RestoreAsync(employee, separation));
        Assert.True(user.Enabled);
        Assert.Equal(["default-roles-hrmanagement", "hr-employee", "payroll"], user.Roles.OrderBy(r => r, StringComparer.Ordinal));
        Assert.Equal(2, user.Attributes.Count);
        var restored = await rig.CommittedAsync(login.Id);
        Assert.True(restored.IsActive);
        Assert.Null(restored.IdpDisabledAt);
        Assert.Null(restored.IdpDisabledBySeparationId);
        Assert.Null(restored.IdpRemovedRolesJson);

        // The login disabled for security before the separation stays disabled, with its roles.
        Assert.False(secured.Enabled);
        Assert.False((await rig.CommittedAsync(securedLogin.Id)).IsActive);
    }

    [Fact]
    public async Task A_status_change_never_gives_back_a_login_a_separation_took_but_a_suspension_ends_as_before()
    {
        using var rig = new Rig();
        var leaver = Guid.NewGuid();
        var leaverUser = rig.Kc.Add(IdentityLeaverService.ProvisionedUsername(leaver), leaver, true, "hr-employee");
        await rig.LoginAsync(leaver, leaverUser.Id);
        await rig.Leaver.CutOffAsync(leaver, Guid.NewGuid());
        Assert.Equal(0, await rig.Leaver.ReturnAfterStatusAsync(leaver));
        Assert.False(leaverUser.Enabled);

        var suspended = Guid.NewGuid();
        var suspendedUser = rig.Kc.Add(IdentityLeaverService.ProvisionedUsername(suspended), suspended, true, "hr-employee");
        var login = await rig.LoginAsync(suspended, suspendedUser.Id);
        await rig.Leaver.CutOffAsync(suspended, null);
        Assert.False(suspendedUser.Enabled);
        Assert.Equal(1, await rig.Leaver.ReturnAfterStatusAsync(suspended));
        Assert.True(suspendedUser.Enabled);
        Assert.Contains("hr-employee", suspendedUser.Roles);
        Assert.True((await rig.CommittedAsync(login.Id)).IsActive);
    }

    [Fact]
    public async Task The_reconciliation_disables_a_leaver_found_enabled_counts_it_and_lists_a_login_with_no_user()
    {
        using var rig = new Rig(extra: new Dictionary<string, string?>
        {
            ["Keycloak:DirectorySync:ReconcileExcludedUsernames:0"] = "negative-disabled"
        });
        var leaver = Guid.NewGuid();
        var user = rig.Kc.Add(IdentityLeaverService.ProvisionedUsername(leaver), leaver, true, "hr-employee");
        await rig.LoginAsync(leaver, user.Id);
        await rig.Leaver.CutOffAsync(leaver, Guid.NewGuid());
        user.Enabled = true;
        user.Roles.Add("hr-admin");

        var withoutUser = await rig.LoginAsync(Guid.NewGuid(), active: false, username: "emp-no-kc");
        var excludedUser = rig.Kc.Add("negative-disabled", Guid.NewGuid(), true);
        var excluded = await rig.LoginAsync(Guid.Parse(excludedUser.Attributes["employee_id"][0]), excludedUser.Id, active: false, username: "negative-disabled");
        var noEmployee = rig.Kc.Add("no-employee-login", null, true);
        rig.Db.AuthUsers.Add(new AuthUser { Username = "no-employee-login", Email = "x@local", PasswordHash = "EXTERNAL_KEYCLOAK", KeycloakUserId = noEmployee.Id, IsActive = false });
        await rig.Db.SaveChangesAsync();

        long drift = 0;
        using var listener = new MeterListener();
        listener.InstrumentPublished = (instrument, l) =>
        {
            if (instrument.Meter.Name == IdentityLifecycleMetrics.MeterName && instrument.Name == "identity_leaver_drift_total")
                l.EnableMeasurementEvents(instrument);
        };
        listener.SetMeasurementEventCallback<long>((_, value, _, _) => Interlocked.Add(ref drift, value));
        listener.Start();

        var summary = await rig.Services.GetRequiredService<IdentityLeaverReconciler>().RunAsync("unit", CancellationToken.None);

        Assert.Equal(1, summary.Drift);
        Assert.Equal(1, Interlocked.Read(ref drift));
        Assert.False(user.Enabled);
        Assert.Equal(["default-roles-hrmanagement"], user.Roles);
        Assert.Equal(1, summary.WithoutKeycloakUser);
        Assert.True(excludedUser.Enabled);
        Assert.True(noEmployee.Enabled);
        Assert.Contains(summary.NeedsAttention, i => i.AuthUserId == withoutUser.Id && i.Reason == IdentityLeaverReconciler.NoKeycloakUserReason);
        Assert.DoesNotContain(summary.NeedsAttention, i => i.AuthUserId == excluded.Id);
        Assert.DoesNotContain(rig.Kc.Users, u => u.Username == "emp-no-kc");
    }
}
