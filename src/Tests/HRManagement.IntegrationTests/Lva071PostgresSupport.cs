using HR.Contracts.Application.Abstractions;
using HR.Contracts.Domain.Entities;
using HR.Contracts.Domain.Enums;
using HR.Contracts.Infrastructure.Data;
using HR.Contracts.Infrastructure.Repositories;
using HRManagement.ServiceDefaults;
using HRManagement.SharedKernel.Enums;
using HRManagement.SharedKernel.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace HRManagement.IntegrationTests;

/// <summary>
/// PLAN-71 on PostgreSQL: an HR.Contracts database migrated by the superuser, TEN-002C's hardening (ENABLE and FORCE on every tenant
/// table), and the application role (NOSUPERUSER NOBYPASSRLS, not the tables' owner) inside one agency at a time, with the interceptors
/// HR.Contracts registers (audit, tenant stamp, session tenant). Every PLAN-71 proof on PostgreSQL runs as that role.
/// </summary>
internal static class Lva071Pg
{
    public static readonly Guid TenantA = Guid.Parse("a0000071-0000-4000-8000-0000000000a1");
    public static readonly Guid TenantB = Guid.Parse("b0000071-0000-4000-8000-0000000000b1");

    public static async Task<string> MigratedAsync(PostgreSqlFixture postgres, string name)
    {
        var admin = await postgres.CreateDatabaseAsync($"lva071_{name}_{Guid.NewGuid():N}"[..40]);
        await using var db = AdminContext(admin);
        await db.Database.MigrateAsync();
        return admin;
    }

    /// <summary>TEN-002C's hardening, then the application role's connection.</summary>
    public static async Task<string> ForcedAppAsync(PostgreSqlFixture postgres, string admin)
    {
        var script = await global::System.IO.File.ReadAllTextAsync(Path.Combine(HRManagement.TestSupport.RepoPaths.Root, "scripts", "sql", "ten002c-harden-tenant-rls.sql"));
        await Pol047Pg.ExecAsync(admin, script.Replace(@"\set ON_ERROR_STOP on", string.Empty, StringComparison.Ordinal));
        var app = await postgres.CreateAppConnectionAsync(new NpgsqlConnectionStringBuilder(admin).Database!);
        Assert.False(await Pol047Pg.ScalarAsync<bool>(app, "SELECT rolsuper OR rolbypassrls FROM pg_roles WHERE rolname = current_user"));
        Assert.Equal(0L, await Pol047Pg.ScalarAsync<long>(app, """SELECT count(*) FROM pg_tables WHERE tablename = 'LeaveBalances' AND tableowner = current_user"""));
        return app;
    }

    /// <summary>The superuser (sees every agency): what a migration and a fixture's arrangement use.</summary>
    public static ContractsDbContext AdminContext(string cs) =>
        new(new DbContextOptionsBuilder<ContractsDbContext>()
            .UseNpgsql(cs, n => n.MigrationsAssembly(typeof(ContractsDbContext).Assembly.GetName().Name))
            .Options);

    /// <summary>The application role, with HR.Contracts' interceptors, as the service registers its context.</summary>
    public static ServiceProvider AppProvider(string app, IDictionary<string, string?>? settings = null) =>
        AppServices(app, settings).BuildServiceProvider();

    /// <summary>The services of <see cref="AppProvider"/>, for a test that adds its own.</summary>
    public static ServiceCollection AppServices(string app, IDictionary<string, string?>? settings = null, params Microsoft.EntityFrameworkCore.Diagnostics.IInterceptor[] extra)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        var values = new Dictionary<string, string?> { ["Database:Rls:ThrowOnMissingTenant"] = "true" };
        foreach (var (key, value) in settings ?? new Dictionary<string, string?>())
            values[key] = value;
        services.AddSingleton<IConfiguration>(new ConfigurationBuilder().AddInMemoryCollection(values).Build());
        services.AddHttpContextAccessor();
        services.AddTenantContext();
        services.AddScoped<AuditSaveChangesInterceptor>();
        services.AddDbContext<ContractsDbContext>((sp, o) => o
            .UseNpgsql(app, n => n.MigrationsAssembly(typeof(ContractsDbContext).Assembly.GetName().Name))
            .AddInterceptors(
                sp.GetRequiredService<AuditSaveChangesInterceptor>(),
                sp.GetRequiredService<TenantIdStampInterceptor>(),
                sp.GetRequiredService<NpgsqlTenantSessionInterceptor>())
            .AddInterceptors(extra));
        services.AddScoped<IContractsRepository, ContractsRepository>();
        return services;
    }

    /// <summary>Runs <paramref name="work"/> inside <paramref name="tenant"/>, in a scope of its own (a new context and connection).</summary>
    public static async Task<T> AsTenantAsync<T>(ServiceProvider provider, Guid tenant, Func<IServiceProvider, Task<T>> work)
    {
        using (TenantIdFlow.Enter(tenant))
        {
            await using var scope = provider.CreateAsyncScope();
            return await work(scope.ServiceProvider);
        }
    }

    /// <summary>A pending leave with its own service transaction, written by the application role in the agency in the session.</summary>
    public static async Task<(Guid Leave, Guid Transaction)> PendingLeaveAsync(
        IServiceProvider sp, Guid employee, DateOnly start, DateOnly end, LeaveType type = LeaveType.Annual, bool withTransaction = true, Guid? createdBy = null)
    {
        var db = sp.GetRequiredService<ContractsDbContext>();
        var transaction = new ServiceTransaction { EmployeeId = employee, TransactionType = ServiceTransactionType.LeaveAdvance };
        var leave = new LeaveRequest
        {
            EmployeeId = employee,
            LeaveType = type,
            StartDate = start,
            EndDate = end,
            DurationDays = HR.Contracts.Domain.Services.LeaveAndAdvanceRules.ComputeLeaveDurationDays(start, end),
            Status = ApprovalStatus.Pending,
            CreatedBy = createdBy ?? Guid.NewGuid()
        };
        if (withTransaction)
        {
            db.ServiceTransactions.Add(transaction);
            leave.ServiceTransactionId = transaction.Id;
        }

        db.LeaveRequests.Add(leave);
        await db.SaveChangesAsync();
        return (leave.Id, withTransaction ? transaction.Id : Guid.Empty);
    }
}
