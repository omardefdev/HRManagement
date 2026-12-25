using HR.Health.Domain.Entities;
using HR.Health.Infrastructure.Data;
using HRManagement.ServiceDefaults;
using HRManagement.ServiceDefaults.Tenancy;
using HRManagement.SharedKernel.Tenancy;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;

namespace HRManagement.IntegrationTests;

/// <summary>
/// PLAN-79 (P-9, P-11, D-TBH-4): the clinical fields' encryption on PostgreSQL, as <c>hr_health_app</c> (never a superuser) under forced row
/// security, with key rings in temporary folders. A write through the host's context stores a protected value, and an entity, a list and
/// a projection read the text, while a context outside the host reads what is stored. The protection of existing rows on planted ones in
/// two agencies: every value protected, another column untouched, a second run a no-op, a value changed between its read and its write
/// left for the next pass, a written-once row protected too, no audit row. The canary: readable → the start goes on; protected data under
/// another ring → refused; protected data with an empty ring folder → refused and no key made; no protected data → goes on. No test
/// records a clinical text or a protected value.
/// </summary>
[Collection("PostgreSql")]
public sealed class Tbh079ClinicalEncryptionPostgresTests(PostgreSqlFixture fixture) : IDisposable
{
    private static readonly Guid Agency = Guid.Parse("a0000079-0000-4000-8000-0000000000c1");
    private static readonly Guid Other = Guid.Parse("a0000079-0000-4000-8000-0000000000d2");
    private readonly List<string> _folders = [];

    public void Dispose()
    {
        foreach (var folder in _folders)
            try { Directory.Delete(folder, recursive: true); } catch (IOException) { }
    }

    private string Folder()
    {
        var folder = Path.Combine(Path.GetTempPath(), $"tbh079-ring-{Guid.NewGuid():N}");
        Directory.CreateDirectory(folder);
        _folders.Add(folder);
        return folder;
    }

    private static IDataProtectionProvider Ring(string folder) =>
        DataProtectionProvider.Create(new DirectoryInfo(folder), b => b.SetApplicationName("HR.Health.Web"));

    private async Task<(string Admin, string App)> DatabaseAsync(string name)
    {
        var admin = await fixture.CreateDatabaseAsync($"tbh079_{name}_{Guid.NewGuid():N}"[..40]);
        await using (var db = new HealthDbContext(new DbContextOptionsBuilder<HealthDbContext>().UseNpgsql(admin).Options))
            await db.Database.MigrateAsync();
        var script = await global::System.IO.File.ReadAllTextAsync(Path.Combine(HRManagement.TestSupport.RepoPaths.Root, "scripts", "sql", "ten002c-harden-tenant-rls.sql"));
        await Pol047Pg.ExecAsync(admin, script.Replace(@"\set ON_ERROR_STOP on", string.Empty, StringComparison.Ordinal));
        var app = await fixture.CreateAppConnectionAsync(new NpgsqlConnectionStringBuilder(admin).Database!);
        Assert.False(await Pol047Pg.ScalarAsync<bool>(app, "SELECT rolsuper OR rolbypassrls FROM pg_roles WHERE rolname = current_user"));
        await Pol047Pg.ExecAsync(admin, $"""
            INSERT INTO "KnownTenants" ("Id", "IsActive", "Source", "FirstSeenAtUtc", "UpdatedAtUtc") VALUES
              ('{Agency:D}', true, 'test', now(), now()), ('{Other:D}', false, 'test', now(), now());
            """);
        return (admin, app);
    }

