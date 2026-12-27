using System.Net;
using System.Text.RegularExpressions;

namespace HRManagement.AcceptanceTests;

/// <summary>
/// PLAN-84 (P-11, P-13, D-COD-6): a pay grade's code is the reference's, so a class that makes a grade of its own adds its code to its
/// agency's reference first — through the reference's page, as a central HR officer does (AC-EST-18) — and deactivates it when done.
/// </summary>
internal static class AcceptanceReferenceGrades
{
    private const string Ui = "ui/hr-core/ReferenceCatalog";

    /// <summary><paramref name="central"/> adds <paramref name="code"/> as a grade of the agency's reference; returns the entry's id.</summary>
    public static async Task<Guid> AddAsync(ScreenSession central, string step, string code, string nameAr)
    {
        var page = await central.PostAsync(step, $"{Ui}/Create?kind=Grade&code={Uri.EscapeDataString(code)}", $"{Ui}/Create",
            new Dictionary<string, string> { ["Kind"] = "Grade", ["Code"] = code, ["NameAr"] = nameAr });
        Assert.True(page.Status is HttpStatusCode.Redirect or HttpStatusCode.Found,
            $"{step}: the reference did not take {code} ({(int)page.Status}): {page.Alerts}");
        var id = Regex.Match(page.Location ?? string.Empty, @"/Details/([0-9a-fA-F-]{36})");
        Assert.True(id.Success, $"{step}: not redirected to the new entry: {page.Location}");
        return Guid.Parse(id.Groups[1].Value);
    }

    /// <summary><paramref name="central"/> deactivates the entry <paramref name="id"/> (one of the class's own).</summary>
    public static async Task DeactivateAsync(ScreenSession central, string step, Guid id)
    {
        var page = await central.PostAsync(step, $"{Ui}/Details/{id:D}", $"{Ui}/Deactivate/{id:D}", new Dictionary<string, string>());
        // A refusal redirects to the entry's page with its reason; a deactivation to the list.
        Assert.True(page.Status is HttpStatusCode.Redirect or HttpStatusCode.Found
                    && !(page.Location ?? string.Empty).Contains("/Details/", StringComparison.OrdinalIgnoreCase),
            $"{step}: the entry was not deactivated ({(int)page.Status}, {page.Location}): {page.Alerts}");
    }
}
