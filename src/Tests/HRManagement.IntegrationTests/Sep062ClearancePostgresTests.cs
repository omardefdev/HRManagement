using HR.Contracts.Domain.Entities;
using HR.Contracts.Domain.Enums;
using HR.Contracts.Infrastructure.Consumers;
using HR.Contracts.Infrastructure.Data;
using HRManagement.IntegrationTests.Support;
using HRManagement.MessageContracts.Commands;
using HRManagement.MessageContracts.Events;
using MassTransit;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace HRManagement.IntegrationTests;

/// <summary>
/// PLAN-62 (§3, the plan's PostgreSQL class): the clearance consumer on PostgreSQL itself, each event in its own transaction as the inbox
/// runs it — two concurrent reports of one item make one row (the record's row lock serializes them and the unique index backs it), and a
/// closure that arrives before its report leaves the right status.
/// </summary>
[Collection("PostgreSql")]
public sealed class Sep062ClearancePostgresTests(PostgreSqlFixture fixture)
{
    private static readonly Guid Tenant = Guid.Parse("a0000062-0000-4000-8000-0000000000c1");

    private static ContractsDbContext Db(string connection) =>
        new(new DbContextOptionsBuilder<ContractsDbContext>().UseNpgsql(connection).Options, new Msg040FixedTenant(Tenant));

    private async Task<(string Connection, SeparationRecord Record)> RecordAsync(string name)
    {
        var connection = await fixture.CreateDatabaseAsync($"sep062c_{name}_{Guid.NewGuid():N}"[..40]);
        await using var db = Db(connection);
        await db.Database.MigrateAsync();
        var record = new SeparationRecord
        {
            TenantId = Tenant,
            EmployeeId = Guid.NewGuid(),
            SeparationType = SeparationType.Termination,
            EffectiveDate = new DateOnly(2026, 12, 4)
        };
        db.SeparationRecords.Add(record);
        await db.SaveChangesAsync();
        return (connection, record);
    }

    private static ConsumeContext<T> Context<T>(T message) where T : class
    {
        var context = new Mock<ConsumeContext<T>>();
        context.SetupGet(c => c.Message).Returns(message);
        context.SetupGet(c => c.CancellationToken).Returns(CancellationToken.None);
        context.Setup(c => c.Publish<ISeparationClearanceStatusChanged>(It.IsAny<object>(), It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);
        return context.Object;
    }

    /// <summary>One consume in its own transaction, as the inbox does.</summary>
    private static async Task InTransactionAsync(string connection, Func<SeparationClearanceConsumer, Task> consume)
    {
        await using var db = Db(connection);
        await using var transaction = await db.Database.BeginTransactionAsync();
        await consume(new SeparationClearanceConsumer(db, NullLogger<SeparationClearanceConsumer>.Instance));
        await transaction.CommitAsync();
    }

    private static ISeparationClearanceItemsReported Report(SeparationRecord record, string service, params string[] refs) =>
        Mock.Of<ISeparationClearanceItemsReported>(m =>
            m.SeparationRecordId == record.Id && m.EmployeeId == record.EmployeeId && m.Service == service && m.ReportedAt == DateTime.UtcNow
            && m.Items == refs.Select(r => new SeparationClearanceReportedItem { ItemType = "Asset", ItemRef = r, Description = r }).ToArray());

    [Trait("Category", "Testcontainers")]
    [SkippableFact]
    public async Task Two_concurrent_reports_of_one_item_make_one_row()
    {
        Skip.IfNot(RealInfra.IsEnabled);
        var (connection, record) = await RecordAsync("race");

        await Task.WhenAll(Enumerable.Range(0, 2).Select(_ => Task.Run(() => InTransactionAsync(connection,
            c => c.Consume(Context(Report(record, ProcessParties.AdminLogistics, "asset-assignment:a1")))))));

        await using var db = Db(connection);
        var row = Assert.Single(await db.SeparationClearanceItems.Where(i => i.SeparationRecordId == record.Id).ToListAsync());
        Assert.Equal(SeparationClearanceItemStatus.Open, row.Status);
        var saved = await db.SeparationRecords.SingleAsync(r => r.Id == record.Id);
        Assert.Equal(SeparationClearanceStatus.Open, saved.ClearanceStatus);
        Assert.Equal(ProcessParties.AdminLogistics, saved.ClearanceReportedServices);
    }

    [Trait("Category", "Testcontainers")]
    [SkippableFact]
    public async Task A_closure_before_its_report_leaves_the_right_status()
    {
        Skip.IfNot(RealInfra.IsEnabled);
        var (connection, record) = await RecordAsync("order");

        await InTransactionAsync(connection, c => c.Consume(Context(Mock.Of<ISeparationClearanceItemClosed>(m =>
            m.SeparationRecordId == record.Id && m.Service == ProcessParties.ItInfra && m.ItemRef == "user-device:d1"
            && m.Resolution == SeparationClearanceResolutions.Returned && m.EvidenceRef == "receipt-9" && m.ClosedAt == DateTime.UtcNow))));
        await using (var db = Db(connection))
            Assert.Equal(SeparationClearanceStatus.NotStarted, (await db.SeparationRecords.SingleAsync(r => r.Id == record.Id)).ClearanceStatus);

        await InTransactionAsync(connection, c => c.Consume(Context(Report(record, ProcessParties.ItInfra, "user-device:d1"))));
        await InTransactionAsync(connection, c => c.Consume(Context(Report(record, ProcessParties.AdminLogistics))));

        await using var check = Db(connection);
        var row = Assert.Single(await check.SeparationClearanceItems.Where(i => i.SeparationRecordId == record.Id).ToListAsync());
        Assert.Equal((SeparationClearanceItemStatus.Closed, "receipt-9", "user-device:d1"), (row.Status, row.EvidenceRef, row.Description));
        Assert.Equal(SeparationClearanceStatus.Closed, (await check.SeparationRecords.SingleAsync(r => r.Id == record.Id)).ClearanceStatus);
    }
}
