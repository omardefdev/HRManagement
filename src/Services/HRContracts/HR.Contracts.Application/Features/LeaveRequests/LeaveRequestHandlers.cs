using FluentValidation;
using HR.Contracts.Application.Abstractions;
using HR.Contracts.Application.Models;
using HR.Contracts.Domain.Entities;
using HR.Contracts.Domain.Enums;
using HR.Contracts.Domain.Services;
using HR.Contracts.Application.Services;
using HRManagement.ServiceDefaults.CodeGeneration;
using HRManagement.ServiceDefaults.Policy;
using HRManagement.SharedKernel.SeparationOfDuties;
using MediatR;
using Microsoft.EntityFrameworkCore;
using HRManagement.SharedKernel.ViewModels;

namespace HR.Contracts.Application.Features.LeaveRequests;

/// <summary>PLAN-71 (§6, P-9): the list's filters.</summary>
public sealed record LeaveRequestFilter(
    HRManagement.SharedKernel.Enums.ApprovalStatus? Status = null,
    LeaveType? LeaveType = null,
    Guid? EmployeeId = null,
    DateOnly? From = null,
    DateOnly? To = null);

/// <summary>A page of leave requests and the total the filters and the scope select.</summary>
public sealed record LeaveRequestPage(IReadOnlyList<LeaveRequest> Items, int Total, int Page, int PageSize)
{
    public int Pages => PageSize <= 0 ? 1 : Math.Max(1, (Total + PageSize - 1) / PageSize);
}

/// <summary>
/// PLAN-71 (§6, P-9): the leave list at an agency's scale — the filters, the caller's allowed units (<paramref name="AllowedOrgUnitIds"/>,
/// null for an unrestricted caller) and the page are all in one database query with a limit, and the total is counted there; nothing is
/// filtered in memory. Newest start first.
/// </summary>
public record GetLeaveRequestsQuery(LeaveRequestFilter Filter, IReadOnlyCollection<Guid>? AllowedOrgUnitIds, int Page = 1, int PageSize = 50)
    : IRequest<LeaveRequestPage>;

/// <summary>
/// PLAN-71 (§6, P-9): «بانتظار اعتمادي» — the pending requests in the caller's scope that he may decide: not his own leave
/// (<paramref name="ApproverEmployeeId"/>) and not one he recorded (<paramref name="ApproverUserId"/>), which the approval would refuse;
/// oldest first, paged in the query.
/// </summary>
public record GetPendingForApproverQuery(Guid? ApproverUserId, Guid? ApproverEmployeeId, IReadOnlyCollection<Guid>? AllowedOrgUnitIds, int Page = 1, int PageSize = 50)
    : IRequest<LeaveRequestPage>;
public record GetLeaveRequestByIdQuery(Guid Id) : IRequest<LeaveRequest?>;
public record CreateLeaveRequestCommand(LeaveRequestDto Model) : IRequest<Guid>;
public record UpdateLeaveRequestCommand(Guid Id, LeaveRequestDto Model) : IRequest<bool>;
public record DeleteLeaveRequestCommand(Guid Id) : IRequest<bool>;
public record CancelLeaveRequestCommand(Guid Id, Guid? CancelledBy) : IRequest<(bool Success, string? Error)>;
/// <summary>
/// <paramref name="ApproverEmployeeId"/> (PLAN-49): the employee record of the approver, from his token, when he has one. The
/// policy fact isSelfApproval compares it with the leave's employee: a leave that somebody else, or the self-service portal,
/// recorded for the approver is his own leave all the same, and the local separation of duties (creator against approver, both
/// user ids) does not see that.
/// </summary>
public record ApproveLeaveRequestCommand(Guid Id, Guid? ApproverId, Guid? ApproverEmployeeId = null) : IRequest<(bool Success, string? Error)>;
public record RejectLeaveRequestCommand(Guid Id, Guid? ApproverId) : IRequest<(bool Success, string? Error)>;

