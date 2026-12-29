using System.Globalization;
using HRManagement.MessageContracts.Events;
using HRManagement.ServiceDefaults;
using HRManagement.TestSupport.Archive;
using HRManagement.TestSupport.CodeGeneration;
using HRManagement.TestSupport.Integration;
using MassTransit;
using Microsoft.EntityFrameworkCore;
using Moq;
using Records.Archive.Domain.Entities;
using Records.Archive.Domain.Services;
using Records.Archive.Infrastructure.Consumers;
using Records.Archive.Infrastructure.Data;
using Records.Archive.Infrastructure.Services;
using Backfill = Records.Archive.Infrastructure.Migrations.ARC081_BackfillSource;

namespace HRManagement.IntegrationTests;

/// <summary>
/// PLAN-81 (P-7, D-81-3) on PostgreSQL: the backfill run by the tables' owner under forced row security, over every title a consumer once wrote
/// in two agencies, and what it must leave alone; then the old separation an event adopts, and the one it does not.
/// </summary>
[Collection("PostgreSql")]
[Trait("Category", "Testcontainers")]
public sealed class Arc081BackfillPostgresTests(PostgreSqlFixture fixture)
{
    private const string Hidden = "نص-لا-يبقى";
    private static readonly DateTime Made = new(2026, 11, 5, 22, 30, 0, DateTimeKind.Utc);

    private sealed record Old(string Key, Guid Agency, string Place, string Title, DateTime CreatedAt, string Reference,
        Guid? Classification = null, int? Retention = 10, Guid Id = default);

    private static async Task PlantAsync(string admin, IEnumerable<Old> items, string classes = "")
    {
        var rows = items.Select(i =>
            $"('{i.Id}', '{i.Agency}', '{i.CreatedAt:O}', '{i.CreatedAt:O}', '{i.Title}', '{i.Reference}', '{i.Place}', "
            + $"{(i.Classification is { } c ? $"'{c}'" : "NULL")}, {i.Retention?.ToString(CultureInfo.InvariantCulture) ?? "NULL"}, 0, false, false)");
        await Arc081Pg.PlantAsync(admin, $"""
            {classes}
            INSERT INTO "ArchiveItems" ("Id", "TenantId", "CreatedAt", "UpdatedAt", "Title", "ReferenceNumber", "StorageLocation",
                "ClassificationId", "RetentionPeriodYears", "Format", "IsDisposeCancelled", "IsOnLegalHold") VALUES
            {string.Join(",\n", rows)};
            """);
    }

