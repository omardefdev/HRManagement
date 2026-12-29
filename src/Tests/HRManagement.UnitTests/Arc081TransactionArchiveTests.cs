using System.Security.Claims;
using HR.Contracts.Application.Features.HireCases;
using HR.Contracts.Application.Features.InboundEvents;
using HR.Contracts.Domain.Entities;
using HR.Contracts.Domain.Enums;
using HR.Contracts.Domain.Services;
using HR.Contracts.Infrastructure.Consumers;
using HR.Contracts.Infrastructure.Data;
using HR.Contracts.Infrastructure.Repositories;
using HR.Contracts.Web.Controllers;
using HRManagement.MessageContracts.Events;
using HRManagement.SharedKernel.Archiving;
using HRManagement.TestSupport.Integration;
using MassTransit;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace HRManagement.UnitTests;

/// <summary>
/// PLAN-81 (P-8, G-ARC-01): a hire, a separation, a leave and an advance are «مؤرشف» only when the archive has answered, whichever comes
/// first; nothing else leads them there; and a hire whose saga has ended is over, though it still waits for the archive.
/// </summary>
public sealed class Arc081TransactionArchiveTests : IDisposable
{
    private const string Reference = "ARC-HIRE-2027-00042";
    private static readonly DateTime ArchivedAt = new(2027, 3, 4, 9, 30, 0, DateTimeKind.Utc);
    private static readonly DateTime Ended = new(2027, 3, 4, 9, 0, 0, DateTimeKind.Utc);

    private readonly ContractsDbContext _db = Fun029TestSupport.CreateDb();
    private readonly Guid _employee = Guid.NewGuid();

    public void Dispose() => _db.Dispose();

    private static ConsumeContext<T> Context<T>(T message) where T : class =>
        Mock.Of<ConsumeContext<T>>(c => c.Message == message && c.CancellationToken == CancellationToken.None);

    private Task AnswerAsync(Guid transaction, string? sourceType = null, Guid? source = null, string reference = Reference) =>
        new TransactionArchivedConsumer(_db, NullLogger<TransactionArchivedConsumer>.Instance).Consume(Context(Mock.Of<ITransactionArchived>(m =>
            m.TransactionId == transaction && m.ArchiveRef == reference && m.ArchivedAt == ArchivedAt && m.SourceType == sourceType && m.SourceId == source)));

    private Task EndHireAsync(Guid transaction) =>
        new HireCaseCompletedConsumer(_db).Consume(Context(Mock.Of<IHireCaseCompleted>(m =>
            m.ServiceTransactionId == transaction && m.EmployeeId == _employee && m.CompletedAt == Ended)));

    private async Task<ServiceTransaction> AddAsync(ServiceTransactionType type, ServiceTransactionState state, Guid? separation = null)
    {
        var tx = new ServiceTransaction { EmployeeId = _employee, TransactionType = type, SeparationRecordId = separation };
        ServiceTransactionState[] path =
        [
            ServiceTransactionState.Submitted, ServiceTransactionState.UnderReview, ServiceTransactionState.InProcess, ServiceTransactionState.PendingApproval,
            ServiceTransactionState.Approved, ServiceTransactionState.Executing, ServiceTransactionState.PostProcessing, ServiceTransactionState.Completed
        ];
        foreach (var next in path.TakeWhile(_ => tx.State != state))
            tx.MoveTo(next, null);
        _db.ServiceTransactions.Add(tx);
        if (type == ServiceTransactionType.Appointment)
            _db.HireChecklists.AddRange(HireChecklistDefaults.CreateForTransaction(tx.Id));
        await _db.SaveChangesAsync();
        return tx;
    }

    private Task<HireChecklist> ArchivedStepAsync(Guid transaction) =>
        _db.HireChecklists.SingleAsync(c => c.ServiceTransactionId == transaction && c.Step == HireStep.HireArchived);