public class LeaveRequestDtoValidator : AbstractValidator<LeaveRequestDto>
{
    public LeaveRequestDtoValidator()
    {
        RuleFor(x => x.EmployeeId).NotEmpty().WithMessage("الموظف مطلوب.");
        RuleFor(x => x.EndDate).GreaterThanOrEqualTo(x => x.StartDate).WithMessage("تاريخ النهاية قبل تاريخ البداية.");
    }
}

public class GetLeaveRequestsHandler(IContractsRepository repository)
    : IRequestHandler<GetLeaveRequestsQuery, LeaveRequestPage>, IRequestHandler<GetPendingForApproverQuery, LeaveRequestPage>
{
    /// <summary>The largest page.</summary>
    public const int MaxPageSize = SearchFilterBase.MaxPageSize;

    /// <summary>A request is in a restricted caller's scope by its unit (as its own page checks it).</summary>
    public static IQueryable<LeaveRequest> InScope(IQueryable<LeaveRequest> query, IReadOnlyCollection<Guid>? allowedOrgUnitIds) =>
        allowedOrgUnitIds is null ? query : query.Where(x => x.OrgUnitId.HasValue && allowedOrgUnitIds.Contains(x.OrgUnitId.Value));

    public async Task<LeaveRequestPage> Handle(GetLeaveRequestsQuery request, CancellationToken cancellationToken)
    {
        var f = request.Filter;
        var query = InScope(repository.LeaveRequests.AsNoTracking(), request.AllowedOrgUnitIds);
        if (f.Status is { } status)
            query = query.Where(x => x.Status == status);
        if (f.LeaveType is { } type)
            query = query.Where(x => x.LeaveType == type);
        if (f.EmployeeId is { } employee)
            query = query.Where(x => x.EmployeeId == employee);
        if (f.From is { } from)
            query = query.Where(x => x.EndDate >= from);
        if (f.To is { } to)
            query = query.Where(x => x.StartDate <= to);
        return await PageAsync(query.OrderByDescending(x => x.StartDate).ThenBy(x => x.Id), request.Page, request.PageSize, cancellationToken);
    }

    public async Task<LeaveRequestPage> Handle(GetPendingForApproverQuery request, CancellationToken cancellationToken)
    {
        var query = InScope(repository.LeaveRequests.AsNoTracking(), request.AllowedOrgUnitIds)
            .Where(x => x.Status == HRManagement.SharedKernel.Enums.ApprovalStatus.Pending);
        if (request.ApproverEmployeeId is { } own)
            query = query.Where(x => x.EmployeeId != own);
        if (request.ApproverUserId is { } recorder)
            query = query.Where(x => x.CreatedBy == null || x.CreatedBy != recorder);
        return await PageAsync(query.OrderBy(x => x.CreatedAt).ThenBy(x => x.Id), request.Page, request.PageSize, cancellationToken);
    }

    private static async Task<LeaveRequestPage> PageAsync(IOrderedQueryable<LeaveRequest> query, int page, int pageSize, CancellationToken ct)
    {
        pageSize = Math.Clamp(pageSize, 1, MaxPageSize);
        var total = await query.CountAsync(ct);
        var pages = Math.Max(1, (total + pageSize - 1) / pageSize);
        page = Math.Clamp(page, 1, pages);
        var items = await query.Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(ct);
        return new LeaveRequestPage(items, total, page, pageSize);
    }
}

public class GetLeaveRequestByIdHandler(IContractsRepository repository) : IRequestHandler<GetLeaveRequestByIdQuery, LeaveRequest?>
{
    public Task<LeaveRequest?> Handle(GetLeaveRequestByIdQuery request, CancellationToken cancellationToken) =>
        repository.GetLeaveRequestAsync(request.Id, cancellationToken);
}

