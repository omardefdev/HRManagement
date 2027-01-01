using HRManagement.ServiceDefaults;
using HRManagement.ServiceDefaults.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace HRManagement.IntegrationTests;

/// <summary>PLAN-85: a service's migrated database read as its application role (NOSUPERUSER NOBYPASSRLS, row security forced), one agency at a time.</summary>
internal sealed class Ux085Pg<TContext> : IAsyncDisposable
    where TContext : DbContext
{
    // EF builds an internal service provider for each new logger factory and throws past twenty in one process: one for all of these.
    private static readonly IServiceProvider Ef = new ServiceCollection().AddEntityFrameworkNpgsql().BuildServiceProvider();

    private readonly ServiceProvider _services;

    private Ux085Pg(string admin, ServiceProvider services) => (Admin, _services) = (admin, services);

    /// <summary>The owner's connection: it sees every agency, and seeds.</summary>
    public string Admin { get; }

    public static async Task<Ux085Pg<TContext>> StartAsync(PostgreSqlFixture postgres, string name, bool nationalReference = false)
    {
        var admin = await postgres.CreateDatabaseAsync($"ux085_{name}_{Guid.NewGuid():N}"[..40]);
        await using (var db = Context(new DbContextOptionsBuilder<TContext>(), admin))
            await db.Database.MigrateAsync();
        var app = await Pol047Pg.ForcedAppAsync(postgres, admin);
        if (nationalReference)
            await Pol047Pg.ApplyNationalSharedReadAsync(admin);

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<IConfiguration>(new ConfigurationBuilder().Build());
        services.AddHttpContextAccessor();
        services.AddTenantContext();
        services.AddScoped<AuditSaveChangesInterceptor>();
        services.AddDbContext<TContext>((sp, o) => o
            .UseNpgsql(app, n => n.MigrationsAssembly(typeof(TContext).Assembly.GetName().Name))
            .UseInternalServiceProvider(Ef)
            .AddInterceptors(
                sp.GetRequiredService<AuditSaveChangesInterceptor>(),
                sp.GetRequiredService<TenantIdStampInterceptor>(),
                sp.GetRequiredService<NpgsqlTenantSessionInterceptor>()));
        return new Ux085Pg<TContext>(admin, services.BuildServiceProvider());
    }

    private static TContext Context(DbContextOptionsBuilder<TContext> options, string connection) =>
        (TContext)Activator.CreateInstance(typeof(TContext),
            options.UseNpgsql(connection, n => n.MigrationsAssembly(typeof(TContext).Assembly.GetName().Name)).UseInternalServiceProvider(Ef).Options, null)!;

    public async Task SeedAsync(params object[] rows)
    {
        await using var db = Context(new DbContextOptionsBuilder<TContext>(), Admin);
        db.AddRange(rows);
        await db.SaveChangesAsync();
    }

    /// <summary>The application inside one agency.</summary>
    public async Task<T> AsAsync<T>(Guid tenant, Func<TContext, Task<T>> work)
    {
        using var inside = TenantIdFlow.Enter(tenant);
        await using var scope = _services.CreateAsyncScope();
        return await work(scope.ServiceProvider.GetRequiredService<TContext>());
    }

    public async ValueTask DisposeAsync()
    {
        await _services.DisposeAsync();
        NpgsqlConnection.ClearAllPools();
    }
}
