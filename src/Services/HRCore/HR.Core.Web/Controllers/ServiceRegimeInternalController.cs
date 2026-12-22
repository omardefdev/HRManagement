using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using HR.Core.Infrastructure.Services.Legal;
using HRManagement.ServiceDefaults;

namespace HR.Core.Web.Controllers;

[ApiController]
[Route("api/internal/service-regime")]
[ValidateAntiForgeryToken]
[OrgScopeNotApplicable("service-to-service: the active service regime for the services")]
public sealed class ServiceRegimeInternalController(
    ServiceRegimePayrollBlockService blockService,
    ServiceRegimeActiveRegimeService activeRegimeService) : ControllerBase
{
    public sealed record PayrollBlockersRequest(IReadOnlyList<Guid> EmployeeIds);

    public sealed record PayrollBlockerDto(Guid EmployeeId, bool Blocked, string? ReasonCode);

    public sealed record ActiveRegimesRequest(IReadOnlyList<Guid> EmployeeIds);

    public sealed record ActiveRegimeDto(Guid EmployeeId, string? LegalRegimeId, Guid? EmploymentRecordId);

    [HttpPost("payroll-blockers")]
    [Authorize(Policy = ServicePolicies.HrCoreInternalS2S)]
    [IgnoreAntiforgeryToken]
    public async Task<ActionResult<object>> GetPayrollBlockers(
        [FromBody] PayrollBlockersRequest request,
        CancellationToken ct)
    {
        var blockers = await blockService.GetBlockersAsync(request.EmployeeIds ?? [], ct);
        return Ok(new
        {
            blockers = blockers.Select(b => new PayrollBlockerDto(b.EmployeeId, b.Blocked, b.ReasonCode)).ToList()
        });
    }

    /// <summary>PLAN-76 (P-6): its own policy — its callers of PLAN-42 and Compliance.</summary>
    [HttpPost("active-regimes")]
    [Authorize(Policy = ServicePolicies.HrCoreActiveRegimeS2S)]
    [IgnoreAntiforgeryToken]
    public async Task<ActionResult<object>> GetActiveRegimes(
        [FromBody] ActiveRegimesRequest request,
        CancellationToken ct)
    {
        var regimes = await activeRegimeService.GetActiveRegimesAsync(request.EmployeeIds ?? [], ct);
        return Ok(new
        {
            regimes = regimes.Select(r => new ActiveRegimeDto(r.EmployeeId, r.LegalRegimeId, r.EmploymentRecordId)).ToList()
        });
    }
}
