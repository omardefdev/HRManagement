using HR.Contracts.Infrastructure.Data;
using HR.Contracts.Infrastructure.Migrations;
using Microsoft.EntityFrameworkCore;

namespace HRManagement.IntegrationTests;

/// <summary>
/// PLAN-61 (P-5; AC-SEP-61h's first half): <c>SEP061_SeparationSourceAndEvidence</c> and <c>SEP061_CancelEmptyEmployeeSeparations</c> as a
/// server runs them — on SEP060's schema, owned by a NOSUPERUSER NOBYPASSRLS role (as production's <c>*_migrator</c>), forced row
/// security on every tenant table, two agencies. Planted rows: records with no employee left open (an executing judgment from before
/// PLAN-60's factory, a draft an older tag wrote after a rollback) with their linked transactions, one already cancelled, and ordinary
/// records. The migrator sees no row under FORCE: the cleanup works only because it lifts FORCE on each table it touches, and puts it back.
/// </summary>
[Collection("PostgreSql")]
public sealed class Sep061MigrationPostgreSqlTests(PostgreSqlFixture fixture)
{
    public const string PreviousMigration = "20261127235200_SEP060_SeparationStatusGovernance";

    private static readonly Guid TenantA = Guid.Parse("a0000061-0000-4000-8000-0000000000a1");
    private static readonly Guid TenantB = Guid.Parse("b0000061-0000-4000-8000-0000000000b1");

    private static readonly string[] TouchedTables = ["SeparationRecords", "ServiceTransactions", "ServiceTransactionStateHistories"];

    /// <summary>A record as SEP060's schema holds it, with its status.</summary>
    private static async Task<Guid> RecordAsync(string admin, Guid tenant, Guid employee, string status, string type = "Judicial")
    {
        var id = Guid.NewGuid();
        var cancelled = status == "Cancelled";
        await Pol047Pg.ExecAsync(admin, $"""
            INSERT INTO "SeparationRecords"
                ("Id","TenantId","CreatedAt","UpdatedAt","EmployeeId","SeparationType","EffectiveDate","IsCancelled","SeparationEventPublished",
                 "Status","IsLegacyDraft","SubmissionNo","CancellationReason")
            VALUES ('{id}','{tenant}',now(),now(),'{employee}','{type}','2026-11-01',{(cancelled ? "true" : "false")},
                    {(status is "Executing" ? "true" : "false")},'{status}',false,0,{(cancelled ? "'PLAN-60: سجل بلا موظف — لا يمكن اعتماده'" : "NULL")});
            """);
        return id;
    }

    private static async Task<Guid> LinkedTransactionAsync(string admin, Guid tenant, Guid record, string state)
    {
        var id = Guid.NewGuid();
        await Pol047Pg.ExecAsync(admin, $"""
            INSERT INTO "ServiceTransactions" ("Id","TenantId","CreatedAt","UpdatedAt","EmployeeId","TransactionType","State","SeparationRecordId")
            VALUES ('{id}','{tenant}',now(),now(),'00000000-0000-0000-0000-000000000000','Separation','{state}','{record}');
            """);
        return id;
    }

    private static Task<string> StatusAsync(string admin, Guid id) =>
        Pol047Pg.ScalarAsync<string>(admin,
            $"""SELECT "Status" || '|' || "IsCancelled"::text || '|' || coalesce("CancellationReason", '') FROM "SeparationRecords" WHERE "Id" = '{id}'""");

    private static Task<string> TransactionStateAsync(string admin, Guid id) =>
        Pol047Pg.ScalarAsync<string>(admin, $"""SELECT "State" FROM "ServiceTransactions" WHERE "Id" = '{id}'""");

