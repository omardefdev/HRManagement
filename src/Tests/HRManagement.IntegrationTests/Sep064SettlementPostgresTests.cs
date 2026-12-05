using HRManagement.MessageContracts.Events;
using HRManagement.ServiceDefaults;
using HRManagement.TestSupport;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.Logging.Abstractions;
using MassTransit;
using Moq;
using Npgsql;
using Payroll.Application.Features.EndOfService;
using Payroll.Application.Features.InboundEvents;
using Payroll.Application.Services;
using Payroll.Domain.Entities;
using Payroll.Domain.Enums;
using Payroll.Domain.Services.EndOfService;
using Payroll.Infrastructure.Consumers;
using Payroll.Infrastructure.Data;
using Payroll.Infrastructure.Repositories;

namespace HRManagement.IntegrationTests;

/// <summary>
/// PLAN-64 (§2, P-5, P-7, P-9) on PostgreSQL:
/// <list type="bullet">
/// <item>The data step of <c>SEP064_SettlementGovernance</c>, run as a non-superuser owner (as production's <c>payroll_migrator</c>) with
/// forced row security on every tenant table: each legacy version of law 50 and law 53 gains the packs' interim rules (a v2 version and a
/// regime without rules gain none), every older settlement is legacy, an older unapplied final recovery its settlement covers is marked
/// (by PLAN-63's marker, or by its employee's one settlement) and the rest are left; FORCE is back on every table it lifted, and on the new
/// tables.</item>
/// <item>The settlement, its lines, the profile it closes and the installments it takes are one save: a failure in the middle leaves
/// nothing; a run's loader never takes an installment a settlement took, after a rehire too.</item>
/// <item>One settlement per separation; its revisions are its lines'.</item>
/// <item>The clearance: heard before the settlement, the settlement starts from it; an older event changes nothing; the party and the
/// clearance consumer on one separation are ordered by its advisory lock (a «مغلقة» heard while the settlement is being made is not
/// lost). Two approvals of one draft at once: one wins (xmin).</item>
/// </list>
/// </summary>
[Collection("PostgreSql")]
public sealed class Sep064SettlementPostgresTests(PostgreSqlFixture fixture)
{
    private const string PreviousMigration = "20261205004931_SEP063_PayProfileSeparationMarker";
    private static readonly Guid TenantA = Guid.Parse("a0000064-0000-4000-8000-0000000000a1");
    private static readonly Guid TenantB = Guid.Parse("b0000064-0000-4000-8000-0000000000b1");

    private static PayrollDbContext Db(string connection, Guid tenant)
    {
        var context = new Msg040FixedTenant(tenant);
        return new PayrollDbContext(
            new DbContextOptionsBuilder<PayrollDbContext>().UseNpgsql(connection).AddInterceptors(new TenantIdStampInterceptor(context)).Options,
            context);
    }

    private static string Sep064(PayrollDbContext db) =>
        db.Database.GetMigrations().Single(m => m.EndsWith("_SEP064_SettlementGovernance", StringComparison.Ordinal));

    /// <summary>A row of the previous schema, written by SQL: its required columns filled (a later plan's columns never matter).</summary>
    private static async Task InsertAsync(string admin, string table, Dictionary<string, string> known)
    {
        var required = (await Pol047Pg.ScalarAsync<string>(admin, $"""
            SELECT string_agg(column_name || ':' || data_type, ',') FROM information_schema.columns
            WHERE table_schema = 'public' AND table_name = '{table}' AND is_nullable = 'NO' AND column_default IS NULL
            """)).Split(',', StringSplitOptions.RemoveEmptyEntries);
        var columns = new List<string>();
        var values = new List<string>();
        foreach (var column in required)
        {
            var parts = column.Split(':', 2);
            columns.Add($"\"{parts[0]}\"");
            values.Add(known.TryGetValue(parts[0], out var value) ? value : parts[1] switch
            {
                "uuid" => $"'{Guid.NewGuid()}'",
                "integer" or "smallint" or "bigint" or "numeric" => "0",
                "boolean" => "false",
                "date" => "'2000-01-01'",
                var t when t.StartsWith("timestamp", StringComparison.Ordinal) => "now()",
                _ => "'x'"
            });
        }

        foreach (var (column, value) in known.Where(k => !required.Any(r => r.StartsWith(k.Key + ":", StringComparison.Ordinal))))
        {
            columns.Add($"\"{column}\"");
            values.Add(value);
        }

        await Pol047Pg.ExecAsync(admin, $"INSERT INTO \"{table}\" ({string.Join(", ", columns)}) VALUES ({string.Join(", ", values)});");
    }

