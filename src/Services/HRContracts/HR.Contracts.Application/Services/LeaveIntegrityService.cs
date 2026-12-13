using System.Globalization;
using HR.Contracts.Application.Abstractions;
using HR.Contracts.Domain.Entities;
using HR.Contracts.Domain.Enums;
using HR.Contracts.Domain.Services;
using HRManagement.ServiceDefaults.CodeGeneration;
using HRManagement.SharedKernel.Enums;
using Microsoft.EntityFrameworkCore;

namespace HR.Contracts.Application.Services;

/// <summary>One broken approved request of the report, with every kind of problem it has.</summary>
public sealed record LeaveIntegrityItem(
    Guid LeaveRequestId,
    Guid EmployeeId,
    LeaveType LeaveType,
    DateOnly StartDate,
    int DurationDays,
    IReadOnlyList<LeaveIntegrityKind> Kinds);

/// <summary>A page of the report and its total.</summary>
public sealed record LeaveIntegrityPage(IReadOnlyList<LeaveIntegrityItem> Items, int Total, int Page, int PageSize);

/// <summary>
/// PLAN-71 (§1, P-10, D-71-5): the integrity report of approved leave requests, and their repair one by one by two people.
/// <list type="bullet">
/// <item><b>The report</b> (the caller's scope, in the query): an approved request with no service transaction of its own; one whose
/// transaction is not completed; one of a type that uses a balance with no <c>Debit</c> line — unless it was approved before the ledger and
/// its balance's used days were written by the migration's one Debit line (its days are inside that line). Whether an
/// <c>ILeaveApproved</c> was ever published cannot be read: the bus's outbox keeps no record of a delivered message, so the report has no
/// «no event» kind (recorded for LVA-E).</item>
/// <item><b>The repair</b>: recorded with a reason by one person, approved by another (not the maker), in one transaction — a transaction of
/// the request's own is made (with a reference number) and completed, or its own is completed, with a history line naming the repair; a
/// missing Debit line is written only when the balance's used days already include the request, otherwise it is refused with the numbers
/// and an adjustment is the way. The repair publishes nothing: HR.Core's and the archive's consumers are idempotent by the request, but
/// Payroll's leave consumers are not (a paid leave adds an adjustment row per message), so a second <c>ILeaveApproved</c> is not sent
/// (LVA-E).</item>
/// </list>
/// No repair in bulk, and none by a job.
/// </summary>
public sealed class LeaveIntegrityService(IContractsRepository repository, ICodeGenerationClient codes, TimeProvider clock)
{
    public const string ReasonRequired = "سبب الإصلاح مطلوب.";
    public const string NotBroken = "الطلب لا يحمل هذا الخلل الآن؛ لا إصلاح.";
    public const string MakerCannotDecide = "لا يبتّ في الإصلاح من سجّله؛ يعتمده أو يرفضه موظف آخر.";
    public const string AlreadyDecided = "تم البتّ في هذا الإصلاح من قبل.";
    public const string AlreadyPending = "يوجد إصلاح معلّق لهذا الطلب ولهذا الخلل.";
    public const string NoBalance = "لا رصيد لهذا الموظف والنوع والسنة؛ لا يُكتب قيد خصم — الطريق تعديل يعتمده موظف آخر.";
    public const string NoEventNote = "لم يُنشر حدث اعتماد الإجازة: مستهلكو الرواتب لا يميّزون تكراره بحسب الطلب (LVA-E).";

    public static string DebitNotCovered(int used, int explained, int days) =>
        string.Create(CultureInfo.InvariantCulture,
            $"المستخدم في الرصيد {used} يوماً، وتشرح قيوده {explained} يوماً؛ لا يشمل أيام الطلب ({days})؛ لا يُكتب قيد خصم — الطريق تعديل.");

