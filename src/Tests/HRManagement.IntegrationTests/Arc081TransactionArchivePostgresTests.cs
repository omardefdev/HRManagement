using HR.Contracts.Application.Features.SeparationRecords;
using HR.Contracts.Domain.Entities;
using HR.Contracts.Domain.Enums;
using HR.Contracts.Domain.Services;
using HR.Contracts.Infrastructure.Consumers;
using HR.Contracts.Infrastructure.Data;
using HR.Contracts.Infrastructure.Repositories;
using HR.Contracts.Infrastructure.Sagas;
using HRManagement.MessageContracts.Events;
using HRManagement.ServiceDefaults;
using HRManagement.SharedKernel.Archiving;
using MassTransit;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Step = HR.Contracts.Infrastructure.Migrations.ARC081_TransactionArchive;

namespace HRManagement.IntegrationTests;

/// <summary>
/// PLAN-81 (P-8) on PostgreSQL, as HR.Contracts' role under forced row security: the end of a hire or a separation and the archive's answer,
/// in either order and at once, each in its own transaction as the consumer's outbox runs it, end in «مؤرشف»; and the columns' data step.
/// </summary>
[Collection("PostgreSql")]
[Trait("Category", "Testcontainers")]
public sealed class Arc081TransactionArchivePostgresTests(PostgreSqlFixture fixture)
{
    private static readonly DateTime Ended = new(2027, 3, 4, 9, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime Kept = new(2027, 3, 4, 9, 1, 0, DateTimeKind.Utc);

    private static ContractsDbContext Db(string app) => new(Arc081Pg.Options<ContractsDbContext>(app, Arc081Pg.Agency), new Msg040FixedTenant(Arc081Pg.Agency));

    private static ConsumeContext<T> Context<T>(T message) where T : class =>
        Mock.Of<ConsumeContext<T>>(c => c.Message == message && c.CancellationToken == CancellationToken.None);

    private static async Task InTransactionAsync(string app, Func<ContractsDbContext, Task> consume)
    {
        using var tenant = TenantIdFlow.Enter(Arc081Pg.Agency);
        await using var db = Db(app);
        await using var transaction = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.ReadCommitted);
        await consume(db);
        await transaction.CommitAsync();
    }

    private static Task AnswerAsync(string app, ServiceTransaction tx) => InTransactionAsync(app, db =>
    {
        var isSeparation = tx.SeparationRecordId is not null;
        return new TransactionArchivedConsumer(db, NullLogger<TransactionArchivedConsumer>.Instance).Consume(Context(Mock.Of<ITransactionArchived>(m =>
            m.TransactionId == (isSeparation ? Guid.Empty : tx.Id) && m.ArchiveRef == "ARC-1" && m.ArchivedAt == Kept
            && m.SourceType == (isSeparation ? ArchiveSourceCodes.Separation : ArchiveSourceCodes.Hire)
            && m.SourceId == (isSeparation ? tx.SeparationRecordId : tx.Id))));
    });

    private static Task EndAsync(string app, ServiceTransaction tx) => InTransactionAsync(app, db => tx.SeparationRecordId is { } record
        ? new SeparationSagaFinalizedConsumer(db, new ContractsRepository(db), NullLogger<SeparationSagaFinalizedConsumer>.Instance)
            .Consume(Context(Mock.Of<ISeparationSagaFinalized>(m => m.SeparationRecordId == record && m.Success)))
        : new HireCaseCompletedConsumer(db).Consume(Context(Mock.Of<IHireCaseCompleted>(m => m.ServiceTransactionId == tx.Id && m.CompletedAt == Ended))));

    /// <summary>A running hire (as its publish leaves it) or an executing separation with its record.</summary>
    private static async Task<ServiceTransaction> RunningAsync(string app, bool separation)
    {
        using var tenant = TenantIdFlow.Enter(Arc081Pg.Agency);
        await using var db = Db(app);
        var tx = new ServiceTransaction { EmployeeId = Guid.NewGuid(), TransactionType = separation ? ServiceTransactionType.Separation : ServiceTransactionType.Appointment };
        if (separation)
        {
            var record = new SeparationRecord { EmployeeId = tx.EmployeeId, SeparationType = SeparationType.Resignation, EffectiveDate = new DateOnly(2027, 3, 1) };
            SeparationTestJourney.MoveTo(record, SeparationStatus.Executing);
            db.SeparationRecords.Add(record);
            tx.SeparationRecordId = record.Id;
            SeparationStatusSync.Follow(tx, SeparationStatus.Draft, SeparationStatus.PendingApproval, null, null);
            SeparationStatusSync.Follow(tx, SeparationStatus.PendingApproval, SeparationStatus.Approved, null, null);
            SeparationStatusSync.Follow(tx, SeparationStatus.Approved, SeparationStatus.Executing, null, null);
        }
        else
        {
            ServiceTransactionWorkflowHelper.AdvanceToCompleted(tx, null, null);
            db.HireChecklists.AddRange(HireChecklistDefaults.CreateForTransaction(tx.Id));
        }

        db.ServiceTransactions.Add(tx);
        await db.SaveChangesAsync();
        return tx;
    }

