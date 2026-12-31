using MassTransit;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using IDCard.Domain.Entities;
using IDCard.Domain.Enums;
using IDCard.Infrastructure.Data;
using IDCard.Infrastructure.Services;
using HRManagement.MessageContracts.Events;

namespace IDCard.Infrastructure.Consumers;

public class EmployeeCreatedConsumer : IConsumer<IEmployeeCreated>
{
    private readonly IDCardDbContext _db;
    private readonly ILogger<EmployeeCreatedConsumer> _logger;

    public EmployeeCreatedConsumer(IDCardDbContext db, ILogger<EmployeeCreatedConsumer> logger)
    {
        _db = db;
        _logger = logger;
    }

    public async Task Consume(ConsumeContext<IEmployeeCreated> context)
    {
        var m = context.Message;
        // PLAN-82 (P-6): an imported employee has the card he works with; a new one is asked for by hand when he needs it.
        if (m.ImportId is not null)
            return;

        _logger.LogInformation("IDCard: EmployeeCreated EmployeeId={EmployeeId}", m.EmployeeId);

        // PLAN-46: a draft, a submitted or an approved request is still open; the hire adds none beside it. The request stays a draft
        // (IdCard:Approval:AutoSubmitOnHire=false): nobody vouches for a request the bus made.
        var exists = await _db.CardRequests.AnyAsync(r =>
            r.EmployeeId == m.EmployeeId
            && !r.IsCancelled
            && (r.Status == CardRequestStatus.Pending || r.Status == CardRequestStatus.PendingApproval || r.Status == CardRequestStatus.Approved));
        if (exists) return;

        // PLAN-77 (P-4): the draft gets its checklist rows, exactly as a manual draft gets them.
        await CardRequestDrafts.AddDraftAsync(_db, new CardRequest
        {
            EmployeeId = m.EmployeeId,
            RequestDate = DateOnly.FromDateTime(DateTime.UtcNow),
            Purpose = CardRequestPurpose.New,
            Status = CardRequestStatus.Pending
        }, context.CancellationToken);
    }
}