    /// <summary>The broken approved requests, scoped by their unit (null: unrestricted), oldest start first, a page at a time.</summary>
    public async Task<LeaveIntegrityPage> ReportAsync(IReadOnlyCollection<Guid>? allowedOrgUnitIds, int page, int pageSize, CancellationToken ct)
    {
        var rows = Candidates(allowedOrgUnitIds);
        var total = await rows.CountAsync(ct);
        pageSize = Math.Clamp(pageSize, 1, 100);
        var pages = Math.Max(1, (total + pageSize - 1) / pageSize);
        page = Math.Clamp(page, 1, pages);
        var items = await rows.OrderBy(x => x.StartDate).ThenBy(x => x.Id).Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(ct);
        return new LeaveIntegrityPage(items.Select(x => new LeaveIntegrityItem(x.Id, x.EmployeeId, x.LeaveType, x.StartDate, x.DurationDays,
            Kinds(x.NoTransaction, x.NotCompleted, x.NoDebit))).ToList(), total, page, pageSize);
    }

    /// <summary>Whether a request has <paramref name="kind"/> now.</summary>
    public async Task<bool> HasAsync(Guid leaveRequestId, LeaveIntegrityKind kind, CancellationToken ct)
    {
        var row = await Candidates(null).FirstOrDefaultAsync(x => x.Id == leaveRequestId, ct);
        return row is not null && Kinds(row.NoTransaction, row.NotCompleted, row.NoDebit).Contains(kind);
    }

    private static IReadOnlyList<LeaveIntegrityKind> Kinds(bool noTransaction, bool notCompleted, bool noDebit)
    {
        var kinds = new List<LeaveIntegrityKind>();
        if (noTransaction) kinds.Add(LeaveIntegrityKind.NoTransaction);
        if (notCompleted) kinds.Add(LeaveIntegrityKind.TransactionNotCompleted);
        if (noDebit) kinds.Add(LeaveIntegrityKind.NoDebitLine);
        return kinds;
    }

    private sealed class Row
    {
        public Guid Id { get; init; }
        public Guid EmployeeId { get; init; }
        public LeaveType LeaveType { get; init; }
        public DateOnly StartDate { get; init; }
        public int DurationDays { get; init; }
        public bool NoTransaction { get; init; }
        public bool NotCompleted { get; init; }
        public bool NoDebit { get; init; }
    }

    /// <summary>The approved requests with at least one problem, as one database query.</summary>
    private IQueryable<Row> Candidates(IReadOnlyCollection<Guid>? allowedOrgUnitIds)
    {
        var requests = repository.LeaveRequests.AsNoTracking().Where(r => r.Status == ApprovalStatus.Approved);
        if (allowedOrgUnitIds is not null)
            requests = requests.Where(r => r.OrgUnitId.HasValue && allowedOrgUnitIds.Contains(r.OrgUnitId.Value));
        var transactions = repository.ServiceTransactions;
        var policies = repository.LeavePolicies;
        var balances = repository.LeaveBalances;
        var entries = repository.LeaveBalanceEntries;
        var migration = LeaveBalanceLedger.MigrationSourceRef;
        return requests
            .Select(r => new Row
            {
                Id = r.Id,
                EmployeeId = r.EmployeeId,
                LeaveType = r.LeaveType,
                StartDate = r.StartDate,
                DurationDays = r.DurationDays,
                NoTransaction = r.ServiceTransactionId == null,
                // Archived follows Completed (the archive's ITransactionArchived): an approved leave's transaction ends there.
                NotCompleted = r.ServiceTransactionId != null
                    && !transactions.Any(t => t.Id == r.ServiceTransactionId
                        && (t.State == ServiceTransactionState.Completed || t.State == ServiceTransactionState.Archived)),
                NoDebit = r.DurationDays > 0
                    && (policies.Any(p => p.LeaveType == r.LeaveType && p.UsesBalance)
                        || (r.LeaveType == LeaveType.Annual && !policies.Any(p => p.LeaveType == r.LeaveType)))
                    && !entries.Any(e => e.Kind == LeaveBalanceEntryKind.Debit && e.SourceRef == r.Id.ToString())
                    && !balances.Any(b => b.EmployeeId == r.EmployeeId && b.LeaveType == r.LeaveType && b.Year == r.StartDate.Year
                        && entries.Any(e => e.LeaveBalanceId == b.Id && e.Kind == LeaveBalanceEntryKind.Debit
                            && e.SourceRef == migration && r.UpdatedAt <= e.CreatedAt))
            })
            .Where(x => x.NoTransaction || x.NotCompleted || x.NoDebit);
    }

