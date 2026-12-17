using HRManagement.TestSupport;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace HRManagement.UnitTests.Architecture;

/// <summary>
/// PLAN-73 (P-4): <b>one point of application</b> for a movement's pay effect in Payroll, on Roslyn syntax trees of
/// <c>src/Services/Payroll</c>:
/// <list type="bullet">
/// <item><b>M1</b> only <c>TransferPartyConsumer</c> and <c>SecondmentPartyConsumer</c> (the saga's party step) call the service's apply
/// or compensate methods;</item>
/// <item><b>M2</b> only <c>MovementPayEffectService</c> names the source <c>PayProfileChangeSource.Transfer</c> (the planner's read-only
/// <c>CheckAsync</c> probe aside), so nothing else gives the applier a transfer's change;</item>
/// <item><b>M3</b> no consumer of a movement's message, and neither the service nor the planner, makes a <c>PayrollAdjustment</c> — a
/// movement pays nothing once-off;</item>
/// <item><b>M4</b> a final event's consumer (<c>ITransferExecuted</c>, <c>ISecondmentExecuted</c>) reaches no applier and no mediator
/// command: it checks and counts.</item>
/// </list>
/// PLAN-74 (P-8): the promotion is the third kind — <c>PromotionPartyConsumer</c> is the third caller, only the service (and the planner's
/// probe) names the source <c>PayProfileChangeSource.Promotion</c>, and <c>IPromotionExecuted</c>'s consumer applies nothing.
/// A planted violation is reported by file and line.
/// </summary>
public sealed class Mov073SingleApplyArchitectureTests
{
    private static readonly HashSet<string> PartySteps = new(StringComparer.Ordinal)
    {
        "TransferPartyConsumer", "SecondmentPartyConsumer", "PromotionPartyConsumer",
    };

    private static readonly HashSet<string> ApplyMethods = new(StringComparer.Ordinal)
    {
        "ApplyTransferAsync", "CompensateTransferAsync", "ApplySecondmentAsync", "CompensateSecondmentAsync",
        "ApplyPromotionAsync", "CompensatePromotionAsync",
    };

    private static readonly HashSet<string> MovementMessages = new(StringComparer.Ordinal)
    {
        "IExecuteTransferParty", "ITransferExecuted", "IExecuteSecondmentParty", "ISecondmentExecuted",
        "IExecutePromotionParty", "IPromotionExecuted",
    };

    private static readonly HashSet<string> FinalEvents = new(StringComparer.Ordinal) { "ITransferExecuted", "ISecondmentExecuted", "IPromotionExecuted" };

