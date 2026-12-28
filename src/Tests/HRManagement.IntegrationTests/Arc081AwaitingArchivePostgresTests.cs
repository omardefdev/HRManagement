using System.Collections.Concurrent;
using System.Net;
using System.Text.RegularExpressions;
using HR.Contracts.Application.Abstractions;
using HR.Contracts.Application.Features.SeparationRecords;
using HR.Contracts.Domain.Entities;
using HR.Contracts.Domain.Enums;
using HR.Contracts.Domain.Services;
using HR.Contracts.Infrastructure.Data;
using HR.Contracts.Infrastructure.OrgScope;
using HR.Contracts.Infrastructure.Sagas;
using HR.Contracts.Infrastructure.Services;
using HRManagement.MessageContracts.Commands;
using HRManagement.MessageContracts.Events;
using HRManagement.ServiceDefaults;
using HRManagement.SharedKernel.Archiving;
using HRManagement.SharedKernel.Entities;
using HRManagement.SharedKernel.Enums;
using HRManagement.SharedKernel.Tenancy;
using HRManagement.TestSupport.Archive;
using HRManagement.TestSupport.CodeGeneration;
using HRManagement.TestSupport.Integration;
using MassTransit;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Moq;
using Records.Archive.Domain.Entities;
using Records.Archive.Infrastructure.Consumers;
using Records.Archive.Infrastructure.Data;

namespace HRManagement.IntegrationTests;

/// <summary>
/// PLAN-81 (P-9) on PostgreSQL: «بانتظار الأرشفة» lists the four kinds with a source and no answer, in three views, in the caller's scope; the
/// resend asks for the record behind the transaction, read again at the click; the archive answers every ask and makes one item.
/// </summary>
[Collection("PostgreSql")]
[Trait("Category", "Testcontainers")]
public sealed class Arc081AwaitingArchivePostgresTests(PostgreSqlFixture fixture)
{
    private sealed record Asked(Guid TransactionId, Guid EmployeeId, string SourceType, Guid SourceId, DateTime CompletedAt);

    private sealed class FixedClock(DateTime now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => new(now, TimeSpan.Zero);
    }

