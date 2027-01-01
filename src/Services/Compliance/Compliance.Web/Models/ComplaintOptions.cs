using Compliance.Infrastructure.Data;
using HRManagement.ServiceDefaults.Input;
using Microsoft.EntityFrameworkCore;

namespace Compliance.Web.Models;

/// <summary>PLAN-85 (P-11): the complaints a form may name — every one that is not cancelled and the one the record names already, the newest first, by its subject alone.</summary>
internal static class ComplaintOptions
{
    public static Task<HrOptionList> ReadAsync(ComplianceDbContext db, Guid? selected, CancellationToken ct) =>
        HrOptionList.ReadAsync(
            db.Complaints.AsNoTracking().Where(c => !c.IsCancelled || c.Id == selected).OrderByDescending(c => c.CreatedAt), c => c.Id, c => c.Subject, selected, ct);
}
