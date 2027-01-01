using System.Text;
using System.Text.RegularExpressions;
using HRManagement.TestSupport;
using Microsoft.AspNetCore.Mvc;
using Xunit.Abstractions;

namespace HRManagement.ArchitectureTests;

/// <summary>
/// PLAN-85 (P-13): no field where an id is typed, no code typed where a list exists, no picker that offers what the server does not check, no
/// refusal nobody reads, no form nobody binds and no list that is cut in silence — over every view and every action, without a ceiling list.
/// </summary>
public sealed class InputFieldGuardTests(ITestOutputHelper output)
{
    /// <summary>A finding that is right as it is, and why. <see cref="Place"/> is null where the reason is the field's own, on any page.</summary>
    public sealed record Exception(string Rule, string Field, string? Place, string Reason)
    {
        public bool Covers(InputFinding finding) =>
            finding.Rule == Rule && finding.Field.Equals(Field, StringComparison.OrdinalIgnoreCase)
            && (Place is null || finding.Place.EndsWith(Place, StringComparison.Ordinal));

        public override string ToString() => $"{Rule} | {Place ?? "*"} | {Field}";
    }

    /// <summary>A row that covers no finding any more fails.</summary>
    public static readonly IReadOnlyList<Exception> Exceptions =
    [
        new(InputFieldScanner.TypedId, "NationalId", null, "A person's national number is not an id of the system: it is read from a card and typed."),
        new(InputFieldScanner.TypedId, "correlationId", null, "The gateway's trace number: it is copied from a message or a log line, and no list holds it."),
        new(InputFieldScanner.AsksForAnId, "مُدخل معرّف الترابط", "Home/Audit.cshtml", "The same trace number, by its name in the log."),
        new(InputFieldScanner.AsksForAnId, "معرّف الترابط لتتبع طلبات محددة", "Home/Operations.cshtml", "The same trace number, by its name in the log."),

        new(InputFieldScanner.UndeclaredCode, "Code", null, "The page defines this code (a course, a shift, a kind of contract, a scale…): what does not exist yet stands in no list."),
        new(InputFieldScanner.UndeclaredCode, "Code", "CandidatePortal/Code.cshtml", "The code a candidate received by message to sign in."),
        new(InputFieldScanner.UndeclaredCode, "StatusCode", null, "A health record's code: PLAN-79 decided it stays the clinician's text."),
        new(InputFieldScanner.UndeclaredCode, "parentCode", "CodePolicies/Index.cshtml", "The parent of a coding policy is PLAN-88's."),
        new(InputFieldScanner.UndeclaredCode, "Grade", "FundedPositionCreateViewModel.GradeCode", "The chosen job's grade, never typed; EstablishmentReferenceValidator checks it."),
        new(InputFieldScanner.UndeclaredCode, "Grade", "JobCatalogFormViewModel.GradeCode", "A picker; EstablishmentReferenceValidator checks it where the import is checked too."),
        new(InputFieldScanner.UndeclaredCode, "Grade", "PayGradeChangeViewModel.GradeCode", "A picker; IPayGradeReferenceCheck checks it at the request and again at the approval."),
        new(InputFieldScanner.UndeclaredCode, "Qualification", "CitizenApplicationApplyViewModel.EducationLevelCode", "A list of the public page, and PublicCareersController refuses what it does not hold."),
        new(InputFieldScanner.UndeclaredCode, "Geography", "AgencyTenantSection.GovernorateCode", "An agency's onboarding manifest, sent by a script: no form holds it."),
        new(InputFieldScanner.UndeclaredCode, "Bank", "RegisterBankAccountViewModel.BankCode", "Payroll's own list of banks (PayrollBankOptions), checked by BankAccountDraft."),
        new(InputFieldScanner.UndeclaredCode, "Bank", "RegisterBankAccountApiRequest.BankCode", "Payroll's own list of banks (PayrollBankOptions), checked by BankAccountDraft."),
        new(InputFieldScanner.OtherDeclaration, "replacedByCode: the page offers reference CatalogKind, the server checks nothing", "ReferenceCatalog/Details.cshtml",
            "The kind is the row's own, known on the page only; the action looks for the replacement in that kind.")
    ];

    /// <summary>Forms of a shared part: the page that holds them says where they go. Their fields are read all the same.</summary>
    public static readonly IReadOnlyList<(string View, string Reason)> UnreadForms =
    [
        ("HR.Core.Web/Views/Competitions/_CompetitionWorkflowPanel.cshtml", "Approve or reject, by the step the panel stands at."),
        ("HR.Core.Web/Views/Shared/_SearchBar.cshtml", "A search of the page that holds it."),
        ("HR.Core.Web/Views/Shared/_WorkflowActionPanel.cshtml", "The controller and the two actions come with the panel's model."),
        ("HR.Core.Web/Views/Shared/_WorkflowRestartPanel.cshtml", "The controller comes with the panel's model."),
        ("HR.Training.Web/Views/Shared/_ArchiveControls.cshtml", "Archive and Restore of the page's own controller."),
        ("Payroll.Web/Views/Shared/_ManualInputDecision.cshtml", "Approve and Reject of the controller its model names."),
        ("HRManagement.Web.Shared/Views/Shared/_HrConfirmModal.cshtml", "The script writes the address of the button that opened it."),
        ("HRManagement.Web.Shared/Views/Shared/_HrSearchBar.cshtml", "A search of the page that holds it."),
        ("HRManagement.Web.Shared/Views/Shared/_ImportBatches.cshtml", "The list of imports of the page's own controller."),
        ("HRManagement.Web.Shared/Views/Shared/_ImportRows.cshtml", "The rows of an import of the page's own controller.")
    ];

