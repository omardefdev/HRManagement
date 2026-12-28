using System.Collections.Concurrent;
using HRManagement.MessageContracts.Events;
using HRManagement.ServiceDefaults;
using HRManagement.SharedKernel.CodeGeneration;
using HRManagement.SharedKernel.Entities;
using HRManagement.TestSupport.Archive;
using HRManagement.TestSupport.CodeGeneration;
using HRManagement.TestSupport.Integration;
using MassTransit;
using Microsoft.EntityFrameworkCore;
using Moq;
using Npgsql;
using Records.Archive.Domain.Entities;
using Records.Archive.Infrastructure.Data;
using Records.Archive.Infrastructure.Services;

namespace HRManagement.IntegrationTests;

/// <summary>
/// PLAN-81 (P-4, P-6, P-13) on PostgreSQL, as the service's role under forced row security, each delivery in a transaction as the consumer's
/// outbox runs it: two at once make one item and are both answered; two agencies hold one number; the new tables are closed to another agency.
/// </summary>
[Collection("PostgreSql")]
[Trait("Category", "Testcontainers")]
public sealed class Arc081IngestionPostgresTests(PostgreSqlFixture fixture)
{
    private static readonly Guid Unit = Guid.Parse("a0000081-0000-4000-8000-000000000001");
    private static readonly DateTime Day = new(2027, 3, 4, 9, 30, 0, DateTimeKind.Utc);

    private readonly ConcurrentBag<string> _answers = [];

    private async Task<string> DatabaseAsync(string name)
    {
        var (_, app) = await Arc081Pg.DatabaseAsync<ArchiveDbContext>(fixture, name, o => new ArchiveDbContext(o));
        return app;
    }

    private IPublishEndpoint Publisher()
    {
        var publisher = new Mock<IPublishEndpoint>();
        publisher.Setup(p => p.Publish<ITransactionArchived>(It.IsAny<object>(), It.IsAny<CancellationToken>()))
            .Callback<object, CancellationToken>((values, _) => _answers.Add((string)values.GetType().GetProperty("ArchiveRef")!.GetValue(values)!))
            .Returns(Task.CompletedTask);
        return publisher.Object;
    }

