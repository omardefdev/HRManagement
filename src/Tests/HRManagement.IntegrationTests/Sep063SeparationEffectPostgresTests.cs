using HR.Core.Domain.Entities;
using HR.Core.Domain.Services;
using HR.Core.Infrastructure.Data;
using HR.Core.Infrastructure.Services.Establishment;
using HR.Core.Infrastructure.Services.Separation;
using HRManagement.SharedKernel.Enums;
using Microsoft.EntityFrameworkCore;

namespace HRManagement.IntegrationTests;

/// <summary>
/// PLAN-63 (§1, the plan's PostgreSQL class): HR.Core's separation party on PostgreSQL itself, each command in its own transaction as the
/// inbox runs it. The vacate, its version and the <see cref="SeparationEffect"/> commit or roll back together; the same command delivered
/// twice at once (the bus runs up to eight of the endpoint concurrently) makes one effect and one vacated version — the employee's row
/// lock serializes them and the unique index backs it.
/// </summary>
[Collection("PostgreSql")]
public sealed class Sep063SeparationEffectPostgresTests(PostgreSqlFixture fixture)
{
    private static readonly Guid Tenant = Guid.Parse("a0000063-0000-4000-8000-0000000000e1");

    private static HRCoreDbContext Db(string connection) =>
        new(new DbContextOptionsBuilder<HRCoreDbContext>().UseNpgsql(connection).Options, new Msg040FixedTenant(Tenant));

    private async Task<(string Connection, Guid Employee, Guid Position)> SeedAsync(string name)
    {
        var connection = await fixture.CreateDatabaseAsync($"sep063e_{name}_{Guid.NewGuid():N}"[..40]);
        await using var db = Db(connection);
        await db.Database.MigrateAsync();
        var org = new OrgUnit { TenantId = Tenant, Code = $"OU-{name}", NameAr = "وحدة", NameEn = "Unit" };
        db.OrgUnits.Add(org);
        var employee = new Employee
        {
            TenantId = Tenant,
            NationalId = Guid.NewGuid().ToString("N")[..11],
            FirstName = "مغادر",
            LastName = "اختبار",
            FullName = "مغادر اختبار",
            CurrentStatus = EmploymentStatus.Active,
            PrimaryOrgUnitId = org.Id
        };
        db.Employees.Add(employee);
        var position = new FundedPosition
        {
            TenantId = Tenant,
            PositionCode = $"POS-{name}",
            GradeCode = "G5",
            BudgetYear = 2026,
            Status = FundedPositionStatus.Occupied,
            OccupantEmployeeId = employee.Id,
            OrgUnitId = org.Id
        };
        db.FundedPositions.Add(position);
        await db.SaveChangesAsync();
        return (connection, employee.Id, position.Id);
    }

    private static async Task ExecuteInTransactionAsync(string connection, Guid separation, Guid employee, bool commit)
    {
        await using var db = Db(connection);
        await using var transaction = await db.Database.BeginTransactionAsync();
        var effects = new SeparationHrCoreEffectsService(db, new EstablishmentService(), new FundedPositionVersionService(db));
        await effects.ExecuteAsync(separation, employee, "Termination", DateTime.UtcNow.Date, "DEC-SEP-2026-00063", CancellationToken.None);
        if (commit)
            await transaction.CommitAsync();
        else
            await transaction.RollbackAsync();
    }

    [Trait("Category", "Testcontainers")]
    [SkippableFact]
    public async Task The_vacate_its_version_and_its_effect_commit_or_roll_back_together()
    {
        Skip.IfNot(RealInfra.IsEnabled);
        var (connection, employee, position) = await SeedAsync("tx");
        var separation = Guid.NewGuid();

        await ExecuteInTransactionAsync(connection, separation, employee, commit: false);
        await using (var db = Db(connection))
        {
            Assert.Equal(FundedPositionStatus.Occupied, (await db.FundedPositions.AsNoTracking().SingleAsync(p => p.Id == position)).Status);
            Assert.Equal(0, await db.SeparationEffects.CountAsync());
            Assert.Equal(0, await db.FundedPositionVersions.CountAsync(v => v.FundedPositionId == position));
        }

        await ExecuteInTransactionAsync(connection, separation, employee, commit: true);
        await using (var db = Db(connection))
        {
            Assert.Equal(FundedPositionStatus.Vacant, (await db.FundedPositions.AsNoTracking().SingleAsync(p => p.Id == position)).Status);
            var effect = await db.SeparationEffects.AsNoTracking().SingleAsync();
            Assert.Equal((separation, (Guid?)position), (effect.SeparationRecordId, effect.VacatedPositionId));
            var version = await db.FundedPositionVersions.AsNoTracking().SingleAsync(v => v.FundedPositionId == position);
            Assert.Equal((EstablishmentOperationType.Vacated, "DEC-SEP-2026-00063"), (version.OperationType, version.DecisionReference!));
            Assert.True(RequisitionWorkflowRules.CanCreate(await db.FundedPositions.AsNoTracking().SingleAsync(p => p.Id == position)));
        }
    }

    [Trait("Category", "Testcontainers")]
    [SkippableFact]
    public async Task The_same_command_twice_at_once_makes_one_effect_and_one_vacated_version()
    {
        Skip.IfNot(RealInfra.IsEnabled);
        var (connection, employee, position) = await SeedAsync("race");
        var separation = Guid.NewGuid();

        await Task.WhenAll(Enumerable.Range(0, 2).Select(_ => Task.Run(() =>
            ExecuteInTransactionAsync(connection, separation, employee, commit: true))));

        await using var db = Db(connection);
        Assert.Equal(1, await db.SeparationEffects.CountAsync(e => e.SeparationRecordId == separation));
        Assert.Equal(1, await db.FundedPositionVersions.CountAsync(v => v.FundedPositionId == position
                                                                       && v.OperationType == EstablishmentOperationType.Vacated));
    }
}
