using HR.Contracts.Infrastructure.Data;
using HR.Core.Domain.Services;
using HR.Core.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Records.Archive.Infrastructure.Consumers;
using Records.Archive.Infrastructure.Data;
using CoreScrub = HR.Core.Infrastructure.Migrations.TBH079_ScrubClinicalText;
using ContractsScrub = HR.Contracts.Infrastructure.Migrations.TBH079_ScrubClinicalText;
using ArchiveScrub = Records.Archive.Infrastructure.Migrations.TBH079_ScrubClinicalText;

namespace HRManagement.IntegrationTests;

/// <summary>
/// PLAN-79 (P-8, P-11, D-79-2): the three data steps that replace the clinical text earlier releases copied out of HR.Health, each on
/// planted rows of two agencies, run by a non-superuser owner of the tables under forced row security, as the migrator runs them: the
/// marker or the prefix kept, the text gone, the fixed line there; a row of another kind untouched; a second run changes nothing; forced
/// row security back on. The planted texts are made up by the test.
/// </summary>
[Collection("PostgreSql")]
public sealed class Tbh079ScrubTests(PostgreSqlFixture fixture)
{
    private static readonly Guid Agency = Guid.Parse("a0000079-0000-4000-8000-0000000000a1");
    private static readonly Guid Other = Guid.Parse("a0000079-0000-4000-8000-0000000000b2");

    /// <summary>A migrated database, its tables owned by a non-superuser role with forced row security on <paramref name="tables"/>.</summary>
    private async Task<(string Admin, string Owner)> PrepareAsync(string name, Func<string, DbContext> context, params string[] tables)
    {
        var admin = await fixture.CreateDatabaseAsync($"tbh079_{name}_{Guid.NewGuid():N}"[..40]);
        await using (var db = context(admin))
            await db.Database.MigrateAsync();
        var role = $"tbh079_{name}_{Guid.NewGuid():N}"[..24];
        var database = new NpgsqlConnectionStringBuilder(admin).Database!;
        var force = string.Join("\n", tables.Select(t => $"ALTER TABLE \"{t}\" ENABLE ROW LEVEL SECURITY; ALTER TABLE \"{t}\" FORCE ROW LEVEL SECURITY;"));
        await Pol047Pg.ExecAsync(admin, $"""
            CREATE ROLE {role} LOGIN PASSWORD 'tbh079_pwd' NOSUPERUSER NOCREATEDB NOCREATEROLE NOBYPASSRLS;
            GRANT CONNECT ON DATABASE "{database}" TO {role};
            GRANT USAGE, CREATE ON SCHEMA public TO {role};
            DO $do$
            DECLARE t record;
            BEGIN
                FOR t IN SELECT tablename FROM pg_tables WHERE schemaname = 'public' LOOP
                    EXECUTE format('ALTER TABLE public.%I OWNER TO {role}', t.tablename);
                END LOOP;
            END
            $do$;
            {force}
            """);
        return (admin, new NpgsqlConnectionStringBuilder(admin) { Username = role, Password = "tbh079_pwd" }.ConnectionString);
    }

    /// <summary>Rows planted as the administrator, foreign keys aside (the steps read only the columns they rewrite).</summary>
    private static Task PlantAsync(string admin, string sql) =>
        Pol047Pg.ExecAsync(admin, $"SET session_replication_role = replica;\n{sql}\nSET session_replication_role = origin;");

    private static async Task SecondRunChangesNothingAsync(string admin, string owner, string step, string fingerprint, params string[] tables)
    {
        var before = await Pol047Pg.ScalarAsync<string>(admin, fingerprint);
        await Pol047Pg.ExecAsync(owner, step);
        Assert.Equal(before, await Pol047Pg.ScalarAsync<string>(admin, fingerprint));
        foreach (var table in tables)
            Assert.True(await Pol047Pg.ScalarAsync<bool>(admin, $"SELECT relrowsecurity AND relforcerowsecurity FROM pg_class WHERE oid = '\"{table}\"'::regclass"), table);
    }

