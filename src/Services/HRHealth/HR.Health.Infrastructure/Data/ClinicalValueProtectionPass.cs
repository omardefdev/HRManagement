using HRManagement.ServiceDefaults.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace HR.Health.Infrastructure.Data;

/// <summary>What the protection of existing clinical values did in one agency (numbers only).</summary>
public sealed record ClinicalProtectionCount(int Protected, int ChangedMeanwhile);

/// <summary>
/// PLAN-79 (P-9, D-TBH-4): the clinical values stored before the encryption are protected by the service at its start — after the canary,
/// before it serves — agency by agency (<see cref="TenantScope.RunForEachAsync(IServiceProvider, string, Func{IServiceProvider, Guid, CancellationToken, Task}, CancellationToken, ILogger?, bool)"/>,
/// the inactive agencies included), not by a migration: the migrator has no key ring. For each clinical column it reads the values not yet
/// protected in batches by their id (so it ends on a table of any size), and writes each one's protected value with a statement that
/// replaces the text only if it is still the text it read: a value someone changed meanwhile is left for the next start. SQL through the
/// context's connection (its agency's session under forced row security), never a save: no audit row, no write-once guard, no other
/// column, and nothing to do on a second start. It logs numbers, never a text or a protected value.
/// </summary>
public static class ClinicalValueProtectionPass
{
    public const string Job = "clinical-value-protection";
    public const int BatchSize = 500;

    /// <summary>One value the pass reads (its id and the stored text).</summary>
    public sealed class Row
    {
        public Guid Id { get; set; }

        public string? Value { get; set; }
    }

    /// <summary>Runs the pass in every known agency; returns what it did in each.</summary>
    public static async Task<IReadOnlyDictionary<Guid, ClinicalProtectionCount>> RunAsync(IServiceProvider services, ILogger logger, CancellationToken ct)
    {
        var counts = new Dictionary<Guid, ClinicalProtectionCount>();
        var run = await TenantScope.RunForEachAsync(services, Job, async (provider, tenant, token) =>
        {
            var db = provider.GetRequiredService<HealthDbContext>();
            counts[tenant] = await ProtectAgencyAsync(db, token, logger);
        }, ct, logger, includeInactive: true);

        foreach (var (tenant, count) in counts)
            logger.LogInformation("Clinical value protection: agency {TenantId}: {Protected} values protected, {Changed} changed meanwhile and left for the next start.",
                tenant, count.Protected, count.ChangedMeanwhile);
        if (run.Failed.Count > 0)
            throw new InvalidOperationException($"HR.Health will not start: the protection of existing clinical values failed in {run.Failed.Count} agency(ies).");
        return counts;
    }

    /// <summary>A batch of a column's values not yet protected, after an id.</summary>
    private static string SelectSql(string table, string column) =>
        "SELECT \"Id\", \"" + column + "\" AS \"Value\" FROM \"" + table + "\" WHERE \"Id\" > {0} AND \"" + column + "\" IS NOT NULL AND \"" + column +
        "\" <> '' AND \"" + column + "\" NOT LIKE '" + ClinicalFieldProtection.ProtectedPrefix + "%' ORDER BY \"Id\" LIMIT " + BatchSize;

    /// <summary>One value's protected text, written only if the text is still the one that was read.</summary>
    private static string UpdateSql(string table, string column) =>
        "UPDATE \"" + table + "\" SET \"" + column + "\" = {0} WHERE \"Id\" = {1} AND \"" + column + "\" = {2}";

    /// <summary>One agency: every clinical column, in batches by id.</summary>
    public static async Task<ClinicalProtectionCount> ProtectAgencyAsync(HealthDbContext db, CancellationToken ct, ILogger? logger = null)
    {
        var protectedCount = 0;
        var changed = 0;
        foreach (var (table, column) in ClinicalColumns.All)
        {
            // The names come from ClinicalDataCatalog (constants), never from a request; the values are parameters.
            var select = SelectSql(table, column);
            var update = UpdateSql(table, column);
            var after = Guid.Empty;
            while (true)
            {
                var rows = await db.Database.SqlQueryRaw<Row>(select, after).ToListAsync(ct);
                if (rows.Count == 0)
                    break;
                foreach (var row in rows)
                {
                    var stored = ClinicalFieldProtection.ToStore(row.Value);
                    var written = await db.Database.ExecuteSqlRawAsync(update, [stored!, row.Id, row.Value!], ct);
                    if (written == 1) protectedCount++;
                    else changed++;
                }

                after = rows[^1].Id;
                logger?.LogInformation("Clinical value protection: {Table}.{Column}: a batch of {Rows} read, {Protected} protected so far in this agency.",
                    table, column, rows.Count, protectedCount);
            }
        }

        return new ClinicalProtectionCount(protectedCount, changed);
    }
}
