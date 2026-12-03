using HR.Contracts.Application.Abstractions;
using HR.Contracts.Application.Services;
using HR.Contracts.Domain.Entities;
using HR.Contracts.Domain.Enums;
using HR.Contracts.Domain.Services;
using HRManagement.ServiceDefaults.CodeGeneration;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace HR.Contracts.Application.Features.SeparationRecords;

/// <summary>What a creation asks for, whichever entry it comes from.</summary>
public sealed record SeparationRecordDraft(
    Guid EmployeeId,
    Guid? ContractId,
    SeparationType SeparationType,
    DateOnly EffectiveDate,
    string? Reason,
    string? Documents,
    string TransactionNote)
{
    /// <summary>PLAN-61: an inbound source (a disciplinary action, a committee report, a case); <c>Manual</c> for a person's form.</summary>
    public SeparationRecordSource Source { get; init; } = SeparationRecordSource.Manual;

    /// <summary>PLAN-61: the evidence and the notice exception a form gave.</summary>
    public SeparationEvidence Evidence { get; init; } = SeparationEvidence.None;

    public Guid? EvidenceFileId { get; init; }
}

/// <summary>PLAN-61 (§3-§5): where a record comes from. An inbound Draft's source reference is its evidence.</summary>
public sealed record SeparationRecordSource(SeparationSourceKind Kind, Guid? EntityId, string? Reference)
{
    public static SeparationRecordSource Manual { get; } = new(SeparationSourceKind.Manual, null, null);

    public bool IsInbound => Kind != SeparationSourceKind.Manual;
}

public sealed record SeparationRecordCreateResult(
    bool Success, string? Error, SeparationRecord? Record, SeparationRefusalKind Kind = SeparationRefusalKind.None);

/// <summary>What the employee and contract checks found: the contract the record takes (chosen for the employee when he has one).</summary>
public sealed record SeparationSubjectCheck(
    bool Success, string? Error, Guid? ContractId, SeparationRefusalKind Kind = SeparationRefusalKind.None);

