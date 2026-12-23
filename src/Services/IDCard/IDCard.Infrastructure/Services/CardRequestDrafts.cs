using IDCard.Domain.Entities;
using IDCard.Domain.Enums;
using IDCard.Domain.Services;
using IDCard.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace IDCard.Infrastructure.Services;

/// <summary>
/// PLAN-77 (P-4): a card request's draft and its checklist, the same for a person's draft, a replacement (<c>Renew</c>) and the draft the bus
/// opens for a new employee (<c>EmployeeCreatedConsumer</c>). A draft made before this plan has no rows: they are made when it is next
/// submitted or processed (<see cref="EnsureChecklistAsync"/>).
/// </summary>
public static class CardRequestDrafts
{
    /// <summary>A draft, its six checklist rows and the first step marked, in one save.</summary>
    public static async Task AddDraftAsync(IDCardDbContext db, CardRequest request, CancellationToken ct)
    {
        db.CardRequests.Add(request);
        await EnsureChecklistAsync(db, request.Id, ct);
        await db.SaveChangesAsync(ct);
    }

    /// <summary>The request's checklist rows, the missing ones added (not saved) and the first step marked. Answers every row.</summary>
    public static async Task<IReadOnlyList<CardChecklist>> EnsureChecklistAsync(IDCardDbContext db, Guid requestId, CancellationToken ct)
    {
        // The rows this context already tracks (added and not yet saved in the same unit) and the stored ones, each once.
        var rows = db.CardChecklists.Local.Where(c => c.CorrelationId == requestId).ToList();
        foreach (var stored in await db.CardChecklists.Where(c => c.CorrelationId == requestId).ToListAsync(ct))
            if (!rows.Contains(stored))
                rows.Add(stored);
        foreach (var step in CardChecklistDefaults.CreateFor(requestId).Where(s => rows.All(r => r.Step != s.Step)).ToList())
        {
            db.CardChecklists.Add(step);
            rows.Add(step);
        }

        var requested = rows.First(r => r.Step == CardChecklistStep.Requested);
        if (!requested.IsCompleted)
            CardChecklistDefaults.Mark(requested, null, $"request:{requestId:D}");
        return rows;
    }

    /// <summary>Marks a step of the card's request once, with what proves it; a step already complete keeps its first proof.</summary>
    public static async Task MarkStepAsync(IDCardDbContext db, Guid requestId, CardChecklistStep step, Guid? by, string evidence, CancellationToken ct)
    {
        var rows = await EnsureChecklistAsync(db, requestId, ct);
        var row = rows.First(r => r.Step == step);
        if (!row.IsCompleted)
            CardChecklistDefaults.Mark(row, by, evidence);
    }

    /// <summary>The request a card was issued from (its checklist's correlation), or null for a seeded or imported card.</summary>
    public static Task<Guid?> RequestOfCardAsync(IDCardDbContext db, Guid cardId, CancellationToken ct) =>
        db.CardRequests.AsNoTracking().Where(r => r.IssuedCardId == cardId).Select(r => (Guid?)r.Id).FirstOrDefaultAsync(ct);
}