    [SkippableFact]
    public async Task Every_old_title_gives_its_item_the_source_the_employee_and_the_class_and_loses_its_ids_and_text()
    {
        Skip.IfNot(RealInfra.IsEnabled);
        var (admin, _) = await Arc081Pg.DatabaseAsync<ArchiveDbContext>(fixture, "backfill", o => new ArchiveDbContext(o));
        var owner = await Arc081Pg.OwnerAsync(admin);

        var employee = Guid.NewGuid();
        var source = Guid.NewGuid();
        var chosen = Guid.NewGuid();
        var n = 0;
        var items = new List<Old>();
        Old Add(string key, Guid agency, ArchiveSourceType kind, string title, Guid? classification = null, int? retention = 10, int minutes = 0, string? reference = null)
        {
            var item = new Old(key, agency, kind.StorageLocation, title, Made.AddMinutes(minutes), reference ?? $"ARC-OLD-{++n:D4}", classification, retention, Guid.NewGuid());
            items.Add(item);
            return item;
        }

        // The seven forms with the source's reference, and the first release's without one, in two agencies: one source may be in both.
        var forms = new (ArchiveSourceType Kind, string Full, string Bare, bool HasSource, string Class, int Years)[]
        {
            (ArchiveSourceTypes.Hire, $"ملف تعيين الموظف {employee} [{source:N}]", $"ملف تعيين الموظف {employee}", true, "employee-file", 75),
            (ArchiveSourceTypes.Separation, $"ملف فصل الموظف {employee} — Resignation [{employee:N}]", $"ملف فصل الموظف {employee} — Retirement", false, "employee-file", 75),
            (ArchiveSourceTypes.LeaveApproval, $"قرار اعتماد إجازة للموظف {employee} [{source:N}]", $"قرار اعتماد إجازة للموظف {employee}", true, "administrative-decision", 30),
            (ArchiveSourceTypes.AdvanceApproval, $"قرار اعتماد سلفة للموظف {employee} [{source:N}]", $"قرار اعتماد سلفة للموظف {employee}", true, "administrative-decision", 30),
            (ArchiveSourceTypes.Complaint, $"ملف شكوى — {Hidden} [سابق]: {Hidden}\n{Hidden} [{source:N}]", $"ملف شكوى — {Hidden}: {Hidden}", true, "complaint-grievance", 10),
            (ArchiveSourceTypes.MedicalRecommendation, $"{MedicalArchiveTitles.RecommendationPrefix}FitnessForDuty للموظف {employee} [{source:N}]",
                $"{MedicalArchiveTitles.RecommendationPrefix}FitnessForDuty للموظف {employee}", true, "employee-file", 75),
            (ArchiveSourceTypes.MedicalDecision, $"{MedicalArchiveTitles.DecisionPrefix}COMPENSATION للموظف {employee} [{source}]",
                $"{MedicalArchiveTitles.DecisionPrefix}COMPENSATION للموظف {employee}", true, "employee-file", 75),
        };
        foreach (var agency in new[] { Arc081Pg.Agency, Arc081Pg.OtherAgency })
            foreach (var (kind, full, bare, _, _, _) in forms)
            {
                Add($"full:{kind.Code}:{agency}", agency, kind, full);
                Add($"bare:{kind.Code}:{agency}", agency, kind, bare, minutes: 5);
            }

        // A decision whose reference is its code and not an id.
        Add("code", Arc081Pg.Agency, ArchiveSourceTypes.MedicalDecision, $"{MedicalArchiveTitles.DecisionPrefix}OTHER للموظف {employee} [OTHER]");
        // Two more items of the leave's source: one made later, one made first — the first takes the source.
        Add("later", Arc081Pg.Agency, ArchiveSourceTypes.LeaveApproval, $"قرار اعتماد إجازة للموظف {employee} [{source:N}]", minutes: 30);
        Add("first", Arc081Pg.Agency, ArchiveSourceTypes.LeaveApproval, $"قرار اعتماد إجازة للموظف {employee} [{source:N}]", minutes: -30, reference: "ARC-LEAVE-FIRST");
        // A class a person chose, longer and shorter than the item's own years.
        var leave2 = Guid.NewGuid();
        var leave3 = Guid.NewGuid();
        Add("chosen", Arc081Pg.Agency, ArchiveSourceTypes.LeaveApproval, $"قرار اعتماد إجازة للموظف {employee} [{leave2:N}]", chosen, 10);
        Add("chosen-longer", Arc081Pg.Agency, ArchiveSourceTypes.LeaveApproval, $"قرار اعتماد إجازة للموظف {employee} [{leave3:N}]", chosen, 99);
        Add("own-longer", Arc081Pg.Agency, ArchiveSourceTypes.AdvanceApproval, $"قرار اعتماد سلفة للموظف {employee} [{leave3:N}]", retention: 60);
        // What must stay as it is: no known form, a known form in another place, an id that is no id.
        var untouched = new[]
        {
            Add("person", Arc081Pg.Agency, ArchiveSourceTypes.LeaveApproval, $"قرار اعتماد إجازة للموظف أحمد {employee}"),
            Add("cut", Arc081Pg.Agency, ArchiveSourceTypes.Hire, $"ملف تعيين الموظف {employee} [{source:N}"),
            Add("elsewhere", Arc081Pg.Agency, ArchiveSourceTypes.Hire with { StorageLocation = "الرف 3" }, $"ملف تعيين الموظف {employee} [{leave2:N}]"),
            Add("after", Arc081Pg.Agency, ArchiveSourceTypes.Separation, $"ملف فصل الموظف محمد — {employee} [{employee:N}]"),
        };
        await PlantAsync(admin, items, $"""
            INSERT INTO "DocumentClassifications" ("Id", "TenantId", "Code", "NameAr", "RetentionYears", "CreatedAt", "UpdatedAt") VALUES
            ('{chosen}', '{Arc081Pg.Agency}', 'chosen-by-hand', 'تصنيف مختار', 40, now(), now());
            """);

        await Pol047Pg.ExecAsync(owner, Backfill.DataStep);

        await using var db = new ArchiveDbContext(new DbContextOptionsBuilder<ArchiveDbContext>().UseNpgsql(admin).Options);
        var found = await db.ArchiveItems.AsNoTracking().IgnoreQueryFilters().Include(i => i.Classification).ToDictionaryAsync(i => i.Id);
        ArchiveItem Of(string key) => found[items.Single(i => i.Key == key).Id];

        foreach (var agency in new[] { Arc081Pg.Agency, Arc081Pg.OtherAgency })
            foreach (var (kind, _, _, hasSource, recordClass, years) in forms)
            {
                var full = Of($"full:{kind.Code}:{agency}");
                var isLaterCopy = kind == ArchiveSourceTypes.LeaveApproval && agency == Arc081Pg.Agency;
                Assert.Equal((kind.Code, hasSource && !isLaterCopy ? source : (Guid?)null), (full.SourceType, full.SourceId));
                foreach (var item in new[] { full, Of($"bare:{kind.Code}:{agency}") })
                {
                    Assert.Equal(kind.BelongsToEmployee ? employee : (Guid?)null, item.EmployeeId);
                    Assert.Equal((recordClass, years, agency), (item.Classification!.Code, item.RetentionPeriodYears!.Value, item.Classification.TenantId));
                    Assert.Equal(kind.TitleOn(item.CreatedAt), item.Title);
                }

                Assert.Null(Of($"bare:{kind.Code}:{agency}").SourceId);
            }

        Assert.Equal(("medical-decision", null, employee), (Of("code").SourceType, Of("code").SourceId, Of("code").EmployeeId!.Value));

        // The oldest took the source; each other one is complete, has no source's id, and an entry that names the first.
        Assert.Equal(source, Of("first").SourceId);
        var entries = await db.ArchiveIndexEntries.AsNoTracking().IgnoreQueryFilters().ToListAsync();
        Assert.Equal(new[] { Of("later").Id, Of($"full:leave-approval:{Arc081Pg.Agency}").Id }.Order(), entries.Select(e => e.ArchiveItemId).Order());
        Assert.All(entries, e => Assert.Equal(("مكرر", "نسخة مكررة من العنصر ARC-LEAVE-FIRST", Arc081Pg.Agency), (e.Keywords, e.Summary, e.TenantId)));
        Assert.Equal(("leave-approval", null, employee, 30), (Of("later").SourceType, Of("later").SourceId, Of("later").EmployeeId!.Value, Of("later").RetentionPeriodYears!.Value));

        // A class chosen by hand stays, and no retention got shorter.
        Assert.Equal((chosen, 40, leave2), (Of("chosen").ClassificationId!.Value, Of("chosen").RetentionPeriodYears!.Value, Of("chosen").SourceId!.Value));
        Assert.Equal((chosen, 99), (Of("chosen-longer").ClassificationId!.Value, Of("chosen-longer").RetentionPeriodYears!.Value));
        Assert.Equal(("administrative-decision", 60), (Of("own-longer").Classification!.Code, Of("own-longer").RetentionPeriodYears!.Value));

        Assert.All(untouched, u => Assert.Equal((u.Title, null, null, null, 10),
            (found[u.Id].Title, found[u.Id].SourceType, found[u.Id].SourceId, found[u.Id].EmployeeId, found[u.Id].RetentionPeriodYears!.Value)));
        Assert.Equal(items.Count, found.Count);

        // Nothing a person wrote and no raw id is left in a title that was read, nor in an entry.
        var read = found.Values.Where(i => i.SourceType is not null).Select(i => i.Title).Concat(entries.Select(e => e.Summary!)).ToList();
        Assert.All(read, t => Assert.DoesNotMatch($"{Hidden}|{ArchiveLegacyTitles.Id}|{ArchiveLegacyTitles.CompactId}", t));

        // One row of each class an agency needed, with the matrix's names and years.
        var classes = await db.DocumentClassifications.AsNoTracking().IgnoreQueryFilters().Where(c => c.Code != "chosen-by-hand").ToListAsync();
        Assert.Equal(6, classes.Count);
        Assert.All(classes, c =>
        {
            var record = ArchiveRecordClasses.Find(c.Code)!;
            Assert.Equal((record.NameAr, record.NameEn, record.RetentionYears, record.Code), (c.NameAr, c.NameEn, c.RetentionYears!.Value, c.RetentionCode));
        });

        // A second run changes nothing, and the three tables are forced again.
        const string print = """
            SELECT md5(coalesce((SELECT string_agg(i::text, '' ORDER BY i."Id") FROM "ArchiveItems" i), '')
                || coalesce((SELECT string_agg(c::text, '' ORDER BY c."Id") FROM "DocumentClassifications" c), '')
                || coalesce((SELECT string_agg(e::text, '' ORDER BY e."Id") FROM "ArchiveIndexEntries" e), ''))
            """;
        var before = await Pol047Pg.ScalarAsync<string>(admin, print);
        await Pol047Pg.ExecAsync(owner, Backfill.DataStep);
        Assert.Equal(before, await Pol047Pg.ScalarAsync<string>(admin, print));
        foreach (var table in new[] { "ArchiveItems", "DocumentClassifications", "ArchiveIndexEntries" })
            Assert.True(await Pol047Pg.ScalarAsync<bool>(admin, $"SELECT relrowsecurity AND relforcerowsecurity FROM pg_class WHERE oid = '\"{table}\"'::regclass"), table);
    }