    [Trait("Category", "Testcontainers")]
    [SkippableFact]
    public async Task HR_Core_keeps_each_marker_and_its_source_and_replaces_the_text_after_it_by_todays_fixed_line()
    {
        Skip.IfNot(RealInfra.IsEnabled);
        var (admin, owner) = await PrepareAsync("core", cs => new HRCoreDbContext(new DbContextOptionsBuilder<HRCoreDbContext>().UseNpgsql(cs).Options),
            "EmploymentStatusHistories", "EmploymentRecords");

        var (retire, other, limited, recommendation, bare, revised, plain, empty) =
            (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        var record = Guid.NewGuid();
        var otherRecord = Guid.NewGuid();
        string Marker(string prefix, Guid id) => $"{prefix}:{id:D}";
        var lines = new Dictionary<Guid, (Guid Tenant, string? Reason)>
        {
            [retire] = (Agency, $"{Marker("MedicalDecision", retire)} Source=HR.Health — {MedicalEmploymentEffectRules.CommitteeRetirementNote} — نص تجريبي أول"),
            [other] = (Agency, $"{Marker("MedicalDecision", other)} Source=HR.Health — نص تجريبي ثانٍ للجنة"),
            [limited] = (Agency, $"{Marker("MedicalDecision", limited)} Source=HR.Health — {MedicalEmploymentEffectRules.LimitedDutiesNote}"),
            [recommendation] = (Other, $"{Marker("MedicalRecommendation", recommendation)} Source=HR.Health — {MedicalEmploymentEffectRules.RecommendationNote} — نص تجريبي ثالث"),
            [bare] = (Other, $"{Marker("MedicalRecommendation", bare)} — نص تجريبي رابع"),
            [revised] = (Agency, $"{Marker("MedicalDecisionRevised", revised)} Source=HR.Health — {MedicalEmploymentEffectRules.RevisionNote}"),
            [plain] = (Agency, "تغيير الحالة — نقل إداري"),
            [empty] = (Agency, null),
        };
        var histories = string.Join(",\n", lines.Select(kv =>
            $"('{kv.Key:D}', '{kv.Value.Tenant:D}', now(), now(), '{Guid.NewGuid():D}', 'Active', 'Active', now(), {(kv.Value.Reason is null ? "NULL" : $"'{kv.Value.Reason}'")})"));
        await PlantAsync(admin, $"""
            INSERT INTO "EmploymentStatusHistories" ("Id", "TenantId", "CreatedAt", "UpdatedAt", "EmployeeId", "OldStatus", "NewStatus", "ChangedAt", "Reason") VALUES
            {histories};
            INSERT INTO "EmploymentRecords" ("Id", "TenantId", "CreatedAt", "UpdatedAt", "EmployeeId", "PositionTitle", "StartDate", "EmploymentType", "Status", "Notes") VALUES
              ('{record:D}', '{Other:D}', now(), now(), '{Guid.NewGuid():D}', 'مهام محدودة (لجنة طبية)', now(), 0, 'Active', '{Marker("MedicalDecision", record)} Source=HR.Health — LIMITED_DUTIES'),
              ('{otherRecord:D}', '{Agency:D}', now(), now(), '{Guid.NewGuid():D}', 'محاسب', now(), 0, 'Active', 'ملاحظة إدارية');
            """);

        await Pol047Pg.ExecAsync(owner, CoreScrub.DataStep);

        Task<string> Reason(Guid id) => Pol047Pg.ScalarAsync<string>(admin, $"SELECT coalesce(\"Reason\", 'none') FROM \"EmploymentStatusHistories\" WHERE \"Id\"='{id:D}'");
        Assert.Equal($"{Marker("MedicalDecision", retire)} Source=HR.Health — {MedicalEmploymentEffectRules.CommitteeRetirementNote}", await Reason(retire));
        Assert.Equal($"{Marker("MedicalDecision", other)} Source=HR.Health — {MedicalEmploymentEffectRules.OtherDecisionNote}", await Reason(other));
        Assert.Equal(lines[limited].Reason, await Reason(limited));
        Assert.Equal($"{Marker("MedicalRecommendation", recommendation)} Source=HR.Health — {MedicalEmploymentEffectRules.RecommendationNote}", await Reason(recommendation));
        Assert.Equal($"{Marker("MedicalRecommendation", bare)} — {MedicalEmploymentEffectRules.RecommendationNote}", await Reason(bare));
        Assert.Equal(lines[revised].Reason, await Reason(revised));
        Assert.Equal(lines[plain].Reason, await Reason(plain));
        Assert.Equal("none", await Reason(empty));
        Assert.Equal($"{Marker("MedicalDecision", record)} Source=HR.Health — {MedicalEmploymentEffectRules.OtherDecisionNote}",
            await Pol047Pg.ScalarAsync<string>(admin, $"SELECT \"Notes\" FROM \"EmploymentRecords\" WHERE \"Id\"='{record:D}'"));
        Assert.Equal("ملاحظة إدارية", await Pol047Pg.ScalarAsync<string>(admin, $"SELECT \"Notes\" FROM \"EmploymentRecords\" WHERE \"Id\"='{otherRecord:D}'"));
        // The made-up texts are nowhere in the two columns.
        Assert.Equal(0L, await Pol047Pg.ScalarAsync<long>(admin,
            "SELECT (SELECT count(*) FROM \"EmploymentStatusHistories\" WHERE \"Reason\" LIKE '%نص تجريبي%') + (SELECT count(*) FROM \"EmploymentRecords\" WHERE \"Notes\" LIKE '%LIMITED_DUTIES%')"));

        await SecondRunChangesNothingAsync(admin, owner, CoreScrub.DataStep, """
            SELECT md5(coalesce((SELECT string_agg("Id"::text || coalesce("Reason", '-'), '' ORDER BY "Id") FROM "EmploymentStatusHistories"), '') ||
                       coalesce((SELECT string_agg("Id"::text || coalesce("Notes", '-'), '' ORDER BY "Id") FROM "EmploymentRecords"), ''))
            """, "EmploymentStatusHistories", "EmploymentRecords");
    }

    [Trait("Category", "Testcontainers")]
    [SkippableFact]
    public async Task HR_Contracts_replaces_the_reason_of_every_separation_from_HR_Health_and_of_no_other()
    {
        Skip.IfNot(RealInfra.IsEnabled);
        var (admin, owner) = await PrepareAsync("contracts", cs => new ContractsDbContext(new DbContextOptionsBuilder<ContractsDbContext>().UseNpgsql(cs).Options),
            "SeparationRecords");

        var (health, healthOther, healthNull, healthBlank, manual) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        string Row(Guid id, Guid tenant, string source, string? reason, int number) =>
            $"('{id:D}', '{tenant:D}', now(), now(), '{Guid.NewGuid():D}', '2027-02-01', 'Medical', 'Draft', '{source}', {(reason is null ? "NULL" : $"'{reason}'")}, " +
            $"{number}, false, false, false, false, false)";
        await PlantAsync(admin, $"""
            INSERT INTO "SeparationRecords" ("Id", "TenantId", "CreatedAt", "UpdatedAt", "EmployeeId", "EffectiveDate", "SeparationType", "Status", "SourceKind",
                                             "Reason", "SubmissionNo", "CompensatesByMarker", "IsCancelled", "IsLegacyDraft", "PostCompletionIssue",
                                             "SeparationEventPublished") VALUES
              {Row(health, Agency, "Health", "نص تجريبي من اللجنة", 0)},
              {Row(healthOther, Other, "Health", "نص تجريبي آخر", 0)},
              {Row(healthNull, Agency, "Health", null, 0)},
              {Row(healthBlank, Agency, "Health", "  ", 0)},
              {Row(manual, Agency, "Manual", "سبب إداري يدوي", 0)};
            """);

        await Pol047Pg.ExecAsync(owner, ContractsScrub.DataStep);

        Task<string> Reason(Guid id) => Pol047Pg.ScalarAsync<string>(admin, $"SELECT coalesce(\"Reason\", 'none') FROM \"SeparationRecords\" WHERE \"Id\"='{id:D}'");
        Assert.Equal(ContractsScrub.MedicalSeparationReason, await Reason(health));
        Assert.Equal(ContractsScrub.MedicalSeparationReason, await Reason(healthOther));
        Assert.Equal("none", await Reason(healthNull));
        Assert.Equal("  ", await Reason(healthBlank));
        Assert.Equal("سبب إداري يدوي", await Reason(manual));

        await SecondRunChangesNothingAsync(admin, owner, ContractsScrub.DataStep,
            """SELECT md5(coalesce((SELECT string_agg("Id"::text || coalesce("Reason", '-'), '' ORDER BY "Id") FROM "SeparationRecords"), ''))""",
            "SeparationRecords");
    }

    /// <summary>The two titles the archive's consumers wrote until PLAN-81, whose own migration rewrites them (ARC081_BackfillSource).</summary>
    private static string OldDecisionTitle(string code, Guid employee, string reference) =>
        $"{MedicalArchiveTitles.DecisionPrefix}{code} للموظف {employee} [{reference}]";

    private static string OldRecommendationTitle(string type, Guid employee, Guid recommendation) =>
        $"{MedicalArchiveTitles.RecommendationPrefix}{type} للموظف {employee} [{recommendation:N}]";

    [Trait("Category", "Testcontainers")]
    [SkippableFact]
    public async Task Records_Archive_removes_the_text_between_the_employee_and_the_reference_so_a_title_is_what_the_consumer_writes_today()
    {
        Skip.IfNot(RealInfra.IsEnabled);
        var (admin, owner) = await PrepareAsync("archive", cs => new ArchiveDbContext(new DbContextOptionsBuilder<ArchiveDbContext>().UseNpgsql(cs).Options),
            "ArchiveItems");

        var employee = Guid.NewGuid();
        var report = Guid.NewGuid();
        var recommendationId = Guid.NewGuid();
        var items = new Dictionary<string, (Guid Tenant, string Title)>
        {
            ["decision"] = (Agency, $"{MedicalArchiveTitles.DecisionPrefix}MEDICAL_RETIREMENT للموظف {employee}: نص تجريبي [مع قوسين] [{report}]"),
            ["decision78"] = (Other, $"{MedicalArchiveTitles.DecisionPrefix}LIMITED_DUTIES للموظف {employee}:  [{report}]"),
            ["recommendation"] = (Agency, $"{MedicalArchiveTitles.RecommendationPrefix}FitnessForDuty للموظف {employee}: تفاصيل تجريبية [{recommendationId:N}]"),
            ["today"] = (Agency, OldDecisionTitle("COMPENSATION", employee, report.ToString())),
            ["unrelated"] = (Agency, "ملف موظف — عقد العمل: نص [ARC-1]"),
            // The oldest shape (before 2026-10-21): no reference after the text.
            ["bare"] = (Other, $"{MedicalArchiveTitles.DecisionPrefix}OTHER للموظف {employee}: نص تجريبي قديم بلا مرجع"),
        };
        var rows = string.Join(",\n", items.Select((kv, i) =>
            $"('{Guid.NewGuid():D}', '{kv.Value.Tenant:D}', now(), now(), '{kv.Value.Title}', 'ARC-79-{i}-{Guid.NewGuid():N}', 0, false, false)"));
        await PlantAsync(admin, $"""
            INSERT INTO "ArchiveItems" ("Id", "TenantId", "CreatedAt", "UpdatedAt", "Title", "ReferenceNumber", "Format", "IsDisposeCancelled", "IsOnLegalHold") VALUES
            {rows};
            """);

        await Pol047Pg.ExecAsync(owner, ArchiveScrub.DataStep);

        async Task<long> Count(string title) =>
            await Pol047Pg.ScalarAsync<long>(admin, $"SELECT count(*) FROM \"ArchiveItems\" WHERE \"Title\" = '{title}'");
        Assert.Equal(1L, await Count(OldDecisionTitle("MEDICAL_RETIREMENT", employee, report.ToString())));
        Assert.Equal(1L, await Count(OldDecisionTitle("LIMITED_DUTIES", employee, report.ToString())));
        Assert.Equal(1L, await Count(OldRecommendationTitle("FitnessForDuty", employee, recommendationId)));
        Assert.Equal(1L, await Count(OldDecisionTitle("COMPENSATION", employee, report.ToString())));
        Assert.Equal(1L, await Count(items["unrelated"].Title));
        Assert.Equal(1L, await Count($"{MedicalArchiveTitles.DecisionPrefix}OTHER للموظف {employee}"));
        Assert.Equal(0L, await Pol047Pg.ScalarAsync<long>(admin, "SELECT count(*) FROM \"ArchiveItems\" WHERE \"Title\" LIKE '%تجريبي%'"));

        await SecondRunChangesNothingAsync(admin, owner, ArchiveScrub.DataStep,
            """SELECT md5(coalesce((SELECT string_agg("Id"::text || "Title", '' ORDER BY "Id") FROM "ArchiveItems"), ''))""",
            "ArchiveItems");
    }
}