    [Trait("Category", "Testcontainers")]
    [SkippableFact]
    public async Task The_cleanup_cancels_every_open_record_with_no_employee_and_its_transaction_as_a_non_superuser_owner_under_forced_row_security()
    {
        Skip.IfNot(RealInfra.IsEnabled);
        var (admin, owner) = await Sep060MigrationPostgreSqlTests.PreviousSchemaOwnedByAMigratorAsync(fixture, "sep061m", PreviousMigration);

        // Records with no employee, left open in each agency (one open record per employee per agency: SEP060's index).
        var executingA = await RecordAsync(admin, TenantA, Guid.Empty, "Executing");
        var executingATx = await LinkedTransactionAsync(admin, TenantA, executingA, "Executing");
        var draftB = await RecordAsync(admin, TenantB, Guid.Empty, "Draft");
        var draftBTx = await LinkedTransactionAsync(admin, TenantB, draftB, "Draft");
        var completedB = await RecordAsync(admin, TenantB, Guid.Empty, "Completed");
        var completedBTx = await LinkedTransactionAsync(admin, TenantB, completedB, "Completed");
        // Already cancelled by PLAN-60: kept with its own reason.
        var alreadyA = await RecordAsync(admin, TenantA, Guid.Empty, "Cancelled");
        // Ordinary records: untouched, with their transactions.
        var ordinaryA = await RecordAsync(admin, TenantA, Guid.NewGuid(), "Draft", "Resignation");
        var ordinaryATx = await LinkedTransactionAsync(admin, TenantA, ordinaryA, "Draft");
        var ordinaryB = await RecordAsync(admin, TenantB, Guid.NewGuid(), "Executing", "Termination");

        // The control: the owner is neither superuser nor exempt, and sees nothing under FORCE.
        Assert.False(await Pol047Pg.ScalarAsync<bool>(owner, "SELECT rolsuper OR rolbypassrls FROM pg_roles WHERE rolname = current_user"));
        Assert.Equal(0L, await Pol047Pg.ScalarAsync<long>(owner, """SELECT count(*) FROM "SeparationRecords" """));

        await using (var migrator = new ContractsDbContext(new DbContextOptionsBuilder<ContractsDbContext>().UseNpgsql(owner).Options))
            await migrator.Database.MigrateAsync();

        var reason = SEP061_CancelEmptyEmployeeSeparations.CancellationReason;
        Assert.Equal($"Cancelled|true|{reason}", await StatusAsync(admin, executingA));
        Assert.Equal($"Cancelled|true|{reason}", await StatusAsync(admin, draftB));
        Assert.Equal($"Cancelled|true|{reason}", await StatusAsync(admin, completedB));
        Assert.Equal("Cancelled|true|PLAN-60: سجل بلا موظف — لا يمكن اعتماده", await StatusAsync(admin, alreadyA));
        Assert.Equal("Draft|false|", await StatusAsync(admin, ordinaryA));
        Assert.Equal("Executing|false|", await StatusAsync(admin, ordinaryB));

        // The linked transactions follow, each with its history row; a completed one is history and stays.
        Assert.Equal("Cancelled", await TransactionStateAsync(admin, executingATx));
        Assert.Equal("Cancelled", await TransactionStateAsync(admin, draftBTx));
        Assert.Equal("Completed", await TransactionStateAsync(admin, completedBTx));
        Assert.Equal("Draft", await TransactionStateAsync(admin, ordinaryATx));
        Assert.Equal("Executing>Cancelled", await Pol047Pg.ScalarAsync<string>(admin,
            $"""SELECT "FromState" || '>' || "ToState" FROM "ServiceTransactionStateHistories" WHERE "TransactionId" = '{executingATx}'"""));
        Assert.Equal(2L, await Pol047Pg.ScalarAsync<long>(admin,
            $"""SELECT count(*) FROM "ServiceTransactionStateHistories" WHERE "Reason" = '{reason}'"""));

        // The record's new columns and the source's index (SEP061_SeparationSourceAndEvidence): an older row is Manual, with no source.
        Assert.Equal("Manual|", await Pol047Pg.ScalarAsync<string>(admin,
            $"""SELECT "SourceKind" || '|' || coalesce("SourceEntityId"::text, '') FROM "SeparationRecords" WHERE "Id" = '{ordinaryA}'"""));
        var index = await Pol047Pg.ScalarAsync<string>(admin,
            $"""SELECT indexdef FROM pg_indexes WHERE indexname = '{ContractsDbContext.SeparationRecordSourceIndexName}'""");
        Assert.Contains("UNIQUE", index);
        Assert.Contains("\"SourceEntityId\" IS NOT NULL", index);

        // FORCE is back on every table the cleanup touched, and the migrator sees no row again.
        foreach (var table in TouchedTables)
            Assert.True(await Pol047Pg.ScalarAsync<bool>(admin, $"SELECT relrowsecurity AND relforcerowsecurity FROM pg_class WHERE relname = '{table}'"), table);
        Assert.Equal(0L, await Pol047Pg.ScalarAsync<long>(owner, """SELECT count(*) FROM "SeparationRecords" """));
        Assert.Equal(2L, await Pol047Pg.ScalarAsync<long>(admin,
            """SELECT count(*) FROM "__EFMigrationsHistory" WHERE "MigrationId" LIKE '%SEP061%'"""));
    }

    [Trait("Category", "Testcontainers")]
    [SkippableFact]
    public async Task On_a_healthy_database_the_cleanup_matches_nothing_and_a_second_run_applies_nothing()
    {
        Skip.IfNot(RealInfra.IsEnabled);
        var (admin, owner) = await Sep060MigrationPostgreSqlTests.PreviousSchemaOwnedByAMigratorAsync(fixture, "sep061h", PreviousMigration);
        var ordinary = await RecordAsync(admin, TenantA, Guid.NewGuid(), "Draft", "Resignation");
        var before = await Pol047Pg.ScalarAsync<string>(admin,
            """SELECT md5(string_agg("Id"::text || "Status" || "IsCancelled"::text, ',' ORDER BY "Id")) FROM "SeparationRecords" """);

        await using (var migrator = new ContractsDbContext(new DbContextOptionsBuilder<ContractsDbContext>().UseNpgsql(owner).Options))
        {
            await migrator.Database.MigrateAsync();
            Assert.Empty(await migrator.Database.GetPendingMigrationsAsync());
            await migrator.Database.MigrateAsync();
        }

        Assert.Equal(before, await Pol047Pg.ScalarAsync<string>(admin,
            """SELECT md5(string_agg("Id"::text || "Status" || "IsCancelled"::text, ',' ORDER BY "Id")) FROM "SeparationRecords" """));
        Assert.Equal("Draft|false|", await StatusAsync(admin, ordinary));
        Assert.Equal(0L, await Pol047Pg.ScalarAsync<long>(admin, """SELECT count(*) FROM "ServiceTransactionStateHistories" """));
    }
}