    /// <summary>One delivery: its own scope and transaction, committed when the consumer returns.</summary>
    private async Task DeliverAsync(string app, Guid agency, FakeCodeGenerationClient codes, FakeHrCoreLookupClient lookup, ArchiveSourceEvent source)
    {
        using var tenant = TenantIdFlow.Enter(agency);
        await using var db = Arc081Pg.Archive(app, agency);
        await using var transaction = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.ReadCommitted);
        await ArchiveTestServices.Ingestion(db, codes, lookup).ArchiveSourceAsync(source, Publisher(), default);
        await transaction.CommitAsync();
    }

    private static FakeCodeGenerationClient Numbers(Func<int, string>? code = null, Barrier? meet = null)
    {
        var issued = 0;
        return new FakeCodeGenerationClient
        {
            GenerateHandler = _ =>
            {
                var n = Interlocked.Increment(ref issued);
                meet?.SignalAndWait(TimeSpan.FromSeconds(20));
                return new CodeGenerationResult { Code = code?.Invoke(n) ?? $"ARC-TEST-{n:D5}" };
            }
        };
    }

    private static ArchiveSourceEvent Leave(Guid source, Guid employee) =>
        new("leave-approval", source, employee, Day, nameof(ILeaveApproved), Guid.NewGuid());

    [SkippableFact]
    public async Task Two_deliveries_at_once_make_one_item_and_are_both_answered()
    {
        Skip.IfNot(RealInfra.IsEnabled);
        var app = await DatabaseAsync("twice");
        var employee = Guid.NewGuid();
        var lookup = new FakeHrCoreLookupClient().Know(employee, "موظف", Unit);
        // The first event makes the class and the employee's snapshot: what the two below race for is the item alone.
        await DeliverAsync(app, Arc081Pg.Agency, Numbers(_ => "ARC-FIRST"), lookup, Leave(Guid.NewGuid(), employee));
        _answers.Clear();

        // Both are past the look for the source's item when each asks for its number: the index decides.
        using var meet = new Barrier(2);
        var codes = Numbers(meet: meet);
        var source = Leave(Guid.NewGuid(), employee);
        await Task.WhenAll(Enumerable.Range(0, 2).Select(_ => Task.Run(() => DeliverAsync(app, Arc081Pg.Agency, codes, lookup, source))));
        Assert.Equal(2, codes.Requests.Count);

        await using var check = Arc081Pg.Archive(app);
        var item = Assert.Single(await check.ArchiveItems.AsNoTracking().Where(i => i.SourceId == source.SourceId).ToListAsync());
        Assert.Equal([item.ReferenceNumber, item.ReferenceNumber], _answers.ToArray());
        Assert.Equal((Unit, employee), (item.OrgUnitId!.Value, item.EmployeeId!.Value));
        Assert.Equal(1, await check.CustodyEvents.CountAsync(c => c.ArchiveItemId == item.Id));
        Assert.Equal(2, await check.ArchiveChecklists.CountAsync(c => c.CorrelationId == item.Id && c.IsCompleted));
        // Nothing of the refused second one is left behind.
        Assert.Equal(2, await check.ArchiveItems.CountAsync());
        Assert.Equal(2 * 7, await check.ArchiveChecklists.CountAsync());
    }

    [SkippableFact]
    public async Task Another_indexs_violation_is_no_duplicate_it_is_thrown_and_its_retry_finds_the_item()
    {
        Skip.IfNot(RealInfra.IsEnabled);
        var app = await DatabaseAsync("other");
        var employee = Guid.NewGuid();
        var lookup = new FakeHrCoreLookupClient().Know(employee, "موظف", Unit);
        await DeliverAsync(app, Arc081Pg.Agency, Numbers(_ => "ARC-TAKEN"), lookup, Leave(Guid.NewGuid(), employee));

        // A number the agency holds already: the reference's index refuses, and that is an error, not «done».
        var source = Leave(Guid.NewGuid(), employee);
        var refused = await Assert.ThrowsAsync<DbUpdateException>(() => DeliverAsync(app, Arc081Pg.Agency, Numbers(_ => "ARC-TAKEN"), lookup, source));
        Assert.Equal(ArchiveDbContext.OneReferencePerAgencyIndex, Assert.IsType<PostgresException>(refused.InnerException).ConstraintName);
        Assert.Single(_answers);

        await DeliverAsync(app, Arc081Pg.Agency, Numbers(_ => "ARC-NEXT"), lookup, source);
        await using var check = Arc081Pg.Archive(app);
        Assert.Equal("ARC-NEXT", (await check.ArchiveItems.SingleAsync(i => i.SourceId == source.SourceId)).ReferenceNumber);
        Assert.Equal(2, _answers.Count);
    }

    [SkippableFact]
    public async Task Two_agencies_archive_side_by_side_with_the_same_number_and_the_same_class()
    {
        Skip.IfNot(RealInfra.IsEnabled);
        var app = await DatabaseAsync("agencies");
        var lookup = new FakeHrCoreLookupClient { KnowsEverybody = true };
        foreach (var agency in new[] { Arc081Pg.Agency, Arc081Pg.OtherAgency })
            await DeliverAsync(app, agency, Numbers(_ => "ARC-HIRE-2027-00001"), lookup, new ArchiveSourceEvent("hire", Guid.NewGuid(), Guid.NewGuid(), Day, "test"));

        foreach (var agency in new[] { Arc081Pg.Agency, Arc081Pg.OtherAgency })
        {
            await using var check = Arc081Pg.Archive(app, agency);
            var item = Assert.Single(await check.ArchiveItems.AsNoTracking().Include(i => i.Classification).ToListAsync());
            Assert.Equal(("ARC-HIRE-2027-00001", agency, "employee-file"), (item.ReferenceNumber, item.TenantId, item.Classification!.Code));
        }
    }

    [SkippableFact]
    public async Task The_new_tables_are_closed_to_another_agency()
    {
        Skip.IfNot(RealInfra.IsEnabled);
        var app = await DatabaseAsync("closed");
        var employee = Guid.NewGuid();
        using (TenantIdFlow.Enter(Arc081Pg.Agency))
        {
            await using var db = Arc081Pg.Archive(app);
            db.OrgUnitSnapshots.Add(new OrgUnitSnapshot { Id = Unit, TenantId = Arc081Pg.Agency, Code = "U1", NameAr = "وحدة", MaterializedPath = $"/{Unit:D}/" });
            db.EmployeeOrgUnitSnapshots.Add(new EmployeeOrgUnitSnapshot { EmployeeId = employee, TenantId = Arc081Pg.Agency, PrimaryOrgUnitId = Unit });
            var item = new ArchiveItem { Title = "وثيقة", ReferenceNumber = "ARC-1" };
            db.ArchiveItems.Add(item);
            db.ArchiveEmployeeLinkRequests.Add(new ArchiveEmployeeLinkRequest
            {
                ArchiveItemId = item.Id,
                EmployeeId = employee,
                Reason = "سبب",
                RequestedBy = Guid.NewGuid(),
                RequestedAt = Day
            });
            await db.SaveChangesAsync();
        }

        foreach (var table in new[] { "OrgUnitSnapshots", "EmployeeOrgUnitSnapshots", "ArchiveEmployeeLinkRequests" })
        {
            Assert.Equal(1, await CountAsync(app, table, Arc081Pg.Agency));
            Assert.Equal(0, await CountAsync(app, table, Arc081Pg.OtherAgency));
            Assert.Equal(0, await CountAsync(app, table, null));
        }

        // A row of the first agency cannot be written from inside the second.
        await using var other = new NpgsqlConnection(app);
        await other.OpenAsync();
        await using var write = new NpgsqlCommand(
            $"""SELECT set_config('app.current_tenant', '{Arc081Pg.OtherAgency}', false); INSERT INTO "EmployeeOrgUnitSnapshots" ("EmployeeId", "TenantId") VALUES (gen_random_uuid(), '{Arc081Pg.Agency}')""", other);
        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, (await Assert.ThrowsAsync<PostgresException>(() => write.ExecuteNonQueryAsync())).SqlState);
    }

    private static async Task<long> CountAsync(string app, string table, Guid? agency)
    {
        await using var connection = new NpgsqlConnection(app);
        await connection.OpenAsync();
        if (agency is { } id)
        {
            await using var enter = new NpgsqlCommand($"SELECT set_config('app.current_tenant', '{id}', false)", connection);
            await enter.ExecuteNonQueryAsync();
        }

        await using var count = new NpgsqlCommand($"SELECT count(*) FROM \"{table}\"", connection);
        return (long)(await count.ExecuteScalarAsync())!;
    }
}