    private static async Task<Guid> VersionAsync(string admin, Guid tenant, string code, string regime, int schema)
    {
        var id = Guid.NewGuid();
        await InsertAsync(admin, "PayrollConfigurations", new()
        {
            ["Id"] = $"'{id}'",
            ["TenantId"] = $"'{tenant}'",
            ["Code"] = $"'{code}'",
            ["RegimeCode"] = $"'{regime}'",
            ["NameAr"] = "'نسخة'",
            ["PublicationStatus"] = "'Published'",
            ["ProrationDaysBasis"] = "'WorkingDays'",
            ["RoundingMode"] = "'AwayFromZero'",
            ["NonWorkingDays"] = "'Friday,Saturday'",
            ["TaxableBaseMode"] = "'GrossPay'",
            ["CurrencyCode"] = "'SYP'",
            ["VersionNumber"] = "1",
            ["HashSchemaVersion"] = schema.ToString(System.Globalization.CultureInfo.InvariantCulture),
            ["EffectiveFrom"] = "'2000-01-01'"
        });
        return id;
    }

    private static async Task<Guid> SettlementAsync(string admin, Guid tenant, Guid employee, Guid? separation)
    {
        var id = Guid.NewGuid();
        await InsertAsync(admin, "EndOfServiceSettlements", new()
        {
            ["Id"] = $"'{id}'",
            ["TenantId"] = $"'{tenant}'",
            ["EmployeeId"] = $"'{employee}'",
            ["Status"] = "'Approved'",
            ["NetSettlement"] = "1250.00",
            ["SeparationRecordId"] = separation is Guid s ? $"'{s}'" : "NULL"
        });
        return id;
    }

    private static async Task<Guid> FinalRecoveryAsync(string admin, Guid tenant, Guid employee, string? reference, Guid? appliedInRun = null)
    {
        var id = Guid.NewGuid();
        await InsertAsync(admin, "DeductionRecords", new()
        {
            ["Id"] = $"'{id}'",
            ["TenantId"] = $"'{tenant}'",
            ["EmployeeId"] = $"'{employee}'",
            ["DeductionType"] = "'AdvanceFinalRecovery'",
            ["Amount"] = "500.00",
            ["ApprovalStatus"] = "'Approved'",
            ["Origin"] = "'System'",
            ["SourceReference"] = reference is null ? "NULL" : $"'{reference}'",
            ["AppliedInRunId"] = appliedInRun is Guid run ? $"'{run}'" : "NULL"
        });
        return id;
    }

