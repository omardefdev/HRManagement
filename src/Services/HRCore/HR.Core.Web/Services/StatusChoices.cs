using HR.Core.Domain.Services;
using HRManagement.SharedKernel.Enums;
using HRManagement.SharedKernel.Localization;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace HR.Core.Web.Services;

/// <summary>PLAN-85 (P-9): the lists of states, in Arabic, where a state was typed.</summary>
public static class StatusChoices
{
    private const string OldValue = "قيمة قديمة";

    /// <summary>The three states of an employment record; a stored one that is none of them stands beside them, marked.</summary>
    public static IReadOnlyList<SelectListItem> OfRecord(string? present)
    {
        var chosen = EmploymentRecordStatuses.Normalise(present);
        var items = EmploymentRecordStatuses.All.Select(s => new SelectListItem(Name(s), s, s == chosen)).ToList();
        if (chosen is null && !string.IsNullOrWhiteSpace(present))
            items.Add(new SelectListItem($"{Name(present)} — {OldValue}", present, selected: true));
        return items;
    }

    /// <summary>
    /// The states the status history holds: the employee's, and the record's three. <c>active</c> is both, and is offered once: the page
    /// compares without the case.
    /// </summary>
    public static IReadOnlyList<SelectListItem> OfHistory(string? present)
    {
        var values = Enum.GetNames<EmploymentStatus>()
            .Concat(EmploymentRecordStatuses.All)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        var items = values.Select(v => new SelectListItem(Name(v), v, string.Equals(v, present?.Trim(), StringComparison.OrdinalIgnoreCase))).ToList();
        if (!string.IsNullOrWhiteSpace(present) && !items.Any(i => i.Selected))
            items.Add(new SelectListItem($"{Name(present)} — {OldValue}", present, selected: true));
        return items;
    }

    private static string Name(string value) => EnumDisplayExtensions.GetStoredEnumDisplayName(nameof(EmploymentStatus), value);
}
