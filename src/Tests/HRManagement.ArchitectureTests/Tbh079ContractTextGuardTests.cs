using System.Reflection;
using System.Text.RegularExpressions;
using HRManagement.MessageContracts.Events;
using HRManagement.TestSupport;

namespace HRManagement.ArchitectureTests;

/// <summary>
/// PLAN-79 (P-7, G-TBH-03, D-79-2): no message carries clinical text and no consumer reads any. Every text member of the three medical
/// contracts is named here as a code or a reference, or is one of the two deprecated members (DEP-2026-004, DEP-2026-005 in the
/// deprecation register: they stay in the contracts, REL-004). HR.Health's publishing code sends those two empty, and no class of the
/// solution outside the contracts reads them from a medical message.
/// </summary>
public sealed class Tbh079ContractTextGuardTests
{
    /// <summary>Each text member of a medical contract, and what it is.</summary>
    private static readonly IReadOnlyDictionary<(Type Contract, string Member), string> NamedTexts = new Dictionary<(Type, string), string>
    {
        [(typeof(IMedicalRecommendationIssued), nameof(IMedicalRecommendationIssued.RecommendationType))] = "code: the recommendation type's enum name",
        [(typeof(IMedicalRecommendationIssued), nameof(IMedicalRecommendationIssued.RecommendationEnum))] = "code: the same enum name",
        [(typeof(IMedicalRecommendationIssued), nameof(IMedicalRecommendationIssued.SourceSystem))] = "code: the publishing service",
        [(typeof(IMedicalDecisionIssued), nameof(IMedicalDecisionIssued.MedicalRef))] = "code: MEDICAL_RETIREMENT, LIMITED_DUTIES, DESK_WORK, COMPENSATION, …",
        [(typeof(IMedicalDecisionIssued), nameof(IMedicalDecisionIssued.SourceSystem))] = "code: the publishing service",
        [(typeof(IMedicalDecisionIssued), nameof(IMedicalDecisionIssued.CorrelationId))] = "reference: the approved report's id",
        [(typeof(IMedicalDecisionIssued), nameof(IMedicalDecisionIssued.LegalReference))] = "reference: a compensation's legal reference (a law's article)",
        [(typeof(IMedicalDecisionRevised), nameof(IMedicalDecisionRevised.OriginalMedicalRef))] = "code: the original decision's code",
        [(typeof(IMedicalDecisionRevised), nameof(IMedicalDecisionRevised.SourceSystem))] = "code: the publishing service",
    };

    /// <summary>The two deprecated free-text members, sent empty and read by nobody.</summary>
    private static readonly IReadOnlyDictionary<Type, string> Deprecated = new Dictionary<Type, string>
    {
        [typeof(IMedicalDecisionIssued)] = nameof(IMedicalDecisionIssued.Notes),
        [typeof(IMedicalRecommendationIssued)] = nameof(IMedicalRecommendationIssued.Details),
    };

    private static readonly Type[] Contracts = [typeof(IMedicalRecommendationIssued), typeof(IMedicalDecisionIssued), typeof(IMedicalDecisionRevised)];

