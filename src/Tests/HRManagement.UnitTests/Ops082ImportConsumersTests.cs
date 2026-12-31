using Dev.Analytics.Infrastructure.Data;
using HRManagement.MessageContracts.Events;
using HRManagement.ServiceDefaults;
using HRManagement.SharedKernel.Interfaces;
using IDCard.Infrastructure.Data;
using IT.Infra.Infrastructure.Data;
using MassTransit;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace HRManagement.UnitTests;

/// <summary>PLAN-82 (P-6): what the services make for an employee who came with a file, and what they no longer do for him.</summary>
public sealed class Ops082ImportConsumersTests
{
    private sealed class Created : IEmployeeCreated
    {
        public Guid EmployeeId { get; init; } = Guid.NewGuid();
        public string FullName { get; init; } = "سامر الأحمد";
        public string NationalIdHash { get; init; } = "";
        public string EmploymentType { get; init; } = "Permanent";
        public Guid? TenantId { get; init; }
        public Guid? PrimaryOrgUnitId { get; init; } = Guid.NewGuid();
        public string? CorrelationId { get; init; }
        public Guid? ImportId { get; init; }
    }

    private static readonly Created Hired = new();
    private static readonly Created Imported = new() { ImportId = Guid.NewGuid() };

    private static ConsumeContext<IEmployeeCreated> Context(Created message) =>
        Mock.Of<ConsumeContext<IEmployeeCreated>>(c => c.Message == message && c.CancellationToken == CancellationToken.None);

    private static DbContextOptions<T> InMemory<T>() where T : DbContext =>
        new DbContextOptionsBuilder<T>().UseInMemoryDatabase(Guid.NewGuid().ToString("N")).Options;

    private static Mock<IDirectoryEntrySyncService> Directory(Created employee, bool takes)
    {
        var directory = new Mock<IDirectoryEntrySyncService>(MockBehavior.Strict);
        directory.Setup(d => d.SyncEmployeeCreatedAsync(employee.EmployeeId, employee.FullName, employee.NationalIdHash, employee.PrimaryOrgUnitId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(takes);
        return directory;
    }

    [Fact]
    public async Task An_imported_employee_gets_no_card_request_and_a_hired_one_does()
    {
        await using var db = new IDCardDbContext(InMemory<IDCardDbContext>());
        var consumer = new IDCard.Infrastructure.Consumers.EmployeeCreatedConsumer(db, NullLogger<IDCard.Infrastructure.Consumers.EmployeeCreatedConsumer>.Instance);

        await consumer.Consume(Context(Imported));
        Assert.Empty(await db.CardRequests.ToListAsync());

        await consumer.Consume(Context(Hired));
        Assert.Equal(Hired.EmployeeId, Assert.Single(await db.CardRequests.ToListAsync()).EmployeeId);
    }

    [Fact]
    public async Task An_imported_employee_gets_his_directory_entry_and_no_ticket()
    {
        await using var db = new ITInfraDbContext(InMemory<ITInfraDbContext>());
        var directory = Directory(Imported, takes: true);

        await ItInfra(db, directory).Consume(Context(Imported));

        directory.VerifyAll();
        Assert.Empty(await db.ITSupportTickets.ToListAsync());

        await ItInfra(db, Directory(Hired, takes: true)).Consume(Context(Hired));
        Assert.Single(await db.ITSupportTickets.ToListAsync());
    }

    [Fact]
    public async Task A_directory_that_refuses_an_imported_employee_fails_the_message()
    {
        await using var db = new ITInfraDbContext(InMemory<ITInfraDbContext>());

        // A transient fault: the bus tries it again, and only then parks the message.
        await Assert.ThrowsAsync<HttpRequestException>(() => ItInfra(db, Directory(Imported, takes: false)).Consume(Context(Imported)));
        Assert.Empty(await db.ITSupportTickets.ToListAsync());

        // A hired one keeps his ticket, which says what failed.
        await ItInfra(db, Directory(Hired, takes: false)).Consume(Context(Hired));
        Assert.Single(await db.ITSupportTickets.ToListAsync());
    }

    [Fact]
    public async Task The_analytics_count_him_and_say_that_he_was_imported()
    {
        await using var db = new AnalyticsDbContext(InMemory<AnalyticsDbContext>());
        var consumer = new Dev.Analytics.Infrastructure.Consumers.EmployeeCreatedConsumer(
            db, NullLogger<Dev.Analytics.Infrastructure.Consumers.EmployeeCreatedConsumer>.Instance);

        await consumer.Consume(Context(Imported));
        await consumer.Consume(Context(Hired));

        var payloads = await db.AnalyticsEvents.Select(e => e.Payload!).ToListAsync();
        Assert.Equal(2, payloads.Count);
        Assert.Contains(payloads, p => p.Contains($"\"ImportId\":\"{Imported.ImportId}\"", StringComparison.Ordinal));
        Assert.Contains(payloads, p => p.Contains("\"ImportId\":null", StringComparison.Ordinal));
    }

    private static IT.Infra.Infrastructure.Consumers.EmployeeCreatedConsumer ItInfra(ITInfraDbContext db, Mock<IDirectoryEntrySyncService> directory) =>
        new(db, directory.Object, NullLogger<IT.Infra.Infrastructure.Consumers.EmployeeCreatedConsumer>.Instance);
}