public class CreateLeaveRequestHandler(
    IContractsRepository repository,
    IPolicyEnforceClient policyClient,
    ICodeGenerationClient codeClient) : IRequestHandler<CreateLeaveRequestCommand, Guid>
{
    public async Task<Guid> Handle(CreateLeaveRequestCommand request, CancellationToken cancellationToken)
    {
        var vm = request.Model;
        var durationDays = LeaveAndAdvanceRules.ComputeLeaveDurationDays(vm.StartDate, vm.EndDate);
        var peerLeaves = await repository.LeaveRequests.AsNoTracking().Where(x => x.EmployeeId == vm.EmployeeId).ToListAsync(cancellationToken);
        var leaveError = LeaveAndAdvanceRules.ValidateLeaveRequest(vm.EmployeeId, vm.StartDate, vm.EndDate, durationDays, peerLeaves, null);
        if (leaveError is not null)
        {
            throw new ValidationException(leaveError);
        }

        // A new request is always Pending with no approver, whatever the caller supplied.
        // Taking these from the request allowed a self-approved leave that debited no balance.
        var entity = new LeaveRequest
        {
            Id = Guid.NewGuid(),
            EmployeeId = vm.EmployeeId,
            LeaveType = vm.LeaveType,
            StartDate = vm.StartDate,
            EndDate = vm.EndDate,
            DurationDays = durationDays,
            Status = HRManagement.SharedKernel.Enums.ApprovalStatus.Pending,
            ApprovedBy = null,
            Notes = string.IsNullOrWhiteSpace(vm.Notes) ? null : vm.Notes.Trim()
        };

        // PLAN-49 (G-POL-04): the facts are the leave's (no employee id: the schema has none), and the tenant is the entity's:
        // empty until the save stamps it, which tells the engine to take the tenant of the call.
        var policyResult = await policyClient.EnforceAsync(
            PolicyDomainFactsBuilders.ForLeaveRequest(entity.Id, entity.TenantId, durationDays, vm.LeaveType.ToString(), LeavePolicyActions.Create),
            cancellationToken);
        if (!policyResult.Allowed)
            throw new ValidationException(policyResult.Decision.DenyReason ?? LeavePolicyActions.DeniedMessage);

        var transaction = new ServiceTransaction
        {
            EmployeeId = vm.EmployeeId,
            TransactionType = ServiceTransactionType.LeaveAdvance,
            Notes = "تسجيل طلب إجازة"
        };
        await ServiceTransactionReferenceSupport.ApplyReferenceAsync(transaction, codeClient, cancellationToken);
        await repository.AddAsync(entity, cancellationToken);
        await repository.AddAsync(transaction, cancellationToken);
        await repository.SaveChangesAsync(cancellationToken);
        entity.ServiceTransactionId = transaction.Id;
        await repository.SaveChangesAsync(cancellationToken);
        return entity.Id;
    }
}

public class UpdateLeaveRequestHandler(
    IContractsRepository repository,
    IPolicyEnforceClient policyClient) : IRequestHandler<UpdateLeaveRequestCommand, bool>
{
    public async Task<bool> Handle(UpdateLeaveRequestCommand request, CancellationToken cancellationToken)
    {
        var entity = await repository.GetLeaveRequestAsync(request.Id, cancellationToken);
        if (entity is null) return false;

        var vm = request.Model;
        var durationDays = LeaveAndAdvanceRules.ComputeLeaveDurationDays(vm.StartDate, vm.EndDate);
        var peerLeaves = await repository.LeaveRequests.AsNoTracking().Where(x => x.EmployeeId == vm.EmployeeId).ToListAsync(cancellationToken);
        var leaveError = LeaveAndAdvanceRules.ValidateLeaveRequest(vm.EmployeeId, vm.StartDate, vm.EndDate, durationDays, peerLeaves, request.Id);
        if (leaveError is not null)
        {
            throw new ValidationException(leaveError);
        }

        // Editing details of a decided request would desynchronise the leave balance that the
        // approval already debited, so detail edits are confined to Pending requests.
        if (entity.Status != HRManagement.SharedKernel.Enums.ApprovalStatus.Pending)
            throw new ValidationException("لا يمكن تعديل طلب إجازة بعد البتّ فيه.");

        // PLAN-49 (G-POL-04): an edit passes the engine as a new request does, with the values it would save; a refusal in
        // Enforce is the same validation error. Nothing is changed before the answer.
        var policyResult = await policyClient.EnforceAsync(
            PolicyDomainFactsBuilders.ForLeaveRequest(entity.Id, entity.TenantId, durationDays, vm.LeaveType.ToString(), LeavePolicyActions.Update),
            cancellationToken);
        if (!policyResult.Allowed)
            throw new ValidationException(policyResult.Decision.DenyReason ?? LeavePolicyActions.DeniedMessage);

        entity.EmployeeId = vm.EmployeeId;
        entity.LeaveType = vm.LeaveType;
        entity.StartDate = vm.StartDate;
        entity.EndDate = vm.EndDate;
        entity.DurationDays = durationDays;
        // Status and ApprovedBy stay under the approval command's control.
        entity.Notes = string.IsNullOrWhiteSpace(vm.Notes) ? null : vm.Notes.Trim();

        await repository.SaveChangesAsync(cancellationToken);
        return true;
    }
}

