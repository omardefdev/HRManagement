using HR.Core.Infrastructure.Data;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace HR.Core.Infrastructure.Seeding;

public static class DemoSeedOrchestrator
{
    public static async Task ApplyAsync(HRCoreDbContext db, IServiceProvider serviceProvider, CancellationToken ct = default)
    {
        var logger = serviceProvider.GetService<ILoggerFactory>()?.CreateLogger("DemoSeed");
        logger?.LogInformation("Applying HR.Core demo seed");
        // PLAN-84 (P-4): the demo's grade codes join the reference first, at every start — before the demo's data, so a failure of the
        // demo seeder (an optional seed: it only warns) cannot keep them out. On the demo server the seeder fails every start with a
        // duplicate key instead of finding its data there; this patch then still runs. It saves on its own and edits no row.
        await DemoMdmReferencePatch.ApplyAsync(db, logger, ct);
        await DemoDataSeeder.SeedAsync(db, logger, ct);
        // PLAN-48: the demo seed writes requisition numbers (and others) itself, so the counters are moved past them (PLAN-43 §10).
        await Services.CodeGeneration.CodeCounterReseeder.ReseedAllTenantsAsync(db, serviceProvider, logger, ct);
    }
}
