using System.Net;
using System.Reflection;
using System.Text.RegularExpressions;
using Auth.Directory.Domain.Entities;
using Auth.Directory.Infrastructure.Consumers;
using Auth.Directory.Infrastructure.Data;
using Auth.Directory.Infrastructure.Keycloak;
using Auth.Directory.Infrastructure.Services;
using Auth.Directory.Web.Controllers;
using HRManagement.MessageContracts.Commands;
using HRManagement.MessageContracts.Events;
using HRManagement.ServiceDefaults;
using HRManagement.SharedKernel.Entities;
using HRManagement.SharedKernel.Tenancy;
using HRManagement.UnitTests;
using MassTransit;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Moq;
using DirectoryHost = HRManagement.IntegrationTests.Iam052PgServiceHost<Auth.Directory.Web.Controllers.AuthUsersController, Auth.Directory.Infrastructure.Data.AuthDirectoryDbContext>;

namespace HRManagement.IntegrationTests;

/// <summary>
/// PLAN-82 (P-9): the logins in stages on PostgreSQL — the consumers and the batches over the service's own context as its application role under
/// forced row security, Keycloak in memory behind the service's own client, and the pages on Auth.Directory.Web itself.
/// </summary>
[Collection("PostgreSql")]
public sealed class Ops082ProvisionBatchPostgresTests(PostgreSqlFixture fixture)
{
    /// <summary>The directory's services over one database for one agency; what is published is recorded, and a test delivers it.</summary>
    private sealed class Rig : IAsyncDisposable
    {
        private readonly ServiceProvider _services;

        private Rig(string app)
        {
            var configuration = Sep062FakeKeycloak.Configuration();
            var services = new ServiceCollection();
            services.AddLogging();
            services.AddSingleton(configuration);
            services.AddHttpContextAccessor();
            services.AddTenantContext();
            services.AddDbContext<AuthDirectoryDbContext>((sp, o) => o.UseNpgsql(app).AddInterceptors(
                sp.GetRequiredService<TenantIdStampInterceptor>(), sp.GetRequiredService<NpgsqlTenantSessionInterceptor>()));
            var publisher = DispatchProxy.Create<IPublishEndpoint, Ops082CoreHost.Recorder>();
            ((Ops082CoreHost.Recorder)(object)publisher).Messages = Messages;
            services.AddSingleton(publisher);
            services.AddSingleton<IKeycloakUserProvisioningService>(_ => Kc.Client(configuration));
            services.AddScoped<IdentityProvisioningService>();
            services.AddScoped<IImportedLoginNames, ImportedLoginNames>();
            services.AddScoped<LoginDirectory>();
            services.AddScoped<IdentityProvisioningBatches>();
            services.AddScoped<EmployeeCreatedConsumer>();
            services.AddScoped<OrgUnitChangedConsumer>();
            services.AddScoped<IdentityProvisionRequestedConsumer>();
            _services = services.BuildServiceProvider();
        }

        public Guid Agency { get; } = Guid.NewGuid();
        public Guid Officer { get; } = Guid.NewGuid();
        public Sep062FakeKeycloak Kc { get; } = new();
        public List<(string Contract, object Values)> Messages { get; } = [];

        public static async Task<Rig> StartAsync(PostgreSqlFixture fixture) =>
            new((await Arc081Pg.DatabaseAsync<AuthDirectoryDbContext>(fixture, "ops082dir", o => new AuthDirectoryDbContext(o))).App);

        public async Task<T> InScopeAsync<T>(Func<IServiceProvider, Task<T>> work, Guid? agency = null)
        {
            using (TenantIdFlow.Enter(agency ?? Agency))
            {
                await using var scope = _services.CreateAsyncScope();
                return await work(scope.ServiceProvider);
            }
        }

        public Task<T> WithAsync<T>(Func<AuthDirectoryDbContext, Task<T>> work, Guid? agency = null) =>
            InScopeAsync(sp => work(sp.GetRequiredService<AuthDirectoryDbContext>()), agency);

