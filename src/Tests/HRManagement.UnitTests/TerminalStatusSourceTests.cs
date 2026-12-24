using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace HRManagement.UnitTests;

/// <summary>
/// PLAN-61 (§2, rule 2; P-6): read from the source with Roslyn's syntax trees, every way an employee's status is written.
/// <list type="bullet">
/// <item>every call of <c>TryChangeStatus</c> passes a literal <c>StatusChangeSource.X</c>;</item>
/// <item><c>SeparationCompleted</c> only from <c>SeparationCompletedConsumer</c>, <c>LegalLifecycle</c> only from
/// <c>EmployeeLegalLifecycleService</c>;</item>
/// <item>no code outside <c>EmployeeLifecycleService</c> assigns <c>CurrentStatus</c> a terminal value; a computed value is written only
/// in <see cref="ComputedWriters"/>, each with its reason, and the list only shrinks (a named writer that no longer writes fails).</item>
/// </list>
/// The checks are text over the syntax (no types): a planted defect of each kind is refused by the same analysis.
/// </summary>
public sealed class TerminalStatusSourceTests
{
    private static readonly string[] Terminal = ["Terminated", "Retired", "Resigned", "Deceased", "Merged", "Anonymized"];

    /// <summary>The source each restricted value may come from.</summary>
    private static readonly IReadOnlyDictionary<string, string> RestrictedSources = new Dictionary<string, string>
    {
        ["SeparationCompleted"] = "SeparationCompletedConsumer",
        ["LegalLifecycle"] = "EmployeeLegalLifecycleService",
        // PLAN-63 (§4): the one way out of a terminal status, through EmployeeLifecycleService.Rehire only.
        ["Rehire"] = "EmployeeLifecycleService"
    };

    /// <summary>
    /// The places a computed value is assigned to a <c>CurrentStatus</c> in HR.Core, outside <c>EmployeeLifecycleService</c>. Each entry
    /// names its class and method and the receiver written (<c>vm</c>, <c>new Employee</c>…), and why it is not a way to end a service: the
    /// same method writing another receiver (an employee in the edit action) is a finding. The list only shrinks.
    /// </summary>
    public static readonly IReadOnlyDictionary<string, string> ComputedWriters = new Dictionary<string, string>
    {
        ["DemoDataSeeder.BuildEmployees (new Employee)"] = "the demo seed: a new employee's computed status, before any service runs",
        ["AcceptanceDataSeeder.SeedEmployeesAsync (new Employee)"] = "the acceptance seed: a new employee's status from its seed state",
        ["LeaveScheduleReconciler.Transition (employee)"] = "a leave's schedule: Active to OnLeave and back, never terminal (its callers pick only those)",
        // EmployeesController.Edit, the one place named before PLAN-61's review, by receiver: its two view models, never the employee.
        ["EmployeesController.Edit (new EmployeeEditViewModel)"] = "the edit page's view model built from the employee (his status shown), not an employee",
        ["EmployeesController.Edit (vm)"] = "the edit page's view model (the status kept after a refusal), not an employee",
        ["AttendanceCorrectionsController.CreateFormAsync (form)"] = "an attendance correction form's day status (another type), not an employee"
    };

    public sealed record Finding(string File, string Place, string What);

    private static string RepoRoot()
    {
        DirectoryInfo? dir = new(AppContext.BaseDirectory);
        while (dir is not null && !System.IO.File.Exists(System.IO.Path.Combine(dir.FullName, "HRManagement.slnx")))
            dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("Repository root not found.");
    }