public class DeleteLeaveRequestHandler(IContractsRepository repository) : IRequestHandler<DeleteLeaveRequestCommand, bool>
{
    public async Task<bool> Handle(DeleteLeaveRequestCommand request, CancellationToken cancellationToken)
    {
        var entity = await repository.GetLeaveRequestAsync(request.Id, cancellationToken);
        if (entity is null) return false;

        // Deleting an approved leave silently stranded the balance days it had already consumed.
        // Reversing an approved leave has to go through a cancellation that credits the balance.
        if (entity.Status != HRManagement.SharedKernel.Enums.ApprovalStatus.Pending)
            throw new ValidationException("لا يمكن حذف طلب إجازة بعد البتّ فيه؛ استخدم الإلغاء لإعادة الرصيد.");

        repository.Remove(entity);
        await repository.SaveChangesAsync(cancellationToken);
        return true;
    }
}

public class CancelLeaveRequestHandler(IContractsRepository repository, IEventPublisher eventPublisher)
    : IRequestHandler<CancelLeaveRequestCommand, (bool Success, string? Error)>
{
    // PLAN-40 (class B): the ExecuteUpdate claim decides the outcome, so the claim, the balance, the transaction and the
    // event commit in one explicit transaction.
    public Task<(bool Success, string? Error)> Handle(CancelLeaveRequestCommand request, CancellationToken cancellationToken) =>
        repository.ExecuteAtomicAsync(token => CancelAsync(request, token), cancellationToken);

    private async Task<(bool Success, string? Error)> CancelAsync(CancelLeaveRequestCommand request, CancellationToken cancellationToken)
    {
        var entity = await repository.GetLeaveRequestAsync(request.Id, cancellationToken);
        if (entity is null) return (false, null);
        if (entity.Status != HRManagement.SharedKernel.Enums.ApprovalStatus.Approved)
            return (false, "يمكن إلغاء طلبات الإجازة المعتمدة فقط.");
        if (request.CancelledBy is null)
            return (false, "تعذر تحديد المستخدم المنفّذ للإلغاء.");

        if (!await LeaveCancellation.CancelApprovedAsync(repository, entity, request.CancelledBy, "إلغاء طلب إجازة معتمد", cancellationToken))
            return (false, "الطلب ليس معتمداً أو تم إلغاؤه بالفعل.");

        var transactionId = entity.ServiceTransactionId ?? Guid.Empty;
        await eventPublisher.PublishLeaveCancelledAsync(
            transactionId,
            entity.Id,
            entity.EmployeeId,
            request.CancelledBy.Value,
            correlationId: null,
            cancellationToken,
            leaveType: entity.LeaveType.ToString(),
            startDate: entity.StartDate,
            endDate: entity.EndDate,
            durationDays: entity.DurationDays);
        await repository.SaveChangesAsync(cancellationToken);
        return (true, null);
    }
}

