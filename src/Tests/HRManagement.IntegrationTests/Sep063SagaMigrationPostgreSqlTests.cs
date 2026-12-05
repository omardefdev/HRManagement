using HR.Contracts.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace HRManagement.IntegrationTests;

/// <summary>
/// PLAN-63 (P-5, P-6): <c>SEP063_SeparationSagaCompensation</c> as a server runs it — on SEP062's schema, owned by a NOSUPERUSER NOBYPASSRLS
/// role (as production's <c>*_migrator</c>), with forced row security on every tenant table, in two agencies. A saga already compensating
/// keeps compensating; PLAN-62's records left waiting for an intervention after their saga's cancel are cancelled with their transaction;
/// a transaction still executing whose record and saga are cancelled is cancelled; every older saga and record keeps
/// <c>CompensatesByMarker = false</c>; the open index counts Compensating; FORCE is back on every table it touched.
/// </summary>
[Collection("PostgreSql")]
public sealed class Sep063SagaMigrationPostgreSqlTests(PostgreSqlFixture fixture)
{
    public const string PreviousMigration = "20261204100337_SEP062_ClearanceItems";

    private static readonly Guid TenantA = Guid.Parse("a0000063-0000-4000-8000-0000000000a1");
    private static readonly Guid TenantB = Guid.Parse("b0000063-0000-4000-8000-0000000000b1");

    private static readonly string[] TouchedTables =
        ["SeparationRecords", "SeparationSagaStates", "ServiceTransactions", "ServiceTransactionStateHistories"];

    private static ContractsDbContext Db(string connection) =>
        new(new DbContextOptionsBuilder<ContractsDbContext>().UseNpgsql(connection).Options);

    private static async Task<Guid> RecordAsync(string admin, Guid tenant, string status, bool cancelled = false)
    {
        var id = Guid.NewGuid();
        await Pol047Pg.ExecAsync(admin, $"""
            INSERT INTO "SeparationRecords"
                ("Id","TenantId","CreatedAt","UpdatedAt","EmployeeId","SeparationType","EffectiveDate","IsCancelled","SeparationEventPublished","Status")
            VALUES ('{id}','{tenant}',now(),now(),'{Guid.NewGuid()}','Termination','2026-11-01',{(cancelled ? "true" : "false")},true,'{status}');
            """);
        return id;
    }

    private static async Task<Guid> TransactionAsync(string admin, Guid tenant, Guid record, string state)
    {
        var id = Guid.NewGuid();
        await Pol047Pg.ExecAsync(admin, $"""
            INSERT INTO "ServiceTransactions" ("Id","TenantId","CreatedAt","UpdatedAt","EmployeeId","TransactionType","State","SeparationRecordId")
            VALUES ('{id}','{tenant}',now(),now(),'{Guid.NewGuid()}','Separation','{state}','{record}');
            """);
        return id;
    }

    private static Task<string> RecordStateAsync(string admin, Guid id) =>
        Pol047Pg.ScalarAsync<string>(admin, $"""
            SELECT "Status" || '|' || "IsCancelled"::text || '|' || "CompensatesByMarker"::text || '|' || coalesce("CancellationReason", '-')
            FROM "SeparationRecords" WHERE "Id" = '{id}'
            """);

