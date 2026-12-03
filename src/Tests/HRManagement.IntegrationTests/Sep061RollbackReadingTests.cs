using HR.Contracts.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace HRManagement.IntegrationTests;

/// <summary>
/// PLAN-61 (P-5, P-17): after a rollback, the previous tag (<c>b48068776b84</c>, SEP060's model) runs on the SEP061 schema. Its inserts name
/// only the columns its model has and succeed — <c>SourceKind</c> takes <c>Manual</c>, the other new columns stay empty — and its reads of
/// those columns return the rows as it wrote them. It writes no <c>SourceEntityId</c>, so it never meets the source's index. The one
/// exception, as PLAN-60's: its model maps <c>SeparationType</c> as text over seven names, and EF refuses <c>Death</c>, so a record of type
/// <c>Death</c> stops its separation pages. <c>docs/OPS_VPS_SINGLE_HOST.md</c> says so; fix forward.
/// </summary>
[Collection("PostgreSql")]
public sealed class Sep061RollbackReadingTests(PostgreSqlFixture fixture)
{
    private static readonly Guid Tenant = Guid.Parse("a0000061-0000-4000-8000-0000000000c1");

    /// <summary>The previous tag's <c>SeparationType</c>, in its order.</summary>
    private enum PreviousSeparationType
    {
        Resignation,
        Termination,
        EndOfContract,
        Retirement,
        Medical,
        Judicial,
        Disciplinary
    }

    [Trait("Category", "Testcontainers")]
    [SkippableFact]
    public async Task The_previous_tag_writes_and_reads_on_this_schema_and_never_meets_the_source_index()
    {
        Skip.IfNot(RealInfra.IsEnabled);
        var admin = await fixture.CreateDatabaseAsync($"sep061r_{Guid.NewGuid():N}"[..40]);
        await using (var db = new ContractsDbContext(new DbContextOptionsBuilder<ContractsDbContext>().UseNpgsql(admin).Options))
            await db.Database.MigrateAsync();

        // The previous tag's insert, in its own columns only (SEP060's model writes no source and no evidence).
        var employee = Guid.NewGuid();
        var record = await Sep060MigrationPostgreSqlTests.RecordAsync(admin, Tenant, employee, published: false);
        var other = await Sep060MigrationPostgreSqlTests.RecordAsync(admin, Tenant, Guid.NewGuid(), published: false);

        Assert.Equal("Manual|||||||", await Pol047Pg.ScalarAsync<string>(admin, $"""
            SELECT "SourceKind" || '|' || coalesce("SourceEntityId"::text, '') || '|' || coalesce("SourceReference", '') || '|'
                   || coalesce("EvidenceReference", '') || '|' || coalesce("NoticeExceptionReason", '') || '|'
                   || coalesce("LegalRuleStatus", '') || '|' || coalesce("SourceFinalityConfirmation", '') || '|' || coalesce("LaterSourceReferences", '')
            FROM "SeparationRecords" WHERE "Id" = '{record}'
            """));
        Assert.Equal($"{employee}|Resignation|2026-10-01|false|false", await Pol047Pg.ScalarAsync<string>(admin, $"""
            SELECT "EmployeeId"::text || '|' || "SeparationType" || '|' || "EffectiveDate"::text || '|' || "IsCancelled"::text || '|' || "SeparationEventPublished"::text
            FROM "SeparationRecords" WHERE "Id" = '{record}'
            """));

        // Many records with no source live side by side: the source's index binds only a record that has one.
        Assert.Equal(2L, await Pol047Pg.ScalarAsync<long>(admin,
            """SELECT count(*) FROM "SeparationRecords" WHERE "SourceEntityId" IS NULL AND "SourceKind" = 'Manual'"""));
        _ = other;

        // This tag's record of one source is the only one: a second insert of the same source is refused by the index.
        var source = Guid.NewGuid();
        await Pol047Pg.ExecAsync(admin, $"""
            UPDATE "SeparationRecords" SET "SourceKind" = 'Compliance', "SourceEntityId" = '{source}' WHERE "Id" = '{record}'
            """);
        var duplicate = await Assert.ThrowsAsync<Npgsql.PostgresException>(() => Pol047Pg.ExecAsync(admin, $"""
            UPDATE "SeparationRecords" SET "SourceKind" = 'Compliance', "SourceEntityId" = '{source}' WHERE "Id" = '{other}'
            """));
        Assert.Equal("23505", duplicate.SqlState);
        Assert.Equal(ContractsDbContext.SeparationRecordSourceIndexName, duplicate.ConstraintName);
    }

    [Fact]
    public void The_previous_tags_mapping_refuses_Death_and_reads_its_own_names_at_their_place()
    {
        var converter = new EnumToStringConverter<PreviousSeparationType>();
        var refused = Assert.Throws<InvalidOperationException>(() => converter.ConvertFromProvider("Death"));
        Assert.Contains("Death", refused.Message, StringComparison.Ordinal);

        // This tag keeps every older name at its place, so a row either tag writes reads back as the same type.
        foreach (var type in Enum.GetValues<PreviousSeparationType>())
        {
            Assert.Equal(type, converter.ConvertFromProvider(type.ToString()));
            Assert.True(Enum.TryParse<HR.Contracts.Domain.Enums.SeparationType>(type.ToString(), out var current) && (int)current == (int)type,
                type.ToString());
        }
    }
}