    [Trait("Category", "Testcontainers")]
    [SkippableFact]
    public async Task The_data_step_as_the_migrator_under_forced_row_security_changes_what_it_names_and_puts_FORCE_back()
    {
        Skip.IfNot(RealInfra.IsEnabled);
        var admin = await fixture.CreateDatabaseAsync($"sep064_mig_{Guid.NewGuid():N}"[..40]);
        string sep064;
        await using (var db = Db(admin, TenantA))
        {
            await db.GetService<IMigrator>().MigrateAsync(PreviousMigration);
            sep064 = Sep064(db);
        }

        // The previous schema's rows, in two agencies (as the superuser).
        var law50A = await VersionAsync(admin, TenantA, "LAW_50_2004", "LAW_50_2004", 1);
        var law53B = await VersionAsync(admin, TenantB, "LAW_53_2021", "LAW_53_2021", 1);
        var v2A = await VersionAsync(admin, TenantA, "LAW_50_2004_V2", "LAW_50_2004", 2);
        var civilA = await VersionAsync(admin, TenantA, "CIVIL_SERVICE_2026", "CIVIL_SERVICE_2026", 1);
        var (e1, e2, e3) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        var s1Separation = Guid.NewGuid();
        var s1 = await SettlementAsync(admin, TenantA, e1, s1Separation);
        var s2 = await SettlementAsync(admin, TenantB, e2, null);
        var run = Guid.NewGuid();
        await InsertAsync(admin, "PayrollRuns", new()
        {
            ["Id"] = $"'{run}'",
            ["TenantId"] = $"'{TenantA}'",
            ["PeriodStart"] = "'2025-01-01'",
            ["PeriodEnd"] = "'2025-01-31'",
            ["RunDate"] = "'2025-01-31'",
            ["Status"] = "8",
            ["RunType"] = "'Regular'"
        });
        var bySeparation = await FinalRecoveryAsync(admin, TenantA, e1, $"SeparationRecordId={s1Separation:D}");
        var byEmployee = await FinalRecoveryAsync(admin, TenantB, e2, null);
        var noSettlement = await FinalRecoveryAsync(admin, TenantA, e3, null);
        var applied = await FinalRecoveryAsync(admin, TenantA, e1, $"SeparationRecordId={s1Separation:D}", run);

        // A non-superuser owner with forced row security on every tenant table, as production's migrator.
        var role = $"sep064_owner_{Guid.NewGuid():N}"[..24];
        var database = new NpgsqlConnectionStringBuilder(admin).Database;
        var login = $"sep064-{Guid.NewGuid():N}";
        await Pol047Pg.ExecAsync(admin, $"""
            CREATE ROLE {role} LOGIN PASSWORD '{login}' NOSUPERUSER NOCREATEDB NOCREATEROLE NOBYPASSRLS;
            GRANT CONNECT ON DATABASE "{database}" TO {role};
            GRANT USAGE, CREATE ON SCHEMA public TO {role};
            DO $do$
            DECLARE t record;
            BEGIN
                FOR t IN SELECT tablename FROM pg_tables WHERE schemaname = 'public' LOOP
                    EXECUTE format('ALTER TABLE public.%I OWNER TO {role}', t.tablename);
                END LOOP;
                FOR t IN SELECT c.table_name FROM information_schema.columns c
                         JOIN pg_tables p ON p.schemaname = 'public' AND p.tablename = c.table_name
                         WHERE c.table_schema = 'public' AND c.column_name = 'TenantId' LOOP
                    EXECUTE format('ALTER TABLE public.%I ENABLE ROW LEVEL SECURITY', t.table_name);
                    EXECUTE format('ALTER TABLE public.%I FORCE ROW LEVEL SECURITY', t.table_name);
                END LOOP;
            END
            $do$;
            """);
        var owner = new NpgsqlConnectionStringBuilder(admin) { Username = role, Password = login }.ConnectionString;
        await using (var migrator = Db(owner, TenantA))
            await migrator.GetService<IMigrator>().MigrateAsync(sep064);

        async Task<long> Count(string sql) => await Pol047Pg.ScalarAsync<long>(admin, sql);
        Assert.Equal(6, await Count($"SELECT count(*) FROM \"EosRules\" WHERE \"PayrollConfigurationId\" = '{law50A}' AND \"TenantId\" = '{TenantA}'"));
        Assert.Equal(2, await Count($"SELECT count(*) FROM \"EosRules\" WHERE \"PayrollConfigurationId\" = '{law53B}' AND \"TenantId\" = '{TenantB}'"));
        Assert.Equal(0, await Count($"SELECT count(*) FROM \"EosRules\" WHERE \"PayrollConfigurationId\" IN ('{v2A}', '{civilA}')"));
        Assert.Equal(1, await Count($"SELECT count(*) FROM \"EosRules\" WHERE \"PayrollConfigurationId\" = '{law53B}' AND \"SeparationTypeCode\" = '*' AND \"GratuityMode\" = 1 AND \"GratuityTiersJson\" = '[{{\"upToYears\":5,\"rate\":0.5}},{{\"upToYears\":null,\"rate\":1}}]'"));
        Assert.Equal(2, await Count($"SELECT count(*) FROM \"EndOfServiceSettlements\" WHERE \"IsLegacy\" AND \"Revision\" = 1 AND \"Id\" IN ('{s1}', '{s2}')"));

        async Task<string> MarkOf(Guid deduction) =>
            await Pol047Pg.ScalarAsync<string>(admin, $"SELECT COALESCE(\"SettledBySettlementId\"::text, '-') FROM \"DeductionRecords\" WHERE \"Id\" = '{deduction}'");
        Assert.Equal(s1.ToString("D"), await MarkOf(bySeparation));
        Assert.Equal(s2.ToString("D"), await MarkOf(byEmployee));
        Assert.Equal("-", await MarkOf(noSettlement));
        Assert.Equal("-", await MarkOf(applied));

        // FORCE back on the tables the step lifted it on, and forced on the four new tables.
        foreach (var table in new[] { "PayrollConfigurations", "EndOfServiceSettlements", "DeductionRecords", "EosRules", "EndOfServiceSettlementLines", "EmployeeReceivables", "SeparationClearanceStates" })
            Assert.True(await Pol047Pg.ScalarAsync<bool>(admin, $"SELECT relforcerowsecurity FROM pg_class WHERE oid = '\"{table}\"'::regclass"), table);

    }

