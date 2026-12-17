using HR.Movements.Domain.Enums;
using HR.Movements.Infrastructure.Data;
using Microsoft.Extensions.DependencyInjection;

namespace HRManagement.IntegrationTests;

/// <summary>
/// PLAN-74 (P-10) on PostgreSQL as <c>hr_movements_app</c>: the delegation's new states (Rejected 4, Cancelled 5) are outside PLAN-72's
/// exclusion constraint (<c>"Status" IN (1, 2) AND NOT "IsCancelled"</c>) — a rejected or cancelled delegation never blocks an approved one of
/// the same period, while two approved ones still do.
/// </summary>
[Collection("PostgreSql")]
public sealed class Mov074StatesPostgresTests(PostgreSqlFixture fixture)
{
    [Trait("Category", "Testcontainers")]
    [SkippableFact]
    public async Task A_rejected_or_cancelled_delegation_is_no_open_period_for_the_constraint()
    {
        Skip.IfNot(RealInfra.IsEnabled);
        var (_, provider) = await Mov072Pg.StackAsync(fixture, "states");
        await using var _ = provider;
        var employee = Guid.NewGuid();
        var start = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(30);

        foreach (var status in new[] { (int)DelegationRequestStatus.Rejected, (int)DelegationRequestStatus.Cancelled, (int)DelegationRequestStatus.Approved })
        {
            await Mov072Pg.AsTenantAsync(provider, async sp =>
            {
                var db = sp.GetRequiredService<MovementsDbContext>();
                Mov072Pg.AddTemporary(db, MovementKind.Delegation, employee, status, start, start.AddMonths(2));
                await db.SaveChangesAsync();
                return true;
            });
        }

        // A second approved delegation of the same period meets the constraint, as before.
        var violation = await Assert.ThrowsAnyAsync<Exception>(() => Mov072Pg.AsTenantAsync(provider, async sp =>
        {
            var db = sp.GetRequiredService<MovementsDbContext>();
            Mov072Pg.AddTemporary(db, MovementKind.Delegation, employee, (int)DelegationRequestStatus.Approved, start, start.AddMonths(2));
            await db.SaveChangesAsync();
            return true;
        }));
        Assert.Contains("EX_DelegationRequests_OpenPeriodPerEmployee", violation.ToString(), StringComparison.Ordinal);
    }
}
