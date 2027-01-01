using System.Runtime.CompilerServices;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace HRManagement.IntegrationTests;

/// <summary>
/// Entity Framework counts its internal service providers in a process and throws in the context that asks for one more than twenty. Each
/// host of a service needs one of its own (its interceptors are singletons of the host), so a half of this suite makes more than thirty.
/// The product's registration writes the warning to the log (<c>UseHrDatabaseProvider</c>); a context that a test builds by itself throws,
/// and only when its kind is first asked for late: the order of the classes decides, and a new class changes the order (PLAN-85: PR #92's
/// first run). The kinds the tests share are opened here once, before any test, so none of them is ever the late one.
/// </summary>
internal static class SharedEfProviders
{
    private sealed class Kind(DbContextOptions<Kind> options) : DbContext(options);

    [ModuleInitializer]
    internal static void Open()
    {
        const string nowhere = "Host=127.0.0.1;Port=1;Database=x;Username=x";
        using var memory = new SqliteConnection("Data Source=:memory:");
        foreach (var provider in new Action<DbContextOptionsBuilder>[] { o => o.UseNpgsql(nowhere), o => o.UseInMemoryDatabase("kind"), o => o.UseSqlite(memory) })
        {
            // By hand, and from a host: Entity Framework keeps one for each. A context takes its provider when it is made; nothing is connected.
            var byHand = new DbContextOptionsBuilder<Kind>();
            provider(byHand);
            using (new Kind(byHand.Options)) { }

            using var host = new ServiceCollection().AddDbContext<Kind>(provider).BuildServiceProvider();
            using var scope = host.CreateScope();
            _ = scope.ServiceProvider.GetRequiredService<Kind>();
        }
    }
}