    private static async Task<(string Connection, Guid Employee, Guid Profile, Guid Installment)> SeededAsync(string name)
    {
        var connection = name;
        var employee = Guid.NewGuid();
        await using var db = Db(connection, TenantA);
        await db.Database.MigrateAsync();
        Sep064PayrollTestData.SeedGoverningVersions(db, TenantA);
        var profile = new EmployeePayProfile { EmployeeId = employee, BaseSalary = 600_000m, EffectiveFrom = new DateTime(2024, 1, 1, 0, 0, 0, DateTimeKind.Utc), IsActive = true };
        var installment = new DeductionRecord { EmployeeId = employee, DeductionType = "AdvanceRecovery", Amount = 50_000m, InstallmentNumber = 4, SourceReference = "AdvanceRequestId=sep064" };
        db.EmployeePayProfiles.Add(profile);
        db.DeductionRecords.Add(installment);
        await db.SaveChangesAsync();
        return (connection, employee, profile.Id, installment.Id);
    }

    private static Task ExecuteAsync(string connection, Guid employee, Guid separation) =>
        ExecuteInAsync(Db(connection, TenantA), employee, separation);

    private static async Task ExecuteInAsync(PayrollDbContext db, Guid employee, Guid separation)
    {
        await using var _ = db;
        await new HandleSeparationCompletedHandler(new PayrollRepository(db), legalGuard: new Pay054CatalogGuard()).Handle(
            new HandleSeparationCompletedCommand(employee, "Resignation", new DateTime(2026, 9, 20, 0, 0, 0, DateTimeKind.Utc), separation,
                SourceLegalRegimeId: "law50", PayrollRegimeCode: "LAW_50_2004", ServiceStartDate: new DateTime(2010, 1, 1, 0, 0, 0, DateTimeKind.Utc),
                ServiceInterruptionDays: 0, LeaveDaysBalance: 6m, LeaveBalanceBasis: "اختبار"),
            CancellationToken.None);
    }

