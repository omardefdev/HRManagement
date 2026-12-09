using HRManagement.ServiceDefaults;
using HRManagement.ServiceDefaults.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Payroll.Infrastructure.Data;

namespace HRManagement.IntegrationTests;

/// <summary>
/// PLAN-69 (P-8, D-69-3) on PostgreSQL as a real application role (NOSUPERUSER NOBYPASSRLS, owner of nothing) under TEN-002C's forced
/// row security: the inbox (<see cref="DbContextIntegrationMessageInbox"/>) writes a message's receipt under the message's agency
/// and reads it there (a second delivery is skipped; the same message id in another agency is another receipt); a message without
/// an agency fails by name and leaves no receipt (none with the empty agency); only a unique violation is a duplicate — a row the
/// policy refuses is an error.
/// </summary>
[Collection("PostgreSql")]
public sealed class Ops069InboxReceiptTests(PostgreSqlFixture fixture)
{
    private static readonly Guid AgencyA = Guid.Parse("a0000001-0000-4000-8000-000000006981");
    private static readonly Guid AgencyB = Guid.Parse("b0000002-0000-4000-8000-000000006982");
    private const string Consumer = "ops069-inbox-probe";

    private static ServiceProvider Provider(string connection, bool stampTenant)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<IConfiguration>(new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { [TenantSession.ThrowOnMissingTenantKey] = "false" })
            .Build());
        services.AddHttpContextAccessor();
        services.AddTenantContext();
        services.AddDbContext<PayrollDbContext>((sp, o) =>
        {
            o.UseNpgsql(connection, n => n.MigrationsAssembly(typeof(PayrollDbContext).Assembly.GetName().Name));
            o.AddInterceptors(sp.GetRequiredService<NpgsqlTenantSessionInterceptor>());
            if (stampTenant)
                o.AddInterceptors(sp.GetRequiredService<TenantIdStampInterceptor>());
        });
        return services.BuildServiceProvider();
    }

    private async Task<(string Admin, string App)> PayrollAsync()
    {
        var admin = await fixture.CreateDatabaseAsync(TestDatabaseNames.Unique("o69inbox_", 50));
        await using (var owner = Provider(admin, stampTenant: false))
        await using (var scope = owner.CreateAsyncScope())
            await scope.ServiceProvider.GetRequiredService<PayrollDbContext>().Database.MigrateAsync();
        return (admin, await Pol047Pg.ForcedAppAsync(fixture, admin));
    }

    private static async Task<T> InAsync<T>(ServiceProvider provider, Guid? agency, Func<PayrollDbContext, Task<T>> work)
    {
        using var frame = agency is Guid a ? TenantIdFlow.Enter(a) : null;
        await using var scope = provider.CreateAsyncScope();
        return await work(scope.ServiceProvider.GetRequiredService<PayrollDbContext>());
    }

    [Trait("Category", "Testcontainers")]
    [SkippableFact]
    public async Task A_receipt_is_written_and_read_under_its_messages_agency_and_a_message_without_one_leaves_none()
    {
        Skip.IfNot(RealInfra.IsEnabled);
        var (admin, app) = await PayrollAsync();
        await using var provider = Provider(app, stampTenant: true);
        var message = Guid.NewGuid().ToString("D");

        // Agency A: not processed, recorded, then processed; a second delivery's record is a duplicate (unique violation), swallowed.
        Assert.False(await InAsync(provider, AgencyA, db => new DbContextIntegrationMessageInbox(db).HasProcessedAsync(message, Consumer)));
        await InAsync(provider, AgencyA, async db => { await new DbContextIntegrationMessageInbox(db).TryRecordAsync(message, Consumer); return 0; });
        Assert.True(await InAsync(provider, AgencyA, db => new DbContextIntegrationMessageInbox(db).HasProcessedAsync(message, Consumer)));
        await InAsync(provider, AgencyA, async db => { await new DbContextIntegrationMessageInbox(db).TryRecordAsync(message, Consumer); return 0; });

        // Agency B: the same message id is another agency's message.
        Assert.False(await InAsync(provider, AgencyB, db => new DbContextIntegrationMessageInbox(db).HasProcessedAsync(message, Consumer)));

        // No agency: the inbox fails by name (the consume filter refused it before; the inbox never writes the empty agency).
        var other = Guid.NewGuid().ToString("D");
        var read = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            InAsync(provider, null, db => new DbContextIntegrationMessageInbox(db).HasProcessedAsync(other, Consumer)));
        Assert.Contains("X-Tenant-ID", read.Message, StringComparison.Ordinal);
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            InAsync(provider, null, async db => { await new DbContextIntegrationMessageInbox(db).TryRecordAsync(other, Consumer); return 0; }));

        Assert.Equal(1L, await Pol047Pg.ScalarAsync<long>(admin,
            $"""SELECT count(*) FROM "IntegrationMessageReceipts" WHERE "MessageId" = '{message}' AND "TenantId" = '{AgencyA}'"""));
        Assert.Equal(1L, await Pol047Pg.ScalarAsync<long>(admin, $"""SELECT count(*) FROM "IntegrationMessageReceipts" WHERE "MessageId" = '{message}'"""));
        Assert.Equal(0L, await Pol047Pg.ScalarAsync<long>(admin, $"""SELECT count(*) FROM "IntegrationMessageReceipts" WHERE "MessageId" = '{other}'"""));
        Assert.Equal(0L, await Pol047Pg.ScalarAsync<long>(admin,
            $"""SELECT count(*) FROM "IntegrationMessageReceipts" WHERE "TenantId" = '{Guid.Empty}'"""));
        NpgsqlConnection.ClearAllPools();
    }

    [Trait("Category", "Testcontainers")]
    [SkippableFact]
    public async Task Only_a_unique_violation_is_a_duplicate_a_row_the_policy_refuses_is_an_error()
    {
        Skip.IfNot(RealInfra.IsEnabled);
        var (_, app) = await PayrollAsync();
        // Without the stamp interceptor, so the row reaches the database and its policy (the interceptor refuses it earlier in the app).
        await using var provider = Provider(app, stampTenant: false);
        var message = Guid.NewGuid().ToString("D");

        await InAsync(provider, AgencyA, async db => { db.StageReceipt(message, Consumer, AgencyA); await db.SaveChangesAsync(); return 0; });
        var duplicate = await Assert.ThrowsAsync<DbUpdateException>(() =>
            InAsync(provider, AgencyA, async db => { db.StageReceipt(message, Consumer, AgencyA); await db.SaveChangesAsync(); return 0; }));
        Assert.True(IntegrationMessageInboxExtensions.IsUniqueViolation(duplicate));

        // A receipt of agency B written in agency A's session: refused by tenant_isolation's WITH CHECK, not a duplicate.
        var refused = await Assert.ThrowsAsync<DbUpdateException>(() =>
            InAsync(provider, AgencyA, async db => { db.StageReceipt(Guid.NewGuid().ToString("D"), Consumer, AgencyB); await db.SaveChangesAsync(); return 0; }));
        Assert.Equal("42501", Assert.IsType<PostgresException>(refused.InnerException).SqlState);
        Assert.False(IntegrationMessageInboxExtensions.IsUniqueViolation(refused));
        NpgsqlConnection.ClearAllPools();
    }
}
