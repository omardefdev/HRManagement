using HRManagement.MessageContracts.Commands;
using HRManagement.ServiceDefaults;
using HRManagement.ServiceDefaults.Policy;
using HRManagement.ServiceDefaults.CodeGeneration;
using HRManagement.ServiceDefaults.Tenancy;
using HRManagement.TestSupport.CodeGeneration;
using HRManagement.TestSupport.Policy;
using HRManagement.TestSupport.Time;
using IDCard.Domain.Entities;
using IDCard.Domain.Enums;
using IDCard.Domain.Services;
using IDCard.Infrastructure.Data;
using IDCard.Infrastructure.Migrations;
using IDCard.Infrastructure.Services;
using MassTransit;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Moq;
using Npgsql;
using IdCardParty = IDCard.Infrastructure.Consumers.SeparationPartyAckConsumer;

namespace HRManagement.IntegrationTests;

/// <summary>
/// PLAN-77 (P-5, P-10): where an index or a mark is the guarantee, on PostgreSQL as <c>idcard_app</c> (never a superuser) under forced row
/// security, with the real bus outbox and an injected clock — one request processed twice at once, two requests of one employee at once, a
/// replacement of an active and of a lost card, the migration's data step on planted rows, the expiry pass, and a separation's compensation
/// beside another active card.
/// </summary>
[Collection("PostgreSql")]
public sealed class Ida077CardUniquenessPostgresTests(PostgreSqlFixture fixture)
{
    private const string PreviousMigration = "20261209165349_OPS069_KnownTenants";
    private static readonly Guid TenantA = Guid.Parse("7a770001-0000-4000-8000-0000000000a1");
    private static readonly Guid TenantB = Guid.Parse("7a770001-0000-4000-8000-0000000000b2");
    private static readonly DateTimeOffset Now = new(2027, 3, 10, 9, 0, 0, TimeSpan.Zero);

    /// <summary>Holds every caller at HR.Core's answer until <paramref name="parties"/> callers arrived: their checks all ran before any write.</summary>
    private sealed class GateHolders(int parties) : ICardHolderStatusCheck
    {
        private readonly TaskCompletionSource _all = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int _arrived;

        public async Task<CardHolderStanding> CheckAsync(Guid employeeId, Guid? tenantId, CancellationToken ct = default)
        {
            if (Interlocked.Increment(ref _arrived) >= parties)
                _all.TrySetResult();
            await _all.Task.WaitAsync(TimeSpan.FromSeconds(30), ct);
            return CardHolderStanding.InService;
        }
    }

    private async Task<(string Admin, string App)> DatabaseAsync(string name)
    {
        var admin = await fixture.CreateDatabaseAsync($"ida077_{name}_{Guid.NewGuid():N}"[..40]);
        await using (var db = new IDCardDbContext(new DbContextOptionsBuilder<IDCardDbContext>().UseNpgsql(admin).Options))
            await db.Database.MigrateAsync();
        var script = await global::System.IO.File.ReadAllTextAsync(Path.Combine(HRManagement.TestSupport.RepoPaths.Root, "scripts", "sql", "ten002c-harden-tenant-rls.sql"));
        await ExecuteAsync(admin, script.Replace(@"\set ON_ERROR_STOP on", string.Empty, StringComparison.Ordinal));
        var app = await fixture.CreateAppConnectionAsync(new NpgsqlConnectionStringBuilder(admin).Database!);
        Assert.False(await ScalarAsync<bool>(app, "SELECT rolsuper OR rolbypassrls FROM pg_roles WHERE rolname = current_user"));
        Assert.True(await ScalarAsync<bool>(admin, """SELECT relforcerowsecurity FROM pg_class WHERE oid = '"IssuedCards"'::regclass"""));
        return (admin, app);
    }

