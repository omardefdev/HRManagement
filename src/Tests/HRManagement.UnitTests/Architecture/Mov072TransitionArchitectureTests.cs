using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace HRManagement.UnitTests.Architecture;

/// <summary>
/// PLAN-72 (P-5): every site in HR.Movements that sets one of the five kinds to an approved, active or executed state is inside
/// the guard — an argument of <c>MovementConflictGuard.ExecuteAtomicAsync</c>, or a method of the same file called from one.
/// A site outside fails by file and line. Read on Roslyn syntax trees: an assignment <c>x.Status = …</c> (or an initializer's
/// <c>Status = …</c>) and an <c>ExecuteUpdate</c>'s <c>SetProperty(x =&gt; x.Status, …)</c>. The seeders write a profile's
/// starting data at start-up, not a decision; the database's constraints hold them (migration MOV072), so they are not sites.
/// </summary>
public class Mov072TransitionArchitectureTests
{
    private static readonly HashSet<string> OpeningStates = new(StringComparer.Ordinal)
    {
        "ApprovalStatus.Approved", "ApprovalStatus.Executed",
        "SecondmentStatus.Approved", "SecondmentStatus.Active",
        "LoanAssignmentStatus.Approved", "LoanAssignmentStatus.Active",
        "DelegationRequestStatus.Approved", "DelegationRequestStatus.Active",
        "PromotionRequestStatus.Approved", "PromotionRequestStatus.Executed",
        // D-72-1: a promotion is open from its submission, so recording one is an opening decision too.
        "PromotionRequestStatus.Pending",
    };

    /// <summary>The start-up seeders (not decisions); every other file of the service is scanned.</summary>
    private static readonly HashSet<string> Seeders = new(StringComparer.Ordinal)
    {
        "src/Services/HRMovements/HR.Movements.Infrastructure/Data/DemoMovementsSeeder.cs",
        "src/Services/HRMovements/HR.Movements.Infrastructure/Data/AcceptanceMovementsSeeder.cs",
    };

    private const string GuardType = "MovementConflictGuard";
    private const string GuardEntry = "ExecuteAtomicAsync";

    private static string RepoRoot
    {
        get
        {
            var dir = new DirectoryInfo(AppContext.BaseDirectory);
            while (dir is not null && !global::System.IO.File.Exists(Path.Combine(dir.FullName, "HRManagement.slnx")))
                dir = dir.Parent;
            return dir?.FullName ?? throw new DirectoryNotFoundException("repo root not found");
        }
    }

    private static IEnumerable<(string Path, string Text)> MovementsSources()
    {
        var root = Path.Combine(RepoRoot, "src", "Services", "HRMovements");
        foreach (var path in Directory.EnumerateFiles(root, "*.cs", SearchOption.AllDirectories))
        {
            var relative = Path.GetRelativePath(RepoRoot, path).Replace('\\', '/');
            if (relative.Contains("/obj/", StringComparison.Ordinal) || relative.Contains("/bin/", StringComparison.Ordinal)
                || relative.Contains("/Migrations/", StringComparison.Ordinal) || Seeders.Contains(relative))
                continue;
            yield return (relative, global::System.IO.File.ReadAllText(path));
        }
    }

    [Fact]
    public void Every_opening_state_change_in_HR_Movements_passes_the_guard()
    {
        var report = Scan(MovementsSources());

        // Transfer approve and execute, the saga's end and the compensation's reopening; secondment approve and activate;
        // loan approve and execute; promotion create, approve and execute; delegation approve and execute.
        Assert.True(report.Guarded >= 13, $"The scanner found only {report.Guarded} guarded sites: it no longer sees the code.");
        Assert.True(report.Violations.Count == 0,
            "A movement's state is set to approved, active or executed outside MovementConflictGuard:\n" + string.Join('\n', report.Violations));
    }

    [Fact]
    public void A_planted_site_outside_the_guard_fails_by_file_and_line()
    {
        const string planted = """
            class Planted(MovementConflictGuard guard)
            {
                async Task Inside(TransferRequest t, MovementsDbContext db) =>
                    await guard.ExecuteAtomicAsync(d, ct => Prepare(ct), async ct => { t.Status = ApprovalStatus.Approved; return null; }, default);
                async Task Helper(SecondmentRequest s) => await guard.ExecuteAtomicAsync(d, p, ct => Apply(s), default);
                Task<string?> Apply(SecondmentRequest s) { s.Status = SecondmentStatus.Active; return null; }
                void Outside(LoanAssignmentRequest l) { l.Status = LoanAssignmentStatus.Active; }
                Task Claim(MovementsDbContext db) => db.TransferRequests.ExecuteUpdateAsync(s => s.SetProperty(x => x.Status, ApprovalStatus.Executed));
                object Seed() => new PromotionRequest { Status = HR.Movements.Domain.Enums.PromotionRequestStatus.Approved };
                void Closing(TransferRequest t) { t.Status = ApprovalStatus.Rejected; }
            }
            """;

        var report = Scan([("planted/Planted.cs", planted)]);

        Assert.Equal(2, report.Guarded);
        Assert.Equal(
            ["planted/Planted.cs:7 l.Status = LoanAssignmentStatus.Active", "planted/Planted.cs:8 SetProperty(x => x.Status, ApprovalStatus.Executed)",
             "planted/Planted.cs:9 Status = HR.Movements.Domain.Enums.PromotionRequestStatus.Approved"],
            report.Violations);
    }