    [Fact]
    public async Task A_hire_ends_complete_and_the_archives_answer_archives_it_once()
    {
        // As the publish leaves it: complete, its saga running.
        var tx = await AddAsync(ServiceTransactionType.Appointment, ServiceTransactionState.Completed);
        Assert.Null(tx.CompletedAt);

        await EndHireAsync(tx.Id);
        Assert.Equal((ServiceTransactionState.Completed, Ended, null), (tx.State, tx.CompletedAt!.Value, tx.ArchiveReference));
        Assert.False((await ArchivedStepAsync(tx.Id)).IsCompleted);

        await AnswerAsync(tx.Id);
        Assert.Equal((ServiceTransactionState.Archived, Reference, ArchivedAt), (tx.State, tx.ArchiveReference, tx.ArchivedAt!.Value));
        var step = await ArchivedStepAsync(tx.Id);
        Assert.Equal((true, Reference), (step.IsCompleted, step.EvidenceRef));

        // A second answer, even with another reference, and a second end change nothing.
        var rows = tx.StateHistory.Count;
        await AnswerAsync(tx.Id, reference: "ARC-HIRE-2027-00099");
        await EndHireAsync(tx.Id);
        Assert.Equal((ServiceTransactionState.Archived, Reference, ArchivedAt, Ended, rows),
            (tx.State, tx.ArchiveReference, tx.ArchivedAt!.Value, tx.CompletedAt!.Value, tx.StateHistory.Count));
        Assert.All(tx.StateHistory.Where(h => h.Reason is not null), h => Assert.DoesNotMatch("[A-Za-z]{4,} ", h.Reason!));
    }

    [Theory]
    [InlineData(ServiceTransactionState.Executing)]
    [InlineData(ServiceTransactionState.PostProcessing)]
    public async Task An_answer_before_the_hires_end_is_kept_and_the_end_archives(ServiceTransactionState state)
    {
        var tx = await AddAsync(ServiceTransactionType.Appointment, state);
        await AnswerAsync(tx.Id);
        Assert.Equal((state, Reference), (tx.State, tx.ArchiveReference));

        await EndHireAsync(tx.Id);
        Assert.Equal((ServiceTransactionState.Archived, Ended), (tx.State, tx.CompletedAt!.Value));
    }

    [Fact]
    public async Task A_separations_transaction_is_found_by_its_record()
    {
        var record = Guid.NewGuid();
        var tx = await AddAsync(ServiceTransactionType.Separation, ServiceTransactionState.Completed, record);
        await AddAsync(ServiceTransactionType.Separation, ServiceTransactionState.Completed, Guid.NewGuid());

        await AnswerAsync(Guid.Empty, ArchiveSourceCodes.Separation, record, "ARC-SEP-2027-00001");
        Assert.Equal([tx.Id], await _db.ServiceTransactions.Where(t => t.State == ServiceTransactionState.Archived).Select(t => t.Id).ToListAsync());
    }

    [Fact]
    public async Task An_unknown_transaction_is_done_with_and_an_answer_with_no_reference_is_refused()
    {
        await AnswerAsync(Guid.NewGuid());
        await AnswerAsync(Guid.Empty, ArchiveSourceCodes.Separation, Guid.NewGuid());
        var tx = await AddAsync(ServiceTransactionType.LeaveAdvance, ServiceTransactionState.Completed);
        await Assert.ThrowsAsync<InvalidOperationException>(() => AnswerAsync(tx.Id, reference: " "));
        Assert.Equal(ServiceTransactionState.Completed, tx.State);
    }