    private static ServiceProvider Provider(string app, ICardHolderStatusCheck holders, DateTimeOffset? at = null)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddHttpContextAccessor();
        services.AddTenantContext();
        services.AddScoped<AuditSaveChangesInterceptor>();
        services.AddDbContext<IDCardDbContext>((sp, o) => o.UseNpgsql(app).AddInterceptors(
            sp.GetRequiredService<AuditSaveChangesInterceptor>(),
            sp.GetRequiredService<TenantIdStampInterceptor>(),
            sp.GetRequiredService<NpgsqlTenantSessionInterceptor>()));
        services.AddMassTransit(x =>
        {
            x.AddEntityFrameworkOutbox<IDCardDbContext>(o =>
            {
                o.UsePostgres();
                o.UseBusOutbox(b => b.DisableDeliveryService());
            });
            x.UsingInMemory((context, cfg) => cfg.ConfigureEndpoints(context));
        });
        services.AddSingleton<ICodeGenerationClient>(new FakeCodeGenerationClient());
        services.AddSingleton<IPolicyEnforceClient>(new FakePolicyEnforceClient());
        services.AddSingleton(holders);
        services.AddSingleton<TimeProvider>(new FixedTimeProvider(at ?? Now));
        services.AddSingleton(Options.Create(new CardIssuanceOptions()));
        services.AddSingleton(Mock.Of<IFileReferenceClient>());
        services.AddScoped<CardIssuanceService>();
        services.AddScoped<CardLifecycleService>();
        return services.BuildServiceProvider();
    }

    /// <summary>Runs <paramref name="work"/> as the app role, inside <paramref name="tenant"/>, in a scope of its own.</summary>
    private static async Task<T> InTenantAsync<T>(ServiceProvider provider, Guid tenant, Func<IServiceProvider, Task<T>> work)
    {
        TenantIdFlow.Set(tenant);
        try
        {
            await using var scope = provider.CreateAsyncScope();
            return await work(scope.ServiceProvider);
        }
        finally
        {
            TenantIdFlow.Set(null);
        }
    }

    private static Task<Guid> DesignAsync(ServiceProvider provider, Guid tenant, int validityDays = 365) =>
        InTenantAsync(provider, tenant, async sp =>
        {
            var db = sp.GetRequiredService<IDCardDbContext>();
            var design = new CardDesign { TenantId = tenant, Name = $"ida077-{validityDays}", ValidityDays = validityDays };
            db.CardDesigns.Add(design);
            await db.SaveChangesAsync();
            return design.Id;
        });

    private static Task<Guid> ApprovedRequestAsync(ServiceProvider provider, Guid tenant, Guid employee,
        CardRequestPurpose purpose = CardRequestPurpose.New, Guid? replaces = null) =>
        InTenantAsync(provider, tenant, async sp =>
        {
            var db = sp.GetRequiredService<IDCardDbContext>();
            var request = new CardRequest
            {
                TenantId = tenant,
                EmployeeId = employee,
                RequestDate = new DateOnly(2027, 3, 1),
                Purpose = purpose,
                ReplacesCardId = replaces,
                Status = CardRequestStatus.Approved,
                WorkflowInstanceId = Guid.NewGuid(),
                SubmissionNo = 1
            };
            await CardRequestDrafts.AddDraftAsync(db, request, default);
            return request.Id;
        });

    private static Task<CardIssueResult> IssueAsync(ServiceProvider provider, Guid tenant, Guid request, Guid design) =>
        InTenantAsync(provider, tenant, sp => sp.GetRequiredService<CardIssuanceService>().IssueFromRequestAsync(request, design, Guid.NewGuid()));

    private static Task<long> OutboxAsync(string admin, string messageType) =>
        ScalarAsync<long>(admin, $"""SELECT count(*) FROM "OutboxMessage" WHERE "MessageType" LIKE '%{messageType}%'""");

    [Trait("Category", "Testcontainers")]
    [SkippableFact]
    public async Task One_request_processed_twice_at_once_gives_one_card_and_one_message()
    {
        Skip.IfNot(RealInfra.IsEnabled);
        var (admin, app) = await DatabaseAsync("twice");
        await using var provider = Provider(app, new GateHolders(2));
        var design = await DesignAsync(provider, TenantA);
        var employee = Guid.NewGuid();
        var request = await ApprovedRequestAsync(provider, TenantA, employee);

        var results = await Task.WhenAll(IssueAsync(provider, TenantA, request, design), IssueAsync(provider, TenantA, request, design));

        Assert.Single(results, r => r.Success);
        Assert.Single(results, r => !r.Success && r.Error is not null);
        Assert.Equal(1L, await ScalarAsync<long>(admin, $"""SELECT count(*) FROM "IssuedCards" WHERE "EmployeeId" = '{employee:D}'"""));
        Assert.Equal(1L, await OutboxAsync(admin, "ICardIssued"));
        Assert.Equal((int)CardRequestStatus.Processed, await ScalarAsync<int>(admin, $"""SELECT "Status" FROM "CardRequests" WHERE "Id" = '{request:D}'"""));
    }

    [Trait("Category", "Testcontainers")]
    [SkippableFact]
    public async Task Two_requests_of_one_employee_processed_at_once_give_one_active_card_and_the_other_is_refused_cleanly()
    {
        Skip.IfNot(RealInfra.IsEnabled);
        var (admin, app) = await DatabaseAsync("pair");
        await using var provider = Provider(app, new GateHolders(2));
        var design = await DesignAsync(provider, TenantA);
        var employee = Guid.NewGuid();
        var first = await ApprovedRequestAsync(provider, TenantA, employee);
        var second = await ApprovedRequestAsync(provider, TenantA, employee);

        var results = await Task.WhenAll(IssueAsync(provider, TenantA, first, design), IssueAsync(provider, TenantA, second, design));

        Assert.Single(results, r => r.Success);
        var refused = Assert.Single(results, r => !r.Success);
        Assert.Equal(CardIssuanceRules.HoldsActiveCardMessage, refused.Error);
        Assert.Equal(1L, await ScalarAsync<long>(admin, $"""SELECT count(*) FROM "IssuedCards" WHERE "EmployeeId" = '{employee:D}' AND "Status" = 0"""));
        Assert.Equal(1L, await ScalarAsync<long>(admin, $"""SELECT count(*) FROM "IssuedCards" WHERE "EmployeeId" = '{employee:D}'"""));
        Assert.Equal(1L, await OutboxAsync(admin, "ICardIssued"));
        // The refused request stays approved, unprocessed: it can be cancelled with its reason.
        Assert.Equal(1L, await ScalarAsync<long>(admin,
            $"""SELECT count(*) FROM "CardRequests" WHERE "Id" IN ('{first:D}','{second:D}') AND "Status" = {(int)CardRequestStatus.Approved} AND "IssuedCardId" IS NULL"""));
    }

    [Trait("Category", "Testcontainers")]
    [SkippableTheory]
    [InlineData(CardStatus.Active)]
    [InlineData(CardStatus.Lost)]
    public async Task A_replacement_revokes_the_old_card_and_activates_the_new_one_in_one_transaction(CardStatus before)
    {
        Skip.IfNot(RealInfra.IsEnabled);
        var (admin, app) = await DatabaseAsync($"repl{(int)before}");
        await using var provider = Provider(app, new GateHolders(1));
        var design = await DesignAsync(provider, TenantA);
        var employee = Guid.NewGuid();
        var original = await IssueAsync(provider, TenantA, await ApprovedRequestAsync(provider, TenantA, employee), design);
        Assert.True(original.Success, original.Error);
        if (before == CardStatus.Lost)
        {
            var lost = await InTenantAsync(provider, TenantA, sp =>
                sp.GetRequiredService<CardLifecycleService>().MarkLostAsync(original.CardId!.Value, "فُقدت", Guid.NewGuid()));
            Assert.True(lost.Success, lost.Error);
        }

        var replacement = await ApprovedRequestAsync(provider, TenantA, employee, CardRequestPurpose.Replacement, original.CardId);
        var substitute = await IssueAsync(provider, TenantA, replacement, design);

        Assert.True(substitute.Success, substitute.Error);
        Assert.Equal((int)CardStatus.Revoked, await ScalarAsync<int>(admin, $"""SELECT "Status" FROM "IssuedCards" WHERE "Id" = '{original.CardId:D}'"""));
        Assert.Equal(CardRevocationReasons.Replaced, await ScalarAsync<string>(admin, $"""SELECT "RevocationReasonCode" FROM "IssuedCards" WHERE "Id" = '{original.CardId:D}'"""));
        Assert.Equal((int)CardStatus.Active, await ScalarAsync<int>(admin, $"""SELECT "Status" FROM "IssuedCards" WHERE "Id" = '{substitute.CardId:D}'"""));
        Assert.Equal(1L, await ScalarAsync<long>(admin, $"""SELECT count(*) FROM "IssuedCards" WHERE "EmployeeId" = '{employee:D}' AND "Status" = 0"""));
        Assert.Equal(2L, await OutboxAsync(admin, "ICardIssued"));
        Assert.Equal(1L, await OutboxAsync(admin, "ICardRevoked"));
    }

    [Trait("Category", "Testcontainers")]
    [SkippableFact]
    public async Task Two_revocations_of_one_card_at_once_revoke_it_once_with_one_message()
    {
        Skip.IfNot(RealInfra.IsEnabled);
        var (admin, app) = await DatabaseAsync("revoke2");
        await using var provider = Provider(app, new GateHolders(1));
        var design = await DesignAsync(provider, TenantA);
        var card = await IssueAsync(provider, TenantA, await ApprovedRequestAsync(provider, TenantA, Guid.NewGuid()), design);
        Assert.True(card.Success, card.Error);

        var results = await Task.WhenAll(
            InTenantAsync(provider, TenantA, sp => sp.GetRequiredService<CardLifecycleService>().RevokeAsync(card.CardId!.Value, "السبب الأول", Guid.NewGuid())),
            InTenantAsync(provider, TenantA, sp => sp.GetRequiredService<CardLifecycleService>().UrgentRevokeAsync(card.CardId!.Value, "السبب الثاني", Guid.NewGuid())));

        Assert.Single(results, r => r.Success);
        Assert.Single(results, r => !r.Success && r.Error is not null);
        Assert.Equal((int)CardStatus.Revoked, await ScalarAsync<int>(admin, $"""SELECT "Status" FROM "IssuedCards" WHERE "Id" = '{card.CardId:D}'"""));
        Assert.Equal(1L, await OutboxAsync(admin, "ICardRevoked"));
    }

    [Trait("Category", "Testcontainers")]
    [SkippableFact]
    public async Task The_expiry_pass_leaves_the_last_day_expires_the_day_after_and_only_once()
    {
        Skip.IfNot(RealInfra.IsEnabled);
        var (admin, app) = await DatabaseAsync("expiry");
        await using (var setup = Provider(app, new GateHolders(1), at: new DateTimeOffset(2024, 3, 10, 9, 0, 0, TimeSpan.Zero)))
        {
            var design = await DesignAsync(setup, TenantA, validityDays: 1095);
            Assert.True((await IssueAsync(setup, TenantA, await ApprovedRequestAsync(setup, TenantA, Guid.NewGuid()), design)).Success);
        }

        // Issued 2024-03-10 (Damascus) + 1095 days: its last day is 2027-03-10.
        Assert.Equal(new DateOnly(2027, 3, 10), await ScalarAsync<DateOnly>(admin, """SELECT "ExpiresAt" FROM "IssuedCards" """));
        await using (var lastDay = Provider(app, new GateHolders(1), at: new DateTimeOffset(2027, 3, 10, 20, 0, 0, TimeSpan.Zero)))
            Assert.Equal(0, await InTenantAsync(lastDay, TenantA, sp => sp.GetRequiredService<CardLifecycleService>().ExpireDueAsync()));
        await using (var dayAfter = Provider(app, new GateHolders(1), at: new DateTimeOffset(2027, 3, 10, 21, 30, 0, TimeSpan.Zero)))
        {
            Assert.Equal(1, await InTenantAsync(dayAfter, TenantA, sp => sp.GetRequiredService<CardLifecycleService>().ExpireDueAsync()));
            Assert.Equal(0, await InTenantAsync(dayAfter, TenantA, sp => sp.GetRequiredService<CardLifecycleService>().ExpireDueAsync()));
        }

        Assert.Equal((int)CardStatus.Expired, await ScalarAsync<int>(admin, """SELECT "Status" FROM "IssuedCards" """));
    }

    private sealed class Probe(IDCardDbContext db) : IdCardParty(db)
    {
        public Task<string?> Execute(ConsumeContext<IExecuteSeparationParty> c) => ExecuteAsync(c);
        public Task<string?> Compensate(ConsumeContext<IExecuteSeparationParty> c) => CompensateAsync(c);
    }

    private static ConsumeContext<IExecuteSeparationParty> PartyContext(Guid employee, Guid separation, bool compensate)
    {
        var context = new Mock<ConsumeContext<IExecuteSeparationParty>>();
        context.SetupGet(c => c.Message).Returns(Mock.Of<IExecuteSeparationParty>(m =>
            m.EmployeeId == employee && m.SeparationRecordId == separation && m.Compensate == compensate));
        context.SetupGet(c => c.CancellationToken).Returns(CancellationToken.None);
        return context.Object;
    }

    [Trait("Category", "Testcontainers")]
    [SkippableFact]
    public async Task A_separations_compensation_beside_a_newer_active_card_leaves_the_old_one_revoked()
    {
        Skip.IfNot(RealInfra.IsEnabled);
        var (admin, app) = await DatabaseAsync("comp");
        await using var provider = Provider(app, new GateHolders(1));
        var design = await DesignAsync(provider, TenantA);
        var employee = Guid.NewGuid();
        var separation = Guid.NewGuid();
        var first = await IssueAsync(provider, TenantA, await ApprovedRequestAsync(provider, TenantA, employee), design);

        Assert.Equal("idcard:revoked:1", await InTenantAsync(provider, TenantA, sp =>
            new Probe(sp.GetRequiredService<IDCardDbContext>()).Execute(PartyContext(employee, separation, compensate: false))));
        // A card issued between the party's execution and the compensation (the employee still in service then).
        var newer = await IssueAsync(provider, TenantA, await ApprovedRequestAsync(provider, TenantA, employee), design);
        Assert.True(newer.Success, newer.Error);

        var answer = await InTenantAsync(provider, TenantA, sp =>
            new Probe(sp.GetRequiredService<IDCardDbContext>()).Compensate(PartyContext(employee, separation, compensate: true)));

        Assert.Equal("idcard:compensate-restored:0:kept-revoked-another-active:1", answer);
        Assert.Equal((int)CardStatus.Revoked, await ScalarAsync<int>(admin, $"""SELECT "Status" FROM "IssuedCards" WHERE "Id" = '{first.CardId:D}'"""));
        Assert.Equal(1L, await ScalarAsync<long>(admin, $"""SELECT count(*) FROM "IssuedCards" WHERE "EmployeeId" = '{employee:D}' AND "Status" = 0"""));
    }

    // The migration's data step.

    private static IDCardDbContext Raw(string connection) =>
        new(new DbContextOptionsBuilder<IDCardDbContext>().UseNpgsql(connection).Options);

    private static string CardRow(Guid id, Guid tenant, Guid employee, Guid design, DateTime issued, int status, string serial, string? expires = null) =>
        $"""
        INSERT INTO "IssuedCards" ("Id", "TenantId", "CreatedAt", "UpdatedAt", "EmployeeId", "CardDesignId", "IssuedAt", "ExpiresAt", "Status",
                                   "SerialNumber", "RevokeSlaHours", "UrgentRevoke")
        VALUES ('{id:D}', '{tenant:D}', '{issued:O}', '{issued:O}', '{employee:D}', '{design:D}', '{issued:O}', {(expires is null ? "NULL" : $"'{expires}'")},
                {status}, '{serial}', 48, false);
        """;

    [Trait("Category", "Testcontainers")]
    [SkippableFact]
    public async Task The_data_step_keeps_each_employees_newest_active_card_gives_every_card_an_expiry_and_a_second_run_changes_nothing()
    {
        Skip.IfNot(RealInfra.IsEnabled);
        var admin = await fixture.CreateDatabaseAsync($"ida077_mig_{Guid.NewGuid():N}"[..40]);
        await using (var db = Raw(admin))
            await db.GetService<IMigrator>().MigrateAsync(PreviousMigration);

        var designA = Guid.NewGuid();
        var designNoDays = Guid.NewGuid();
        var designB = Guid.NewGuid();
        var employee = Guid.NewGuid();
        var oldest = Guid.Parse("00000000-0000-4000-8000-000000000001");
        var tieLow = Guid.Parse("00000000-0000-4000-8000-000000000002");
        var tieHigh = Guid.Parse("00000000-0000-4000-8000-000000000003");
        var lostNoExpiry = Guid.NewGuid();
        var otherAgency = Guid.NewGuid();
        var issued = new DateTime(2026, 6, 1, 22, 30, 0, DateTimeKind.Utc); // 2026-06-02 in Damascus
        await ExecuteAsync(admin, $"""
            INSERT INTO "CardDesigns" ("Id", "TenantId", "CreatedAt", "UpdatedAt", "Name", "ValidityDays") VALUES
              ('{designA:D}', '{TenantA:D}', now(), now(), 'A', 1095),
              ('{designNoDays:D}', '{TenantA:D}', now(), now(), 'بلا مدة', 0),
              ('{designB:D}', '{TenantB:D}', now(), now(), 'B', 365);
            {CardRow(oldest, TenantA, employee, designA, issued.AddDays(-10), 0, "DEMO-1")}
            {CardRow(tieLow, TenantA, employee, designA, issued, 0, "DEMO-2", "2029-01-01")}
            {CardRow(tieHigh, TenantA, employee, designNoDays, issued, 0, "DEMO-3")}
            {CardRow(lostNoExpiry, TenantA, Guid.NewGuid(), designA, issued, 1, "DEMO-4")}
            {CardRow(otherAgency, TenantB, employee, designB, issued.AddDays(-30), 0, "DEMO-1")}
            """);

        // As in production: a non-superuser owner under forced row security runs the migration.
        var role = $"ida077_owner_{Guid.NewGuid():N}"[..24];
        var database = new NpgsqlConnectionStringBuilder(admin).Database!;
        await ExecuteAsync(admin, $"""
            CREATE ROLE {role} LOGIN PASSWORD 'ida077_pwd' NOSUPERUSER NOCREATEDB NOCREATEROLE NOBYPASSRLS;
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
            ALTER TABLE "IssuedCards" ENABLE ROW LEVEL SECURITY;
            ALTER TABLE "IssuedCards" FORCE ROW LEVEL SECURITY;
            ALTER TABLE "CardDesigns" ENABLE ROW LEVEL SECURITY;
            ALTER TABLE "CardDesigns" FORCE ROW LEVEL SECURITY;
            """);
        var owner = new NpgsqlConnectionStringBuilder(admin) { Username = role, Password = "ida077_pwd" }.ConnectionString;
        Assert.Equal(0L, await ScalarAsync<long>(owner, """SELECT count(*) FROM "IssuedCards" """));

        await using (var migrator = Raw(owner))
            await migrator.Database.MigrateAsync();

        // The newest by the issue's time, then by id, stays; the others are revoked with their reason; another agency is not touched.
        Assert.Equal(0, await ScalarAsync<int>(admin, $"""SELECT "Status" FROM "IssuedCards" WHERE "Id" = '{tieHigh:D}'"""));
        foreach (var revoked in new[] { oldest, tieLow })
        {
            Assert.Equal(3, await ScalarAsync<int>(admin, $"""SELECT "Status" FROM "IssuedCards" WHERE "Id" = '{revoked:D}'"""));
            Assert.Equal(CardRevocationReasons.DuplicateActive, await ScalarAsync<string>(admin, $"""SELECT "RevocationReasonCode" FROM "IssuedCards" WHERE "Id" = '{revoked:D}'"""));
            Assert.Equal(CardIssuanceRules.DuplicateActiveReason, await ScalarAsync<string>(admin, $"""SELECT "RevocationReason" FROM "IssuedCards" WHERE "Id" = '{revoked:D}'"""));
            Assert.True(await ScalarAsync<bool>(admin, $"""SELECT "RevokedAt" IS NOT NULL FROM "IssuedCards" WHERE "Id" = '{revoked:D}'"""));
        }

        Assert.Equal(0, await ScalarAsync<int>(admin, $"""SELECT "Status" FROM "IssuedCards" WHERE "Id" = '{otherAgency:D}'"""));
        // Every card has an expiry: the issue's day in Damascus plus the design's days, or 60 months; an expiry already set is kept.
        Assert.Equal(new DateOnly(2026, 6, 2).AddDays(1095), await ScalarAsync<DateOnly>(admin, $"""SELECT "ExpiresAt" FROM "IssuedCards" WHERE "Id" = '{lostNoExpiry:D}'"""));
        Assert.Equal(new DateOnly(2031, 6, 2), await ScalarAsync<DateOnly>(admin, $"""SELECT "ExpiresAt" FROM "IssuedCards" WHERE "Id" = '{tieHigh:D}'"""));
        Assert.Equal(new DateOnly(2029, 1, 1), await ScalarAsync<DateOnly>(admin, $"""SELECT "ExpiresAt" FROM "IssuedCards" WHERE "Id" = '{tieLow:D}'"""));
        Assert.Equal(0L, await ScalarAsync<long>(admin, """SELECT count(*) FROM "IssuedCards" WHERE "ExpiresAt" IS NULL"""));
        Assert.True(await ScalarAsync<bool>(admin, """SELECT relforcerowsecurity FROM pg_class WHERE oid = '"IssuedCards"'::regclass"""));
        Assert.True(await ScalarAsync<bool>(admin, """SELECT relforcerowsecurity FROM pg_class WHERE oid = '"CardDesigns"'::regclass"""));
        Assert.Equal(2L, await ScalarAsync<long>(admin,
            """SELECT count(*) FROM pg_indexes WHERE tablename = 'IssuedCards' AND indexname IN ('UX_IssuedCards_OneActivePerEmployee', 'UX_IssuedCards_Serial')"""));

        // A second run changes nothing.
        var picture = await ScalarAsync<string>(admin,
            """SELECT string_agg("Id"::text || ':' || "Status" || ':' || coalesce("ExpiresAt"::text, '-') || ':' || "UpdatedAt"::text, ',' ORDER BY "Id") FROM "IssuedCards" """);
        await ExecuteAsync(owner, IDA077_CardUniqueness.DataStep);
        Assert.Equal(picture, await ScalarAsync<string>(admin,
            """SELECT string_agg("Id"::text || ':' || "Status" || ':' || coalesce("ExpiresAt"::text, '-') || ':' || "UpdatedAt"::text, ',' ORDER BY "Id") FROM "IssuedCards" """));
        Assert.True(await ScalarAsync<bool>(admin, """SELECT relforcerowsecurity FROM pg_class WHERE oid = '"IssuedCards"'::regclass"""));
    }

    [Trait("Category", "Testcontainers")]
    [SkippableFact]
    public async Task A_serial_that_repeats_in_an_agency_fails_the_migration()
    {
        Skip.IfNot(RealInfra.IsEnabled);
        var admin = await fixture.CreateDatabaseAsync($"ida077_dup_{Guid.NewGuid():N}"[..40]);
        await using (var db = Raw(admin))
            await db.GetService<IMigrator>().MigrateAsync(PreviousMigration);
        var design = Guid.NewGuid();
        var issued = new DateTime(2026, 6, 1, 8, 0, 0, DateTimeKind.Utc);
        await ExecuteAsync(admin, $"""
            INSERT INTO "CardDesigns" ("Id", "TenantId", "CreatedAt", "UpdatedAt", "Name", "ValidityDays") VALUES ('{design:D}', '{TenantA:D}', now(), now(), 'A', 365);
            {CardRow(Guid.NewGuid(), TenantA, Guid.NewGuid(), design, issued, 0, "SAME-1")}
            {CardRow(Guid.NewGuid(), TenantA, Guid.NewGuid(), design, issued, 0, "SAME-1")}
            """);

        await using var migrator = Raw(admin);
        await Assert.ThrowsAsync<PostgresException>(() => migrator.Database.MigrateAsync());
    }

    private static async Task ExecuteAsync(string connection, string sql)
    {
        await using var c = new NpgsqlConnection(connection);
        await c.OpenAsync();
        await using var command = new NpgsqlCommand(sql, c);
        await command.ExecuteNonQueryAsync();
    }

    private static async Task<T> ScalarAsync<T>(string connection, string sql)
    {
        await using var c = new NpgsqlConnection(connection);
        await c.OpenAsync();
        await using var command = new NpgsqlCommand(sql, c);
        var value = await command.ExecuteScalarAsync();
        return value switch
        {
            T typed => typed,
            DateTime date when typeof(T) == typeof(DateOnly) => (T)(object)DateOnly.FromDateTime(date),
            _ => (T)Convert.ChangeType(value!, typeof(T), System.Globalization.CultureInfo.InvariantCulture)
        };
    }
}