    [Trait("Category", "Testcontainers")]
    [SkippableFact]
    public async Task The_settlement_its_lines_the_closed_profile_and_the_taken_installment_are_one_save()
    {
        Skip.IfNot(RealInfra.IsEnabled);
        var (connection, employee, profile, installment) = await SeededAsync(await fixture.CreateDatabaseAsync($"sep064_tx_{Guid.NewGuid():N}"[..40]));
        var separation = Guid.NewGuid();

        // A failure in the middle of the save (a line refused by a planted trigger): nothing of it stays.
        await Pol047Pg.ExecAsync(connection, """
            CREATE FUNCTION sep064_planted_failure() RETURNS trigger AS $$ BEGIN RAISE EXCEPTION 'sep064 planted failure'; END $$ LANGUAGE plpgsql;
            CREATE TRIGGER sep064_planted_failure BEFORE INSERT ON "EndOfServiceSettlementLines" FOR EACH ROW EXECUTE FUNCTION sep064_planted_failure();
            """);
        await Assert.ThrowsAnyAsync<DbUpdateException>(() => ExecuteAsync(connection, employee, separation));
        await using (var db = Db(connection, TenantA))
        {
            Assert.Empty(await db.EndOfServiceSettlements.Where(e => e.SeparationRecordId == separation).ToListAsync());
            Assert.Empty(await db.EndOfServiceSettlementLines.ToListAsync());
            Assert.Null((await db.DeductionRecords.AsNoTracking().SingleAsync(d => d.Id == installment)).SettledBySettlementId);
            Assert.True((await db.EmployeePayProfiles.AsNoTracking().SingleAsync(p => p.Id == profile)).IsActive);
        }

        await Pol047Pg.ExecAsync(connection, "DROP TRIGGER sep064_planted_failure ON \"EndOfServiceSettlementLines\";");
        await ExecuteAsync(connection, employee, separation);
        await using (var db = Db(connection, TenantA))
        {
            var settlement = await db.EndOfServiceSettlements.AsNoTracking().SingleAsync(e => e.SeparationRecordId == separation);
            Assert.NotEmpty(await db.EndOfServiceSettlementLines.Where(l => l.EndOfServiceSettlementId == settlement.Id && l.Revision == 1).ToListAsync());
            Assert.Equal(settlement.Id, (await db.DeductionRecords.AsNoTracking().SingleAsync(d => d.Id == installment)).SettledBySettlementId);
            Assert.False((await db.EmployeePayProfiles.AsNoTracking().SingleAsync(p => p.Id == profile)).IsActive);
            Assert.Equal(64, settlement.InputsHash!.Length);
            Assert.Empty(await db.DeductionRecords.Where(d => d.DeductionType == "AdvanceFinalRecovery").ToListAsync());
        }
    }

    [Trait("Category", "Testcontainers")]
    [SkippableFact]
    public async Task No_run_loads_an_installment_a_settlement_took_after_a_rehire_too()
    {
        Skip.IfNot(RealInfra.IsEnabled);
        var (connection, employee, _, installment) = await SeededAsync(await fixture.CreateDatabaseAsync($"sep064_ld_{Guid.NewGuid():N}"[..40]));
        await ExecuteAsync(connection, employee, Guid.NewGuid());

        // Rehired: a new active profile; a later month's run loads his free deductions.
        await using (var db = Db(connection, TenantA))
        {
            db.EmployeePayProfiles.Add(new EmployeePayProfile { EmployeeId = employee, BaseSalary = 650_000m, EffectiveFrom = new DateTime(2026, 11, 1, 0, 0, 0, DateTimeKind.Utc), IsActive = true });
            db.DeductionRecords.Add(new DeductionRecord { EmployeeId = employee, DeductionType = "AdvanceRecovery", Amount = 7_000m, SourceReference = "AdvanceRequestId=new" });
            await db.SaveChangesAsync();
        }

        await using var read = Db(connection, TenantA);
        var run = new PayrollRun { PeriodStart = new DateTime(2027, 1, 1, 0, 0, 0, DateTimeKind.Utc), PeriodEnd = new DateTime(2027, 1, 31, 0, 0, 0, DateTimeKind.Utc) };
        var bag = await PayrollPartitionInputLoader.LoadAsync(new PayrollRepository(read), [employee], run,
            new DateOnly(2027, 1, 1), new DateOnly(2027, 1, 31), CancellationToken.None);
        Assert.DoesNotContain(bag.DeductionsFor(employee), d => d.Id == installment);
        Assert.Contains(bag.DeductionsFor(employee), d => d.Amount == 7_000m);
    }