    [Trait("Category", "Testcontainers")]
    [SkippableFact]
    public async Task The_migration_keeps_compensating_sagas_and_closes_the_cancelled_leftovers_as_a_non_superuser_under_forced_row_security()
    {
        Skip.IfNot(RealInfra.IsEnabled);
        var (admin, owner) = await Sep060MigrationPostgreSqlTests.PreviousSchemaOwnedByAMigratorAsync(fixture, "sep063m", PreviousMigration);

        // A saga already compensating (agency A); an older saga still executing (agency B).
        var compensating = await RecordAsync(admin, TenantA, "Executing");
        await Sep060MigrationPostgreSqlTests.SagaAsync(admin, TenantA, compensating, "Compensating");
        var executing = await RecordAsync(admin, TenantB, "Executing");
        await Sep060MigrationPostgreSqlTests.SagaAsync(admin, TenantB, executing, "AwaitingParties");
        var executingTx = await TransactionAsync(admin, TenantB, executing, "Executing");

        // PLAN-62's D16 leftover: the record still waiting, its saga cancelled, its transaction executing.
        var leftover = await RecordAsync(admin, TenantA, "AwaitingIntervention");
        await Sep060MigrationPostgreSqlTests.SagaAsync(admin, TenantA, leftover, "Cancelled");
        var leftoverTx = await TransactionAsync(admin, TenantA, leftover, "Executing");
        // The reconciler cancelled the record at a start, its transaction left executing.
        var reconciled = await RecordAsync(admin, TenantB, "Cancelled", cancelled: true);
        await Sep060MigrationPostgreSqlTests.SagaAsync(admin, TenantB, reconciled, "Cancelled");
        var reconciledTx = await TransactionAsync(admin, TenantB, reconciled, "Executing");
        // A record waiting for an intervention whose saga is not cancelled: untouched.
        var waiting = await RecordAsync(admin, TenantA, "AwaitingIntervention");
        await Sep060MigrationPostgreSqlTests.SagaAsync(admin, TenantA, waiting, "AwaitingIntervention");

        Assert.False(await Pol047Pg.ScalarAsync<bool>(owner, "SELECT rolsuper OR rolbypassrls FROM pg_roles WHERE rolname = current_user"));
        Assert.Equal(0L, await Pol047Pg.ScalarAsync<long>(owner, """SELECT count(*) FROM "SeparationRecords" """));

        await using (var migrator = Db(owner))
            await migrator.Database.MigrateAsync();

        Assert.True(await Pol047Pg.ScalarAsync<bool>(admin, $"""SELECT "IsCompensating" FROM "SeparationSagaStates" WHERE "SeparationRecordId" = '{compensating}'"""));
        Assert.False(await Pol047Pg.ScalarAsync<bool>(admin, $"""SELECT "IsCompensating" FROM "SeparationSagaStates" WHERE "SeparationRecordId" = '{executing}'"""));
        Assert.Equal(0L, await Pol047Pg.ScalarAsync<long>(admin, """SELECT count(*) FROM "SeparationSagaStates" WHERE "CompensatesByMarker" """));

        Assert.Equal("Cancelled|true|false|PLAN-63: إلغاء سابق اكتمل تعويضه", await RecordStateAsync(admin, leftover));
        Assert.Equal("Cancelled", await Pol047Pg.ScalarAsync<string>(admin, $"""SELECT "State" FROM "ServiceTransactions" WHERE "Id" = '{leftoverTx}'"""));
        Assert.Equal("Cancelled", await Pol047Pg.ScalarAsync<string>(admin, $"""SELECT "State" FROM "ServiceTransactions" WHERE "Id" = '{reconciledTx}'"""));
        Assert.Equal(2L, await Pol047Pg.ScalarAsync<long>(admin, $"""
            SELECT count(*) FROM "ServiceTransactionStateHistories"
            WHERE "TransactionId" IN ('{leftoverTx}', '{reconciledTx}') AND "FromState" = 'Executing' AND "ToState" = 'Cancelled'
              AND "Reason" = 'PLAN-63: إلغاء سابق اكتمل تعويضه'
            """));
        Assert.Equal(TenantB, await Pol047Pg.ScalarAsync<Guid>(admin,
            $"""SELECT "TenantId" FROM "ServiceTransactionStateHistories" WHERE "TransactionId" = '{reconciledTx}'"""));
        Assert.Equal("Executing|false|false|-", await RecordStateAsync(admin, executing));
        Assert.Equal("Executing", await Pol047Pg.ScalarAsync<string>(admin, $"""SELECT "State" FROM "ServiceTransactions" WHERE "Id" = '{executingTx}'"""));
        Assert.Equal("AwaitingIntervention|false|false|-", await RecordStateAsync(admin, waiting));
        Assert.Equal("Executing|false|false|-", await RecordStateAsync(admin, compensating));

        Assert.Contains("'Compensating'", await Pol047Pg.ScalarAsync<string>(admin,
            """SELECT indexdef FROM pg_indexes WHERE indexname = 'IX_SeparationRecords_Tenant_Employee_Open'"""));

        foreach (var table in TouchedTables)
            Assert.True(await Pol047Pg.ScalarAsync<bool>(admin, $"SELECT relrowsecurity AND relforcerowsecurity FROM pg_class WHERE relname = '{table}'"), table);
        Assert.Equal(0L, await Pol047Pg.ScalarAsync<long>(owner, """SELECT count(*) FROM "SeparationRecords" """));
    }
}