    /// <summary>The host's services: its context with the protection, the agencies' registry, the audit interceptor.</summary>
    private static ServiceProvider Host(string app)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddHttpContextAccessor();
        services.AddTenantContext();
        services.AddScoped<AuditSaveChangesInterceptor>();
        services.AddDbContext<HealthDbContext>((sp, o) => o.UseNpgsql(app).UseClinicalFieldProtection().AddInterceptors(
            sp.GetRequiredService<AuditSaveChangesInterceptor>(),
            sp.GetRequiredService<TenantIdStampInterceptor>(),
            sp.GetRequiredService<NpgsqlTenantSessionInterceptor>()));
        services.AddScoped<DbKnownTenantRegistry<HealthDbContext>>();
        services.AddScoped<IKnownTenantSource>(sp => sp.GetRequiredService<DbKnownTenantRegistry<HealthDbContext>>());
        return services.BuildServiceProvider();
    }

    private static async Task<T> InTenantAsync<T>(ServiceProvider provider, Guid tenant, Func<HealthDbContext, Task<T>> work)
    {
        using (TenantIdFlow.Enter(tenant))
        {
            await using var scope = provider.CreateAsyncScope();
            return await work(scope.ServiceProvider.GetRequiredService<HealthDbContext>());
        }
    }

    private static string Stored(string column, string table, Guid id) =>
        $"SELECT coalesce((SELECT \"{column}\" FROM \"{table}\" WHERE \"Id\"='{id:D}'), 'none')";

    [Trait("Category", "Testcontainers")]
    [SkippableFact]
    public async Task A_write_through_the_host_stores_a_protected_value_and_an_entity_a_list_and_a_projection_read_the_text()
    {
        Skip.IfNot(RealInfra.IsEnabled);
        var (admin, app) = await DatabaseAsync("write");
        ClinicalFieldProtection.Configure(Ring(Folder()));
        await using var host = Host(app);
        var text = $"نص سريري مختلق {Guid.NewGuid():N}";

        var record = await InTenantAsync(host, Agency, async db =>
        {
            var r = new MedicalRecord { TenantId = Agency, EmployeeId = Guid.NewGuid(), MedicalHistory = text, CancellationReason = "إداري" };
            db.MedicalRecords.Add(r);
            await db.SaveChangesAsync();
            return r.Id;
        });

        var stored = await Pol047Pg.ScalarAsync<string>(admin, Stored("MedicalHistory", "MedicalRecords", record));
        Assert.StartsWith(ClinicalFieldProtection.ProtectedPrefix, stored, StringComparison.Ordinal);
        Assert.DoesNotContain(text, stored, StringComparison.Ordinal);
        Assert.Equal("إداري", await Pol047Pg.ScalarAsync<string>(admin, Stored("CancellationReason", "MedicalRecords", record)));

        var (entity, list, projection) = await InTenantAsync(host, Agency, async db => (
            (await db.MedicalRecords.AsNoTracking().SingleAsync(r => r.Id == record)).MedicalHistory,
            (await db.MedicalRecords.AsNoTracking().Where(r => r.Id == record).ToListAsync()).Single().MedicalHistory,
            await db.MedicalRecords.AsNoTracking().Where(r => r.Id == record).Select(r => r.MedicalHistory).SingleAsync()));
        Assert.Equal((text, text, text), (entity, list, projection));

        // A context outside the host (the migrator's, a test's) reads and writes what it is given.
        var tenant = new Msg040FixedTenant(Agency);
        await using var outside = new HealthDbContext(new DbContextOptionsBuilder<HealthDbContext>().UseNpgsql(app)
            .AddInterceptors(new TenantIdStampInterceptor(tenant), new NpgsqlTenantSessionInterceptor(tenant)).Options, tenant);
        Assert.Equal(stored, await outside.MedicalRecords.AsNoTracking().Where(r => r.Id == record).Select(r => r.MedicalHistory).SingleAsync());
    }

    [Trait("Category", "Testcontainers")]
    [SkippableFact]
    public async Task The_existing_values_are_protected_once_in_every_agency_without_an_audit_row_and_a_value_changed_meanwhile_waits()
    {
        Skip.IfNot(RealInfra.IsEnabled);
        var (admin, app) = await DatabaseAsync("pass");
        ClinicalFieldProtection.Configure(Ring(Folder()));
        await using var host = Host(app);
        var (inAgency, inOther, changing, recommendation) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        var overrideId = Guid.NewGuid();
        await Pol047Pg.ExecAsync(admin, $"""
            INSERT INTO "MedicalRecords" ("Id", "TenantId", "CreatedAt", "UpdatedAt", "EmployeeId", "IsCancelled", "MedicalHistory", "Allergies", "LastExamDate") VALUES
              ('{inAgency:D}', '{Agency:D}', now(), now(), '{Guid.NewGuid():D}', false, 'تاريخ مختلق أول', 'حساسية مختلقة', '2026-05-01'),
              ('{inOther:D}', '{Other:D}', now(), now(), '{Guid.NewGuid():D}', false, 'تاريخ مختلق ثان', NULL, NULL),
              ('{changing:D}', '{Agency:D}', now(), now(), '{Guid.NewGuid():D}', false, 'قبل التغيير', NULL, NULL);
            INSERT INTO "MedicalRecommendations" ("Id", "TenantId", "CreatedAt", "UpdatedAt", "EmployeeId", "RecommendationType", "Details")
              VALUES ('{recommendation:D}', '{Agency:D}', now(), now(), '{Guid.NewGuid():D}', 0, 'تفاصيل مختلقة');
            INSERT INTO "EmergencyOverrides" ("Id", "TenantId", "CreatedAt", "UpdatedAt", "RecommendationId", "EmployeeId", "Reason", "UsedAt", "ReviewDueAt")
              VALUES ('{overrideId:D}', '{Agency:D}', now(), now(), '{recommendation:D}', '{Guid.NewGuid():D}', 'سبب مختلق مكتوب مرة', now(), now());
            """);
        var audits = await Pol047Pg.ScalarAsync<long>(admin, "SELECT count(*) FROM \"AuditLogs\"");

        // A clinician changes one value while the pass reads it: the pass's write finds another text and leaves it for the next start.
        await using var meanwhile = new NpgsqlConnection(admin);
        await meanwhile.OpenAsync();
        await using var hold = await meanwhile.BeginTransactionAsync();
        await using (var change = new NpgsqlCommand($"UPDATE \"MedicalRecords\" SET \"MedicalHistory\" = 'بعد التغيير' WHERE \"Id\"='{changing:D}'", meanwhile, hold))
            await change.ExecuteNonQueryAsync();
        var pass = ClinicalValueProtectionPass.RunAsync(host, NullLogger.Instance, CancellationToken.None);
        var deadline = DateTime.UtcNow.AddSeconds(30);
        while (await Pol047Pg.ScalarAsync<long>(admin, "SELECT count(*) FROM pg_stat_activity WHERE wait_event_type = 'Lock' AND query LIKE 'UPDATE \"MedicalRecords\"%'") == 0
               && DateTime.UtcNow < deadline && !pass.IsCompleted)
            await Task.Delay(200);
        await hold.CommitAsync();
        var counts = await pass;

        Assert.Equal(new ClinicalProtectionCount(4, 1), counts[Agency]);
        Assert.Equal(new ClinicalProtectionCount(1, 0), counts[Other]);
        foreach (var (column, table, id) in new[]
                 {
                     ("MedicalHistory", "MedicalRecords", inAgency), ("Allergies", "MedicalRecords", inAgency), ("MedicalHistory", "MedicalRecords", inOther),
                     ("Details", "MedicalRecommendations", recommendation), ("Reason", "EmergencyOverrides", overrideId),
                 })
            Assert.StartsWith(ClinicalFieldProtection.ProtectedPrefix, await Pol047Pg.ScalarAsync<string>(admin, Stored(column, table, id)), StringComparison.Ordinal);
        Assert.Equal("بعد التغيير", await Pol047Pg.ScalarAsync<string>(admin, Stored("MedicalHistory", "MedicalRecords", changing)));
        Assert.Equal("2026-05-01", await Pol047Pg.ScalarAsync<string>(admin, $"SELECT \"LastExamDate\"::text FROM \"MedicalRecords\" WHERE \"Id\"='{inAgency:D}'"));
        Assert.Equal(audits, await Pol047Pg.ScalarAsync<long>(admin, "SELECT count(*) FROM \"AuditLogs\""));
        var text = await InTenantAsync(host, Agency, db => db.EmergencyOverrides.AsNoTracking().Where(o => o.Id == overrideId).Select(o => o.Reason).SingleAsync());
        Assert.Equal("سبب مختلق مكتوب مرة", text);

        // The next start protects the value that changed, and then there is nothing left to do.
        var next = await ClinicalValueProtectionPass.RunAsync(host, NullLogger.Instance, CancellationToken.None);
        Assert.Equal(new ClinicalProtectionCount(1, 0), next[Agency]);
        var last = await ClinicalValueProtectionPass.RunAsync(host, NullLogger.Instance, CancellationToken.None);
        Assert.All(last.Values, c => Assert.Equal(new ClinicalProtectionCount(0, 0), c));
    }

    private ClinicalKeyRingCanary Canary(string app, IDataProtectionProvider ring, string? folder) =>
        new(new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:HealthDb"] = app,
            [DataProtectionExtensions.RequirePersistentKeyRingKey] = "true",
            ["Database:RunMigrationsAtStartup"] = "false",
        }).Build(),
            new HostEnv(), ring, new HrDataProtectionRegistration("HR.Health.Web", folder, null), NullLogger<ClinicalKeyRingCanary>.Instance);

    private sealed class HostEnv : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = "Acceptance";
        public string ApplicationName { get; set; } = "HR.Health.Web";
        public string ContentRootPath { get; set; } = Path.GetTempPath();
        public Microsoft.Extensions.FileProviders.IFileProvider ContentRootFileProvider { get; set; } = new Microsoft.Extensions.FileProviders.NullFileProvider();
    }

    [Trait("Category", "Testcontainers")]
    [SkippableFact]
    public async Task The_canary_lets_a_readable_ring_start_and_refuses_another_ring_or_an_empty_one_without_making_a_key()
    {
        Skip.IfNot(RealInfra.IsEnabled);
        var (_, app) = await DatabaseAsync("canary");
        var folder = Folder();
        var ring = Ring(folder);

        // No protected data yet: the start goes on, whatever the ring.
        await Canary(app, Ring(Folder()), Folder()).RunAsync(CancellationToken.None);

        ClinicalFieldProtection.Configure(ring);
        await using (var host = Host(app))
            await InTenantAsync(host, Other, async db =>
            {
                db.HealthStatusEntries.Add(new HealthStatusEntry { TenantId = Other, EmployeeId = Guid.NewGuid(), EntryDate = DateTime.UtcNow, Notes = "ملاحظة مختلقة" });
                return await db.SaveChangesAsync();
            });

        await Canary(app, ring, folder).RunAsync(CancellationToken.None);

        var otherFolder = Folder();
        var other = Ring(otherFolder);
        _ = other.CreateProtector("warm").Protect("a key of its own");
        var refused = await Assert.ThrowsAsync<InvalidOperationException>(() => Canary(app, other, otherFolder).RunAsync(CancellationToken.None));
        Assert.Contains("does not decrypt", refused.Message, StringComparison.Ordinal);

        var empty = Folder();
        var lost = await Assert.ThrowsAsync<InvalidOperationException>(() => Canary(app, Ring(empty), empty).RunAsync(CancellationToken.None));
        Assert.Contains("holds no key", lost.Message, StringComparison.Ordinal);
        Assert.Empty(Directory.GetFiles(empty));
    }
}
