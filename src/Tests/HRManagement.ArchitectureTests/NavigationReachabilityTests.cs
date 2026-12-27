using System.Text;
using HRManagement.TestSupport;
using HRManagement.Web.Shared.Models;
using Microsoft.AspNetCore.Mvc;

namespace HRManagement.ArchitectureTests;

/// <summary>A controller that renders views and has an <c>Index</c> view, as the reach guard sees it.</summary>
public sealed record ReachPage(string Service, string Project, string Controller, string? ClassOverride, string? ModulePolicy);

/// <summary>A row of a navigation list: the controller, the view that links it, and why it is not in its module's menu.</summary>
public sealed record ReachRow(string Controller, string LinkingView, string Reason);

/// <summary>
/// PLAN-84 (P-9, G-UX-13): every page is reached by a click. Every controller of a service that renders views and has an <c>Index</c> view is
/// linked — by its name in a tag helper or by its path — from its module's <c>_Layout.cshtml</c>, or, for a self-service page, from the
/// employee's portal; otherwise it is a row of <c>tests/architecture/navigation-allowlist/&lt;service&gt;.txt</c> naming the view that links
/// it, and that view must link it. Every such controller behind a <c>[ModulePolicyOverride]</c> whose policy is not its module's door has its
/// direct entry in the gateway's list (<see cref="HrDirectEntryCatalog"/>) or a row saying which link its outside audience has. No ceiling:
/// a controller is linked or named with its linking view.
/// </summary>
public sealed class NavigationReachabilityTests
{
    public const string ListFolder = "tests/architecture/navigation-allowlist";

    public const string PortalView = "src/Services/HRCore/HR.Core.Web/Views/EssPortal/Index.cshtml";

    public const string GatewayListView = "src/Gateway/HRManagement.Gateway/Views/Shared/_HrGatewayModuleNav.cshtml";

    private static string Read(string relative)
    {
        var path = Path.Combine(RepoPaths.Root, relative);
        return global::System.IO.File.Exists(path) ? global::System.IO.File.ReadAllText(path, Encoding.UTF8) : string.Empty;
    }

    /// <summary>The module's path in the gateway (<c>/ui/hr-core</c>); the gateway itself has none.</summary>
    public static string? UiPathOf(string service) => service is "gateway" or "shared" ? null : "/ui/" + service;

    /// <summary>Does <paramref name="viewText"/> (in <paramref name="viewProject"/>) link the page?</summary>
    public static bool Links(string viewText, string viewProject, ReachPage page)
    {
        if (viewProject == page.Project && viewText.Contains($"asp-controller=\"{page.Controller}\"", StringComparison.Ordinal))
            return true;
        var ui = UiPathOf(page.Service);
        if (ui is null)
            return false;
        if (viewText.Contains($"{ui}/{page.Controller}", StringComparison.OrdinalIgnoreCase))
            return true;
        // A module's root: the gateway's list and the shared module list link it by the module's path, from the module catalogue.
        if (page.Controller == "Home")
        {
            if (viewText.Contains($"\"{ui}\"", StringComparison.Ordinal))
                return true;
            if (viewText.Contains("HrModuleCatalog.", StringComparison.Ordinal)
                && HrModuleCatalog.AllModules.Any(m => string.Equals(m.UiPath, ui, StringComparison.OrdinalIgnoreCase)))
                return true;
        }

        return false;
    }