    private static (IEventPublisher Publisher, ConcurrentQueue<Asked> Asked) Recorder()
    {
        var asked = new ConcurrentQueue<Asked>();
        var publisher = new Mock<IEventPublisher>();
        publisher.Setup(p => p.PublishArchiveTransactionRequestedAsync(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<Guid>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .Callback<Guid, Guid, string, Guid, DateTime, CancellationToken>((tx, employee, type, source, at, _) => asked.Enqueue(new Asked(tx, employee, type, source, at)))
            .Returns(Task.CompletedTask);
        return (publisher.Object, asked);
    }

    private static ServiceTransaction Completed(ServiceTransactionType type, Guid? employee = null)
    {
        var tx = new ServiceTransaction { EmployeeId = employee ?? Guid.NewGuid(), TransactionType = type };
        ServiceTransactionWorkflowHelper.AdvanceToCompleted(tx, null, null);
        return tx;
    }

    private static HireCaseSagaState Saga(ServiceTransaction tx, string state) => new()
    {
        CorrelationId = Guid.NewGuid(),
        TenantId = Arc081Pg.Agency,
        ServiceTransactionId = tx.Id,
        EmployeeId = tx.EmployeeId,
        CurrentState = state,
        CreatedAt = DateTime.UtcNow,
        UpdatedAt = DateTime.UtcNow
    };

    private static LeaveRequest Leave(ServiceTransaction tx, ApprovalStatus status, ApprovalStatus? before = null) => new()
    {
        EmployeeId = tx.EmployeeId,
        ServiceTransactionId = tx.Id,
        Status = status,
        StatusBeforeSeparation = before,
        StartDate = new DateOnly(2027, 3, 1),
        EndDate = new DateOnly(2027, 3, 1),
        DurationDays = 1
    };

    [SkippableFact]
    public async Task What_waits_is_listed_by_its_source_and_a_resend_asks_for_that_source()
    {
        Skip.IfNot(RealInfra.IsEnabled);
        var (admin, app) = await Arc081Pg.DatabaseAsync<ContractsDbContext>(fixture, "waiting", o => new ContractsDbContext(o));
        using var tenant = TenantIdFlow.Enter(Arc081Pg.Agency);
        await using var db = new ContractsDbContext(Arc081Pg.Options<ContractsDbContext>(app, Arc081Pg.Agency), new Msg040FixedTenant(Arc081Pg.Agency));

        var hire = Completed(ServiceTransactionType.Appointment);
        var hireRunning = Completed(ServiceTransactionType.Appointment);
        var hireSeeded = Completed(ServiceTransactionType.Appointment);
        db.HireCaseSagaStates.AddRange(Saga(hire, "Completed"), Saga(hireRunning, "AwaitingParties"));

        var record = new SeparationRecord { EmployeeId = Guid.NewGuid(), SeparationType = SeparationType.Resignation, EffectiveDate = new DateOnly(2027, 3, 1) };
        SeparationTestJourney.MoveTo(record, SeparationStatus.Completed);
        var separation = Completed(ServiceTransactionType.Separation, record.EmployeeId);
        separation.SeparationRecordId = record.Id;
        db.SeparationRecords.Add(record);

        var leave = Completed(ServiceTransactionType.LeaveAdvance);
        var leaveCancelledLater = Completed(ServiceTransactionType.LeaveAdvance);
        var leaveNeverApproved = Completed(ServiceTransactionType.LeaveAdvance);
        var leavePending = Completed(ServiceTransactionType.LeaveAdvance);
        var advance = Completed(ServiceTransactionType.LeaveAdvance);
        var leaveRow = Leave(leave, ApprovalStatus.Approved);
        db.LeaveRequests.AddRange(leaveRow, Leave(leaveCancelledLater, ApprovalStatus.Cancelled),
            Leave(leaveNeverApproved, ApprovalStatus.Cancelled, before: ApprovalStatus.Pending), Leave(leavePending, ApprovalStatus.Pending));
        var advanceRow = new AdvanceRequest { EmployeeId = advance.EmployeeId, ServiceTransactionId = advance.Id, Amount = 100, Status = ApprovalStatus.Approved };
        db.AdvanceRequests.Add(advanceRow);

        var answered = Completed(ServiceTransactionType.LeaveAdvance);
        answered.KeepArchiveAnswer("ARC-1", DateTime.UtcNow);
        answered.ArchiveWhenAnswered();
        db.LeaveRequests.Add(Leave(answered, ApprovalStatus.Approved));
        // «مؤرشف» from before this release, with its leave and no reference: only its own view shows it.
        var old = Completed(ServiceTransactionType.LeaveAdvance);
        db.LeaveRequests.Add(Leave(old, ApprovalStatus.Approved));
        // A kind that never waits for the archive.
        var other = Completed(ServiceTransactionType.Confirmation);
        db.ServiceTransactions.AddRange(hire, hireRunning, hireSeeded, separation, leave, leaveCancelledLater, leaveNeverApproved, leavePending, advance, answered, old, other);
        await db.SaveChangesAsync();
        await Arc081Pg.PlantAsync(admin, $"""UPDATE "ServiceTransactions" SET "State" = 'Archived' WHERE "Id" = '{old.Id}';""");
        db.ChangeTracker.Clear();

        var (publisher, asked) = Recorder();
        async Task<Dictionary<Guid, string>> ListAsync(ArchiveWaitingView view, DateTime now)
        {
            var waiting = new ArchiveWaitingTransactions(db, publisher, new FixedClock(now));
            return await waiting.Rows(waiting.Query(view)).ToDictionaryAsync(r => r.TransactionId, r => r.SourceType);
        }

        var now = DateTime.UtcNow;
        var expected = new Dictionary<Guid, string>
        {
            [hire.Id] = ArchiveSourceCodes.Hire,
            [separation.Id] = ArchiveSourceCodes.Separation,
            [leave.Id] = ArchiveSourceCodes.LeaveApproval,
            [leaveCancelledLater.Id] = ArchiveSourceCodes.LeaveApproval,
            [advance.Id] = ArchiveSourceCodes.AdvanceApproval
        };
        // A hire's completion is its saga's end, which this one's row does not carry: it waits, and «late» needs a time.
        await Arc081Pg.PlantAsync(admin, $"""UPDATE "ServiceTransactions" SET "CompletedAt" = now() WHERE "Id" = '{hire.Id}';""");
        Assert.Equal(expected.OrderBy(e => e.Key), (await ListAsync(ArchiveWaitingView.All, now)).OrderBy(e => e.Key));
        Assert.Empty(await ListAsync(ArchiveWaitingView.Late, now.AddHours(23)));
        Assert.Equal(expected.OrderBy(e => e.Key), (await ListAsync(ArchiveWaitingView.Late, now.AddHours(25))).OrderBy(e => e.Key));
        Assert.Equal([old.Id], (await ListAsync(ArchiveWaitingView.Old, now)).Keys);
        var service = new ArchiveWaitingTransactions(db, publisher, TimeProvider.System);
        Assert.Equal(new[] { hireSeeded.Id, leaveNeverApproved.Id, leavePending.Id }.Order(), (await service.WithoutSource().Select(t => t.Id).ToListAsync()).Order());

        // The ask names the record behind each transaction; nothing here archives it.
        var person = Guid.NewGuid();
        foreach (var id in new[] { hire.Id, separation.Id, leave.Id, advance.Id, old.Id })
            Assert.Null(await service.ResendAsync(id, person, default));
        Assert.Equal(
            [
                (hire.Id, hire.EmployeeId, ArchiveSourceCodes.Hire, hire.Id),
                (separation.Id, record.EmployeeId, ArchiveSourceCodes.Separation, record.Id),
                (leave.Id, leave.EmployeeId, ArchiveSourceCodes.LeaveApproval, leaveRow.Id),
                (advance.Id, advance.EmployeeId, ArchiveSourceCodes.AdvanceApproval, advanceRow.Id)
            ],
            asked.Take(4).Select(a => (a.TransactionId, a.EmployeeId, a.SourceType, a.SourceId)));
        Assert.All(asked, a => Assert.True(a.CompletedAt > now.AddMinutes(-5)));

        // What is answered, running, sourceless or another kind's is refused at the click, whatever the page showed.
        foreach (var id in new[] { answered.Id, hireRunning.Id, hireSeeded.Id, leaveNeverApproved.Id, leavePending.Id, other.Id, Guid.NewGuid() })
            Assert.Equal(ArchiveWaitingTransactions.NotWaitingMessage, await service.ResendAsync(id, person, default));
        Assert.Equal(5, asked.Count);

        db.ChangeTracker.Clear();
        var after = await db.ServiceTransactions.AsNoTracking().Include(t => t.StateHistory).SingleAsync(t => t.Id == leave.Id);
        Assert.Equal((ServiceTransactionState.Completed, null), (after.State, after.ArchiveReference));
        Assert.Equal(person, Assert.Single(after.StateHistory, h => h.Reason == ArchiveWaitingTransactions.ResentHistoryNote).ChangedBy);

        // Another agency sees none of it.
        using var theirs = TenantIdFlow.Enter(Arc081Pg.OtherAgency);
        await using var foreign = new ContractsDbContext(Arc081Pg.Options<ContractsDbContext>(app, Arc081Pg.OtherAgency), new Msg040FixedTenant(Arc081Pg.OtherAgency));
        Assert.Empty(await new ArchiveWaitingTransactions(foreign, publisher, TimeProvider.System).Query(ArchiveWaitingView.All).ToListAsync());
    }

    [SkippableFact]
    public async Task The_page_and_the_resend_keep_to_the_branch_and_to_who_may_write()
    {
        Skip.IfNot(RealInfra.IsEnabled);
        static async Task<Dictionary<Type, Guid>> SeedAsync(ContractsDbContext db, Guid unit)
        {
            var employee = new EmployeeOrgUnitSnapshot { EmployeeId = Guid.NewGuid(), TenantId = TenantDefaults.DefaultTenantId, PrimaryOrgUnitId = unit };
            db.EmployeeOrgUnitSnapshots.Add(employee);
            var tx = Completed(ServiceTransactionType.LeaveAdvance, employee.EmployeeId);
            tx.TenantId = TenantDefaults.DefaultTenantId;
            var leave = Leave(tx, ApprovalStatus.Approved);
            leave.TenantId = TenantDefaults.DefaultTenantId;
            db.ServiceTransactions.Add(tx);
            db.LeaveRequests.Add(leave);
            // One the page counts and does not list.
            var bare = Completed(ServiceTransactionType.LeaveAdvance, employee.EmployeeId);
            bare.TenantId = TenantDefaults.DefaultTenantId;
            db.ServiceTransactions.Add(bare);
            await db.SaveChangesAsync();
            return new Dictionary<Type, Guid> { [typeof(ServiceTransaction)] = tx.Id };
        }

        var (publisher, asked) = Recorder();
        await using var host = await Iam052PgServiceHost<HR.Contracts.Web.Controllers.HireWizardController, ContractsDbContext>.StartAsync(
            fixture, "ContractsDb", ContractsOrgScopeKeys.Registry,
            $"{HrManagementRoles.BranchManager},{HrManagementRoles.HrContracts}", HrManagementRoles.HrContracts,
            "/LeaveRequests/Create", SeedAsync,
            services =>
            {
                services.RemoveAll<IEventPublisher>();
                services.AddSingleton(publisher);
            },
            new Dictionary<string, string?> { ["Seed:Profile"] = "None" });
        var (own, foreign) = host.Records[typeof(ServiceTransaction)];
        const string all = "/ServiceTransactions/AwaitingArchive?view=All";

        static async Task<(string Html, string? Token)> GetAsync(HttpClient client, string page)
        {
            using var response = await client.GetAsync(page);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            var html = await response.Content.ReadAsStringAsync();
            var match = Regex.Match(html, "<input[^>]*name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"");
            return (WebUtility.HtmlDecode(html), match.Success ? WebUtility.HtmlDecode(match.Groups[1].Value) : null);
        }

        static Task<HttpResponseMessage> PostAsync(HttpClient client, Guid id, string token) =>
            client.PostAsync($"/ServiceTransactions/ResendToArchive/{id}", new FormUrlEncodedContent([new("__RequestVerificationToken", token), new("view", "All")]));

        using (var central = host.Central())
        {
            var (html, _) = await GetAsync(central, all);
            Assert.Contains($"data-transaction=\"{own}\"", html);
            Assert.Contains($"data-transaction=\"{foreign}\"", html);
            Assert.Contains("data-without-source=\"2\"", html);
            Assert.Contains("بانتظار الأرشفة", html);
            // Nothing is a day late yet, and that is what the page opens on.
            Assert.DoesNotContain("data-transaction=", (await GetAsync(central, "/ServiceTransactions/AwaitingArchive")).Html);
        }

        using (var restricted = host.Restricted())
        {
            var (html, token) = await GetAsync(restricted, all);
            Assert.Contains($"data-transaction=\"{own}\"", html);
            Assert.DoesNotContain(foreign.ToString(), html);
            Assert.Contains("data-without-source=\"1\"", html);

            using (var refused = await PostAsync(restricted, foreign, token!))
                Assert.Equal(HttpStatusCode.Forbidden, refused.StatusCode);
            Assert.Empty(asked);
            using (var sent = await PostAsync(restricted, own, token!))
                Assert.True((int)sent.StatusCode is >= 300 and < 400 or 200, $"{(int)sent.StatusCode}");
            Assert.Equal(own, Assert.Single(asked).TransactionId);
        }

        // A management approver reads the module and is offered no button; his own request is refused by the action's policy.
        using (var approver = host.WithRoles(HrManagementRoles.HrManagementApprover, HrManagementRoles.HrManagementApprover).Central())
        {
            var (html, _) = await GetAsync(approver, all);
            Assert.Contains($"data-transaction=\"{own}\"", html);
            Assert.DoesNotContain("إعادة الإرسال إلى الأرشيف", html);
            var (_, token) = await GetAsync(approver, "/LeaveRequests/Create");
            using var refused = await PostAsync(approver, own, token!);
            Assert.Equal(HttpStatusCode.Forbidden, refused.StatusCode);
        }

        Assert.Single(asked);
    }

    [SkippableFact]
    public async Task The_archive_answers_every_ask_makes_one_item_and_takes_an_older_separations()
    {
        Skip.IfNot(RealInfra.IsEnabled);
        var (_, app) = await Arc081Pg.DatabaseAsync<ArchiveDbContext>(fixture, "ask", o => new ArchiveDbContext(o));
        var at = new DateTime(2027, 3, 4, 9, 0, 0, DateTimeKind.Utc);
        var answers = new ConcurrentQueue<(string Reference, Guid Transaction)>();
        var issued = 0;
        var codes = new FakeCodeGenerationClient
        {
            GenerateHandler = _ => new HRManagement.SharedKernel.CodeGeneration.CodeGenerationResult { Code = $"ARC-ASK-{Interlocked.Increment(ref issued)}" }
        };

        async Task AskAsync(string type, Guid source, Guid employee, Guid transaction)
        {
            using var tenant = TenantIdFlow.Enter(Arc081Pg.Agency);
            await using var db = Arc081Pg.Archive(app);
            await using var dbTransaction = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.ReadCommitted);
            var context = new Mock<ConsumeContext<IArchiveTransactionRequested>>();
            context.SetupGet(c => c.Message).Returns(Mock.Of<IArchiveTransactionRequested>(m => m.TransactionId == transaction && m.EmployeeId == employee
                && m.SourceType == type && m.SourceId == source && m.CompletedAt == at && m.SchemaVersion == 1));
            context.Setup(c => c.Publish<ITransactionArchived>(It.IsAny<object>(), It.IsAny<CancellationToken>()))
                .Callback<object, CancellationToken>((v, _) => answers.Enqueue((
                    (string)v.GetType().GetProperty("ArchiveRef")!.GetValue(v)!, (Guid)v.GetType().GetProperty("TransactionId")!.GetValue(v)!)))
                .Returns(Task.CompletedTask);
            await new ArchiveTransactionRequestedConsumer(ArchiveTestServices.Ingestion(db, codes)).Consume(context.Object);
            await dbTransaction.CommitAsync();
        }

        var (leave, person, tx) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        await AskAsync(ArchiveSourceCodes.LeaveApproval, leave, person, tx);
        await AskAsync(ArchiveSourceCodes.LeaveApproval, leave, person, tx);
        Assert.Equal([("ARC-ASK-1", tx), ("ARC-ASK-1", tx)], answers.ToArray());

        // An item the archive made before it kept the separation's id: taken, not made again.
        Guid older;
        var leaver = Guid.NewGuid();
        using (TenantIdFlow.Enter(Arc081Pg.Agency))
        {
            await using var db = Arc081Pg.Archive(app);
            var item = new ArchiveItem
            {
                Title = "إنهاء خدمة",
                ReferenceNumber = "ARC-OLD",
                SourceType = ArchiveSourceCodes.Separation,
                EmployeeId = leaver,
                ClassificationId = (await db.ArchiveItems.AsNoTracking().FirstAsync()).ClassificationId,
                CreatedAt = at.AddHours(2)
            };
            db.ArchiveItems.Add(item);
            await db.SaveChangesAsync();
            older = item.Id;
        }

        var record = Guid.NewGuid();
        await AskAsync(ArchiveSourceCodes.Separation, record, leaver, Guid.NewGuid());
        Assert.Equal("ARC-OLD", answers.Last().Reference);
        await using (var check = Arc081Pg.Archive(app))
        {
            Assert.Equal(2, await check.ArchiveItems.CountAsync());
            Assert.Equal(record, (await check.ArchiveItems.AsNoTracking().SingleAsync(i => i.Id == older)).SourceId);
        }

        // Only the four kinds wait for an answer.
        await Assert.ThrowsAsync<InvalidOperationException>(() => AskAsync("complaint", Guid.NewGuid(), person, tx));
        Assert.Equal(3, answers.Count);
    }
}
