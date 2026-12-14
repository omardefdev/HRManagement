using HR.Movements.Domain.Enums;
using HR.Movements.Domain.Services;
using HR.Movements.Infrastructure.Data;
using HRManagement.SharedKernel.Enums;
using Microsoft.EntityFrameworkCore;

namespace HR.Movements.Infrastructure.Services;

/// <summary>
/// PLAN-72 (P-5): an employee's open movements of the five kinds (D-72-1), read in the database by state and date — never
/// the whole history into memory. PLAN-73 and PLAN-74 read «which movement is open for an employee on a date» here.
/// </summary>
public interface IMovementLedgerQuery
{
    /// <summary>
    /// The employee's movements that are open on <paramref name="onDate"/>: transfers approved and not executed; secondments,
    /// loans and delegations approved or active whose last day is on or after <paramref name="onDate"/>; promotions pending or
    /// approved. Cancelled, rejected, closed and executed movements are left out. The agency is the context's (row security).
    /// </summary>
    Task<IReadOnlyList<OpenMovement>> OpenMovementsAsync(Guid employeeId, DateOnly onDate, CancellationToken ct = default);
}

public sealed class MovementLedgerQuery(MovementsDbContext db) : IMovementLedgerQuery
{
    public async Task<IReadOnlyList<OpenMovement>> OpenMovementsAsync(Guid employeeId, DateOnly onDate, CancellationToken ct = default)
    {
        var open = new List<OpenMovement>();

        open.AddRange((await db.TransferRequests.AsNoTracking()
                .Where(x => x.EmployeeId == employeeId && !x.IsCancelled && x.Status == ApprovalStatus.Approved)
                .ToListAsync(ct))
            .Select(OpenMovement.From));

        open.AddRange((await db.SecondmentRequests.AsNoTracking()
                .Where(x => x.EmployeeId == employeeId && !x.IsCancelled
                            && (x.Status == SecondmentStatus.Approved || x.Status == SecondmentStatus.Active)
                            && x.EndDate >= onDate)
                .ToListAsync(ct))
            .Select(OpenMovement.From));

        open.AddRange((await db.LoanAssignmentRequests.AsNoTracking()
                .Where(x => x.EmployeeId == employeeId && !x.IsCancelled
                            && (x.Status == LoanAssignmentStatus.Approved || x.Status == LoanAssignmentStatus.Active)
                            && x.EndDate >= onDate)
                .ToListAsync(ct))
            .Select(OpenMovement.From));

        open.AddRange((await db.DelegationRequests.AsNoTracking()
                .Where(x => x.EmployeeId == employeeId && !x.IsCancelled
                            && (x.Status == DelegationRequestStatus.Approved || x.Status == DelegationRequestStatus.Active)
                            && x.EndDate >= onDate)
                .ToListAsync(ct))
            .Select(OpenMovement.From));

        open.AddRange((await db.PromotionRequests.AsNoTracking()
                .Where(x => x.EmployeeId == employeeId && !x.IsCancelled
                            && (x.Status == PromotionRequestStatus.Pending || x.Status == PromotionRequestStatus.Approved))
                .ToListAsync(ct))
            .Select(OpenMovement.From));

        return open;
    }
}
