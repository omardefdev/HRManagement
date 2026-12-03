using HR.Contracts.Application.Features.InboundEvents;
using HR.Contracts.Application.Features.SeparationRecords;
using HR.Contracts.Domain.Entities;
using HR.Contracts.Domain.Enums;
using HR.Contracts.Infrastructure.Data;
using HRManagement.IntegrationTests.Support;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;

namespace HRManagement.IntegrationTests;

/// <summary>
/// PLAN-61 (§3, P-7; the plan's PostgreSQL class): on PostgreSQL itself, the source's partial unique index. Two deliveries of one
/// disciplinary action that both pass the «already recorded» check (they meet at the save) leave one record, and the loser ends without
/// an error — whichever of the two unique indexes refuses it. Two records of one source are refused by the index itself.
/// </summary>
[Collection("PostgreSql")]
public sealed class Sep061InboundSeparationPostgresTests(PostgreSqlFixture fixture)
{
    /// <summary>Holds each save that adds a separation record until <paramref name="parties"/> saves have arrived.</summary>
    private sealed class Rendezvous(int parties) : SaveChangesInterceptor
    {
        private int _arrived;
        private readonly TaskCompletionSource _all = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            if (eventData.Context!.ChangeTracker.Entries<SeparationRecord>().Any(e => e.State == EntityState.Added))
            {
                if (Interlocked.Increment(ref _arrived) >= parties)
                    _all.TrySetResult();
                await _all.Task.WaitAsync(TimeSpan.FromSeconds(30), cancellationToken);
            }

            return result;
        }
    }

    private async Task<string> MigratedAsync(string name)
    {
        var connection = await fixture.CreateDatabaseAsync($"sep061i_{name}_{Guid.NewGuid():N}"[..40]);
        await using var db = new ContractsDbContext(new DbContextOptionsBuilder<ContractsDbContext>().UseNpgsql(connection).Options);
        await db.Database.MigrateAsync();
        return connection;
    }

    [Trait("Category", "Testcontainers")]
    [SkippableFact]
    public async Task Two_concurrent_deliveries_of_one_dismissal_leave_one_record_and_no_error()
    {
        Skip.IfNot(RealInfra.IsEnabled);
        var connection = await MigratedAsync("race");
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton(new Rendezvous(2));
        services.AddDbContext<ContractsDbContext>((sp, o) => o.UseNpgsql(connection).AddInterceptors(sp.GetRequiredService<Rendezvous>()));
        services.AddSingleton(Moq.Mock.Of<HR.Contracts.Application.Abstractions.IExecutionContextAccessor>(a => a.SourceSystem == "HRContracts"));
        services.AddSingleton(Moq.Mock.Of<HR.Contracts.Application.Abstractions.IEventPublisher>());
        services.AddContractsApplicationForTests();
        await using var provider = services.BuildServiceProvider();

        var employee = Guid.NewGuid();
        var action = Guid.NewGuid();
        var source = new SeparationRecordSource(SeparationSourceKind.Compliance, action, $"DisciplinaryAction:{action:D}");

        async Task DeliverAsync()
        {
            await using var scope = provider.CreateAsyncScope();
            await scope.ServiceProvider.GetRequiredService<IMediator>().Send(new ProcessSeparationRequestCommand(
                employee, SeparationType.Disciplinary, new DateOnly(2026, 11, 28), "قرار الفصل", null, source));
        }

        await Task.WhenAll(Task.Run(DeliverAsync), Task.Run(DeliverAsync));

        await using var db = new ContractsDbContext(new DbContextOptionsBuilder<ContractsDbContext>().UseNpgsql(connection).Options);
        var record = Assert.Single(await db.SeparationRecords.AsNoTracking().ToListAsync());
        Assert.Equal((employee, SeparationSourceKind.Compliance, (Guid?)action), (record.EmployeeId, record.SourceKind, record.SourceEntityId));
        Assert.Null(record.LaterSourceReferences);
        Assert.Equal(1, await db.ServiceTransactions.CountAsync(t => t.SeparationRecordId == record.Id));
        Assert.Equal(1, await db.ServiceTransactions.CountAsync());
    }

    [Trait("Category", "Testcontainers")]
    [SkippableFact]
    public async Task The_index_refuses_a_second_record_of_one_source_and_binds_no_record_without_a_source()
    {
        Skip.IfNot(RealInfra.IsEnabled);
        var connection = await MigratedAsync("index");
        var source = Guid.NewGuid();
        var tenant = Guid.Parse("a0000061-0000-4000-8000-0000000000d1");
        SeparationRecord Of(Guid? sourceId) => new()
        {
            TenantId = tenant,
            EmployeeId = Guid.NewGuid(),
            SeparationType = SeparationType.Disciplinary,
            EffectiveDate = new DateOnly(2026, 11, 28),
            SourceKind = sourceId is null ? SeparationSourceKind.Manual : SeparationSourceKind.Compliance,
            SourceEntityId = sourceId
        };

        await using (var db = new ContractsDbContext(new DbContextOptionsBuilder<ContractsDbContext>().UseNpgsql(connection).Options))
        {
            db.SeparationRecords.AddRange(Of(null), Of(null), Of(source));
            await db.SaveChangesAsync();
        }

        await using (var db = new ContractsDbContext(new DbContextOptionsBuilder<ContractsDbContext>().UseNpgsql(connection).Options))
        {
            db.SeparationRecords.Add(Of(source));
            var refused = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
            Assert.True(SeparationRecordFactory.IsSourceViolation(refused));
            Assert.False(SeparationRecordFactory.IsOpenRecordViolation(refused));
        }

        // Another source kind with the same id is another source.
        await using (var db = new ContractsDbContext(new DbContextOptionsBuilder<ContractsDbContext>().UseNpgsql(connection).Options))
        {
            db.SeparationRecords.Add(new SeparationRecord
            {
                TenantId = tenant,
                EmployeeId = Guid.NewGuid(),
                SeparationType = SeparationType.Judicial,
                EffectiveDate = new DateOnly(2026, 11, 28),
                SourceKind = SeparationSourceKind.Judicial,
                SourceEntityId = source
            });
            await db.SaveChangesAsync();
            Assert.Equal(4, await db.SeparationRecords.CountAsync());
        }
    }
}