    /// <summary>The guard itself, over its inputs (so <c>GuardSelfTests</c> can plant a defect): the findings, empty when every page is reached.</summary>
    public static IReadOnlyList<string> Check(
        IEnumerable<ReachPage> pages,
        Func<string, string> layoutOf,
        string portal,
        Func<string, IReadOnlyList<ReachRow>> rowsOf,
        Func<string, string> readView,
        IEnumerable<HrDirectEntry> directEntries)
    {
        var findings = new List<string>();
        var entries = directEntries.ToList();
        var pageList = pages.ToList();
        foreach (var page in pageList)
        {
            var rows = rowsOf(page.Service).Where(r => r.Controller == page.Controller).ToList();
            var linked = Links(layoutOf(page.Service), page.Project, page) || Links(portal, "HR.Core.Web", page);
            var outside = page.ClassOverride is not null && page.ClassOverride != page.ModulePolicy;
            var hasEntry = entries.Any(e => e.Project == page.Project && e.Controller == page.Controller);

            if (!linked && rows.Count == 0)
                findings.Add($"{page.Service}: {page.Controller} has an Index view and no link from its module's menu or the employee's portal, and no row naming the view that links it");
            if (outside && !hasEntry && rows.Count == 0)
                findings.Add($"{page.Service}: {page.Controller} admits a role from outside its door ({page.ClassOverride}) and has no direct entry in the gateway's list and no row saying which link its audience has");

            foreach (var row in rows)
            {
                var text = readView(row.LinkingView);
                if (string.IsNullOrEmpty(text))
                    findings.Add($"{page.Service}: the row of {page.Controller} names {row.LinkingView}, which does not exist");
                else if (!Links(text, InterfaceTextScanner.ProjectOf(row.LinkingView), page))
                    findings.Add($"{page.Service}: the row of {page.Controller} names {row.LinkingView}, which does not link it");
                if (string.IsNullOrWhiteSpace(row.Reason))
                    findings.Add($"{page.Service}: the row of {page.Controller} gives no reason");
                if (linked && !(outside && !hasEntry))
                    findings.Add($"{page.Service}: the row of {page.Controller} is not needed — its module's menu or the portal links it (remove it)");
            }
        }

        return findings;
    }

    // ------------------------------------------------------------------ the repository's inputs

    private static readonly Lazy<IReadOnlyList<ReachPage>> RepositoryPages = new(() =>
    {
        var views = InterfaceTextScanner.ViewFiles();
        var pages = new List<ReachPage>();
        foreach (var entry in WebAssemblyCatalog.Entries.Where(e => e.IsWebAssembly))
        {
            foreach (var controller in WebAssemblyCatalog.Controllers(entry.Service).Where(t => typeof(Controller).IsAssignableFrom(t)))
            {
                var name = controller.Name.EndsWith("Controller", StringComparison.Ordinal) ? controller.Name[..^"Controller".Length] : controller.Name;
                var hasIndex = views.Any(v => InterfaceTextScanner.ProjectOf(v) == entry.AssemblyName
                                              && v.EndsWith($"/Views/{name}/Index.cshtml", StringComparison.Ordinal));
                if (!hasIndex)
                    continue;
                var classOverride = ActionCatalog.ReadController(entry.Service, controller).FirstOrDefault()?.ClassOverride;
                pages.Add(new ReachPage(entry.Service, entry.AssemblyName, name, classOverride, entry.ModulePolicy));
            }
        }

        return pages;
    });

    private static string LayoutOf(string service)
    {
        var project = WebAssemblyCatalog.Entry(service).AssemblyName;
        var layout = InterfaceTextScanner.ViewFiles()
            .FirstOrDefault(v => InterfaceTextScanner.ProjectOf(v) == project && v.EndsWith("/Views/Shared/_Layout.cshtml", StringComparison.Ordinal));
        return layout is null ? string.Empty : Read(layout);
    }

    public static IReadOnlyList<ReachRow> RowsOf(string service) => ParseRows(Read($"{ListFolder}/{service}.txt"));

    public static IReadOnlyList<ReachRow> ParseRows(string text) =>
        text.Split('\n')
            .Select(l => l.Trim())
            .Where(l => l.Length > 0 && !l.StartsWith('#'))
            .Select(l => l.Split('|', 3).Select(p => p.Trim()).ToArray())
            .Select(p => new ReachRow(p[0], p.Length > 1 ? p[1] : string.Empty, p.Length > 2 ? p[2] : string.Empty))
            .ToList();

