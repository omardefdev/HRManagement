using HR.Movements.Domain.Enums;
using HR.Movements.Domain.Services;
using HR.Movements.Infrastructure.Data;
using HRManagement.ServiceDefaults;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;

namespace HR.Movements.Web;

/// <summary>
/// PLAN-72 (P-7): a conflict names the other movement only as far as the caller may see it. A transfer is visible when both its
/// units are in the caller's scope (and his principal's, for a delegate); a loan when both its lending and borrowing units are;
/// a secondment, a promotion and a delegation carry only an employee, so they are central (OrgScopeCentralOnly) — visible to an
/// unrestricted caller only. Outside the scope a movement is named by its kind and «خارج نطاقك», without its reference, state,
/// dates or link — in the panel and in the refusal alike.
/// </summary>
public static class MovementConflictVisibility
{
    public const string OutOfScope = "خارج نطاقك";

    public static string ControllerOf(MovementKind kind) => kind switch
    {
        MovementKind.Transfer => "TransferRequests",
        MovementKind.Secondment => "SecondmentRequests",
        MovementKind.Loan => "LoanAssignmentRequests",
        MovementKind.Delegation => "DelegationRequests",
        _ => "PromotionRequests",
    };

    public static async Task<IReadOnlyList<VisibleConflict>> ForCallerAsync(
        HttpContext http, MovementsDbContext db, IReadOnlyList<MovementConflict> conflicts)
    {
        ArgumentNullException.ThrowIfNull(http);
        ArgumentNullException.ThrowIfNull(db);
        if (conflicts.Count == 0)
            return [];

        var scope = await OrgScopeResolver.GetAllowedOrgUnitIdsAsync(http.User, db.OrgUnitSnapshots);
        var principal = await MovementApprovalActing.PrincipalScopeAsync(MovementApprovalActing.AdmittedBy(http), db.OrgUnitSnapshots);
        var visible = new List<VisibleConflict>(conflicts.Count);
        foreach (var conflict in conflicts)
        {
            var other = conflict.Other;
            var units = other.Kind switch
            {
                MovementKind.Transfer => await db.TransferRequests.AsNoTracking().Where(x => x.Id == other.Id)
                    .Select(x => new[] { x.FromOrgUnitId, x.ToOrgUnitId }).FirstOrDefaultAsync(),
                MovementKind.Loan => await db.LoanAssignmentRequests.AsNoTracking().Where(x => x.Id == other.Id)
                    .Select(x => new[] { x.LendingOrgUnitId, x.BorrowingOrgUnitId }).FirstOrDefaultAsync(),
                _ => null,
            };
            bool seen;
            if (scope.IsDenied)
                seen = false;
            else if (other.Kind is MovementKind.Transfer or MovementKind.Loan)
                seen = units is not null && (scope.IsUnrestricted || units.All(u => scope.CanAccess(u))) && MovementApprovalActing.Allows(principal, units);
            else
                seen = scope.IsUnrestricted && (principal is null || principal.IsUnrestricted);
            visible.Add(seen
                ? new VisibleConflict(conflict.Message, ControllerOf(other.Kind), other.Id)
                : new VisibleConflict($"{MovementConflictRules.ReasonOf(conflict.Rule)}: {MovementConflictRules.KindName(other.Kind)} {OutOfScope}", null, null));
        }

        return visible;
    }
}
