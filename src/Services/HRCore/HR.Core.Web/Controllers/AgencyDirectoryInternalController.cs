using HR.Core.Infrastructure.Data;
using HRManagement.ServiceDefaults;
using HRManagement.ServiceDefaults.Tenancy;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace HR.Core.Web.Controllers;

/// <summary>
/// PLAN-69 (P-5): the agencies' ids and states, for the daily reconciliation of every service's registry of agencies
/// (<c>KnownTenants</c>). Service-to-service, read-only; <c>Tenants</c> is a platform table (global, outside row-level security).
/// </summary>
[ApiController]
[Route("api/internal/agencies")]
[Authorize(Policy = ServicePolicies.HrCoreAgencyDirectory)]
[OrgScopeNotApplicable("service-to-service: the list of agencies (ids and states) the services' registries reconcile with")]
public sealed class AgencyDirectoryInternalController(HRCoreDbContext db) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<KnownAgencyDto>>> List(CancellationToken ct) =>
        Ok(await db.Tenants.AsNoTracking()
            .OrderBy(t => t.Id)
            .Select(t => new KnownAgencyDto(t.Id, t.IsActive))
            .ToListAsync(ct));
}
