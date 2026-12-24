using System.Reflection;
using System.Text.RegularExpressions;
using HR.Health.Domain.Services;
using HR.Health.Infrastructure.Data;
using HRManagement.ServiceDefaults;
using HRManagement.SharedKernel;
using HRManagement.TestSupport;
using Microsoft.EntityFrameworkCore;

namespace HRManagement.ArchitectureTests;

/// <summary>
/// PLAN-79 (P-4, G-TBH-03): clinical data is for clinicians alone, read from the one table of HR.Health's clinical data
/// (<see cref="ClinicalDataCatalog"/>). Every action of a controller that reads a clinical entity carries the clinical policy or one of the
/// committee's — the module's root is its one named exception, which checks the clinical policy inside the action. No other controller
/// reads a clinical entity's set (the dashboard's counts are the one named exception, behind the policy in the action), and no
/// administrative page or model carries an accident's medical description. Every clinical field is redacted from the audit log, and every
/// text field of a clinical entity is in the table, as clinical or as administrative with its reason.
/// </summary>
public sealed class Tbh079ClinicalPolicyArchitectureTests
{
    private const string Service = "hr-health";

    /// <summary>The policies a clinical page may carry: the clinical policy, the committee's pages and the director's acts.</summary>
    private static readonly IReadOnlySet<string> ClinicalPolicies = new HashSet<string>(StringComparer.Ordinal)
    {
        HrManagementPolicies.HrHealthClinical,
        HrManagementPolicies.HrHealthCommitteeAccess,
        HrManagementPolicies.HrHealthDirector,
    };