    /// <summary>The classes allowed to name the source «نقل», each with its reason.</summary>
    private static readonly IReadOnlyDictionary<string, string> TransferSourceNamers = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["MovementPayEffectService"] = "PLAN-73: the one point of application",
        ["MovementPayPlanner"] = "PLAN-73: the applier's CheckAsync of a transfer's date, read-only (the estimate and the party step)",
    };

    /// <summary>PLAN-74: the classes allowed to name the source «ترفيع», each with its reason.</summary>
    private static readonly IReadOnlyDictionary<string, string> PromotionSourceNamers = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["MovementPayEffectService"] = "PLAN-74: the one point of application of a promotion's pay",
        ["MovementPayPlanner"] = "PLAN-74: the applier's CheckAsync of a promotion's date, read-only (the estimate and the party step)",
    };

    private static readonly HashSet<string> AppliersAndCommands = new(StringComparer.Ordinal)
    {
        "ApplySystemChangeAsync", "StageSystemChangeAsync", "ApplyAsync", "Send",
    };

    public sealed record Violation(string Rule, string File, int Line, string What)
    {
        public override string ToString() => $"{Rule} {File}:{Line} {What}";
    }

    public static IReadOnlyList<Violation> Scan(IEnumerable<(string Path, string Text)> sources)
    {
        var violations = new List<Violation>();
        foreach (var (path, text) in sources)
        {
            var root = CSharpSyntaxTree.ParseText(text, path: path).GetRoot();
            foreach (var type in root.DescendantNodes().OfType<ClassDeclarationSyntax>())
            {
                var name = type.Identifier.Text;
                var consumed = (type.BaseList?.Types ?? default)
                    .Select(t => t.Type)
                    .OfType<GenericNameSyntax>()
                    .Where(g => g.Identifier.Text == "IConsumer")
                    .Select(g => g.TypeArgumentList.Arguments.FirstOrDefault()?.ToString() ?? string.Empty)
                    .ToHashSet(StringComparer.Ordinal);
                var movementConsumer = consumed.Overlaps(MovementMessages);
                var finalConsumer = consumed.Overlaps(FinalEvents);
                var movementCode = movementConsumer || name is "MovementPayEffectService" or "MovementPayPlanner";

                foreach (var node in type.DescendantNodes())
                {
                    var line = node.GetLocation().GetLineSpan().StartLinePosition.Line + 1;
                    switch (node)
                    {
                        case InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax access }:
                            {
                                var method = access.Name.Identifier.Text;
                                if (ApplyMethods.Contains(method) && !PartySteps.Contains(name) && name != "MovementPayEffectService")
                                    violations.Add(new Violation("M1", path, line, $"{name} calls {method}: only the saga's party consumers apply a movement's pay"));
                                if (finalConsumer && (AppliersAndCommands.Contains(method) || ApplyMethods.Contains(method)))
                                    violations.Add(new Violation("M4", path, line, $"{name} consumes a final event and calls {method}: the final event applies nothing"));
                                break;
                            }

                        case MemberAccessExpressionSyntax { Expression: IdentifierNameSyntax { Identifier.Text: "PayProfileChangeSource" }, Name.Identifier.Text: "Transfer" }
                            when !TransferSourceNamers.ContainsKey(name):
                            violations.Add(new Violation("M2", path, line, $"{name} names PayProfileChangeSource.Transfer: only MovementPayEffectService applies a transfer"));
                            break;

                        case MemberAccessExpressionSyntax { Expression: IdentifierNameSyntax { Identifier.Text: "PayProfileChangeSource" }, Name.Identifier.Text: "Promotion" }
                            when !PromotionSourceNamers.ContainsKey(name):
                            violations.Add(new Violation("M2", path, line, $"{name} names PayProfileChangeSource.Promotion: only MovementPayEffectService applies a promotion"));
                            break;

                        case IdentifierNameSyntax { Identifier.Text: "PayrollAdjustment" or "PayrollAdjustments" } when movementCode:
                            violations.Add(new Violation("M3", path, line, $"{name} touches a PayrollAdjustment: a movement makes no one-off payment"));
                            break;
                    }
                }
            }
        }

        return violations;
    }

    private static IEnumerable<(string Path, string Text)> PayrollSources()
    {
        var root = Path.Combine(RepoPaths.Root, "src", "Services", "Payroll");
        foreach (var file in Directory.EnumerateFiles(root, "*.cs", SearchOption.AllDirectories))
        {
            var relative = Path.GetRelativePath(RepoPaths.Root, file).Replace('\\', '/');
            if (relative.Contains("/bin/", StringComparison.Ordinal) || relative.Contains("/obj/", StringComparison.Ordinal)
                || relative.Contains("/Migrations/", StringComparison.Ordinal))
                continue;
            yield return (relative, global::System.IO.File.ReadAllText(file));
        }
    }

    [Fact]
    public void Payroll_has_one_point_of_application_for_a_movement_pay_effect()
    {
        var violations = Scan(PayrollSources());
        Assert.True(violations.Count == 0, string.Join(Environment.NewLine, violations));
    }

    [Fact]
    public void The_party_consumers_and_the_service_exist_where_the_rule_names_them()
    {
        var sources = PayrollSources().ToList();
        string Holder(string type) => Assert.Single(sources, s => s.Text.Contains($"class {type}", StringComparison.Ordinal)).Path;
        Assert.EndsWith("Payroll.Infrastructure/Consumers/PayrollEventConsumers.cs", Holder("TransferPartyConsumer"), StringComparison.Ordinal);
        Assert.EndsWith("Payroll.Application/Features/Movements/MovementPayEffectService.cs", Holder("MovementPayEffectService"), StringComparison.Ordinal);
        Assert.All(TransferSourceNamers.Values, reason => Assert.False(string.IsNullOrWhiteSpace(reason)));
        // The final events' consumers are there, and reach the service's check only.
        var consumers = sources.Single(s => s.Path.EndsWith("PayrollEventConsumers.cs", StringComparison.Ordinal)).Text;
        Assert.Contains("class TransferExecutedConsumer(MovementPayEffectService service", consumers, StringComparison.Ordinal);
        Assert.Contains("class SecondmentExecutedConsumer(MovementPayEffectService service", consumers, StringComparison.Ordinal);
        Assert.Contains("class PromotionExecutedConsumer(MovementPayEffectService service", consumers, StringComparison.Ordinal);
        Assert.Contains("class PromotionPartyConsumer(MovementPayEffectService service)", consumers, StringComparison.Ordinal);
        Assert.All(PromotionSourceNamers.Values, reason => Assert.False(string.IsNullOrWhiteSpace(reason)));
        Assert.DoesNotContain("HandleTransferExecutedCommand", consumers, StringComparison.Ordinal);
        Assert.DoesNotContain("HandleSecondmentExecutedCommand", consumers, StringComparison.Ordinal);
    }

    [Fact]
    public void A_planted_second_application_is_reported_by_file_and_line()
    {
        const string planted = """
            public class TransferExecutedConsumer(MovementPayEffectService service, IPayProfileChangeApplier applier) : IConsumer<ITransferExecuted>
            {
                public async Task Consume(ConsumeContext<ITransferExecuted> context)
                {
                    await service.ApplyTransferAsync(null!, context.CancellationToken);
                    await applier.ApplySystemChangeAsync(default, default, PayProfileChangeSource.Transfer, null, 1m, null, default);
                    await repository.AddAsync(new PayrollAdjustment { Amount = 1m }, default);
                }
            }

            public class SomeHandler
            {
                public Task Run(IPayProfileChangeApplier applier) =>
                    applier.ApplySystemChangeAsync(default, default, PayProfileChangeSource.Transfer, null, 1m, null, default);
            }
            """;

        var violations = Scan([("planted/Planted.cs", planted)]);

        Assert.Contains(violations, v => v is { Rule: "M1", File: "planted/Planted.cs", Line: 5 });
        Assert.Contains(violations, v => v is { Rule: "M4", Line: 5 });
        Assert.Contains(violations, v => v is { Rule: "M4", Line: 6 });
        Assert.Contains(violations, v => v is { Rule: "M2", Line: 6 });
        Assert.Contains(violations, v => v is { Rule: "M3", Line: 7 });
        Assert.Contains(violations, v => v is { Rule: "M2", Line: 14 });
        Assert.All(violations, v => Assert.Contains("planted/Planted.cs:", v.ToString(), StringComparison.Ordinal));
    }

    [Fact]
    public void A_planted_second_application_of_a_promotion_is_reported_by_file_and_line()
    {
        const string planted = """
            public class PromotionExecutedConsumer(MovementPayEffectService service, IPayProfileChangeApplier applier) : IConsumer<IPromotionExecuted>
            {
                public async Task Consume(ConsumeContext<IPromotionExecuted> context)
                {
                    await service.ApplyPromotionAsync(null!, context.CancellationToken);
                    await applier.StageSystemChangeAsync(new PayProfileSystemChange(default, default, PayProfileChangeSource.Promotion, null, 1m, null, default), default);
                    await repository.AddAsync(new PayrollAdjustment { Amount = 1m }, default);
                }
            }

            public class PromotionShortcut
            {
                public Task Run(MovementPayEffectService service) => service.CompensatePromotionAsync(default, default, default, default);
            }
            """;

        var violations = Scan([("planted/Promotion.cs", planted)]);

        Assert.Contains(violations, v => v is { Rule: "M1", File: "planted/Promotion.cs", Line: 5 });
        Assert.Contains(violations, v => v is { Rule: "M4", Line: 5 });
        Assert.Contains(violations, v => v is { Rule: "M4", Line: 6 });
        Assert.Contains(violations, v => v is { Rule: "M2", Line: 6 });
        Assert.Contains(violations, v => v is { Rule: "M3", Line: 7 });
        Assert.Contains(violations, v => v is { Rule: "M1", Line: 13 });
    }
}