    /// <summary>Records a repair (Pending) of a request that has the kind now. The caller has checked the request is in its scope.</summary>
    public async Task<(Guid? Id, string? Error)> RecordAsync(Guid leaveRequestId, LeaveIntegrityKind kind, string? reason, Guid makerId, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(reason))
            return (null, ReasonRequired);
        var request = await repository.LeaveRequests.AsNoTracking().FirstOrDefaultAsync(r => r.Id == leaveRequestId, ct);
        if (request is null)
            return (null, null);
        if (!await HasAsync(leaveRequestId, kind, ct))
            return (null, NotBroken);
        if (await repository.LeaveRequestRepairs.AnyAsync(x => x.LeaveRequestId == leaveRequestId && x.Kind == kind && x.State == LeaveAdjustmentState.Pending, ct))
            return (null, AlreadyPending);

        var repair = new LeaveRequestRepair
        {
            LeaveRequestId = leaveRequestId,
            EmployeeId = request.EmployeeId,
            Kind = kind,
            Reason = reason.Trim() is { Length: > LeaveRequestRepair.TextMaxLength } longReason ? longReason[..LeaveRequestRepair.TextMaxLength] : reason.Trim(),
            MakerId = makerId,
            State = LeaveAdjustmentState.Pending
        };
        await repository.AddAsync(repair, ct);
        await repository.SaveChangesAsync(ct);
        return (repair.Id, null);
    }

    public Task<(bool Success, string? Error)> ApproveAsync(Guid repairId, Guid approverId, CancellationToken ct) => DecideAsync(repairId, approverId, true, ct);

    public Task<(bool Success, string? Error)> RejectAsync(Guid repairId, Guid deciderId, CancellationToken ct) => DecideAsync(repairId, deciderId, false, ct);

    private async Task<(bool Success, string? Error)> DecideAsync(Guid repairId, Guid deciderId, bool approve, CancellationToken ct)
    {
        try
        {
            return await repository.ExecuteAtomicAsync(async token =>
            {
                var repair = await repository.LeaveRequestRepairs.AsNoTracking().FirstOrDefaultAsync(x => x.Id == repairId, token);
                if (repair is null)
                    return (false, (string?)null);
                if (repair.MakerId == deciderId)
                    return (false, MakerCannotDecide);
                if (repair.State != LeaveAdjustmentState.Pending)
                    return (false, AlreadyDecided);
                var request = await repository.GetLeaveRequestAsync(repair.LeaveRequestId, token);
                if (request is null)
                    return (false, (string?)null);

                string result;
                if (!approve)
                {
                    result = "رُفض الإصلاح؛ لم يتغيّر شيء.";
                }
                else
                {
                    if (!await HasAsync(request.Id, repair.Kind, token))
                        return (false, NotBroken);
                    var (done, why) = await RepairAsync(repair, request, deciderId, token);
                    if (!done)
                        return (false, why);
                    result = why!;
                }

                var now = clock.GetUtcNow().UtcDateTime;
                var target = approve ? LeaveAdjustmentState.Approved : LeaveAdjustmentState.Rejected;
                var claimed = await repository.LeaveRequestRepairs
                    .Where(x => x.Id == repairId && x.State == LeaveAdjustmentState.Pending && x.MakerId != deciderId)
                    .ExecuteUpdateAsync(s => s
                        .SetProperty(x => x.State, target)
                        .SetProperty(x => x.DeciderId, deciderId)
                        .SetProperty(x => x.DecidedAt, now)
                        .SetProperty(x => x.Result, result)
                        .SetProperty(x => x.UpdatedAt, now), token);
                if (claimed == 0)
                    throw new LeaveRepairRefusedException(AlreadyDecided);
                return (true, (string?)null);
            }, ct);
        }
        catch (LeaveRepairRefusedException ex)
        {
            return (false, ex.Message);
        }
    }

    /// <summary>The repair itself, inside the decision's transaction: what it did (Arabic), or why it could not.</summary>
    private async Task<(bool Done, string? Why)> RepairAsync(LeaveRequestRepair repair, LeaveRequest request, Guid approverId, CancellationToken ct)
    {
        var historyReason = string.Create(CultureInfo.InvariantCulture, $"إصلاح طلب إجازة معتمد (PLAN-71) {repair.Id:D}");
        switch (repair.Kind)
        {
            case LeaveIntegrityKind.NoTransaction:
                {
                    var transaction = new ServiceTransaction
                    {
                        EmployeeId = request.EmployeeId,
                        TransactionType = ServiceTransactionType.LeaveAdvance,
                        Notes = "معاملة طلب إجازة أُنشئت بإصلاح"
                    };
                    await ServiceTransactionReferenceSupport.ApplyReferenceAsync(transaction, codes, ct);
                    ServiceTransactionWorkflowHelper.AdvanceToCompleted(transaction, approverId, historyReason);
                    await repository.AddAsync(transaction, ct);
                    await repository.SaveChangesAsync(ct);
                    var linked = await repository.LeaveRequests
                        .Where(r => r.Id == request.Id && r.ServiceTransactionId == null && r.Status == ApprovalStatus.Approved)
                        .ExecuteUpdateAsync(s => s.SetProperty(r => r.ServiceTransactionId, transaction.Id), ct);
                    if (linked == 0)
                        throw new LeaveRepairRefusedException(NotBroken);
                    return (true, $"أُنشئت للطلب معاملة خدمة مكتملة وربطت به. {NoEventNote}");
                }

            case LeaveIntegrityKind.TransactionNotCompleted:
                {
                    var transaction = await repository.GetServiceTransactionAsync(request.ServiceTransactionId!.Value, ct);
                    if (transaction is null || transaction.EmployeeId != request.EmployeeId
                        || !HR.Contracts.Application.Features.LeaveRequests.ApproveLeaveRequestHandler.CanComplete(transaction.State))
                        return (false, HR.Contracts.Application.Features.LeaveRequests.ApproveLeaveRequestHandler.TransactionNotCompletableError);
                    var before = transaction.StateHistory.Count;
                    ServiceTransactionWorkflowHelper.AdvanceToCompleted(transaction, approverId, historyReason);
                    await repository.TrackNewHistoryAsync(transaction, before, ct);
                    await repository.SaveChangesAsync(ct);
                    return (true, $"أُكملت معاملة الطلب. {NoEventNote}");
                }

            default:
                {
                    var balance = await repository.LeaveBalances.AsNoTracking()
                        .FirstOrDefaultAsync(b => b.EmployeeId == request.EmployeeId && b.LeaveType == request.LeaveType && b.Year == request.StartDate.Year, ct);
                    if (balance is null)
                        return (false, NoBalance);
                    var (done, used, explained) = await LeaveBalanceLedger.TryRecordMissingDebitAsync(repository, balance.Id, request,
                        new LeaveBalanceMovement(LeaveBalanceEntrySource.Repair, request.Id.ToString("D"), approverId, historyReason), ct);
                    return done
                        ? (true, "كُتب قيد خصم الطلب في سجل الرصيد؛ أيامه كانت في المستخدم ولم يتغيّر الرصيد.")
                        : (false, DebitNotCovered(used, explained, request.DurationDays));
                }
        }
    }
}

/// <summary>A repair refused after it began: thrown so its transaction rolls back.</summary>
public sealed class LeaveRepairRefusedException(string message) : Exception(message);