    [Fact]
    public void The_guard_reads_the_repositorys_pages()
    {
        var pages = RepositoryPages.Value;
        Assert.True(pages.Count >= 170, $"Only {pages.Count} pages with an Index view found: the guard lost its root.");
        Assert.Contains(pages, p => p.Service == "hr-core" && p.Controller == "FundedPositions");
        Assert.Contains(pages, p => p.Service == "payroll" && p.Controller == "PayrollAuditRecords" && p.ClassOverride is not null);
    }

    [Fact]
    public void Every_page_is_reached_by_a_click()
    {
        var findings = Check(RepositoryPages.Value, LayoutOf, Read(PortalView), RowsOf, Read, HrDirectEntryCatalog.Entries);
        Assert.True(findings.Count == 0, "Pages a user cannot reach by a click (link them, or name the view that links them):\n  " + string.Join("\n  ", findings));
    }

    [Fact]
    public void Every_row_names_a_page_that_exists()
    {
        var pages = RepositoryPages.Value;
        var stale = new List<string>();
        foreach (var entry in WebAssemblyCatalog.Entries.Where(e => e.IsWebAssembly))
            stale.AddRange(RowsOf(entry.Service)
                .Where(r => !pages.Any(p => p.Service == entry.Service && p.Controller == r.Controller))
                .Select(r => $"{entry.Service}: {r.Controller}"));
        Assert.True(stale.Count == 0, "Rows for controllers with no Index view (remove them):\n  " + string.Join("\n  ", stale));
    }

    [Fact]
    public void Every_list_belongs_to_a_service()
    {
        var folder = Path.Combine(RepoPaths.Root, ListFolder);
        Assert.True(Directory.Exists(folder), $"{ListFolder} is missing");
        var strays = Directory.EnumerateFiles(folder, "*.txt").Select(Path.GetFileNameWithoutExtension)
            .Where(n => !WebAssemblyCatalog.Entries.Any(e => e.IsWebAssembly && e.Service == n)).ToList();
        Assert.True(strays.Count == 0, $"{ListFolder} holds lists for unknown services: " + string.Join(", ", strays));
    }

    [Fact]
    public void Every_direct_entry_names_a_page_behind_an_override_and_a_title_its_page_carries()
    {
        foreach (var entry in HrDirectEntryCatalog.Entries)
        {
            var page = RepositoryPages.Value.SingleOrDefault(p => p.Project == entry.Project && p.Controller == entry.Controller);
            Assert.True(page is not null, $"direct entry {entry.Controller}: no such page in {entry.Project}");
            Assert.Equal(entry.PagePolicy, page!.ClassOverride);
            Assert.Equal(entry.ModulePolicy, page.ModulePolicy);
            Assert.Equal($"{UiPathOf(page.Service)}/{entry.Controller}", entry.UiPath);
            var view = InterfaceTextScanner.ViewFiles().Single(v => InterfaceTextScanner.ProjectOf(v) == entry.Project
                                                                   && v.EndsWith($"/Views/{entry.Controller}/Index.cshtml", StringComparison.Ordinal));
            Assert.Contains($"ViewData[\"Title\"] = \"{entry.TitleAr}\"", Read(view), StringComparison.Ordinal);
            // PLAN-84 (review): the entry's audience must open the list itself — its Index names no policy narrower than the override.
            var service = WebAssemblyCatalog.Entries.Single(e => e.AssemblyName == entry.Project).Service;
            var index = ActionCatalog.Of(service).Where(a => a.ControllerName == entry.Controller && a.Method.Name == "Index" && !a.IsWrite).ToList();
            Assert.True(index.Count > 0, $"direct entry {entry.Controller}: no Index action");
            Assert.All(index, a => Assert.True(a.ActionPolicies.All(p => p == entry.PagePolicy),
                $"direct entry {entry.Controller}: its Index names {string.Join(", ", a.ActionPolicies)}, which its audience may not pass"));
        }
    }
}