    [SkippableFact]
    public async Task A_separation_takes_the_item_made_within_a_day_of_it_and_no_other()
    {
        Skip.IfNot(RealInfra.IsEnabled);
        var (admin, app) = await Arc081Pg.DatabaseAsync<ArchiveDbContext>(fixture, "adopt", o => new ArchiveDbContext(o));
        var owner = await Arc081Pg.OwnerAsync(admin);
        var (left, leftLongAgo, colleague) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        Old Item(string key, Guid employee, DateTime made) => new(key, Arc081Pg.Agency, "HRContracts/Separations",
            $"ملف فصل الموظف {employee} — Resignation [{employee:N}]", made, $"ARC-SEP-{key}", Id: Guid.NewGuid());
        await PlantAsync(admin,
        [
            Item("second", left, Made.AddHours(3)), Item("oldest", left, Made.AddHours(1)),
            Item("far", leftLongAgo, Made.AddDays(-2)), Item("colleague", colleague, Made)
        ]);
        await Pol047Pg.ExecAsync(owner, Backfill.DataStep);

        // The role that owns the tables is the migrator's; the service's reads and writes them.
        app = await fixture.CreateAppConnectionAsync(new Npgsql.NpgsqlConnectionStringBuilder(admin).Database!);
        var answers = new List<string>();
        var publisher = new Mock<IPublishEndpoint>();
        publisher.Setup(p => p.Publish<ITransactionArchived>(It.IsAny<object>(), It.IsAny<CancellationToken>()))
            .Callback<object, CancellationToken>((values, _) => answers.Add((string)values.GetType().GetProperty("ArchiveRef")!.GetValue(values)!))
            .Returns(Task.CompletedTask);
        var lookup = new FakeHrCoreLookupClient { KnowsEverybody = true };
        var codes = new FakeCodeGenerationClient { GenerateHandler = _ => new HRManagement.SharedKernel.CodeGeneration.CodeGenerationResult { Code = "ARC-SEP-NEW" } };
        async Task DeliverAsync(Guid record, Guid employee)
        {
            using var tenant = TenantIdFlow.Enter(Arc081Pg.Agency);
            await using var db = Arc081Pg.Archive(app);
            await using var transaction = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.ReadCommitted);
            await ArchiveTestServices.Ingestion(db, codes, lookup).ArchiveSourceAsync(
                new ArchiveSourceEvent("separation", record, employee, Made, nameof(ISeparationCompleted)), publisher.Object, default);
            await transaction.CommitAsync();
        }

        // The same separation twice, and at once: the oldest of the two is taken, once.
        var record = Guid.NewGuid();
        await Task.WhenAll(DeliverAsync(record, left), DeliverAsync(record, left));
        Assert.Equal(["ARC-SEP-oldest", "ARC-SEP-oldest"], answers.ToArray());
        Assert.Empty(codes.Requests);

        // Made two days from the completion: another separation's, as far as anyone can tell. A new item is made.
        await DeliverAsync(Guid.NewGuid(), leftLongAgo);
        Assert.Equal("ARC-SEP-NEW", answers[^1]);

        await using var check = Arc081Pg.Archive(app);
        var items = await check.ArchiveItems.AsNoTracking().ToDictionaryAsync(i => i.ReferenceNumber);
        Assert.Equal(record, items["ARC-SEP-oldest"].SourceId);
        Assert.All(new[] { "ARC-SEP-second", "ARC-SEP-far", "ARC-SEP-colleague" }, r => Assert.Null(items[r].SourceId));
        Assert.Equal(5, items.Count);
        // The adopted item has its checklist from now on.
        Assert.Equal(2, await check.ArchiveChecklists.CountAsync(c => c.CorrelationId == items["ARC-SEP-oldest"].Id && c.IsCompleted));
    }
}
