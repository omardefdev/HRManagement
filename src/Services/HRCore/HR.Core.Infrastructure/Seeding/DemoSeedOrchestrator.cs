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
        await DemoDataSeeder.SeedAsync(db, logger, ct);
        // PLAN-84 (P-4): the demo's grade codes join the reference, at every start, also when the demo's data was already there.
        await DemoMdmReferencePatch.ApplyAsync(db, logger, ct);
        // PLAN-48: the demo seed writes requisition numbers (and others) itself, so the counters are moved past them (PLAN-43 §10).
        await Services.CodeGeneration.CodeCounterReseeder.ReseedAllTenantsAsync(db, serviceProvider, logger, ct);
    }
}
