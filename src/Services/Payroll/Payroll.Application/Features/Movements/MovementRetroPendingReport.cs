using Microsoft.EntityFrameworkCore;
using Payroll.Domain.Entities;
using Payroll.Domain.Enums;

namespace Payroll.Application.Features.Movements;

/// <summary>One pending retroactive difference of a movement, as the report lists it.</summary>
public sealed record MovementRetroPendingItem(
    Guid EffectId,
    string MovementType,
    Guid MovementRequestId,
    string Reference,
    Guid EmployeeId,
    DateOnly EffectiveDate,
    DateOnly? AppliedFrom,
    DateOnly PendingFrom,
    DateOnly PendingTo,
    decimal PendingAmount,
    decimal? BaseSalaryBefore,
    decimal? BaseSalaryAfter,
    Guid? ChangeRequestId);

public sealed record MovementRetroPendingPage(IReadOnlyList<MovementRetroPendingItem> Items, int Page, int PageSize, int Total, decimal TotalAmount);

/// <summary>
/// PLAN-73 (P-6, D-MOV-8): the pending retroactive differences that movements left — for PAY-H, which will pay them. Nothing here pays:
/// no adjustment, no run line. A compensated movement owes nothing. The caller passes the rows already narrowed to its branch scope.
/// </summary>
public static class MovementRetroPendingReport
{
    public const int DefaultPageSize = 50;
    public const int MaxPageSize = 200;

    /// <summary>A request's reference on the pages: the first eight characters of its id (PLAN-72).</summary>
    public static string ReferenceOf(Guid requestId) => requestId.ToString("N")[..8].ToUpperInvariant();

    public static async Task<MovementRetroPendingPage> ReadAsync(
        IQueryable<MovementPayEffect> scoped, Guid? employeeId, int page, int pageSize, CancellationToken ct)
    {
        pageSize = pageSize <= 0 ? DefaultPageSize : Math.Min(pageSize, MaxPageSize);
        page = Math.Max(1, page);
        var query = scoped.AsNoTracking()
            .Where(e => e.PendingRetroAmount > 0 && e.PendingFrom != null && e.PendingTo != null
                        && e.Compensation != MovementPayCompensation.Compensated);
        if (employeeId is Guid employee)
            query = query.Where(e => e.EmployeeId == employee);

        var total = await query.CountAsync(ct);
        var totalAmount = await query.SumAsync(e => e.PendingRetroAmount ?? 0m, ct);
        var rows = await query
            .OrderByDescending(e => e.PendingFrom).ThenBy(e => e.EmployeeId).ThenBy(e => e.Id)
            .Skip((page - 1) * pageSize).Take(pageSize)
            .ToListAsync(ct);
        var items = rows.Select(e => new MovementRetroPendingItem(
                e.Id, e.MovementType.ToString(), e.MovementRequestId, ReferenceOf(e.MovementRequestId), e.EmployeeId, e.EffectiveDate,
                e.AppliedFrom, e.PendingFrom!.Value, e.PendingTo!.Value, e.PendingRetroAmount!.Value, e.BaseSalaryBefore, e.BaseSalaryAfter,
                e.ChangeRequestId))
            .ToList();
        return new MovementRetroPendingPage(items, page, pageSize, total, totalAmount);
    }
}
