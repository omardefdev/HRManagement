using HRManagement.ServiceDefaults;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Payroll.Application.Abstractions;
using Payroll.Application.Services;

namespace Payroll.Web.Controllers;

/// <summary>
/// PLAN-85 (P-10): the grades a pay change may propose on a day (<c>data-hr-picker="pay-grade"</c>), in the shape of HR.Core's lookups: whole,
/// and the same as <see cref="PayGradesInForce"/> the command reads.
/// </summary>
[ApiController]
[Route("api/lookup/pay-grades")]
[Authorize(Policy = HrManagementPolicies.PayrollProcess)]
[OrgScopeNotApplicable("The agency's salary scales: no branch owns a grade.")]
public sealed class PayGradeLookupController(IPayrollRepository repository, IPayrollCalendar calendar) : ControllerBase
{
    public sealed record LookupItemDto(Guid Id, string Label, string? Sublabel);

    public sealed record LookupPageDto(IReadOnlyList<LookupItemDto> Items, bool HasMore);

    [HttpGet]
    public async Task<ActionResult<LookupPageDto>> Search([FromQuery] string? q, [FromQuery] DateOnly? asOf, CancellationToken ct = default)
    {
        var term = q?.Trim();
        var grades = await PayGradesInForce.ListAsync(repository, asOf ?? calendar.Today, ct);
        return Ok(new LookupPageDto(
            [.. grades.Select(g => new LookupItemDto(g.Id, PayGradesInForce.Label(g), null))
                .Where(i => string.IsNullOrEmpty(term) || i.Label.Contains(term, StringComparison.OrdinalIgnoreCase))],
            HasMore: false));
    }
}