    private static IEnumerable<string> SourceFiles(params string[] under) =>
        Directory.GetFiles(Path.Combine([RepoPaths.Root, .. under]), "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                        && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                        && !f.Contains($"{Path.DirectorySeparatorChar}Migrations{Path.DirectorySeparatorChar}", StringComparison.Ordinal));

    /// <summary>The classes of a source file with their bodies (brace-matched from the class's first brace).</summary>
    private static IEnumerable<(string Name, string Body)> Classes(string source)
    {
        foreach (Match m in Regex.Matches(source, @"\bclass\s+(\w+)[^{;]*\{"))
        {
            var depth = 0;
            var start = m.Index + m.Length - 1;
            for (var i = start; i < source.Length; i++)
            {
                if (source[i] == '{') depth++;
                else if (source[i] == '}' && --depth == 0)
                {
                    yield return (m.Groups[1].Value, source.Substring(m.Index, i - m.Index + 1));
                    break;
                }
            }
        }
    }

    [Fact]
    public void Every_text_member_of_a_medical_contract_is_a_code_a_reference_or_one_of_the_two_deprecated()
    {
        foreach (var contract in Contracts)
        {
            var texts = contract.GetProperties(BindingFlags.Public | BindingFlags.Instance).Where(p => p.PropertyType == typeof(string)).Select(p => p.Name);
            foreach (var member in texts)
            {
                var deprecated = Deprecated.TryGetValue(contract, out var d) && d == member;
                Assert.True(deprecated || NamedTexts.ContainsKey((contract, member)),
                    $"{contract.Name}.{member} is a text member that is neither a named code or reference nor deprecated: a new free-text member carries clinical text out of HR.Health");
            }
        }

        foreach (var ((contract, member), _) in NamedTexts)
            Assert.True(contract.GetProperty(member)?.PropertyType == typeof(string), $"{contract.Name}.{member} is not a text member any more");
    }

    [Fact]
    public void The_two_deprecated_members_are_in_the_deprecation_register()
    {
        var register = System.IO.File.ReadAllText(Path.Combine(RepoPaths.Root, "docs", "rel-compat", "deprecation-register.json"));
        foreach (var (contract, member) in Deprecated)
            Assert.Matches($"\"surface\": \"{contract.Name}\",\\s+\"fieldOrParameter\": \"{member}\"", register);
    }

    [Fact]
    public void HR_Health_publishes_the_two_deprecated_members_empty()
    {
        var publishes = 0;
        foreach (var file in SourceFiles("src", "Services", "HRHealth"))
        {
            var source = System.IO.File.ReadAllText(file);
            foreach (var (contract, member) in Deprecated)
            {
                foreach (Match call in Regex.Matches(source, $@"Publish<{contract.Name}>\(new\s*\{{(?<body>[^}}]*)\}}"))
                {
                    publishes++;
                    var assignments = Regex.Matches(call.Groups["body"].Value, $@"\b{member}\s*=\s*(?<value>[^,\r\n]+)").Select(a => a.Groups["value"].Value.Trim()).ToList();
                    Assert.True(assignments.Count == 1 && assignments[0] == "string.Empty",
                        $"{Path.GetFileName(file)} publishes {contract.Name} with {member} = {string.Join(" | ", assignments.DefaultIfEmpty("(unset)"))}: it is sent empty");
                }
            }
        }

        Assert.True(publishes >= 2, "HR.Health's publishers of the two medical messages were not found");
    }

    [Fact]
    public void No_consumer_in_the_solution_reads_the_two_deprecated_members()
    {
        var offenders = new List<string>();
        var readers = 0;
        // HR.Health is the publisher: its own records' fields of the same names are not the message's.
        var publisher = Path.Combine(RepoPaths.Root, "src", "Services", "HRHealth");
        foreach (var file in SourceFiles("src", "Services").Concat(SourceFiles("src", "Gateway")).Where(f => !f.StartsWith(publisher, StringComparison.Ordinal)))
        {
            var source = System.IO.File.ReadAllText(file);
            foreach (var (contract, member) in Deprecated)
            {
                if (!source.Contains(contract.Name, StringComparison.Ordinal))
                    continue;
                foreach (var (name, body) in Classes(source).Where(c => c.Body.Contains(contract.Name, StringComparison.Ordinal)))
                {
                    readers++;
                    if (Regex.IsMatch(body, $@"\.\s*{member}\b"))
                        offenders.Add($"{Path.GetFileName(file)}: {name} reads {contract.Name}.{member}");
                }
            }
        }

        Assert.True(readers > 0, "no class that uses the medical messages was found");
        Assert.True(offenders.Count == 0, string.Join("; ", offenders));
    }
}