    [SkippableTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task The_end_and_the_answer_archive_in_either_order_and_at_once(bool separation)
    {
        Skip.IfNot(RealInfra.IsEnabled);
        var (_, app) = await Arc081Pg.DatabaseAsync<ContractsDbContext>(fixture, separation ? "tx_sep" : "tx_hire", o => new ContractsDbContext(o));

        var endFirst = await RunningAsync(app, separation);
        await EndAsync(app, endFirst);
        await using (var db = Db(app))
        {
            var waiting = await db.ServiceTransactions.AsNoTracking().SingleAsync(t => t.Id == endFirst.Id);
            Assert.Equal((ServiceTransactionState.Completed, null), (waiting.State, waiting.ArchiveReference));
            Assert.NotNull(waiting.CompletedAt);
        }

        await AnswerAsync(app, endFirst);

        var answerFirst = await RunningAsync(app, separation);
        await AnswerAsync(app, answerFirst);
        await EndAsync(app, answerFirst);

        // At once, several times: without the row they share, one of the two would miss the other's write now and then.
        var together = new List<ServiceTransaction>();
        for (var i = 0; i < 8; i++)
            together.Add(await RunningAsync(app, separation));
        foreach (var tx in together)
            await Task.WhenAll(Task.Run(() => EndAsync(app, tx)), Task.Run(() => AnswerAsync(app, tx)));

        await using var check = Db(app);
        var all = await check.ServiceTransactions.AsNoTracking().Include(t => t.StateHistory).ToListAsync();
        Assert.Equal(10, all.Count);
        Assert.All(all, t =>
        {
            Assert.Equal((ServiceTransactionState.Archived, "ARC-1", Kept), (t.State, t.ArchiveReference, t.ArchivedAt!.Value));
            Assert.Single(t.StateHistory, h => h.ToState == ServiceTransactionState.Archived);
            if (!separation)
                Assert.Equal(Ended, t.CompletedAt);
        });
        if (!separation)
            Assert.Equal(10, await check.HireChecklists.CountAsync(c => c.Step == HireStep.HireArchived && c.IsCompleted && c.EvidenceRef == "ARC-1"));
    }

    [SkippableFact]
    public async Task The_columns_are_filled_from_the_history_and_the_ended_sagas_and_no_state_moves()
    {
        Skip.IfNot(RealInfra.IsEnabled);
        var (admin, _) = await Arc081Pg.DatabaseAsync<ContractsDbContext>(fixture, "tx_step", o => new ContractsDbContext(o));
        var owner = await Arc081Pg.OwnerAsync(admin);
        var at = new DateTime(2026, 11, 1, 8, 0, 0, DateTimeKind.Utc);
        var sql = new List<string>();
        Guid Row(Guid agency, string type, string state, params (string From, string To, string? Reason, bool ByPerson, int Minutes)[] history)
        {
            var id = Guid.NewGuid();
            sql.Add($"""
                INSERT INTO "ServiceTransactions" ("Id", "TenantId", "EmployeeId", "TransactionType", "State", "CreatedAt", "UpdatedAt")
                VALUES ('{id}', '{agency}', gen_random_uuid(), '{type}', '{state}', '{at:O}', '{at:O}');
                """);
            foreach (var h in history)
                sql.Add($"""
                    INSERT INTO "ServiceTransactionStateHistories" ("Id", "TenantId", "TransactionId", "FromState", "ToState", "Reason", "ChangedBy", "CreatedAt", "UpdatedAt")
                    VALUES (gen_random_uuid(), '{agency}', '{id}', '{h.From}', '{h.To}', {(h.Reason is null ? "NULL" : $"'{h.Reason}'")},
                        {(h.ByPerson ? "gen_random_uuid()" : "NULL")}, '{at.AddMinutes(h.Minutes):O}', '{at:O}');
                    """);
            return id;
        }

        void Saga(Guid agency, Guid transaction, string state, int minutes) => sql.Add($"""
            INSERT INTO "HireCaseSagaStates" ("CorrelationId", "TenantId", "ServiceTransactionId", "EmployeeId", "CurrentState", "PendingParties", "CompletedParties", "CreatedAt", "UpdatedAt")
            VALUES (gen_random_uuid(), '{agency}', '{transaction}', gen_random_uuid(), '{state}', '', '', '{at:O}', '{at.AddMinutes(minutes):O}');
            """);

        var (a, b) = (Arc081Pg.Agency, Arc081Pg.OtherAgency);
        (string, string, string?, bool, int) done = ("PostProcessing", "Completed", null, true, 10);
        var leaveAnswered = Row(a, "LeaveAdvance", "Archived", done, ("Completed", "Archived", "Archived: ARC-LEAVE-2026-00007", false, 12));
        var leaveOther = Row(b, "LeaveAdvance", "Archived", done, ("Completed", "Archived", "Archived: ARC-LEAVE-2026-00007", false, 12));
        var leaveWaiting = Row(a, "LeaveAdvance", "Completed", done);
        // A person's words that look like the answer are not the answer.
        var leaveByHand = Row(a, "LeaveAdvance", "Archived", done, ("Completed", "Archived", "Archived: كتبها شخص", true, 12));
        var leaveOpen = Row(a, "LeaveAdvance", "InProcess");
        var separation = Row(a, "Separation", "Archived", ("Completed", "Archived", "سجل الفصل", false, 20));
        var hireEnded = Row(a, "Appointment", "Archived", ("Completed", "Archived", "Hire archived after saga completed", false, 31));
        Saga(a, hireEnded, "Completed", 30);
        var hireArchived = Row(b, "Appointment", "Archived", ("Completed", "Archived", "Registered in Diwan", false, 40));
        var hireRunning = Row(a, "Appointment", "Completed", done);
        Saga(a, hireRunning, "AwaitingParties", 50);
        await Arc081Pg.PlantAsync(admin, string.Join("\n", sql));

        await Pol047Pg.ExecAsync(owner, Step.DataStep);

        await using var db = new ContractsDbContext(new DbContextOptionsBuilder<ContractsDbContext>().UseNpgsql(admin).Options);
        var rows = await db.ServiceTransactions.IgnoreQueryFilters().AsNoTracking().ToDictionaryAsync(t => t.Id);
        (ServiceTransactionState, double?, string?, double?) Of(Guid id) =>
            (rows[id].State, (rows[id].CompletedAt - at)?.TotalMinutes, rows[id].ArchiveReference, (rows[id].ArchivedAt - at)?.TotalMinutes);
        Assert.Equal((ServiceTransactionState.Archived, 10, "ARC-LEAVE-2026-00007", 12), Of(leaveAnswered));
        Assert.Equal((ServiceTransactionState.Archived, 10, "ARC-LEAVE-2026-00007", 12), Of(leaveOther));
        Assert.Equal((ServiceTransactionState.Completed, 10, null, null), Of(leaveWaiting));
        Assert.Equal((ServiceTransactionState.Archived, 10, null, null), Of(leaveByHand));
        Assert.Equal((ServiceTransactionState.InProcess, null, null, null), Of(leaveOpen));
        Assert.Equal((ServiceTransactionState.Archived, 20, null, null), Of(separation));
        Assert.Equal((ServiceTransactionState.Archived, 30, null, null), Of(hireEnded));
        Assert.Equal((ServiceTransactionState.Archived, 40, null, null), Of(hireArchived));
        Assert.Equal((ServiceTransactionState.Completed, null, null, null), Of(hireRunning));

        const string print = """SELECT md5(string_agg(t::text, '' ORDER BY t."Id")) FROM "ServiceTransactions" t""";
        var before = await Pol047Pg.ScalarAsync<string>(admin, print);
        await Pol047Pg.ExecAsync(owner, Step.DataStep);
        Assert.Equal(before, await Pol047Pg.ScalarAsync<string>(admin, print));
        foreach (var table in new[] { "ServiceTransactions", "ServiceTransactionStateHistories" })
            Assert.True(await Pol047Pg.ScalarAsync<bool>(admin, $"SELECT relrowsecurity AND relforcerowsecurity FROM pg_class WHERE oid = '\"{table}\"'::regclass"), table);
    }
}