/// <summary>
/// The cancellation of an approved leave — its claim (Approved → Cancelled, decided by the UPDATE), the balance credited back and its
/// transaction cancelled — shared by the person's cancel (<see cref="CancelLeaveRequestHandler"/>) and, PLAN-63 (§3), by HR.Contracts'
/// separation party for an approved leave that starts after the effective date. Each caller publishes <c>ILeaveCancelled</c> itself and
/// saves. <paramref name="cancelledBy"/> null (the system) keeps the approver on the request.
/// </summary>
public static class LeaveCancellation
{
    public static async Task<bool> CancelApprovedAsync(
        IContractsRepository repository, LeaveRequest entity, Guid? cancelledBy, string transactionReason, CancellationToken cancellationToken)
    {
        var balance = await repository.LeaveBalances
            .FirstOrDefaultAsync(b => b.EmployeeId == entity.EmployeeId
                && b.LeaveType == entity.LeaveType
                && b.Year == entity.StartDate.Year, cancellationToken);

        var claim = repository.LeaveRequests
            .Where(x => x.Id == entity.Id && x.Status == HRManagement.SharedKernel.Enums.ApprovalStatus.Approved);
        var claimed = cancelledBy is Guid by
            ? await claim.ExecuteUpdateAsync(
                s => s
                    .SetProperty(x => x.Status, HRManagement.SharedKernel.Enums.ApprovalStatus.Cancelled)
                    .SetProperty(x => x.ApprovedBy, by)
                    .SetProperty(x => x.UpdatedAt, _ => DateTime.UtcNow),
                cancellationToken)
            : await claim.ExecuteUpdateAsync(
                s => s
                    .SetProperty(x => x.Status, HRManagement.SharedKernel.Enums.ApprovalStatus.Cancelled)
                    .SetProperty(x => x.UpdatedAt, _ => DateTime.UtcNow),
                cancellationToken);
        if (claimed == 0)
            return false;

        // PLAN-38: the claim changed xmin; re-read the entity instead of saving it against the old one.
        await repository.ReloadAsync(entity, cancellationToken);

        // PLAN-71 (P-4): the days come back through the ledger, with their Credit line, in this transaction. A type that no longer uses a
        // balance (P-8) gives back only what a Debit line of this request took — an older balance of that type is left as it is.
        if (balance is not null && entity.DurationDays > 0)
        {
            var policy = await repository.LeavePolicies.AsNoTracking().FirstOrDefaultAsync(p => p.LeaveType == entity.LeaveType, cancellationToken);
            await LeaveBalanceLedger.CreditForCancellationAsync(repository, balance.Id, entity, cancelledBy, cancellationToken,
                creditWithoutDebitLine: LeaveAndAdvanceRules.UsesBalance(policy, entity.LeaveType));
        }

        if (entity.ServiceTransactionId.HasValue)
        {
            var transaction = await repository.GetServiceTransactionAsync(entity.ServiceTransactionId.Value, cancellationToken);
            if (transaction is not null)
            {
                var historyBefore = transaction.StateHistory.Count;
                ServiceTransactionWorkflowHelper.AdvanceToCancelled(transaction, cancelledBy, transactionReason);
                await repository.TrackNewHistoryAsync(transaction, historyBefore, cancellationToken);
            }
        }

        return true;
    }
}