    internal sealed record ScanReport(IReadOnlyList<string> Violations, int Guarded);

    internal static ScanReport Scan(IEnumerable<(string Path, string Text)> sources)
    {
        var violations = new List<string>();
        var guarded = 0;
        foreach (var (path, text) in sources)
        {
            var root = CSharpSyntaxTree.ParseText(text).GetCompilationUnitRoot();
            var guardNames = GuardNames(root);
            var guardCalls = root.DescendantNodes().OfType<InvocationExpressionSyntax>()
                .Where(call => IsGuardCall(call, guardNames))
                .ToList();
            var methodsCalledInside = guardCalls
                .SelectMany(call => call.ArgumentList.DescendantNodes().OfType<InvocationExpressionSyntax>())
                .Select(call => call.Expression switch
                {
                    IdentifierNameSyntax id => id.Identifier.Text,
                    MemberAccessExpressionSyntax { Expression: ThisExpressionSyntax } access => access.Name.Identifier.Text,
                    _ => null,
                })
                .OfType<string>()
                .ToHashSet(StringComparer.Ordinal);

            foreach (var (node, shown) in OpeningSites(root))
            {
                var inside = node.Ancestors().OfType<ArgumentListSyntax>().Any(args => guardCalls.Any(call => call.ArgumentList == args))
                             || (node.Ancestors().OfType<MethodDeclarationSyntax>().FirstOrDefault() is { } method
                                 && methodsCalledInside.Contains(method.Identifier.Text));
                if (inside)
                {
                    guarded++;
                    continue;
                }

                var line = node.GetLocation().GetLineSpan().StartLinePosition.Line + 1;
                violations.Add($"{path}:{line} {shown}");
            }
        }

        return new ScanReport(violations.Order(StringComparer.Ordinal).ToList(), guarded);
    }

    /// <summary>The names a file gives a <c>MovementConflictGuard</c>: fields, properties, parameters (primary constructors too).</summary>
    private static HashSet<string> GuardNames(CompilationUnitSyntax root)
    {
        var names = new HashSet<string>(StringComparer.Ordinal);
        foreach (var parameter in root.DescendantNodes().OfType<ParameterSyntax>())
        {
            if (parameter.Type is { } type && IsGuardType(type))
                names.Add(parameter.Identifier.Text);
        }

        foreach (var field in root.DescendantNodes().OfType<FieldDeclarationSyntax>().Where(f => IsGuardType(f.Declaration.Type)))
        {
            foreach (var variable in field.Declaration.Variables)
                names.Add(variable.Identifier.Text);
        }

        foreach (var property in root.DescendantNodes().OfType<PropertyDeclarationSyntax>().Where(p => IsGuardType(p.Type)))
            names.Add(property.Identifier.Text);
        return names;
    }

    private static bool IsGuardType(TypeSyntax type)
    {
        var text = type.ToString().TrimEnd('?');
        return text == GuardType || text.EndsWith("." + GuardType, StringComparison.Ordinal);
    }

    private static bool IsGuardCall(InvocationExpressionSyntax call, HashSet<string> guardNames) =>
        call.Expression is MemberAccessExpressionSyntax access
        && access.Name.Identifier.Text == GuardEntry
        && access.Expression switch
        {
            IdentifierNameSyntax id => guardNames.Contains(id.Identifier.Text),
            MemberAccessExpressionSyntax { Expression: ThisExpressionSyntax } member => guardNames.Contains(member.Name.Identifier.Text),
            _ => false,
        };

    private static IEnumerable<(SyntaxNode Node, string Shown)> OpeningSites(CompilationUnitSyntax root)
    {
        foreach (var assignment in root.DescendantNodes().OfType<AssignmentExpressionSyntax>())
        {
            var target = assignment.Left switch
            {
                MemberAccessExpressionSyntax access => access.Name.Identifier.Text,
                IdentifierNameSyntax id => id.Identifier.Text,
                _ => null,
            };
            if (target == "Status" && IsOpeningState(assignment.Right))
                yield return (assignment, assignment.ToString());
        }

        foreach (var call in root.DescendantNodes().OfType<InvocationExpressionSyntax>())
        {
            if (call.Expression is not MemberAccessExpressionSyntax { Name.Identifier.Text: "SetProperty" }
                || call.ArgumentList.Arguments.Count != 2)
                continue;
            var selector = call.ArgumentList.Arguments[0].Expression as SimpleLambdaExpressionSyntax;
            if (selector?.Body is MemberAccessExpressionSyntax { Name.Identifier.Text: "Status" } && IsOpeningState(call.ArgumentList.Arguments[1].Expression))
                yield return (call, $"SetProperty({call.ArgumentList.Arguments[0]}, {call.ArgumentList.Arguments[1]})");
        }
    }

    private static bool IsOpeningState(ExpressionSyntax value)
    {
        var text = value.ToString().Replace(" ", string.Empty, StringComparison.Ordinal);
        return OpeningStates.Any(state => text == state || text.EndsWith("." + state, StringComparison.Ordinal));
    }
}