/// <summary>
/// PLAN-60 (§6, G-SEP-11): the one creation path of a separation record — the wizard's <c>Step1</c>, the form's <c>Create</c> and the
/// inbound requests (<c>ProcessSeparationRequestHandler</c>). It checks the employee (he exists and his service has not ended, read with
/// the legal hold in one call to HR.Core, fail-closed), that he has no other open record, and that the contract is his; PLAN-61 (§1): then
/// the type against the catalog of his service regime (an inbound Draft: the type and its legal status; HR meets the notice at the
/// submission). A refusal creates no record and no transaction. Then it saves the record, its clearance items and its transaction, already
/// linked, in one save.
/// </summary>
public sealed class SeparationRecordFactory(
    IContractsRepository repository,
    ICodeGenerationClient codeClient,
    IEmployeeLifecycleGate lifecycleGate,
    SeparationTypeCatalog catalog,
    SeparationClock clock,
    IOptions<SeparationOptions> options)
{
    public const string OpenRecordMessage = "يوجد سجل فصل مفتوح لهذا الموظف";
    public const string EmployeeRequiredMessage = "الموظف مطلوب.";
    public const string ContractNotEmployeesMessage = "العقد المختار ليس عقداً نشطاً أو معلّقاً لهذا الموظف.";
    public const string ContractChoiceRequiredMessage = "للموظف أكثر من عقد نشط أو معلّق — اختر العقد الذي ينتهي بالفصل.";

    /// <summary>
    /// The employee and contract checks of a creation and of a submission (P-7 checks them again). <paramref name="exceptRecordId"/> is the
    /// record being submitted: it does not count as «another» open record.
    /// </summary>
    public async Task<SeparationSubjectCheck> CheckSubjectAsync(
        Guid employeeId, Guid? contractId, Guid? exceptRecordId, CancellationToken ct)
    {
        if (employeeId == Guid.Empty)
            return new(false, EmployeeRequiredMessage, null, SeparationRefusalKind.EmployeeMissing);

        // PLAN-42's gate, one call: the employee exists, is not under a legal hold, and his service has not ended (D-S2S-4: no answer refuses).
        var gate = await lifecycleGate.AssertCanStartSeparationAsync(employeeId, ct);
        if (!gate.Allowed)
            return new(false, gate.Error, null, gate.Kind == SeparationRefusalKind.None ? SeparationRefusalKind.Unverified : gate.Kind);

        var open = SeparationWorkflowRules.OpenStatuses.ToList();
        if (await repository.SeparationRecords.AnyAsync(
                r => r.EmployeeId == employeeId && open.Contains(r.Status) && (exceptRecordId == null || r.Id != exceptRecordId), ct))
            return new(false, OpenRecordMessage, null, SeparationRefusalKind.OpenRecord);

        var (contractOk, contractError, chosen) = await ResolveContractAsync(employeeId, contractId, ct);
        return new(contractOk, contractError, chosen,
            contractOk ? SeparationRefusalKind.None
            : contractError == ContractChoiceRequiredMessage ? SeparationRefusalKind.ContractChoiceRequired
            : SeparationRefusalKind.ContractNotEmployees);
    }

    /// <summary>
    /// The contract must be the same employee's, <c>Active</c> or <c>Pending</c>. With one such contract and none chosen, it is chosen for
    /// him; with several, the choice is required; with none, the record has no contract.
    /// </summary>
    public async Task<(bool Success, string? Error, Guid? ContractId)> ResolveContractAsync(
        Guid employeeId, Guid? contractId, CancellationToken ct)
    {
        var candidates = await repository.Contracts.AsNoTracking()
            .Where(c => c.EmployeeId == employeeId && (c.Status == ContractStatus.Active || c.Status == ContractStatus.Pending))
            .Select(c => c.Id)
            .ToListAsync(ct);

        if (contractId is Guid chosen)
            return candidates.Contains(chosen) ? (true, null, chosen) : (false, ContractNotEmployeesMessage, null);

        return candidates.Count switch
        {
            0 => (true, null, null),
            1 => (true, null, candidates[0]),
            _ => (false, ContractChoiceRequiredMessage, null)
        };
    }

    public async Task<SeparationRecordCreateResult> CreateAsync(SeparationRecordDraft draft, CancellationToken ct)
    {
        var check = await CheckSubjectAsync(draft.EmployeeId, draft.ContractId, exceptRecordId: null, ct);
        // An inbound source names no contract: with several, the Draft waits for HR's choice (its edit), which the submission requires.
        if (!check.Success && !(draft.Source.IsInbound && check.Kind == SeparationRefusalKind.ContractChoiceRequired))
            return new(false, check.Error, null, check.Kind);

        // PLAN-61 (§1): the type against the catalog of the employee's regime, before anything is written.
        var today = clock.Today;
        var evidence = draft.Source.IsInbound
            ? draft.Evidence with { Reference = draft.Evidence.Reference ?? draft.Source.Reference }
            : draft.Evidence;
        var legal = await catalog.ValidateAsync(
            draft.EmployeeId, draft.SeparationType, draft.EffectiveDate, today, evidence,
            draft.Source.IsInbound ? SeparationCheckPoint.InboundCreation : SeparationCheckPoint.Creation, ct);
        if (!legal.Success)
            return new(false, legal.Error, null, legal.Kind);

        var record = new SeparationRecord
        {
            EmployeeId = draft.EmployeeId,
            ContractId = check.Success ? check.ContractId : null,
            SeparationType = draft.SeparationType,
            EffectiveDate = draft.EffectiveDate,
            Reason = string.IsNullOrWhiteSpace(draft.Reason) ? null : draft.Reason.Trim(),
            Documents = string.IsNullOrWhiteSpace(draft.Documents) ? null : draft.Documents.Trim(),
            // The request date is the creation's, in Damascus: the clock's, so a later check judges the same date.
            CreatedAt = clock.UtcNow,
            SourceKind = draft.Source.Kind,
            SourceEntityId = draft.Source.EntityId,
            SourceReference = Trimmed(draft.Source.Reference, 200),
            EvidenceReference = Trimmed(evidence.Reference, 200),
            EvidenceDate = evidence.Date,
            EvidenceFileId = draft.EvidenceFileId,
            NoticeExceptionReason = legal.NoticeShortened ? Trimmed(evidence.NoticeExceptionReason, 1000) : null,
            LegalRuleStatus = legal.Rule?.Status
        };
        var items = SeparationChecklistDefaults
            .CreateForRecord(record.Id, options.Value.Checklist.RequireEmployeeNotification)
            .ToList();
        var transaction = new ServiceTransaction
        {
            EmployeeId = draft.EmployeeId,
            TransactionType = ServiceTransactionType.Separation,
            SeparationRecordId = record.Id,
            Notes = draft.TransactionNote
        };
        await ServiceTransactionReferenceSupport.ApplyReferenceAsync(transaction, codeClient, ct);

        await repository.AddAsync(record, ct);
        foreach (var item in items)
            await repository.AddAsync(item, ct);
        await repository.AddAsync(transaction, ct);

        try
        {
            await repository.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (IsOpenRecordViolation(ex) || IsSourceViolation(ex))
        {
            // Another creation for the same employee, or for the same source, won the race: the indexes are the last word.
            repository.Remove(transaction);
            foreach (var item in items)
                repository.Remove(item);
            repository.Remove(record);
            return IsSourceViolation(ex)
                ? new(false, SourceAlreadyRecordedMessage, null, SeparationRefusalKind.SourceAlreadyRecorded)
                : new(false, OpenRecordMessage, null, SeparationRefusalKind.OpenRecord);
        }

        return new(true, null, record);
    }

    public const string SourceAlreadyRecordedMessage = "سُجّل هذا المصدر في سجل فصل سابق.";

    /// <summary>PLAN-61: the source's partial unique index refused a second record for one source (a concurrent second delivery).</summary>
    public static bool IsSourceViolation(Exception ex)
    {
        for (var e = (Exception?)ex; e is not null; e = e.InnerException)
        {
            if (e.Message.Contains("IX_SeparationRecords_Tenant_Source", StringComparison.Ordinal)
                || e.Message.Contains("SeparationRecords.TenantId, SeparationRecords.SourceKind, SeparationRecords.SourceEntityId", StringComparison.Ordinal))
                return true;
        }

        return false;
    }

    private static string? Trimmed(string? value, int max)
    {
        if (string.IsNullOrWhiteSpace(value))
            return null;
        var clean = value.Trim();
        return clean.Length <= max ? clean : clean[..max];
    }

    /// <summary>The partial unique index refused a second open record (PostgreSQL names the index; SQLite names its columns).</summary>
    public static bool IsOpenRecordViolation(Exception ex)
    {
        for (var e = (Exception?)ex; e is not null; e = e.InnerException)
        {
            if (e.Message.Contains("IX_SeparationRecords_Tenant_Employee_Open", StringComparison.Ordinal)
                || e.Message.Contains("SeparationRecords.TenantId, SeparationRecords.EmployeeId", StringComparison.Ordinal))
                return true;
        }

        return false;
    }
}