    private static IEnumerable<string> Sources(string relative) =>
        Directory.EnumerateFiles(System.IO.Path.Combine(RepoRoot(), relative), "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{System.IO.Path.DirectorySeparatorChar}obj{System.IO.Path.DirectorySeparatorChar}")
                        && !f.Contains($"{System.IO.Path.DirectorySeparatorChar}bin{System.IO.Path.DirectorySeparatorChar}")
                        && !f.Contains($"{System.IO.Path.DirectorySeparatorChar}Migrations{System.IO.Path.DirectorySeparatorChar}"));

    private static string Place(SyntaxNode node)
    {
        var type = node.Ancestors().OfType<TypeDeclarationSyntax>().FirstOrDefault()?.Identifier.Text ?? "?";
        var method = node.Ancestors().OfType<MethodDeclarationSyntax>().FirstOrDefault()?.Identifier.Text
                     ?? node.Ancestors().OfType<LocalFunctionStatementSyntax>().FirstOrDefault()?.Identifier.Text
                     ?? node.Ancestors().OfType<ConstructorDeclarationSyntax>().FirstOrDefault()?.Identifier.Text
                     ?? "?";
        return $"{type}.{method}";
    }

    /// <summary>What a <c>CurrentStatus</c> assignment writes: the member access's receiver (<c>vm</c>), or the object an initializer
    /// creates (<c>new Employee</c>).</summary>
    private static string Receiver(AssignmentExpressionSyntax assignment) => assignment.Left switch
    {
        MemberAccessExpressionSyntax m => m.Expression.ToString(),
        _ => assignment.Ancestors().OfType<BaseObjectCreationExpressionSyntax>().FirstOrDefault() switch
        {
            ObjectCreationExpressionSyntax o => $"new {o.Type}",
            { } other => other.ToString().Split('{')[0].Trim(),
            null => "?"
        }
    };

    /// <summary>The calls of <c>TryChangeStatus</c> in <paramref name="code"/>: each with its place and its literal source, or a finding.</summary>
    public static (List<(string Place, string Source)> Calls, List<Finding> Findings) AnalyzeCalls(string file, string code)
    {
        var calls = new List<(string, string)>();
        var findings = new List<Finding>();
        var root = CSharpSyntaxTree.ParseText(code).GetRoot();
        foreach (var call in root.DescendantNodes().OfType<InvocationExpressionSyntax>())
        {
            var name = call.Expression switch
            {
                MemberAccessExpressionSyntax m => m.Name.Identifier.Text,
                IdentifierNameSyntax i => i.Identifier.Text,
                _ => null
            };
            if (name != "TryChangeStatus")
                continue;

            var place = Place(call);
            var args = call.ArgumentList.Arguments;
            var source = args.FirstOrDefault(a => a.NameColon?.Name.Identifier.Text == "source")
                         ?? (args.Count > 5 && args[5].NameColon is null ? args[5] : null);
            if (source?.Expression is MemberAccessExpressionSyntax { Expression: IdentifierNameSyntax { Identifier.Text: "StatusChangeSource" } } literal)
            {
                var value = literal.Name.Identifier.Text;
                calls.Add((place, value));
                var type = place.Split('.')[0];
                if (RestrictedSources.TryGetValue(value, out var owner) && owner != type)
                    findings.Add(new Finding(file, place, $"StatusChangeSource.{value} outside {owner}"));
            }
            else
            {
                findings.Add(new Finding(file, place, "TryChangeStatus without a literal StatusChangeSource"));
            }
        }

        return (calls, findings);
    }

    /// <summary>The writes of a <c>CurrentStatus</c> in <paramref name="code"/>: a terminal literal anywhere but the lifecycle service, or a
    /// computed value outside <see cref="ComputedWriters"/>, is a finding; the places of computed writes are returned.</summary>
    public static (List<string> ComputedPlaces, List<Finding> Findings) AnalyzeWrites(string file, string code)
    {
        var computed = new List<string>();
        var findings = new List<Finding>();
        var root = CSharpSyntaxTree.ParseText(code).GetRoot();
        foreach (var assignment in root.DescendantNodes().OfType<AssignmentExpressionSyntax>().Where(a => a.IsKind(SyntaxKind.SimpleAssignmentExpression)))
        {
            var target = assignment.Left switch
            {
                MemberAccessExpressionSyntax m => m.Name.Identifier.Text,
                IdentifierNameSyntax i => i.Identifier.Text,
                _ => null
            };
            if (target != "CurrentStatus")
                continue;

            var place = Place(assignment);
            if (place.StartsWith("EmployeeLifecycleService.", StringComparison.Ordinal))
                continue;
            place = $"{place} ({Receiver(assignment)})";

            // A literal of an enum is «EnumType.Value»: the type's name is PascalCase and ends with «Status» (EmploymentStatus,
            // DailyAttendanceStatus…). «vm.CurrentStatus» or «request.Status» is a computed value, judged below.
            if (assignment.Right is MemberAccessExpressionSyntax { Expression: IdentifierNameSyntax enumType } member
                && char.IsUpper(enumType.Identifier.Text[0])
                && enumType.Identifier.Text.EndsWith("Status", StringComparison.Ordinal))
            {
                // A literal of an enum: an employee's status is judged; another type's status (an attendance day, a request) is not his.
                if (enumType.Identifier.Text == "EmploymentStatus" && Terminal.Contains(member.Name.Identifier.Text))
                    findings.Add(new Finding(file, place, $"CurrentStatus = EmploymentStatus.{member.Name.Identifier.Text}"));
                continue;
            }

            computed.Add(place);
            if (!ComputedWriters.ContainsKey(place))
                findings.Add(new Finding(file, place, $"CurrentStatus = {assignment.Right} (a computed value outside the named list)"));
        }

        return (computed, findings);
    }

    [Fact]
    public void Every_status_change_names_its_source_and_only_the_journey_ends_a_service()
    {
        var calls = new List<(string Place, string Source)>();
        var findings = new List<Finding>();
        foreach (var file in Sources("src/Services").Concat(Sources("src/Shared")))
        {
            var (c, f) = AnalyzeCalls(file, System.IO.File.ReadAllText(file));
            calls.AddRange(c);
            findings.AddRange(f);
        }

        Assert.True(findings.Count == 0, string.Join(Environment.NewLine, findings.Select(f => $"{f.File}: {f.Place}: {f.What}")));
        // The callers PLAN-61 names, each with its literal source (§2).
        Assert.Contains(("SeparationCompletedConsumer.Consume", "SeparationCompleted"), calls);
        Assert.Contains(("EmployeesController.Edit", "ManualEdit"), calls);
        Assert.Contains(("EmployeeCorrectionService.ApplyApproved", "Correction"), calls);
        Assert.Equal(3, calls.Count(c => c.Source == "LegalLifecycle"));
        Assert.DoesNotContain(calls, c => c.Place.StartsWith("MedicalRecommendationIssuedConsumer.", StringComparison.Ordinal));
        // PLAN-78 (P-8, D-TBH-1): a committee's decision changes no status in HR.Core either — not even a return to work.
        Assert.DoesNotContain(calls, c => c.Place.StartsWith("MedicalDecisionIssuedConsumer.", StringComparison.Ordinal));
    }

    [Fact]
    public void No_code_but_the_lifecycle_service_writes_a_terminal_status_and_the_computed_writers_are_named()
    {
        var computed = new List<string>();
        var findings = new List<Finding>();
        foreach (var file in Sources("src/Services/HRCore"))
        {
            var (c, f) = AnalyzeWrites(file, System.IO.File.ReadAllText(file));
            computed.AddRange(c);
            findings.AddRange(f);
        }

        Assert.True(findings.Count == 0, string.Join(Environment.NewLine, findings.Select(f => $"{f.File}: {f.Place}: {f.What}")));
        // The list only shrinks: a named writer that no longer writes is taken off the list.
        var stale = ComputedWriters.Keys.Where(k => !computed.Contains(k)).ToList();
        Assert.True(stale.Count == 0, "No longer a computed writer, remove from the list: " + string.Join(", ", stale));
    }

    // ── The guard's own negative cases.

    [Fact]
    public void A_call_without_a_literal_source_is_refused()
    {
        var (_, findings) = AnalyzeCalls("planted.cs", """
            class Anywhere { void M(StatusChangeSource s) { EmployeeLifecycleService.TryChangeStatus(e, EmploymentStatus.Active, "r", null, h, s); } }
            """);
        Assert.Contains(findings, f => f.What.Contains("without a literal", StringComparison.Ordinal));
    }

    [Fact]
    public void A_call_with_no_source_at_all_is_refused()
    {
        var (_, findings) = AnalyzeCalls("planted.cs", """
            class Anywhere { void M() { EmployeeLifecycleService.TryChangeStatus(e, EmploymentStatus.Active, "r", null, h); } }
            """);
        Assert.Single(findings);
    }

    [Theory]
    [InlineData("SeparationCompleted")]
    [InlineData("LegalLifecycle")]
    public void A_restricted_source_from_another_class_is_refused(string source)
    {
        var (_, findings) = AnalyzeCalls("planted.cs", $$"""
            class MedicalDecisionIssuedConsumer { void Consume() { EmployeeLifecycleService.TryChangeStatus(e, EmploymentStatus.Retired, "r", null, h, StatusChangeSource.{{source}}); } }
            """);
        Assert.Contains(findings, f => f.What.Contains($"StatusChangeSource.{source} outside", StringComparison.Ordinal));
    }

    [Fact]
    public void A_named_source_argument_counts_as_literal()
    {
        var (calls, findings) = AnalyzeCalls("planted.cs", """
            class SeparationCompletedConsumer { void Consume() { EmployeeLifecycleService.TryChangeStatus(e, t, "r", null, h, allowAdminOverride: false, source: StatusChangeSource.SeparationCompleted); } }
            """);
        Assert.Empty(findings);
        Assert.Single(calls);
    }

    [Theory]
    [InlineData("Retired")]
    [InlineData("Terminated")]
    [InlineData("Deceased")]
    [InlineData("Anonymized")]
    public void A_terminal_literal_written_outside_the_service_is_refused(string status)
    {
        var (_, findings) = AnalyzeWrites("planted.cs", $$"""
            class SomeConsumer { void Consume() { employee.CurrentStatus = EmploymentStatus.{{status}}; } }
            """);
        Assert.Single(findings);
        var (_, initializer) = AnalyzeWrites("planted.cs", $$"""
            class SomeImport { void Run() { var e = new Employee { CurrentStatus = EmploymentStatus.{{status}} }; } }
            """);
        Assert.Single(initializer);
    }

    [Fact]
    public void A_computed_write_outside_the_list_is_refused_and_a_non_terminal_literal_is_not()
    {
        var (_, computed) = AnalyzeWrites("planted.cs", """
            class SomeConsumer { void Consume(EmploymentStatus s) { employee.CurrentStatus = s; } }
            """);
        Assert.Single(computed);
        var (_, literal) = AnalyzeWrites("planted.cs", """
            class SomeConsumer { void Consume() { employee.CurrentStatus = EmploymentStatus.OnLeave; day.CurrentStatus = DailyAttendanceStatus.Absent; } }
            """);
        Assert.Empty(literal);
        var (_, inside) = AnalyzeWrites("planted.cs", """
            static class EmployeeLifecycleService { static void TryChangeStatus(Employee employee, EmploymentStatus newStatus) { employee.CurrentStatus = newStatus; } }
            """);
        Assert.Empty(inside);
    }

    /// <summary>
    /// The review's case: a listed method writing another receiver. The edit action may write its view model, not the employee — the old
    /// else-branch (<c>employee.CurrentStatus = vm.CurrentStatus</c>) would make old equal new before the source rule is judged.
    /// </summary>
    [Fact]
    public void A_listed_method_writing_an_employee_instead_of_its_view_model_is_refused()
    {
        var (_, findings) = AnalyzeWrites("planted.cs", """
            class EmployeesController { void Edit(EmployeeEditViewModel vm) { employee.CurrentStatus = vm.CurrentStatus; } }
            """);
        Assert.Contains(findings, f => f.Place == "EmployeesController.Edit (employee)");
        var (_, allowed) = AnalyzeWrites("planted.cs", """
            class EmployeesController { void Edit(EmployeeEditViewModel vm, EmploymentStatus oldStatus) { vm.CurrentStatus = oldStatus; } }
            """);
        Assert.Empty(allowed);
    }
}
