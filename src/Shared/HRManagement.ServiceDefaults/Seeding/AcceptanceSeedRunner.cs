using Microsoft.EntityFrameworkCore;

namespace HRManagement.ServiceDefaults.Seeding;

public static class AcceptanceSeedRunner
{
    public static async Task ForEachAgencyAsync<TDbContext>(
        TDbContext db,
        Func<TDbContext, CancellationToken, Task> seedAgency,
        CancellationToken ct = default)
        where TDbContext : DbContext
    {
        var serviceName = typeof(TDbContext).Name;
        await AcceptanceSeedReceiptStore.EnsureTableAsync(db, ct);
        foreach (var agency in AcceptanceSeedCatalog.Agencies)
        {
            // PLAN-69 (P-6): everything of an agency's seed — its receipt check included — runs inside that agency, so under row-level
            // security the check sees the agency's receipt and a second start writes nothing.
            using var frame = AcceptanceSeedExecution.Push(agency);
            if (!await AcceptanceSeedReceiptStore.ShouldApplyAsync(db, agency.Id, serviceName, ct))
                continue;

            await using var transaction = db.Database.IsRelational()
                ? await db.Database.BeginTransactionAsync(ct)
                : null;
            try
            {
                await seedAgency(db, ct);
                await AcceptanceSeedReceiptStore.WriteAppliedAsync(db, agency, serviceName, ct);
                if (transaction is not null)
                    await transaction.CommitAsync(ct);
            }
            catch
            {
                if (transaction is not null)
                    await transaction.RollbackAsync(ct);
                throw;
            }
            finally
            {
                db.ChangeTracker.Clear();
            }
        }
    }
}