    /// <summary>The module's root (PLAN-78, P-6): it answers 200 to a clinician and redirects anyone else, so its policy is checked inside.</summary>
    private static readonly IReadOnlyDictionary<string, string> PolicyInsideTheAction = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["MedicalRecommendations.Index"] = "the module's root: the clinical policy is checked in the action, which redirects whoever fails it to the dashboard",
    };

    /// <summary>Controllers that read a clinical entity's set without being clinical pages, each with its reason.</summary>
    private static readonly IReadOnlyDictionary<string, string> CountReaders = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["Dashboard"] = "two counts (medical records, periodic checks), read and shown only when the user passes the clinical policy",
    };

    private static string ControllersFolder =>
        Path.Combine(RepoPaths.Root, "src", "Services", "HRHealth", "HR.Health.Web", "Controllers");

    private static string ViewsFolder =>
        Path.Combine(RepoPaths.Root, "src", "Services", "HRHealth", "HR.Health.Web", "Views");

    /// <summary>The name of each entity's set on <see cref="HealthDbContext"/>.</summary>
    private static IReadOnlyDictionary<Type, string> SetNames() =>
        typeof(HealthDbContext).GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(p => p.PropertyType.IsGenericType && p.PropertyType.GetGenericTypeDefinition() == typeof(DbSet<>))
            .ToDictionary(p => p.PropertyType.GetGenericArguments()[0], p => p.Name);

    /// <summary>Each controller's source, by its name without the suffix (one controller per file).</summary>
    private static IReadOnlyDictionary<string, string> ControllerSources() =>
        Directory.GetFiles(ControllersFolder, "*Controller.cs")
            .ToDictionary(f => Path.GetFileNameWithoutExtension(f)[..^"Controller".Length], System.IO.File.ReadAllText, StringComparer.Ordinal);

    [Fact]
    public void Each_controller_file_holds_the_one_controller_it_is_named_after()
    {
        foreach (var (name, source) in ControllerSources())
        {
            var classes = Regex.Matches(source, @"\bclass\s+(\w+Controller)\b").Select(m => m.Groups[1].Value).ToList();
            Assert.Equal([name + "Controller"], classes);
        }

        Assert.DoesNotContain(Directory.GetFiles(ControllersFolder, "*.cs"), f => !f.EndsWith("Controller.cs", StringComparison.Ordinal));
    }

    [Fact]
    public void Every_action_of_a_clinical_controller_carries_the_clinical_policy_or_one_of_the_committees()
    {
        var actions = ActionCatalog.Of(Service).ToList();
        var offenders = new List<string>();
        foreach (var controller in ClinicalDataCatalog.ClinicalControllers)
        {
            var own = actions.Where(a => a.ControllerName == controller).ToList();
            Assert.True(own.Count > 0, $"{controller}: the catalog names a controller HR.Health does not have");
            foreach (var action in own)
            {
                if (PolicyInsideTheAction.ContainsKey(action.Key))
                    continue;
                // The class's policy and the action's both apply: one clinical policy among them is enough, none of them may be weaker alone.
                if (!action.AllPolicies.Any(ClinicalPolicies.Contains))
                    offenders.Add($"{action.Key} ({string.Join(", ", action.AllPolicies.DefaultIfEmpty("module policy only"))})");
            }
        }

        Assert.True(offenders.Count == 0, "These actions read or write clinical data without the clinical policy: " + string.Join("; ", offenders));
    }

    [Fact]
    public void The_root_that_checks_the_policy_inside_is_still_the_modules_root()
    {
        var root = ActionCatalog.Of(Service).Single(a => a.Key == "MedicalRecommendations.Index");
        Assert.DoesNotContain(root.AllPolicies, ClinicalPolicies.Contains);
        var source = ControllerSources()["MedicalRecommendations"];
        var index = source[source.IndexOf("public async Task<IActionResult> Index()", StringComparison.Ordinal)..];
        index = index[..index.IndexOf("\n    }", StringComparison.Ordinal)];
        Assert.Contains("HrManagementPolicies.HrHealthClinical", index, StringComparison.Ordinal);
        Assert.Contains("RedirectToAction(\"Index\", \"Dashboard\")", index, StringComparison.Ordinal);
    }

    [Fact]
    public void No_other_controller_reads_a_clinical_entity()
    {
        var sets = SetNames();
        var offenders = new List<string>();
        foreach (var (controller, source) in ControllerSources())
        {
            foreach (var entity in ClinicalDataCatalog.Entities.Where(e => !e.AdministrativeRecord))
            {
                var set = sets[entity.EntityType];
                var reads = Regex.IsMatch(source, $@"\bdb\.{set}\b") || source.Contains($"Set<{entity.EntityType.Name}>", StringComparison.Ordinal);
                if (!reads || entity.Controllers.Contains(controller) || CountReaders.ContainsKey(controller))
                    continue;
                offenders.Add($"{controller} reads {set}");
            }
        }

        Assert.True(offenders.Count == 0, "Only the catalog's clinical controllers read clinical entities: " + string.Join("; ", offenders));
        foreach (var (controller, _) in CountReaders)
        {
            var source = ControllerSources()[controller];
            Assert.Contains("HrManagementPolicies.HrHealthClinical", source, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void An_administrative_records_clinical_field_is_read_by_its_clinical_controller_and_by_no_administrative_page_or_model()
    {
        foreach (var entity in ClinicalDataCatalog.Entities.Where(e => e.AdministrativeRecord))
        {
            foreach (var field in entity.ClinicalFields)
            {
                var readers = ControllerSources().Where(kv => Regex.IsMatch(kv.Value, $@"\.{field}\b")).Select(kv => kv.Key).ToList();
                Assert.All(readers, r => Assert.Contains(r, entity.Controllers));

                var views = Directory.GetFiles(ViewsFolder, "*.cshtml", SearchOption.AllDirectories)
                    .Where(f => Regex.IsMatch(System.IO.File.ReadAllText(f), $@"\b{field}\b"))
                    .Select(f => Path.GetRelativePath(ViewsFolder, f).Replace('\\', '/'))
                    .ToList();
                Assert.All(views, v => Assert.True(entity.Controllers.Any(c => v.StartsWith(c + "/", StringComparison.Ordinal)),
                    $"{v} shows {entity.EntityType.Name}.{field}, which only its clinical page may show"));

                // No model of the web project other than the clinical page's input carries the field.
                var models = typeof(HR.Health.Web.Models.WorkplaceAccidentView).Assembly.GetTypes()
                    .Where(t => t.Namespace == "HR.Health.Web.Models" && t.GetProperty(field) is not null)
                    .Select(t => t.Name)
                    .ToList();
                Assert.Equal([nameof(HR.Health.Web.Models.WorkplaceAccidentMedicalInput)], models);
            }
        }
    }

    [Fact]
    public void Every_clinical_field_is_redacted_from_the_audit_log()
    {
        foreach (var entity in ClinicalDataCatalog.Entities)
            foreach (var field in entity.ClinicalFields)
            {
                var property = entity.EntityType.GetProperty(field);
                Assert.True(property is not null, $"{entity.EntityType.Name}.{field} does not exist");
                Assert.True(property!.PropertyType == typeof(string), $"{entity.EntityType.Name}.{field} is not a text");
                Assert.True(property.IsDefined(typeof(AuditRedactAttribute), inherit: true), $"{entity.EntityType.Name}.{field} is not [AuditRedact]");
            }
    }

    [Fact]
    public void Every_text_field_of_a_clinical_entity_is_named_clinical_or_administrative_with_its_reason()
    {
        foreach (var entity in ClinicalDataCatalog.Entities)
        {
            var texts = entity.EntityType.GetProperties(BindingFlags.Public | BindingFlags.Instance)
                .Where(p => p.PropertyType == typeof(string) && p.CanWrite)
                .Select(p => p.Name)
                .ToHashSet(StringComparer.Ordinal);
            var named = entity.ClinicalFields.Concat(entity.AdministrativeTextFields.Keys).ToHashSet(StringComparer.Ordinal);
            Assert.True(texts.SetEquals(named),
                $"{entity.EntityType.Name}: unnamed text fields [{string.Join(", ", texts.Except(named))}], unknown names [{string.Join(", ", named.Except(texts))}]");
            Assert.Empty(entity.ClinicalFields.Intersect(entity.AdministrativeTextFields.Keys));
            Assert.All(entity.AdministrativeTextFields, kv => Assert.False(string.IsNullOrWhiteSpace(kv.Value), $"{entity.EntityType.Name}.{kv.Key}: no reason"));
        }
    }

    /// <summary>PLAN-79 (P-9): a clinical field is a protected value in the database — nothing filters, sorts or groups by one.</summary>
    [Fact]
    public void Nothing_searches_or_sorts_by_a_clinical_field()
    {
        var fields = ClinicalDataCatalog.Entities.SelectMany(e => e.ClinicalFields).ToHashSet(StringComparer.Ordinal);
        var call = new Regex(@"\.(Where|OrderBy|OrderByDescending|ThenBy|ThenByDescending|GroupBy|Any|All|Count|First|FirstOrDefault|Single|SingleOrDefault|Min|Max)(Async)?\(\s*(?<p>\w+)\s*=>(?<body>[^;]*?)\)\s*[;.)\n]");
        var offenders = new List<string>();
        var root = Path.Combine(RepoPaths.Root, "src", "Services", "HRHealth");
        foreach (var file in Directory.GetFiles(root, "*.cs", SearchOption.AllDirectories)
                     .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                                 && !f.Contains($"{Path.DirectorySeparatorChar}Migrations{Path.DirectorySeparatorChar}", StringComparison.Ordinal)))
        {
            foreach (Match m in call.Matches(System.IO.File.ReadAllText(file)))
            {
                var parameter = m.Groups["p"].Value;
                foreach (Match used in Regex.Matches(m.Groups["body"].Value, $@"\b{parameter}\.(\w+)"))
                    if (fields.Contains(used.Groups[1].Value))
                        offenders.Add($"{Path.GetFileName(file)}: .{m.Groups[1].Value}(… {parameter}.{used.Groups[1].Value} …)");
            }
        }

        Assert.True(offenders.Count == 0, "A query filters, sorts or groups by a clinical field (a protected value): " + string.Join("; ", offenders));
    }
}
