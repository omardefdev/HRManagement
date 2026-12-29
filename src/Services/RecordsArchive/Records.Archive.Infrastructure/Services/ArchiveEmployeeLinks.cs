using Microsoft.EntityFrameworkCore;
using Records.Archive.Domain.Entities;
using Records.Archive.Domain.Enums;
using Records.Archive.Domain.Services;
using Records.Archive.Infrastructure.Data;

namespace Records.Archive.Infrastructure.Services;

/// <summary>
/// PLAN-81 (P-13, D-81-3): an item with no employee is tied to its employee by two people — one asks, with a reason, and another decides. No
/// title is read to guess who it is, an item that has an employee is not touched, and the decision writes both people in the custody record.
/// </summary>
public sealed class ArchiveEmployeeLinks(ArchiveDbContext db, ArchiveEmployeeUnits employeeUnits)
{
    public const string ReasonRequiredMessage = "سبب الربط مطلوب.";
    public const string HasEmployeeMessage = "العنصر مرتبط بموظف، ولا يُعاد ربطه من هنا.";
    public const string AlreadyAskedMessage = "لهذا العنصر طلب ربط قائم بانتظار القرار.";
    public const string NoRequestMessage = "لا يوجد طلب قائم: سبق أن بُتّ فيه.";
    public const string OwnRequestMessage = "يبتّ في الطلب شخص آخر غير مقدّمه.";
    public const string NoteRequiredMessage = "اكتب سبب الرفض.";
    public const string NobodyMessage = "تعذّرت معرفة المستخدم؛ سجّل الدخول من جديد.";

    /// <summary>
    /// «تحتاج ربطاً يدوياً»: the items with no employee whose kind of source has one, and those of no known source in a place an event's items
    /// are kept (an old title in an unknown form). A complaint's item is neither: its event names no employee.
    /// </summary>
    public static IQueryable<ArchiveItem> NeedingLink(IQueryable<ArchiveItem> items)
    {
        var types = ArchiveSourceTypes.All.Where(t => t.BelongsToEmployee).Select(t => t.Code).ToArray();
        var places = ArchiveSourceTypes.All.Select(t => t.StorageLocation).ToArray();
        return items.Where(i => i.EmployeeId == null
            && ((i.SourceType != null && types.Contains(i.SourceType)) || (i.SourceType == null && i.StorageLocation != null && places.Contains(i.StorageLocation))));
    }

    public async Task<ArchiveFormRefusal?> RequestAsync(Guid itemId, Guid employeeId, string? reason, Guid? actor, CancellationToken ct)
    {
        if (actor is not { } requester)
            return new ArchiveFormRefusal(string.Empty, NobodyMessage);
        if (string.IsNullOrWhiteSpace(reason))
            return new ArchiveFormRefusal(nameof(ArchiveEmployeeLinkRequest.Reason), ReasonRequiredMessage);
        if (!await db.ArchiveItems.AnyAsync(i => i.Id == itemId && i.EmployeeId == null, ct))
            return new ArchiveFormRefusal(string.Empty, HasEmployeeMessage);
        if (await db.ArchiveEmployeeLinkRequests.AnyAsync(r => r.ArchiveItemId == itemId && r.Status == ArchiveEmployeeLinkStatus.Pending, ct))
            return new ArchiveFormRefusal(string.Empty, AlreadyAskedMessage);
        if (await UnitAsync(employeeId, ct) is { Refusal: { } unknown })
            return new ArchiveFormRefusal(nameof(ArchiveEmployeeLinkRequest.EmployeeId), unknown);

        db.ArchiveEmployeeLinkRequests.Add(new ArchiveEmployeeLinkRequest
        {
            ArchiveItemId = itemId,
            EmployeeId = employeeId,
            Reason = reason.Trim(),
            RequestedBy = requester,
            RequestedAt = DateTime.UtcNow
        });
        try
        {
            await db.SaveChangesAsync(ct);
            return null;
        }
        catch (DbUpdateException ex) when (ArchiveUniqueViolations.IsViolationOf(ex, ArchiveDbContext.OneOpenLinkRequestIndex))
        {
            // Two people asked at once: the index let one through.
            db.ChangeTracker.Clear();
            return new ArchiveFormRefusal(string.Empty, AlreadyAskedMessage);
        }
    }

    /// <summary>
    /// Another person's decision; the text that refuses it, or null. The item's row is held while it is made, so two decisions, or a decision
    /// and an event that names the employee, follow one another.
    /// </summary>
    public async Task<string?> DecideAsync(Guid requestId, bool approve, string? note, Guid? actor, CancellationToken ct)
    {
        if (actor is not { } decider)
            return NobodyMessage;
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var itemId = await db.ArchiveEmployeeLinkRequests.Where(r => r.Id == requestId).Select(r => r.ArchiveItemId).SingleAsync(ct);
        await db.Database.ExecuteSqlInterpolatedAsync($"""SELECT 1 FROM "ArchiveItems" WHERE "Id" = {itemId} FOR UPDATE""", ct);
        var request = await db.ArchiveEmployeeLinkRequests.Include(r => r.ArchiveItem).SingleAsync(r => r.Id == requestId, ct);
        var item = request.ArchiveItem!;
        if (request.Status != ArchiveEmployeeLinkStatus.Pending)
            return NoRequestMessage;
        if (request.RequestedBy == decider)
            return OwnRequestMessage;
        if (!approve && string.IsNullOrWhiteSpace(note))
            return NoteRequiredMessage;

        if (approve)
        {
            if (item.EmployeeId is not null)
                return HasEmployeeMessage;
            var (unit, refusal) = await UnitAsync(request.EmployeeId, ct);
            if (refusal is not null)
                return refusal;
            item.EmployeeId = request.EmployeeId;
            item.OrgUnitId = unit;
            db.CustodyEvents.Add(ArchiveEvidenceRules.CreateCustody(
                item.Id, ArchiveCustodyActions.EmployeeLinked, ArchiveCustodyActions.RequestedBy(request.RequestedBy), decider));
        }

        request.Status = approve ? ArchiveEmployeeLinkStatus.Approved : ArchiveEmployeeLinkStatus.Rejected;
        request.DecidedBy = decider;
        request.DecidedAt = DateTime.UtcNow;
        request.DecisionNote = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return null;
    }

    private async Task<(Guid? Unit, string? Refusal)> UnitAsync(Guid employeeId, CancellationToken ct)
    {
        try
        {
            var known = await employeeUnits.ResolveAsync(employeeId, ct);
            return known.IsKnown ? (known.OrgUnitId, null) : (null, ArchiveManualItems.EmployeeUnknownMessage);
        }
        catch (ArchiveEmployeeUnitUnavailableException)
        {
            return (null, ArchiveManualItems.EmployeeUnavailableMessage);
        }
    }
}
