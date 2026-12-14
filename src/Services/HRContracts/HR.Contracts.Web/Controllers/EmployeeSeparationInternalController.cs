using HR.Contracts.Application.Abstractions;
using HR.Contracts.Domain.Services;
using HRManagement.ServiceDefaults;
using HRManagement.SharedKernel.Employment;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace HR.Contracts.Web.Controllers;

/// <summary>
/// PLAN-72 (§2, P-6, D-72-3): whether an employee has an open separation record (PLAN-60: draft, pending approval, approved,
/// executing, awaiting an intervention, compensating). HR.Contracts owns the record; HR.Core learns of a separation only at its
/// execution, so HR.Movements asks here at every decision on a movement. Read-only, one agency (row security, <c>X-Tenant-ID</c>).
/// </summary>
[ApiController]
[Route("api/internal/employees")]
[Authorize(Policy = ServicePolicies.ContractsOpenSeparationS2S)]
[OrgScopeNotApplicable("service-to-service: whether an employee has an open separation record, which HR.Movements asks at every decision on a movement")]
public class EmployeeSeparationInternalController(IContractsRepository repository) : ControllerBase
{
    [HttpGet("{employeeId:guid}/open-separation")]
    public async Task<ActionResult<OpenSeparationAnswer>> Get(Guid employeeId, CancellationToken ct)
    {
        var open = SeparationWorkflowRules.OpenStatuses.ToList();
        var record = await repository.SeparationRecords.AsNoTracking()
            .Where(r => r.EmployeeId == employeeId && open.Contains(r.Status))
            .Select(r => (Guid?)r.Id)
            .FirstOrDefaultAsync(ct);
        return Ok(new OpenSeparationAnswer(employeeId, record is not null, record));
    }
}