        /// <summary>A message as the bus delivers it: in the agency, inside the transaction its inbox opens.</summary>
        public Task DeliverAsync<TConsumer, T>(T message) where TConsumer : class, IConsumer<T> where T : class => InScopeAsync(async sp =>
        {
            var context = new Mock<ConsumeContext<T>> { DefaultValue = DefaultValue.Mock };
            context.SetupGet(c => c.Message).Returns(message);
            context.SetupGet(c => c.CancellationToken).Returns(CancellationToken.None);
            await using var transaction = await sp.GetRequiredService<AuthDirectoryDbContext>().Database.BeginTransactionAsync();
            await sp.GetRequiredService<TConsumer>().Consume(context.Object);
            await transaction.CommitAsync();
            return 0;
        });

        public async Task<Guid> UnitAsync(string name, Guid? parent = null)
        {
            var id = Guid.NewGuid();
            var path = parent is null ? "/" : await WithAsync(db => db.OrgUnitSnapshots.Where(u => u.Id == parent).Select(u => u.MaterializedPath).SingleAsync());
            await DeliverAsync<OrgUnitChangedConsumer, IOrgUnitChanged>(Mock.Of<IOrgUnitChanged>(m =>
                m.OrgUnitId == id && m.TenantId == Agency && m.ParentId == parent && m.Code == name && m.NameAr == name && m.MaterializedPath == $"{path}{id:D}/"));
            return id;
        }

        /// <summary>An employee an import brought: his event, and his directory entry as IT.Infra writes it.</summary>
        public async Task<Guid> ImportedAsync(string name, Guid unit, bool withEntry = true)
        {
            var employee = Guid.NewGuid();
            await DeliverAsync<EmployeeCreatedConsumer, IEmployeeCreated>(Mock.Of<IEmployeeCreated>(m =>
                m.EmployeeId == employee && m.FullName == name && m.TenantId == Agency && m.PrimaryOrgUnitId == unit
                && m.ImportId == (Guid?)Guid.NewGuid() && m.ProvisionIdentity == false));
            if (withEntry)
                await EntryAsync(employee, name, unit);
            return employee;
        }

        public Task<int> EntryAsync(Guid employee, string name, Guid unit) => WithAsync(db =>
        {
            db.DirectoryEntries.Add(new DirectoryEntry { TenantId = Agency, EmployeeId = employee, DisplayName = name, PrimaryOrgUnitId = unit });
            return db.SaveChangesAsync();
        });

        public Task<ProvisioningStart> StartBatchAsync(LoginChoice choice) => InScopeAsync(async sp =>
            await sp.GetRequiredService<IdentityProvisioningBatches>().StartAsync(await sp.GetRequiredService<LoginDirectory>().ChosenAsync(choice, default), Officer, default));

        public Task<ProvisioningBatchLine?> BatchAsync(Guid id) => InScopeAsync(sp => sp.GetRequiredService<IdentityProvisioningBatches>().FindAsync(id, default));

        public IReadOnlyList<Guid> Asked() =>
            [.. Messages.Where(m => m.Contract == nameof(IIdentityProvisionRequested)).Select(m => Ops082CoreHost.Value<Guid>(m.Values, "LoginId"))];

        /// <summary>Delivers what was asked for, once.</summary>
        public async Task RunAsync()
        {
            var asked = Asked();
            Messages.Clear();
            foreach (var login in asked)
                await DeliverAsync<IdentityProvisionRequestedConsumer, IIdentityProvisionRequested>(Mock.Of<IIdentityProvisionRequested>(m => m.LoginId == login && m.TenantId == Agency));
        }

        public Task<AuthUser> LoginAsync(Guid employee) => WithAsync(db => db.AuthUsers.AsNoTracking().SingleAsync(u => u.EmployeeId == employee));

        public async ValueTask DisposeAsync() => await _services.DisposeAsync();
    }