    /// <summary>The C# of the web projects, where pages get their lists.</summary>
    private static readonly Lazy<IReadOnlyList<(string Path, string Text)>> Sources = new(() =>
        Directory.EnumerateFiles(Path.Combine(RepoPaths.Root, "src"), "*.cs", SearchOption.AllDirectories)
            .Select(f => Path.GetRelativePath(RepoPaths.Root, f).Replace('\\', '/'))
            .Where(f => Regex.IsMatch(f, @"\.Web/|/HRManagement\.Gateway/") && !Regex.IsMatch(f, "/(?:bin|obj)/"))
            .OrderBy(f => f, StringComparer.Ordinal)
            .Select(f => (f, global::System.IO.File.ReadAllText(Path.Combine(RepoPaths.Root, f), Encoding.UTF8)))
            .ToList());

    private static readonly Lazy<(IReadOnlyList<InputFinding> Findings, IReadOnlyList<ViewForm> Unresolved, int Forms, int Fields)> Repository = new(() =>
    {
        var services = WebAssemblyCatalog.Entries.ToDictionary(e => e.AssemblyName, e => ActionCatalog.Of(e.Service).ToList(), StringComparer.Ordinal);
        var findings = new List<InputFinding>();
        var unresolved = new List<ViewForm>();
        var (forms, fields) = (0, 0);
        foreach (var view in InterfaceTextScanner.ViewFiles())
        {
            var (found, unread) = InputFieldScanner.ScanView(view, InputFieldScanner.Views.Repository,
                services.TryGetValue(InterfaceTextScanner.ProjectOf(view), out var own) ? own : ActionCatalog.Actions);
            findings.AddRange(found);
            unresolved.AddRange(unread);
            var read = InputFieldScanner.Forms(view, InputFieldScanner.Views.Repository);
            (forms, fields) = (forms + read.Count(f => f.Line > 0), fields + read.Sum(f => f.Fields.Count));
        }

        findings.AddRange(InputFieldScanner.UndeclaredCodes(ActionCatalog.Actions));
        findings.AddRange(InputFieldScanner.UnreadRefusals(ActionCatalog.Actions, SourceOf));
        foreach (var file in Sources.Value)
            findings.AddRange(InputFieldScanner.CutLists(file.Path, file.Text));
        return (findings.DistinctBy(f => f.ToString()).ToList(), unresolved, forms, fields);
    });

    /// <summary>The source of a controller: every file of its project that declares a part of the class.</summary>
    private static string? SourceOf(Type controller)
    {
        var project = $"/{controller.Assembly.GetName().Name}/";
        var parts = Sources.Value.Where(f => f.Path.Contains(project, StringComparison.Ordinal) && Regex.IsMatch(f.Text, $@"\bclass\s+{controller.Name}\b"))
            .Select(f => f.Text[Regex.Match(f.Text, $@"\bclass\s+{controller.Name}\b").Index..]).ToList();
        return parts.Count == 0 ? null : string.Join("\n", parts);
    }

    [Fact]
    public void No_form_asks_for_what_a_list_holds_and_no_refusal_is_lost()
    {
        var (findings, _, forms, fields) = Repository.Value;
        output.WriteLine($"{forms} forms, {fields} fields, {findings.Count} findings before the exceptions");
        var defects = findings.Where(f => !Exceptions.Any(e => e.Covers(f))).Select(f => f.ToString()).Order(StringComparer.Ordinal).ToList();
        Assert.True(defects.Count == 0, $"{defects.Count} field(s):\n  " + string.Join("\n  ", defects));
        Assert.True(forms > 400 && fields > 1500, $"Only {forms} forms and {fields} fields were read: the scan no longer sees the views.");
    }

    [Fact]
    public void Every_exception_still_names_a_finding_and_says_why()
    {
        Assert.All(Exceptions, e => Assert.False(string.IsNullOrWhiteSpace(e.Reason), e.ToString()));
        var stale = Exceptions.Where(e => !Repository.Value.Findings.Any(e.Covers)).Select(e => e.ToString()).ToList();
        Assert.True(stale.Count == 0, "An exception of nothing:\n  " + string.Join("\n  ", stale));
        Assert.Equal(Exceptions.Count, Exceptions.Select(e => e.ToString()).Distinct(StringComparer.Ordinal).Count());
    }

    [Fact]
    public void A_form_whose_action_cannot_be_read_is_listed()
    {
        var (_, unresolved, forms, _) = Repository.Value;
        output.WriteLine($"{unresolved.Count} of {forms} forms");
        var unlisted = unresolved.Where(f => !UnreadForms.Any(u => f.View.EndsWith(u.View, StringComparison.Ordinal)))
            .Select(f => $"{f.View}:{f.Line} → {f.Controller}.{f.Action}").ToList();
        Assert.True(unlisted.Count == 0, $"{unlisted.Count} form(s) whose action was not found:\n  " + string.Join("\n  ", unlisted));
        var stale = UnreadForms.Where(u => !unresolved.Any(f => f.View.EndsWith(u.View, StringComparison.Ordinal))).Select(u => u.View).ToList();
        Assert.True(stale.Count == 0, "Listed and read again:\n  " + string.Join("\n  ", stale));
    }
}