    [Trait("Category", "Testcontainers")]
    [SkippableFact]
    public async Task One_settlement_per_separation_its_revisions_are_its_lines()
    {
        Skip.IfNot(RealInfra.IsEnabled);
        var (connection, employee, _, _) = await SeededAsync(await fixture.CreateDatabaseAsync($"sep064_ux_{Guid.NewGuid():N}"[..40]));
        var separation = Guid.NewGuid();
        await ExecuteAsync(connection, employee, separation);

        await using (var db = Db(connection, TenantA))
        {
            var settlement = await db.EndOfServiceSettlements.SingleAsync(e => e.SeparationRecordId == separation);
            db.EndOfServiceSettlementLines.Add(new EndOfServiceSettlementLine
            {
                EndOfServiceSettlementId = settlement.Id,
                Revision = 2,
                Kind = EosLineKind.FinalPay,
                Basis = "مراجعة",
                ExplanationAr = "مراجعة"
            });
            await db.SaveChangesAsync();
            Assert.Equal([1, 2], await db.EndOfServiceSettlementLines.Where(l => l.EndOfServiceSettlementId == settlement.Id)
                .Select(l => l.Revision).Distinct().OrderBy(r => r).ToListAsync());

            db.EndOfServiceSettlements.Add(new EndOfServiceSettlement { EmployeeId = employee, SeparationRecordId = separation });
            var duplicate = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
            Assert.Equal(PostgresErrorCodes.UniqueViolation, (duplicate.InnerException as PostgresException)?.SqlState);
        }
    }

    private static async Task ClearanceAsync(PayrollDbContext db, Guid employee, Guid separation, string status, DateTime changedAt)
    {
        var context = new Mock<ConsumeContext<ISeparationClearanceStatusChanged>>();
        context.SetupGet(c => c.Message).Returns(Mock.Of<ISeparationClearanceStatusChanged>(m =>
            m.SeparationRecordId == separation && m.EmployeeId == employee && m.Status == status && m.OpenItems == 0
            && m.ChangedAt == changedAt && m.TenantId == TenantA));
        context.SetupGet(c => c.CancellationToken).Returns(CancellationToken.None);
        await new SeparationClearanceStatusConsumer(db, NullLogger<SeparationClearanceStatusConsumer>.Instance).Consume(context.Object);
    }

    private static async Task HeardAsync(string connection, Guid employee, Guid separation, string status, DateTime changedAt)
    {
        await using var db = Db(connection, TenantA);
        await using var transaction = await db.Database.BeginTransactionAsync();
        await ClearanceAsync(db, employee, separation, status, changedAt);
        await transaction.CommitAsync();
    }

    private static async Task<EndOfServiceSettlement> SettlementOfAsync(string connection, Guid separation)
    {
        await using var db = Db(connection, TenantA);
        return await db.EndOfServiceSettlements.AsNoTracking().SingleAsync(e => e.SeparationRecordId == separation);
    }

    [Trait("Category", "Testcontainers")]
    [SkippableFact]
    public async Task A_clearance_heard_before_the_settlement_is_where_it_starts_and_an_older_event_changes_nothing()
    {
        Skip.IfNot(RealInfra.IsEnabled);
        var (connection, employee, _, _) = await SeededAsync(await fixture.CreateDatabaseAsync($"sep064_cl_{Guid.NewGuid():N}"[..40]));
        var separation = Guid.NewGuid();
        var t0 = new DateTime(2026, 9, 21, 8, 0, 0, DateTimeKind.Utc);

        // Closed at t0+2h, then an older «مفتوحة» (t0+1h) arrives late: the state stays closed.
        await HeardAsync(connection, employee, separation, SeparationClearanceState.Closed, t0.AddHours(2));
        await HeardAsync(connection, employee, separation, SeparationClearanceState.Open, t0.AddHours(1));
        await using (var db = Db(connection, TenantA))
            Assert.Equal(SeparationClearanceState.Closed, (await db.SeparationClearanceStates.AsNoTracking().SingleAsync(c => c.SeparationRecordId == separation)).Status);

        // The settlement made after starts from it: a draft, not held.
        await ExecuteAsync(connection, employee, separation);
        var made = await SettlementOfAsync(connection, separation);
        Assert.Equal((EosStatus.Draft, SeparationClearanceState.Closed, (string?)null), (made.Status, made.ClearanceStatus, made.HoldReason));

        // Reopened later: held «بانتظار براءة الذمة» at its stage; closed again: back where it was.
        await HeardAsync(connection, employee, separation, SeparationClearanceState.Open, t0.AddHours(3));
        var held = await SettlementOfAsync(connection, separation);
        Assert.Equal((EosStatus.OnHold, (EosStatus?)EosStatus.Draft, EosSettlementRules.ClearanceHold), (held.Status, held.StatusBeforeHold, held.HoldReason!));
        await HeardAsync(connection, employee, separation, SeparationClearanceState.Closed, t0.AddHours(4));
        Assert.Equal(EosStatus.Draft, (await SettlementOfAsync(connection, separation)).Status);
    }

