using HRManagement.ServiceDefaults;
using HRManagement.ServiceDefaults.Localization;
using HRManagement.SharedKernel.ViewModels;
using IDCard.Domain.Entities;
using IDCard.Domain.Enums;
using IDCard.Infrastructure.Data;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace IDCard.Web.Controllers;

/// <summary>
/// PLAN-85 (P-5): the card picker's list (<c>data-hr-picker="issued-card"</c>), in the shape of HR.Core's lookups: the chosen employee's
/// cards that open a door today — active, their last day not passed —, newest first. The module's own policy, by the module filter.
/// </summary>
[ApiController]
[Route("api/lookup/issued-cards")]
[OrgScopeNotApplicable("the module's records follow no org scope, as the cards' own pages: its policy admits no role a branch restricts (D-IAM-3)")]
public sealed class IssuedCardLookupController(IDCardDbContext db) : ControllerBase
{
    public sealed record LookupItemDto(Guid Id, string Label, string? Sublabel);

    public sealed record LookupPageDto(IReadOnlyList<LookupItemDto> Items, bool HasMore);

    [HttpGet]
    public async Task<ActionResult<LookupPageDto>> Search([FromQuery] Guid ofEmployee, [FromQuery] string? q, CancellationToken ct = default)
    {
        var cards = Usable(db.IssuedCards.AsNoTracking()).Where(c => c.EmployeeId == ofEmployee);
        if (!string.IsNullOrWhiteSpace(q))
        {
            var term = q.Trim();
            cards = cards.Where(c => c.SerialNumber.Contains(term));
        }

        var found = await cards.OrderByDescending(c => c.IssuedAt).ThenBy(c => c.Id).Take(SearchFilterBase.LookupMaxPageSize + 1).ToListAsync(ct);
        return Ok(new LookupPageDto(
            [.. found.Take(SearchFilterBase.LookupMaxPageSize).Select(c => new LookupItemDto(c.Id, c.SerialNumber, Description(c)))],
            HasMore: found.Count > SearchFilterBase.LookupMaxPageSize));
    }

    /// <summary>What the list offers and the forms accept.</summary>
    public static IQueryable<IssuedCard> Usable(IQueryable<IssuedCard> cards)
    {
        var today = HrLocalTime.DayOf(DateTime.UtcNow);
        return cards.Where(c => c.Status == CardStatus.Active && (c.ExpiresAt == null || c.ExpiresAt >= today));
    }

    /// <summary>The card's state and its dates.</summary>
    public static string Description(IssuedCard card)
    {
        var state = HRManagement.SharedKernel.Localization.EnumDisplayExtensions.GetDisplayName(card.Status);
        var issued = $"أُصدرت {HrLocalTime.FormatDate(HrLocalTime.DayOf(card.IssuedAt))}";
        return card.ExpiresAt is { } last ? $"{state} — {issued} — حتى {HrLocalTime.FormatDate(last)}" : $"{state} — {issued}";
    }
}
