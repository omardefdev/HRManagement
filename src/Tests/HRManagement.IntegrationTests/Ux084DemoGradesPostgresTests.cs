using System.Text.Json;
using HR.Core.Infrastructure.Seeding;
using HR.Core.Infrastructure.Services.Establishment;
using HRManagement.ServiceDefaults;
using HRManagement.SharedKernel.MasterData;
using HRManagement.SharedKernel.Tenancy;
using HRManagement.TestSupport;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Npgsql;

namespace HRManagement.IntegrationTests;

/// <summary>
/// PLAN-84 (P-4, P-12, D-84-1) on PostgreSQL: HR.Core's real start-up under the Demo seed profile, as the application role
/// (<c>hr_core_app</c>-like: NOSUPERUSER NOBYPASSRLS) — the national pack, the demo's data and the demo's reference patch. Every grade code
/// of the demo's jobs and positions then passes the establishment's check, the reference holds each of <c>G1</c>..<c>G10</c> once, the sixteen
/// national grades are as the pack gives them, a second start adds nothing, and codes the owner added by hand are left as they were.
/// </summary>
[Collection("PostgreSql")]
public sealed class Ux084DemoGradesPostgresTests(PostgreSqlFixture fixture)
{
    private static readonly Guid National = TenantDefaults.DefaultTenantId;