public class ApproveLeaveRequestHandler(
    IContractsRepository repository,
    IEventPublisher eventPublisher,
    IPolicyEnforceClient policyClient) : IRequestHandler<ApproveLeaveRequestCommand, (bool Success, string? Error)>
{
    public const string LeaveRequestChangedError = "تغيّر طلب الإجازة منذ قراءته؛ أعد فتحه ثم اعتمده.";

    /// <summary>PLAN-71 (P-4): a request with no service transaction of its own is refused before anything is claimed.</summary>
    public const string NoTransactionError = "الطلب بلا معاملة خدمة؛ راجع تقرير سلامة الطلبات";

    /// <summary>PLAN-71 (P-4): the request's own transaction cannot be completed (it is closed, or it is another employee's).</summary>
    public const string TransactionNotCompletableError = "معاملة الخدمة المرتبطة بالطلب لا تقبل الإكمال؛ راجع تقرير سلامة الطلبات";

    /// <summary>
    /// The states from which a leave's transaction can be completed (Completed itself: the completion moves nothing, as before). A
    /// cancelled, rejected or archived transaction cannot be.
    /// </summary>
    public static bool CanComplete(ServiceTransactionState state) =>
        state is not (ServiceTransactionState.Cancelled or ServiceTransactionState.Rejected or ServiceTransactionState.Archived);

    // PLAN-40 (class B): the claim and the debit are ExecuteUpdate row counts, so they, the service transaction and the
    // event commit in one explicit transaction.
    public Task<(bool Success, string? Error)> Handle(ApproveLeaveRequestCommand request, CancellationToken cancellationToken) =>
        repository.ExecuteAtomicAsync(token => ApproveAsync(request, token), cancellationToken);

    private async Task<(bool Success, string? Error)> ApproveAsync(ApproveLeaveRequestCommand request, CancellationToken cancellationToken)
    {
        var entity = await repository.GetLeaveRequestAsync(request.Id, cancellationToken);
        if (entity is null) return (false, null);
        if (entity.Status != HRManagement.SharedKernel.Enums.ApprovalStatus.Pending) return (false, "الطلب ليس قيد الانتظار");
        if (request.ApproverId is null) return (false, "تعذر تحديد المعتمد");

        // PLAN-71 (P-4, G-LVA-01): an approval completes its own request's transaction only. The search for «the employee's newest
        // LeaveAdvance transaction» could complete an advance's or another leave's; a request without one is refused here, before the
        // engine is asked and before anything is claimed (the integrity report lists such requests, and two people repair them).
        if (entity.ServiceTransactionId is not Guid ownTransactionId)
            return (false, NoTransactionError);
        var transaction = await repository.GetServiceTransactionAsync(ownTransactionId, cancellationToken);
        if (transaction is null)
            return (false, NoTransactionError);
        if (transaction.EmployeeId != entity.EmployeeId || !CanComplete(transaction.State))
            return (false, TransactionNotCompletableError);
        // The transaction is this request's alone: no advance and no other leave request points to it (corrupt data could otherwise let
        // this approval complete theirs).
        if (await repository.AdvanceRequests.AnyAsync(a => a.ServiceTransactionId == ownTransactionId, cancellationToken)
            || await repository.LeaveRequests.AnyAsync(r => r.Id != entity.Id && r.ServiceTransactionId == ownTransactionId, cancellationToken))
            return (false, TransactionNotCompletableError);

        var sod = new SeparationOfDutiesService();
        var sodResult = sod.ValidateAction(
            request.ApproverId.Value,
            null,
            "LeaveRequest",
            entity.Id,
            SodAction.Check,
            entity.CreatedBy,
            null);
        if (!sodResult.Allowed)
            return (false, sodResult.DenialReason);

        // PLAN-49 (G-POL-04): the approval passes the engine, after the local separation of duties and before anything is
        // claimed. isSelfApproval is the one fact only this action can send: the approver recorded the request (the local check
        // above already refuses that) or it is his own leave (which that check does not see when somebody else, or the
        // self-service portal, recorded it).
        var isSelfApproval = request.ApproverId == entity.CreatedBy
            || (request.ApproverEmployeeId is Guid approverEmployee && approverEmployee == entity.EmployeeId);
        var policyResult = await policyClient.EnforceAsync(
            PolicyDomainFactsBuilders.ForLeaveRequest(
                entity.Id, entity.TenantId, entity.DurationDays, entity.LeaveType.ToString(), LeavePolicyActions.Approve, isSelfApproval),
            cancellationToken);
        if (!policyResult.Allowed)
            return (false, policyResult.Decision.DenyReason ?? LeavePolicyActions.DeniedMessage);

        // PLAN-71 (P-8): every limit is the agency's policy's — none is written in code.
        var policy = await repository.LeavePolicies.AsNoTracking()
            .FirstOrDefaultAsync(p => p.LeaveType == entity.LeaveType, cancellationToken);
        var usesBalance = LeaveAndAdvanceRules.UsesBalance(policy, entity.LeaveType);
        if (!usesBalance && policy is null)
            return (false, LeaveAndAdvanceRules.NoPolicyError);
        var requestLimitError = LeaveAndAdvanceRules.ValidateRequestLimit(policy, entity.LeaveType, entity.DurationDays);
        if (requestLimitError is not null) return (false, requestLimitError);

        var policyError = LeaveAndAdvanceRules.ValidateLeavePolicy(policy, entity.LeaveType, DateOnly.FromDateTime(DateTime.UtcNow), entity.StartDate);
        if (policyError is not null) return (false, policyError);

        LeaveBalance? balance = null;
        var year = entity.StartDate.Year;
        if (usesBalance)
        {
            balance = await repository.LeaveBalances
                .FirstOrDefaultAsync(b => b.EmployeeId == entity.EmployeeId
                    && b.LeaveType == entity.LeaveType
                    && b.Year == year, cancellationToken);

            var balanceError = LeaveAndAdvanceRules.ValidateLeaveBalance(balance, entity.DurationDays);
            if (balanceError is not null) return (false, balanceError);
        }
        else
        {
            // PLAN-71 (P-8, D-71-1): a type without a balance — this request and the year's approved days of the type within the policy's
            // yearly limit. The count runs under a lock two approvals of the same employee, type and year cannot both hold, so the second
            // counts the first's days.
            await repository.LockLeaveLimitAsync(entity.EmployeeId, entity.LeaveType, year, cancellationToken);
            var from = new DateOnly(year, 1, 1);
            var to = new DateOnly(year, 12, 31);
            // Approved and Executed (taken) leaves both count.
            var approvedDays = await repository.LeaveRequests.AsNoTracking()
                .Where(x => x.EmployeeId == entity.EmployeeId && x.LeaveType == entity.LeaveType && x.Id != entity.Id
                    && (x.Status == HRManagement.SharedKernel.Enums.ApprovalStatus.Approved
                        || x.Status == HRManagement.SharedKernel.Enums.ApprovalStatus.Executed)
                    && x.StartDate >= from && x.StartDate <= to)
                .SumAsync(x => x.DurationDays, cancellationToken);
            var limitError = LeaveAndAdvanceRules.ValidateLeaveLimits(policy, entity.LeaveType, entity.DurationDays, approvedDays, year);
            if (limitError is not null) return (false, limitError);
        }

        // DATA-001: claim Pending→Approved atomically before debiting balance. The claim also matches the values validated
        // above: an edit committed since the read (another employee, type, dates or duration) leaves it unclaimed instead
        // of approving and debiting content nobody validated (the re-read below would otherwise take the edit in).
        var employeeId = entity.EmployeeId;
        var leaveType = entity.LeaveType;
        var startDate = entity.StartDate;
        var endDate = entity.EndDate;
        var durationDays = entity.DurationDays;
        var claimed = await repository.LeaveRequests
            .Where(x => x.Id == entity.Id && x.Status == HRManagement.SharedKernel.Enums.ApprovalStatus.Pending
                && x.EmployeeId == employeeId && x.LeaveType == leaveType && x.StartDate == startDate
                && x.EndDate == endDate && x.DurationDays == durationDays)
            .ExecuteUpdateAsync(
                s => s
                    .SetProperty(x => x.Status, HRManagement.SharedKernel.Enums.ApprovalStatus.Approved)
                    .SetProperty(x => x.ApprovedBy, request.ApproverId)
                    .SetProperty(x => x.UpdatedAt, _ => DateTime.UtcNow),
                cancellationToken);
        if (claimed == 0)
        {
            var stillPending = await repository.LeaveRequests.AsNoTracking()
                .AnyAsync(x => x.Id == entity.Id && x.Status == HRManagement.SharedKernel.Enums.ApprovalStatus.Pending, cancellationToken);
            return (false, stillPending ? LeaveRequestChangedError : "الطلب ليس قيد الانتظار");
        }

        // PLAN-38 (PLAN-37 defect 1): the claim changed the row, and with it PostgreSQL's xmin concurrency token. Setting
        // the properties on the tracked entity made the later SaveChanges update it against the old xmin (0 rows,
        // DbUpdateConcurrencyException, HTTP 500 on every approval). Re-read it instead: it is Approved, unmodified and
        // carries the current token, so SaveChanges writes only the service transaction.
        await repository.ReloadAsync(entity, cancellationToken);

        if (balance is not null)
        {
            // DATA-001: atomic debit — concurrent approvals cannot overdraw. PLAN-71 (P-4): through the ledger, with its Debit line, in
            // this transaction.
            if (!await LeaveBalanceLedger.TryDebitAsync(repository, balance.Id, entity.DurationDays, entity.Id, request.ApproverId, cancellationToken))
            {
                // Approval and debit have to succeed or fail together. Returning here without
                // undoing the claim left the request Approved while no balance had been consumed.
                await RevertApprovalClaimAsync(repository, entity, cancellationToken);
                return (false, "الرصيد أو الكمية غير كافية أو حدث تعارض تزامن.");
            }
        }

        var historyBefore = transaction.StateHistory.Count;
        ServiceTransactionWorkflowHelper.AdvanceToCompleted(transaction, request.ApproverId, "اعتماد طلب إجازة");
        await repository.TrackNewHistoryAsync(transaction, historyBefore, cancellationToken);
        await eventPublisher.PublishLeaveApprovedAsync(
            transaction.Id,
            entity.Id,
            entity.EmployeeId,
            request.ApproverId.Value,
            correlationId: null,
            cancellationToken,
            leaveType: entity.LeaveType.ToString(),
            startDate: entity.StartDate,
            endDate: entity.EndDate,
            durationDays: entity.DurationDays);
        await repository.SaveChangesAsync(cancellationToken);
        return (true, null);
    }

    /// <summary>Puts a claimed request back to Pending after a later step in the approval failed.</summary>
    private static async Task RevertApprovalClaimAsync(
        IContractsRepository repository,
        LeaveRequest entity,
        CancellationToken cancellationToken)
    {
        await repository.LeaveRequests
            .Where(x => x.Id == entity.Id && x.Status == HRManagement.SharedKernel.Enums.ApprovalStatus.Approved)
            .ExecuteUpdateAsync(
                s => s
                    .SetProperty(x => x.Status, HRManagement.SharedKernel.Enums.ApprovalStatus.Pending)
                    .SetProperty(x => x.ApprovedBy, (Guid?)null)
                    .SetProperty(x => x.UpdatedAt, _ => DateTime.UtcNow),
                cancellationToken);

        // Same reason as after the claim: re-read rather than modify the tracked entity.
        await repository.ReloadAsync(entity, cancellationToken);
    }
}

