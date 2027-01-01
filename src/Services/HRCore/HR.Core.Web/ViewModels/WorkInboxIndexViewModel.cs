using HRManagement.ServiceDefaults.Workflow;
using HRManagement.SharedKernel.Localization;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace HR.Core.Web.ViewModels;

public sealed class WorkInboxIndexViewModel
{
    public IReadOnlyList<WorkInboxItem> Items { get; init; } = [];

    public int PendingCount { get; init; }

    public int WorkflowCount { get; init; }

    public int LegacyCount { get; init; }

    public string? EntityTypeFilter { get; init; }

    public string? SourceFilter { get; init; }

    public IReadOnlyList<WorkInboxItem> FilteredItems =>
        Items.Where(MatchesFilters).OrderBy(i => i.CreatedAt).ToList();

    /// <summary>PLAN-85 (P-9): the types this user's inbox holds, by their Arabic names; a type in the address that it does not hold stays shown.</summary>
    public IReadOnlyList<SelectListItem> EntityTypes =>
        [.. Items.Select(i => i.EntityType).Append(EntityTypeFilter)
            .Where(t => !string.IsNullOrWhiteSpace(t))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Select(t => new SelectListItem(EntityTypeNamesAr.Get(t), t, string.Equals(t, EntityTypeFilter, StringComparison.OrdinalIgnoreCase)))
            .OrderBy(t => t.Text, StringComparer.CurrentCulture)];

    private bool MatchesFilters(WorkInboxItem item)
    {
        if (!string.IsNullOrWhiteSpace(SourceFilter)
            && !string.Equals(item.SourceSystem, SourceFilter, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        return string.IsNullOrWhiteSpace(EntityTypeFilter)
               || string.Equals(item.EntityType, EntityTypeFilter.Trim(), StringComparison.OrdinalIgnoreCase);
    }
}
