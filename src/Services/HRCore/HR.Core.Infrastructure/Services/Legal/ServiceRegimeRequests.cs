using HR.Core.Domain.Entities;
using HR.Core.Domain.Services;
using HR.Core.Infrastructure.Data;
using HRManagement.ServiceDefaults.Localization;
using HRManagement.MessageContracts.Events;
using HRManagement.ServiceDefaults;
using HRManagement.ServiceDefaults.Messaging;
using HRManagement.SharedKernel.Legal;
using MassTransit;
using Microsoft.EntityFrameworkCore;

namespace HR.Core.Infrastructure.Services.Legal;

/// <summary>What one person proposes for one employee, or for several who have no regime.</summary>
public sealed record RegimeProposal(string? ToRegimeId, string? ConditionCode, string? DecisionReference, DateOnly? EffectiveFrom, string? Reason);

/// <summary>
/// PLAN-82 (P-10, D-82-3): an employee's service regime is proposed by one person and decided by another. The approval writes the history and the
/// record, resolves the open «unclassified» exception and tells Payroll, all or nothing; until then nothing that reads the exception changes.
/// </summary>
public sealed class ServiceRegimeRequests(
    HRCoreDbContext db, ServiceRegimeTransitionService transitions, ServiceRegimeValidator regimes, IPublishEndpoint publish)
{
    public const int MaxEmployees = 100;

    public const string NobodyMessage = "تعذّرت معرفة المستخدم؛ سجّل الدخول من جديد.";
    public const string NoEmployeeMessage = "اختر موظفاً واحداً على الأقل.";
    public const string RegimeRequiredMessage = "اختر نظام الخدمة.";
    public const string ReasonRequiredMessage = "السبب مطلوب.";
    public const string ConditionRequiredMessage = "شرط الانتقال غير مقبول بين هذين النظامين.";
    public const string DateRequiredMessage = "تاريخ نفاذ تغيير النظام مطلوب.";
    public const string FutureDateMessage = "تاريخ النفاذ في المستقبل: يُقترح التغيير يوم نفاذه.";
    public const string BeforeRecordMessage = "تاريخ النفاذ أقدم من بداية السجل الوظيفي المفتوح.";
    public const string AlreadyAskedMessage = "له طلب قائم بانتظار القرار.";
    public const string NoRequestMessage = "لا يوجد طلب قائم: سبق أن بُتّ فيه.";
    public const string OwnRequestMessage = "يبتّ في الطلب شخص آخر غير مقدّمه.";
    public const string NoteRequiredMessage = "اكتب سبب الإعادة.";
    public const string RecordChangedMessage = "تغيّر السجل الوظيفي للموظف منذ الاقتراح: أعِد الطلب ليُقترح من جديد.";

    /// <summary>
    /// The record a decision is about: the employee's open one, and among several the one without a regime, because that one stops the payroll.
    /// </summary>
    public static EmploymentRecord? OpenRecord(IEnumerable<EmploymentRecord> records) =>
        records.Where(r => r.EndDate is null).OrderBy(r => r.LegalRegimeId is not null).ThenByDescending(r => r.StartDate).FirstOrDefault();

    /// <summary>Asks for the regime of these employees, with one reference; the text that refuses, or null. One refused employee refuses them all.</summary>
    public async Task<string?> ProposeAsync(IReadOnlyCollection<Guid> employeeIds, RegimeProposal proposal, Guid? actor, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(proposal);
        if (actor is not { } requester)
            return NobodyMessage;
        if (employeeIds.Count is 0 or > MaxEmployees)
            return NoEmployeeMessage;
        if (string.IsNullOrWhiteSpace(proposal.ToRegimeId))
            return RegimeRequiredMessage;
        if (string.IsNullOrWhiteSpace(proposal.DecisionReference))
            return ServiceRegimeTransitionRules.DecisionRefRequiredMessage;
        if (string.IsNullOrWhiteSpace(proposal.Reason))
            return ReasonRequiredMessage;
        if (await regimes.ValidateAssignableAsync(proposal.ToRegimeId, ct) is { } notAssignable)
            return notAssignable;

        var employees = await db.Employees.AsNoTracking().Where(e => employeeIds.Contains(e.Id))
            .Select(e => new { e.Id, e.FullName, Records = e.EmploymentRecords.Where(r => r.EndDate == null).ToList() }).ToListAsync(ct);
        var asked = await db.EmployeeRegimeClassificationRequests
            .Where(r => employeeIds.Contains(r.EmployeeId) && r.Status == RegimeRequestStatus.Pending).Select(r => r.EmployeeId).ToListAsync(ct);
        var now = DateTime.UtcNow;
        foreach (var employee in employees)
        {
            var record = OpenRecord(employee.Records);
            if ((asked.Contains(employee.Id) ? AlreadyAskedMessage : Refusal(record, proposal)) is { } refusal)
                return $"{employee.FullName}: {refusal}";
            db.EmployeeRegimeClassificationRequests.Add(new EmployeeRegimeClassificationRequest
            {
                EmployeeId = employee.Id,
                EmploymentRecordId = record!.Id,
                FromRegimeId = record.LegalRegimeId,
                ToRegimeId = proposal.ToRegimeId,
                ConditionCode = record.LegalRegimeId is null ? null : proposal.ConditionCode,
                DecisionReference = proposal.DecisionReference.Trim(),
                EffectiveFrom = proposal.EffectiveFrom,
                Reason = proposal.Reason.Trim(),
                RequestedBy = requester,
                RequestedAt = now
            });
        }

        try
        {
            await db.SaveChangesAsync(ct);
            return null;
        }
        catch (DbUpdateException ex) when (ConcurrencyExtensions.IsUniqueViolation(ex))
        {
            // Two people asked at once: the index let one through.
            db.ChangeTracker.Clear();
            return $"أحد الموظفين المختارين {AlreadyAskedMessage}";
        }
    }

    /// <summary>
    /// Another person's decision; the text that refuses it, or null. The request's row is held while it is made, so two decisions follow one another.
    /// </summary>
    public Task<string?> DecideAsync(Guid requestId, bool approve, string? note, Guid? actor, CancellationToken ct) =>
        OutboxUnitOfWork.ExecuteAsync(db, async token =>
        {
            if (actor is not { } decider)
                return NobodyMessage;
            if (db.Database.IsRelational())
                await db.Database.ExecuteSqlInterpolatedAsync(
                    $"""SELECT 1 FROM "EmployeeRegimeClassificationRequests" WHERE "Id" = {requestId} FOR UPDATE""", token);
            var request = await db.EmployeeRegimeClassificationRequests.FirstOrDefaultAsync(r => r.Id == requestId, token);
            if (request is not { Status: RegimeRequestStatus.Pending })
                return NoRequestMessage;
            if (request.RequestedBy == decider)
                return OwnRequestMessage;
            if (!approve && string.IsNullOrWhiteSpace(note))
                return NoteRequiredMessage;
            if (approve && await ApplyRequestAsync(request, decider, token) is { } refusal)
                return refusal;

            request.Status = approve ? RegimeRequestStatus.Approved : RegimeRequestStatus.Returned;
            request.DecidedBy = decider;
            request.DecidedAt = DateTime.UtcNow;
            request.DecisionNote = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
            return null;
        }, ct);

    [StagesOutboxMessages]
    private async Task<string?> ApplyRequestAsync(EmployeeRegimeClassificationRequest request, Guid decider, CancellationToken ct)
    {
        var records = await db.EmploymentRecords.Where(r => r.EmployeeId == request.EmployeeId && r.EndDate == null).ToListAsync(ct);
        var record = records.FirstOrDefault(r => r.Id == request.EmploymentRecordId);
        if (record is null || record.LegalRegimeId != request.FromRegimeId)
            return RecordChangedMessage;

        var from = request.EffectiveFrom ?? DateOnly.FromDateTime(record.StartDate);
        if (await transitions.ApplyTransitionAsync(
                request.EmployeeId, request.ToRegimeId, request.DecisionReference, request.ConditionCode,
                from.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc), decider, record.Id, ct: ct) is { } refusal)
            return refusal;

        // Another open record without a regime still stops the payroll: the exception stays open, and now stands for that one.
        var stillWithout = OpenRecord(records) is { LegalRegimeId: null } other ? other : null;
        var exceptions = await db.ServiceRegimeExceptions
            .Where(e => e.EmployeeId == request.EmployeeId && e.ExceptionType == ServiceRegimeExceptionType.UnclassifiedRegime
                && e.Status == ServiceRegimeExceptionStatus.Open).ToListAsync(ct);
        foreach (var exception in exceptions)
        {
            if (stillWithout is not null)
            {
                exception.EmploymentRecordId = stillWithout.Id;
                continue;
            }

            exception.Status = ServiceRegimeExceptionStatus.Resolved;
            exception.ResolvedRegimeId = request.ToRegimeId;
            exception.Resolution = $"تصنيف بقرار {request.DecisionReference}";
            exception.ResolvedBy = decider;
            exception.ResolvedAt = DateTime.UtcNow;
        }

        await publish.Publish<IEmployeeServiceRegimeSet>(new
        {
            request.EmployeeId,
            LegalRegimeId = request.ToRegimeId,
            PayrollRegimeCode = ServiceRegimeToPayrollMapper.MapToPayrollCode(request.ToRegimeId),
            EffectiveFrom = from,
            request.DecisionReference,
            TenantId = (Guid?)request.TenantId,
            SchemaVersion = 1
        }, ct);
        return null;
    }

    private static string? Refusal(EmploymentRecord? record, RegimeProposal proposal)
    {
        if (record is null)
            return ServiceRegimeTransitionRules.EmploymentRecordRequiredMessage;
        if (string.Equals(record.LegalRegimeId, proposal.ToRegimeId, StringComparison.OrdinalIgnoreCase))
            return ServiceRegimeTransitionRules.SameRegimeMessage;
        if (record.LegalRegimeId is not null)
        {
            if (!ServiceRegimeTransitionRules.IsAllowed(record.LegalRegimeId, proposal.ToRegimeId!, conditionCode: null))
                return ServiceRegimeTransitionRules.TransitionNotAllowedMessage;
            if (string.IsNullOrWhiteSpace(proposal.ConditionCode)
                || !ServiceRegimeTransitionRules.IsAllowed(record.LegalRegimeId, proposal.ToRegimeId!, proposal.ConditionCode))
                return ConditionRequiredMessage;
            if (proposal.EffectiveFrom is null)
                return DateRequiredMessage;
        }

        if (proposal.EffectiveFrom > DateOnly.FromDateTime(HrLocalTime.ToLocal(DateTime.UtcNow, HrLocalTime.Zone)))
            return FutureDateMessage;
        return proposal.EffectiveFrom < DateOnly.FromDateTime(record.StartDate) ? BeforeRecordMessage : null;
    }
}