public class RejectLeaveRequestHandler(IContractsRepository repository) : IRequestHandler<RejectLeaveRequestCommand, (bool Success, string? Error)>
{
    public async Task<(bool Success, string? Error)> Handle(RejectLeaveRequestCommand request, CancellationToken cancellationToken)
    {
        var entity = await repository.GetLeaveRequestAsync(request.Id, cancellationToken);
        if (entity is null) return (false, null);
        if (entity.Status != HRManagement.SharedKernel.Enums.ApprovalStatus.Pending) return (false, "الطلب ليس قيد الانتظار");

        entity.Status = HRManagement.SharedKernel.Enums.ApprovalStatus.Rejected;
        entity.ApprovedBy = request.ApproverId;

        if (entity.ServiceTransactionId.HasValue)
        {
            var transaction = await repository.GetServiceTransactionAsync(entity.ServiceTransactionId.Value, cancellationToken);
            if (transaction is not null)
            {
                var historyBefore = transaction.StateHistory.Count;
                if (transaction.State == ServiceTransactionState.PendingApproval)
                    ServiceTransactionWorkflowHelper.AdvanceToRejected(transaction, request.ApproverId, "رفض طلب إجازة");
                else
                    ServiceTransactionWorkflowHelper.AdvanceToCancelled(transaction, request.ApproverId, "رفض طلب إجازة");
                await repository.TrackNewHistoryAsync(transaction, historyBefore, cancellationToken);
            }
        }

        await repository.SaveChangesAsync(cancellationToken);
        return (true, null);
    }
}