    [Trait("Category", "Testcontainers")]
    [SkippableFact]
    public async Task A_unit_and_what_is_under_it_is_provisioned_one_message_a_login_and_a_failure_is_kept_and_repeated()
    {
        Skip.IfNot(RealInfra.IsEnabled);
        await using var rig = await Rig.StartAsync(fixture);
        var root = await rig.UnitAsync("المديرية");
        var branch = await rig.UnitAsync("الفرع", root);
        var section = await rig.UnitAsync("القسم", branch);
        var elsewhere = await rig.UnitAsync("فرع آخر", root);
        var inBranch = await rig.ImportedAsync("سامر الأحمد", branch);
        var inSection = await rig.ImportedAsync("ليلى حسن", section);
        var moved = await rig.ImportedAsync("رنا علي", elsewhere);
        var nameless = await rig.ImportedAsync("هاني", section, withEntry: false);
        var outside = await rig.ImportedAsync("وائل", elsewhere);
        // A transfer empties the login's own unit and keeps the entry's right (PLAN-52): he is in the section now.
        await rig.WithAsync(async db =>
        {
            await db.AuthUsers.Where(u => u.EmployeeId == moved).ExecuteUpdateAsync(s => s.SetProperty(u => u.ScopeOrgUnitId, (Guid?)null));
            return await db.DirectoryEntries.Where(e => e.EmployeeId == moved).ExecuteUpdateAsync(s => s.SetProperty(e => e.PrimaryOrgUnitId, section));
        });
        Assert.Empty(rig.Kc.Calls);

        var started = await rig.StartBatchAsync(new LoginChoice { All = true, UnitId = branch, State = LoginProvisioningState.Deferred });
        Assert.Equal((4, (string?)null), (started.Count, started.Refusal));
        var chosen = new[] { inBranch, inSection, moved, nameless };
        var logins = await rig.WithAsync(db => db.AuthUsers.AsNoTracking().Where(u => chosen.Contains(u.EmployeeId!.Value)).ToListAsync());
        Assert.Equal(logins.Select(l => l.Id).Order(), rig.Asked().Order());
        Assert.All(logins, l => Assert.Equal((IdpProvisioningStatuses.Pending, started.BatchId), (l.IdpProvisioningStatus, l.IdpProvisioningBatchId)));
        Assert.Equal(IdpProvisioningStatuses.Deferred, (await rig.LoginAsync(outside)).IdpProvisioningStatus);
        // Asked for already: a second start finds nobody.
        Assert.Equal(IdentityProvisioningBatches.NothingMessage, (await rig.StartBatchAsync(new LoginChoice { All = true, UnitId = branch })).Refusal);

        await rig.RunAsync();
        var batch = await rig.BatchAsync(started.BatchId!.Value);
        Assert.Equal((4, 3, 0, 1, ProvisioningBatchState.WithFailures, rig.Officer),
            (batch!.Batch.Requested, batch.Succeeded, batch.Waiting, batch.Failed, batch.State, batch.Batch.RequestedBy));
        var failed = await rig.LoginAsync(nameless);
        Assert.Contains(IdentityProvisionRequestedConsumer.WithoutEntryMessage, failed.IdpProvisioningError);
        // What Keycloak holds is the directory's: the agency, the employee and his present unit.
        var user = rig.Kc.Find((await rig.LoginAsync(moved)).KeycloakUserId!)!;
        Assert.Equal((rig.Agency.ToString("D"), moved.ToString("D"), section.ToString("D")),
            (user.Attributes["tenant_id"][0], user.Attributes["employee_id"][0], user.Attributes["scope_org_unit_id"][0]));
        Assert.Matches("^e1[0-9]{6}$", user.Username);

        await rig.EntryAsync(nameless, "هاني", section);
        var again = await rig.InScopeAsync(sp => sp.GetRequiredService<IdentityProvisioningBatches>().RetryFailedAsync(started.BatchId.Value, rig.Officer, default));
        Assert.Equal((1, (string?)null), (again.Count, again.Refusal));
        Assert.Equal([failed.Id], rig.Asked());
        await rig.RunAsync();
        batch = await rig.BatchAsync(started.BatchId.Value);
        Assert.Equal((4, 0, 0, ProvisioningBatchState.Finished), (batch!.Succeeded, batch.Waiting, batch.Failed, batch.State));
        Assert.Equal(4, rig.Kc.Users.Count);

        // A message that comes twice makes nobody twice, and another agency sees none of it.
        var calls = rig.Kc.Calls.Count;
        await rig.DeliverAsync<IdentityProvisionRequestedConsumer, IIdentityProvisionRequested>(Mock.Of<IIdentityProvisionRequested>(m => m.LoginId == failed.Id));
        Assert.Equal(calls, rig.Kc.Calls.Count);
        Assert.Equal((0, 0, 0), await rig.WithAsync(async db => (await db.AuthUsers.CountAsync(), await db.IdentityProvisioningBatches.CountAsync(), await db.OrgUnitSnapshots.CountAsync()), Guid.NewGuid()));
    }

