using HR.Contracts.Application.Features.Lookup;
using HR.Contracts.Domain.Entities;
using HRManagement.ServiceDefaults;
using HRManagement.SharedKernel.Entities;
using HRManagement.SharedKernel.ViewModels;
using MediatR;
using Microsoft.AspNetCore.Mvc;

namespace HR.Contracts.Web.Controllers;

/// <summary>
/// PLAN-85 (P-5): the contract picker's list (<c>data-hr-picker="contract"</c>), in the shape of HR.Core's lookups: the chosen employee's own
/// active and waiting contracts, in the caller's scope — the separation forms' query. A list's filter asks for the ended ones too. The
/// module's own policy, by the module filter.
/// </summary>
[ApiController]
[Route("api/lookup/contracts")]
[OrgScoped(typeof(Contract))]
public sealed class ContractLookupController(IMediator mediator) : ControllerBase
{
    public sealed record LookupItemDto(Guid Id, string Label, string? Sublabel);

    public sealed record LookupPageDto(IReadOnlyList<LookupItemDto> Items, bool HasMore);

    [HttpGet]
    public async Task<ActionResult<LookupPageDto>> Search(
        [FromQuery, OrgScopeId(typeof(EmployeeOrgUnitSnapshot))] Guid ofEmployee,
        [FromQuery] string? q,
        [FromQuery] bool includeEnded = false,
        CancellationToken ct = default)
    {
        var contracts = await mediator.Send(
            new GetEmployeeContractsLookupQuery(ofEmployee, await ContractPickList.InScopeAsync(HttpContext), includeEnded), ct);
        var term = q?.Trim();
        var found = string.IsNullOrEmpty(term) ? contracts : [.. contracts.Where(c => c.Label.Contains(term, StringComparison.OrdinalIgnoreCase))];
        return Ok(new LookupPageDto(
            [.. found.Take(SearchFilterBase.LookupMaxPageSize).Select(c => new LookupItemDto(c.Id, c.Label, null))],
            HasMore: found.Count > SearchFilterBase.LookupMaxPageSize));
    }
}