    private static WebApplicationFactory<HRCoreWebProgram> DemoHost(string app) =>
        new WebApplicationFactory<HRCoreWebProgram>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment(Environments.Development);
            builder.UseSetting("ConnectionStrings:HRCoreDb", app);
            builder.UseSetting("Seed:Profile", "Demo");
            builder.UseSetting("HrGateway:InternalBaseUrl", "http://localhost:5200");
            builder.UseSetting("Integration:FileStorageBaseUrl", "http://localhost:56129");
            builder.UseSetting("Keycloak:Authority", "http://localhost:8080/realms/hrmanagement");
            builder.UseSetting("HrAuth:BehindGateway", "true");
            builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Database:RunMigrationsAtStartup"] = "false",
                ["ConnectionStrings:HRCoreDb"] = app,
                ["Seed:Profile"] = "Demo",
                ["HrAuth:BehindGateway"] = "true",
                ["Keycloak:Authority"] = "http://localhost:8080/realms/hrmanagement",
                ["HrGateway:InternalBaseUrl"] = "http://localhost:5200",
                ["Integration:FileStorageBaseUrl"] = "http://localhost:56129"
            }));
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<IHostedService>();
                services.AddIntegrationTestAuthentication();
            });
        });

    private async Task<(string Admin, string App)> DatabaseAsync()
    {
        var admin = await Pol047Pg.MigratedAsync(fixture, "ux84demo");
        var app = await Pol047Pg.ForcedAppAsync(fixture, admin);
        await Pol047Pg.ApplyNationalSharedReadAsync(admin);
        return (admin, app);
    }

    /// <summary>The national agency's grade rows, read as the owner (code → name, active, source).</summary>
    private static async Task<Dictionary<string, (string NameAr, bool IsActive, string? Source)>> GradesAsync(string admin)
    {
        await using var conn = new NpgsqlConnection(admin);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            """SELECT "Code", "NameAr", "IsActive", "SourceAuthority" FROM "ReferenceCatalogEntries" WHERE "TenantId" = @t AND "CatalogKind" = 'Grade'""",
            conn);
        cmd.Parameters.AddWithValue("t", National);
        var rows = new Dictionary<string, (string, bool, string?)>(StringComparer.Ordinal);
        await using var reader = await cmd.ExecuteReaderAsync();
        while (await reader.ReadAsync())
            rows.Add(reader.GetString(0), (reader.GetString(1), reader.GetBoolean(2), reader.IsDBNull(3) ? null : reader.GetString(3)));
        return rows;
    }

    private static async Task<long> CountAsync(string admin, string table) =>
        await Pol047Pg.ScalarAsync<long>(admin, $"""SELECT count(*) FROM "{table}" WHERE "TenantId" = '{National:D}'""");

    /// <summary>The grades the national pack gives, code → Arabic name.</summary>
    private static Dictionary<string, string> PackGrades()
    {
        using var doc = JsonDocument.Parse(global::System.IO.File.ReadAllText(Path.Combine(RepoPaths.Root, "seed-packs", "national-mdm-sy-v1", "catalog.json")));
        return doc.RootElement.GetProperty("entries").EnumerateArray()
            .Where(e => e.GetProperty("kind").GetString() == nameof(CatalogKind.Grade))
            .ToDictionary(e => e.GetProperty("code").GetString()!, e => e.GetProperty("nameAr").GetString()!, StringComparer.Ordinal);
    }

    private static async Task<IReadOnlyList<UnreferencedGradeCode>> UnreferencedAsAppAsync(WebApplicationFactory<HRCoreWebProgram> host)
    {
        using var national = TenantIdFlow.Enter(National);
        await using var scope = host.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<UnreferencedGradeCodeReport>().ListAsync();
    }

    [Trait("Category", "Testcontainers")]
    [SkippableFact]
    public async Task The_demos_start_puts_its_grade_codes_in_the_reference_once_and_every_job_and_position_passes_the_check()
    {
        Skip.IfNot(RealInfra.IsEnabled);
        var (admin, app) = await DatabaseAsync();

        await using (var first = DemoHost(app))
        {
            _ = first.Services;
            // The demo's data ran as the application role (an optional seed that failed would only have warned).
            Assert.True(await CountAsync(admin, "JobCatalogEntries") >= 40, "the demo's job catalogue was not seeded");
            Assert.True(await CountAsync(admin, "FundedPositions") > 0, "the demo's positions were not seeded");
            Assert.Empty(await UnreferencedAsAppAsync(first));
        }

        var grades = await GradesAsync(admin);
        foreach (var (code, nameAr) in DemoMdmReferencePatch.Grades)
        {
            Assert.True(grades.TryGetValue(code, out var row), $"{code} is not in the reference");
            Assert.Equal((nameAr, true, DemoMdmReferencePatch.SourceAuthority), row);
        }

        // The sixteen national grades are as the pack gives them, and the demo's codes are not among them.
        var pack = PackGrades();
        Assert.Equal(16, pack.Count);
        foreach (var (code, nameAr) in pack)
        {
            Assert.True(grades.TryGetValue(code, out var row), $"national {code} missing");
            Assert.Equal(nameAr, row.NameAr);
            Assert.True(row.IsActive);
        }

        Assert.Equal(pack.Count + DemoMdmReferencePatch.Grades.Count, grades.Count);

        var referenceRows = await CountAsync(admin, "ReferenceCatalogEntries");
        await using (var second = DemoHost(app))
            _ = second.Services;
        Assert.Equal(referenceRows, await CountAsync(admin, "ReferenceCatalogEntries"));
        NpgsqlConnection.ClearAllPools();
    }

    [Trait("Category", "Testcontainers")]
    [SkippableFact]
    public async Task Codes_the_owner_added_by_hand_are_left_as_they_were_and_the_seven_others_are_added()
    {
        Skip.IfNot(RealInfra.IsEnabled);
        var (admin, app) = await DatabaseAsync();

        // Three of the ten by hand, under other names, one of them inactive — before the demo's first start.
        var owners = new Dictionary<string, (string NameAr, bool IsActive)>(StringComparer.Ordinal)
        {
            ["G4"] = ("درجة المالك الرابعة", true),
            ["G5"] = ("درجة المالك الخامسة", false),
            ["G6"] = ("درجة المالك السادسة", true),
        };
        await using (var db = Pol047Pg.AdminContext(admin))
        {
            foreach (var (code, (nameAr, isActive)) in owners)
            {
                db.ReferenceCatalogEntries.Add(new ReferenceCatalogEntry
                {
                    TenantId = National,
                    CatalogKind = CatalogKind.Grade,
                    Code = code,
                    NameAr = nameAr,
                    IsActive = isActive,
                    Version = 1
                });
            }

            await db.SaveChangesAsync();
        }

        await using (var host = DemoHost(app))
            _ = host.Services;

        var grades = await GradesAsync(admin);
        foreach (var (code, (nameAr, isActive)) in owners)
            Assert.Equal((nameAr, isActive, (string?)null), grades[code]);
        var added = DemoMdmReferencePatch.Grades.Where(g => !owners.ContainsKey(g.Code)).ToList();
        Assert.Equal(7, added.Count);
        foreach (var (code, nameAr) in added)
            Assert.Equal((nameAr, true, DemoMdmReferencePatch.SourceAuthority), grades[code]);
        Assert.Equal(1, grades.Keys.Count(k => k == "G5"));
        NpgsqlConnection.ClearAllPools();
    }
}