    [Theory]
    [InlineData(ServiceTransactionType.Appointment, false)]
    [InlineData(ServiceTransactionType.Separation, false)]
    [InlineData(ServiceTransactionType.LeaveAdvance, false)]
    [InlineData(ServiceTransactionType.Confirmation, true)]
    [InlineData(ServiceTransactionType.JobUpdate, true)]
    public async Task The_diwan_writes_its_note_and_the_button_archives_only_what_nothing_else_does(ServiceTransactionType type, bool byHand)
    {
        var diwan = await AddAsync(type, ServiceTransactionState.Completed);
        await new ProcessTransactionRegisteredInDiwanHandler(new ContractsRepository(_db))
            .Handle(new ProcessTransactionRegisteredInDiwanCommand(diwan.Id, "D-2027-7"), CancellationToken.None);
        Assert.Contains("D-2027-7", diwan.Notes, StringComparison.Ordinal);
        Assert.Equal(byHand ? ServiceTransactionState.Archived : ServiceTransactionState.Completed, diwan.State);

        var tx = await AddAsync(type, ServiceTransactionState.Completed);
        var http = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity([new Claim("sub", Guid.NewGuid().ToString())], "test")) };
        using var controller = new ServiceTransactionsController(new ContractsRepository(_db), new FakeHrCoreLookupClient(), _db)
        {
            ControllerContext = new ControllerContext { HttpContext = http },
            TempData = new TempDataDictionary(http, Mock.Of<ITempDataProvider>())
        };
        Assert.IsType<RedirectToActionResult>(await controller.Advance(tx.Id, ServiceTransactionState.Archived, null));
        Assert.Equal(byHand ? ServiceTransactionState.Archived : ServiceTransactionState.Completed, tx.State);
        Assert.Equal(byHand, controller.TempData["Error"] is null);
        if (type is ServiceTransactionType.Appointment or ServiceTransactionType.LeaveAdvance)
            Assert.Equal(ServiceTransaction.ArchivedByAnswerMessage, controller.TempData["Error"]);
    }

    [Fact]
    public async Task The_step_of_the_archiving_is_not_ticked_by_a_person()
    {
        var tx = await AddAsync(ServiceTransactionType.Appointment, ServiceTransactionState.Executing);
        var (done, error) = await new CompleteHireChecklistStepHandler(new ContractsRepository(_db)).Handle(
            new CompleteHireChecklistStepCommand(tx.Id, HireStep.HireArchived, "ملاحظة", "دليل"), CancellationToken.None);
        Assert.Equal((false, ServiceTransaction.ArchivedByAnswerMessage), (done, error));
        Assert.False((await ArchivedStepAsync(tx.Id)).IsCompleted);
    }

    [Fact]
    public async Task A_finished_hire_is_closed_while_it_waits_and_a_running_one_is_open()
    {
        var repository = new ContractsRepository(_db);
        var tx = await AddAsync(ServiceTransactionType.Appointment, ServiceTransactionState.Completed);
        foreach (var item in await _db.HireChecklists.ToListAsync())
            item.IsCompleted = true;
        await _db.SaveChangesAsync();
        Assert.True(HireWorkflowRules.HasOpenAppointmentTransaction([tx]));
        Assert.False(HireWorkflowRules.IsRejectedOrCancelled(tx));
        Assert.NotNull(await HireCaseSupport.GetOpenAppointmentTransactionAsync(repository, _employee, default));

        await EndHireAsync(tx.Id);
        Assert.Equal(ServiceTransactionState.Completed, tx.State);
        Assert.False(HireWorkflowRules.HasOpenAppointmentTransaction([tx]));
        Assert.True(HireWorkflowRules.IsRejectedOrCancelled(tx));
        Assert.Null(await HireCaseSupport.GetOpenAppointmentTransactionAsync(repository, _employee, default));

        // No second publish starts a second saga for it.
        var publisher = new Mock<HR.Contracts.Application.Abstractions.IEventPublisher>(MockBehavior.Strict);
        var (started, _) = await new PublishHireCaseHandler(repository, publisher.Object).Handle(new PublishHireCaseCommand(tx.Id), CancellationToken.None);
        Assert.False(started);
    }

    [Fact]
    public async Task A_rehire_while_the_first_hire_waits_for_the_archive_is_a_new_episode_and_a_redelivery_is_not()
    {
        await Fun029TestSupport.SeedContractTypeAsync(_db, "PERMANENT");
        var first = Guid.NewGuid();
        await Fun029TestSupport.CreateHandler(_db).Handle(Fun029TestSupport.V4Command(_employee, first), CancellationToken.None);
        var tx = await _db.ServiceTransactions.SingleAsync();
        ServiceTransactionWorkflowHelper.AdvanceToCompleted(tx, null, null);
        await _db.SaveChangesAsync();
        await EndHireAsync(tx.Id);

        await Fun029TestSupport.CreateHandler(_db).Handle(Fun029TestSupport.V4Command(_employee, first), CancellationToken.None);
        Assert.Equal(1, await _db.ServiceTransactions.CountAsync());

        // An older message that names no application: the finished hire is not its.
        await Fun029TestSupport.CreateHandler(_db).Handle(Fun029TestSupport.V4Command(_employee) with { RecruitmentApplicationId = null }, CancellationToken.None);
        Assert.Equal(2, await _db.ServiceTransactions.CountAsync());
    }
}