    [Trait("Category", "Testcontainers")]
    [SkippableFact]
    public async Task The_party_and_the_clearance_consumer_on_one_separation_are_ordered_by_its_lock()
    {
        Skip.IfNot(RealInfra.IsEnabled);
        var (connection, employee, _, _) = await SeededAsync(await fixture.CreateDatabaseAsync($"sep064_lk_{Guid.NewGuid():N}"[..40]));
        var separation = Guid.NewGuid();

        // The party makes the settlement in its transaction (no clearance heard yet: held, fail-closed) and has not committed yet.
        await using var party = Db(connection, TenantA);
        await using var partyTransaction = await party.Database.BeginTransactionAsync();
        await new HandleSeparationCompletedHandler(new PayrollRepository(party), legalGuard: new Pay054CatalogGuard()).Handle(
            new HandleSeparationCompletedCommand(employee, "Resignation", new DateTime(2026, 9, 20, 0, 0, 0, DateTimeKind.Utc), separation,
                SourceLegalRegimeId: "law50", PayrollRegimeCode: "LAW_50_2004", ServiceStartDate: new DateTime(2010, 1, 1, 0, 0, 0, DateTimeKind.Utc),
                ServiceInterruptionDays: 0, LeaveDaysBalance: 6m, LeaveBalanceBasis: "اختبار"),
            CancellationToken.None);

        // «مغلقة» arrives meanwhile: its consumer waits on the separation's lock instead of missing the settlement.
        var heard = HeardAsync(connection, employee, separation, SeparationClearanceState.Closed, DateTime.UtcNow);
        await Task.Delay(TimeSpan.FromSeconds(2));
        Assert.False(heard.IsCompleted);
        await partyTransaction.CommitAsync();
        await heard;

        var settlement = await SettlementOfAsync(connection, separation);
        Assert.Equal((EosStatus.Draft, SeparationClearanceState.Closed, (string?)null), (settlement.Status, settlement.ClearanceStatus, settlement.HoldReason));
    }

    [Trait("Category", "Testcontainers")]
    [SkippableFact]
    public async Task Two_approvals_of_one_draft_at_once_one_wins()
    {
        Skip.IfNot(RealInfra.IsEnabled);
        var (connection, employee, _, _) = await SeededAsync(await fixture.CreateDatabaseAsync($"sep064_ap_{Guid.NewGuid():N}"[..40]));
        var separation = Guid.NewGuid();
        await HeardAsync(connection, employee, separation, SeparationClearanceState.Closed, DateTime.UtcNow);
        await ExecuteAsync(connection, employee, separation);
        var id = (await SettlementOfAsync(connection, separation)).Id;

        // The second approver's request read the draft before the first one saved.
        await using var late = Db(connection, TenantA);
        Assert.Equal(EosStatus.Draft, (await late.EndOfServiceSettlements.SingleAsync(e => e.Id == id)).Status);
        await using (var first = Db(connection, TenantA))
            Assert.True((await new ApproveEosSettlementHandler(new PayrollRepository(first)).Handle(new ApproveEosSettlementCommand(id, Guid.NewGuid()), default)).Success);
        var second = await new ApproveEosSettlementHandler(new PayrollRepository(late)).Handle(new ApproveEosSettlementCommand(id, Guid.NewGuid()), default);
        Assert.Equal((false, EosSettlementMessages.ChangedMeanwhile), (second.Success, second.Error));
        Assert.Equal(EosStatus.Approved, (await SettlementOfAsync(connection, separation)).Status);
    }
}