    [Trait("Category", "Testcontainers")]
    [SkippableFact]
    public async Task Events_and_batches_at_the_same_moment_share_no_name_and_no_login()
    {
        Skip.IfNot(RealInfra.IsEnabled);
        await using var rig = await Rig.StartAsync(fixture);
        var unit = await rig.UnitAsync("المديرية");
        await Task.WhenAll(Enumerable.Range(0, 12).Select(i => rig.ImportedAsync($"موظف {i}", unit)));
        var names = await rig.WithAsync(db => db.AuthUsers.Select(u => u.Username).ToListAsync());
        Assert.Equal(Enumerable.Range(1_000_001, 12).Select(n => $"e{n}"), names.Order(StringComparer.Ordinal));

        var starts = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => rig.StartBatchAsync(new LoginChoice { All = true })));
        Assert.Equal(12, starts.Sum(s => s.Count));
        Assert.Equal(12, rig.Asked().Count);
        Assert.Equal(12, rig.Asked().Distinct().Count());
        Assert.Equal(starts.Count(s => s.BatchId is not null), await rig.WithAsync(db => db.IdentityProvisioningBatches.CountAsync()));
    }

    // ---- The pages --------------------------------------------------------------------------------------------------------------------------

    private static readonly Guid Agency = TenantDefaults.DefaultTenantId;

    private static string Token(string html) => Regex.Match(html, "name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"").Groups[1].Value;

    private static async Task<string> PageAsync(HttpClient client, string path)
    {
        var response = await client.GetAsync(path);
        Assert.True(response.IsSuccessStatusCode, $"{path}: {(int)response.StatusCode}");
        return WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());
    }

    private static async Task<HttpResponseMessage> PostAsync(HttpClient client, string page, string path, params (string Name, string Value)[] fields)
    {
        var token = Token(await client.GetStringAsync(page));
        return await client.PostAsync(path, new FormUrlEncodedContent(
            fields.Select(f => KeyValuePair.Create(f.Name, f.Value)).Append(KeyValuePair.Create("__RequestVerificationToken", token))));
    }

    [Trait("Category", "Testcontainers")]
    [SkippableFact]
    public async Task The_pages_filter_the_logins_say_how_many_before_a_batch_and_show_a_password_once()
    {
        Skip.IfNot(RealInfra.IsEnabled);
        var kc = new Sep062FakeKeycloak();
        var configuration = Sep062FakeKeycloak.Configuration();
        var messages = new List<(string Contract, object Values)>();
        var publisher = DispatchProxy.Create<IPublishEndpoint, Ops082CoreHost.Recorder>();
        ((Ops082CoreHost.Recorder)(object)publisher).Messages = messages;
        await using var host = await DirectoryHost.StartAsync(fixture, "AuthDirectoryDb", new OrgScopeKeyRegistry("auth-directory"),
            HrManagementRoles.BranchManager, HrManagementRoles.AuthDirectory, "/ProvisioningBatches/Create", SeedAsync,
            services =>
            {
                services.RemoveAll<IKeycloakUserProvisioningService>();
                services.AddSingleton<IKeycloakUserProvisioningService>(_ => kc.Client(configuration));
                services.RemoveAll<IPublishEndpoint>();
                services.AddSingleton(publisher);
            },
            new Dictionary<string, string?>
            {
                ["Seed:Profile"] = "None",
                ["Keycloak:DirectorySync:Enabled"] = "true",
                ["HrGateway:PublicBaseUrl"] = "https://hr.agency.test",
            });
        using var officer = host.Central();
        using var branch = host.Restricted();
        foreach (var path in new[] { "/AuthUsers", "/ProvisioningBatches", "/LoginCards/Create" })
            Assert.Equal(HttpStatusCode.Forbidden, (await branch.GetAsync(path)).StatusCode);

        // The list: thirty of each branch, twenty-five on a page; by unit, by name, by state; a filter it cannot read filters nothing and says so.
        var all = await PageAsync(officer, "/AuthUsers");
        Assert.Contains("data-logins-total>60<", all);
        Assert.Equal(25, Regex.Count(all, "data-login=\""));
        Assert.Contains("data-logins-total>30<", await PageAsync(officer, $"/AuthUsers?UnitId={host.OwnUnit}"));
        Assert.Contains("data-logins-total>0<", await PageAsync(officer, $"/AuthUsers?UnitId={Guid.NewGuid()}"));
        Assert.Contains("data-logins-total>2<", await PageAsync(officer, $"/AuthUsers?SearchTerm={Uri.EscapeDataString("موظف 07")}"));
        Assert.Contains("data-logins-total>60<", await PageAsync(officer, "/AuthUsers?State=Deferred&Active=true"));
        Assert.Contains("data-logins-total>0<", await PageAsync(officer, "/AuthUsers?State=Succeeded"));
        Assert.Contains("قيمة في التصفية غير صالحة", await PageAsync(officer, "/AuthUsers?State=nothing"));

        // A filter that was not read never becomes «everybody».
        var unread = await PageAsync(officer, "/ProvisioningBatches/Create?All=true&UnitId=nothing");
        Assert.Contains("data-provision-count>0<", unread);
        Assert.Contains(ProvisioningBatchesController.UnreadableChoiceMessage, unread);
        await PostAsync(officer, "/ProvisioningBatches/Create", "/ProvisioningBatches/Start", ("All", "true"), ("UnitId", "nothing"));
        Assert.Empty(messages);

        var confirm = $"/ProvisioningBatches/Create?All=true&UnitId={host.OwnUnit}";
        Assert.Contains("data-provision-count>30<", await PageAsync(officer, confirm));
        var started = await PostAsync(officer, confirm, "/ProvisioningBatches/Start", ("All", "true"), ("UnitId", host.OwnUnit.ToString()));
        Assert.Equal(HttpStatusCode.Redirect, started.StatusCode);
        Assert.Equal(30, messages.Count(m => m.Contract == nameof(IIdentityProvisionRequested)));
        var batch = await PageAsync(officer, started.Headers.Location!.OriginalString);
        Assert.Contains("data-batch-requested>30<", batch);
        Assert.Contains("data-batch-waiting>30<", batch);
        Assert.Contains("data-batches-total>1<", await PageAsync(officer, "/ProvisioningBatches?State=Running"));
        Assert.Contains("data-batches-total>0<", await PageAsync(officer, "/ProvisioningBatches?State=Finished"));

        // One of them is provisioned: he gets a card, whose password is on that page and in no store of the browser.
        var login = await host.WithDbAsync(async db =>
        {
            var one = await db.Set<AuthUser>().OrderBy(u => u.Username).FirstAsync(u => u.IdpProvisioningStatus == IdpProvisioningStatuses.Pending);
            var user = kc.Add(one.Username, one.EmployeeId);
            (one.KeycloakUserId, one.IdpProvisioningStatus) = (user.Id, IdpProvisioningStatuses.Succeeded);
            await db.SaveChangesAsync();
            return one;
        });
        var ask = $"/LoginCards/Create?loginIds={login.Id}";
        Assert.Contains("data-cards-chosen>1<", await PageAsync(officer, ask));
        var cards = await PostAsync(officer, ask, "/LoginCards/Issue", ("loginIds", login.Id.ToString()));
        Assert.Equal(HttpStatusCode.OK, cards.StatusCode);
        Assert.True(cards.Headers.CacheControl!.NoStore);
        var page = WebUtility.HtmlDecode(await cards.Content.ReadAsStringAsync());
        var password = kc.Find(login.KeycloakUserId!)!.Password!;
        Assert.Contains($"data-login-password>{password}<", page);
        Assert.Contains("https://hr.agency.test", page);
        Assert.Contains(login.Username, page);
        Assert.False(cards.Headers.TryGetValues("Set-Cookie", out var cookies) && cookies.Any(c => c.Contains(password, StringComparison.Ordinal)));
        Assert.DoesNotContain(password, await PageAsync(officer, ask));
        var issuedBy = await host.WithDbAsync(db => db.Set<AuthAuditLog>().Where(a => a.Action == LoginCards.AuditAction).Select(a => new { a.EntityId, a.Details }).SingleAsync());
        Assert.Equal((login.Id, null), (issuedBy.EntityId, issuedBy.Details));

        // The roles: who holds each in the realm, of this agency's people only; the ones nobody holds are found.
        kc.Find(login.KeycloakUserId!)!.Roles.Add("payroll");
        kc.Add("another-agency", Guid.NewGuid(), true, "payroll", "auth-directory");
        Assert.Contains("data-role=\"payroll\" data-role-holders=\"1\"", await PageAsync(officer, "/Roles?PageSize=100"));
        var unheld = await PageAsync(officer, "/Roles?Unheld=true&PageSize=100");
        Assert.DoesNotContain("data-role=\"payroll\"", unheld);
        foreach (var role in new[] { "er-investigator", "er-decision-authority", "auth-directory" })
            Assert.Contains($"data-role=\"{role}\" data-role-holders=\"0\"", unheld);

        // The interface does what the page does, and says why it did not.
        var api = await officer.GetFromJsonAsync("/api/auth-directory/admin/antiforgery");
        var asked = await officer.PostJsonAsync("/api/auth-directory/admin/provision-batch", api, $$"""{"all":true,"unitId":"{{host.ForeignUnit}}"}""");
        Assert.True(asked.IsSuccessStatusCode, $"{(int)asked.StatusCode}");
        Assert.Equal(60, messages.Count(m => m.Contract == nameof(IIdentityProvisionRequested)));
        Assert.Equal(HttpStatusCode.Conflict,
            (await officer.PostJsonAsync("/api/auth-directory/admin/provision-batch", api, """{"loginIds":[]}""")).StatusCode);
    }

    /// <summary>Thirty deferred logins of each branch, with their entries.</summary>
    private static async Task<Dictionary<Type, Guid>> SeedAsync(AuthDirectoryDbContext db, Guid unit)
    {
        var first = await db.AuthUsers.CountAsync();
        for (var i = 0; i < 30; i++)
        {
            var employee = Guid.NewGuid();
            db.AuthUsers.Add(new AuthUser
            {
                TenantId = Agency,
                EmployeeId = employee,
                Username = ImportedLoginNames.Format(ImportedLoginNames.First + first + i),
                Email = $"{employee:N}@directory.local",
                ScopeOrgUnitId = unit,
                IdpProvisioningStatus = IdpProvisioningStatuses.Deferred
            });
            db.DirectoryEntries.Add(new DirectoryEntry { TenantId = Agency, EmployeeId = employee, DisplayName = $"موظف {i:D2}", PrimaryOrgUnitId = unit });
        }

        await db.SaveChangesAsync();
        return [];
    }
}

file static class DirectoryApi
{
    public static async Task<System.Text.Json.JsonElement> GetFromJsonAsync(this HttpClient client, string path) =>
        System.Text.Json.JsonDocument.Parse(await client.GetStringAsync(path)).RootElement;

    public static Task<HttpResponseMessage> PostJsonAsync(this HttpClient client, string path, System.Text.Json.JsonElement token, string json)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, path) { Content = new StringContent(json, System.Text.Encoding.UTF8, "application/json") };
        request.Headers.Add(token.GetProperty("headerName").GetString()!, token.GetProperty("requestToken").GetString());
        return client.SendAsync(request);
    }
}
