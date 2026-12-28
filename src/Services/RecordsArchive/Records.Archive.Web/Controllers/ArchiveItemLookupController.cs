using HRManagement.ServiceDefaults;
using HRManagement.SharedKernel.ViewModels;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Records.Archive.Domain.Entities;
using Records.Archive.Infrastructure.Data;
using Records.Archive.Infrastructure.Services;

namespace Records.Archive.Web.Controllers;

/// <summary>
/// PLAN-81 (P-12): the item picker's lookup (<c>data-hr-picker="archive-item"</c>), in the shape of HR.Core's: the items of the caller's reach
/// whose reference or title holds the text, newest first. The module's own policy, by the module filter.
/// </summary>
[ApiController]
[Route("api/lookup/archive-items")]
[OrgScoped(typeof(ArchiveItem))]
public sealed class ArchiveItemLookupController(ArchiveDbContext db) : ControllerBase
{
    public sealed record LookupItemDto(Guid Id, string Label, string? Sublabel);

    public sealed record LookupPageDto(IReadOnlyList<LookupItemDto> Items, bool HasMore);

    [HttpGet]
    public async Task<ActionResult<LookupPageDto>> Search([FromQuery] string? q, [FromQuery] int page = 1, [FromQuery] int pageSize = 20, CancellationToken ct = default)
    {
        page = SearchFilterBase.ClampPage(page);
        pageSize = Math.Clamp(pageSize, 1, SearchFilterBase.LookupMaxPageSize);
        var items = await db.ArchiveItems.AsNoTracking().InOrgScopeAsync(HttpContext, db);
        if (q?.Trim().ToLowerInvariant() is { Length: > 0 } term)
            items = items.Where(i => i.ReferenceNumber.ToLower().Contains(term) || i.Title.ToLower().Contains(term));
        var found = await items.NewestFirst().Skip((page - 1) * pageSize).Take(pageSize + 1)
            .Select(i => new LookupItemDto(i.Id, i.ReferenceNumber, i.Title)).ToListAsync(ct);
        return Ok(new LookupPageDto(found.Take(pageSize).ToList(), HasMore: found.Count > pageSize));
    }
}
