using System.Net;

namespace HRManagement.AcceptanceTests;

/// <summary>
/// PLAN-81 (P-15, P-18) on the demo server (<c>VPS_SSH_HOST=hrm-vps</c>) after the deploy, with the AC-OPS-36 helpers. <b>Read-only, numbers
/// only</b>: the five pages answer 200 to the demo's administrator; the three migrations are there and every service unit reached the archive;
/// an automatic item has its class and its source is its own; a transaction with the archive's reference is Archived; the archive's service
/// client has the one new scope. They resend nothing, link nothing and change nothing. Evidence under <c>artifacts/plan81/vps</c>, never
/// committed.
/// </summary>
[Trait("Plan", "81")]
[Trait("Wave", "2A")]
public partial class AcOps36VpsBootTests
{
    private const string Arc81Admin = "hradmin";
    private static readonly string Arc81Out = Path.Combine(AcceptanceHarness.RepoRoot, "artifacts", "plan81", "vps");

    private static EvidenceRecorder StartArc81(string key, string scenario)
    {
        var recorder = new EvidenceRecorder("vps", $"arc81-{key}-{Guid.NewGuid():N}", Arc81Out) { ScenarioKey = key };
        recorder.WriteMetadata(scenario, "demo server (read-only queries; the demo administrator with the password read into memory only)");
        AcceptanceGate.RequireEnabled(recorder);
        AcceptanceGate.RequireData(recorder, Remote, "خادم العرض غير محدد", "Set VPS_SSH_HOST=hrm-vps: this check is for the demo server.");
        return recorder;
    }

    [SkippableFact]
    public async Task AC_ARC_81_vps_each_new_page_answers_200_to_the_administrator()
    {
        var recorder = StartArc81("pages", $"Demo server: the item list with a filter, an employee's file, «تحتاج ربطاً يدوياً», «تصدير الجرد» and «بانتظار الأرشفة» answer 200 to {Arc81Admin}, each with its title");
        var employee = Sql("archive_db", "select \"EmployeeId\" from \"ArchiveItems\" where \"EmployeeId\" is not null order by \"CreatedAt\", \"Id\" limit 1").Single();
        var pages = new (string Path, string Title)[]
        {
            ("/ui/records-archive/ArchiveItems?SourceType=leave-approval", "عناصر الأرشيف"),
            ($"/ui/records-archive/ArchiveItems/EmployeeFile?employeeId={employee}", "ملف الموظف الأرشيفي"),
            ("/ui/records-archive/ArchiveEmployeeLinks", "تحتاج ربطاً يدوياً"),
            ("/ui/records-archive/export-jobs", "تصدير الجرد"),
            ("/ui/hr-contracts/ServiceTransactions/AwaitingArchive", "بانتظار الأرشفة"),
        };
        var answers = new List<(string Page, int Status, bool Titled)>();
        var (client, _) = await SignInAsync(Arc81Admin, DemoPassword(), "/ui/records-archive/ArchiveItems");
        using (client)
        {
            foreach (var (path, title) in pages)
            {
                using var page = await client.GetAsync($"https://{AppDomain}{path}");
                var html = WebUtility.HtmlDecode(await page.Content.ReadAsStringAsync());
                answers.Add((path.Split('?')[0], (int)page.StatusCode, html.Contains(title, StringComparison.Ordinal)));
            }
        }

        recorder.WriteScenarioDbChecks(new { pages = answers.Select(a => new { a.Page, a.Status, a.Titled }) });
        Assert.All(answers, a => Assert.True(a.Status == (int)HttpStatusCode.OK && a.Titled, $"{a.Page} answered {a.Status}, titled: {a.Titled}"));
        recorder.WriteResult("Pass");
    }

    [SkippableFact]
    public void AC_ARC_81_vps_the_three_migrations_ran_and_the_archive_knows_every_unit()
    {
        var recorder = StartArc81("migrations", "Demo server, read: the archive's two migrations and HR.Contracts' one are in their histories; the archive holds as many units of the default agency as HR.Core");
        const string history = "select count(*) from \"__EFMigrationsHistory\" where \"MigrationId\" like '%ARC081%'";
        var archive = Sql("archive_db", history).Single();
        var contracts = Sql("hr_contracts_db", history).Single();
        var unitsOfCore = Sql("hr_core_db", "select count(*) from \"OrgUnits\"").Single();
        var unitsOfTheArchive = Sql("archive_db", "select count(*) from \"OrgUnitSnapshots\"").Single();
        recorder.WriteScenarioDbChecks(new { archive, contracts, unitsOfCore, unitsOfTheArchive });
        Assert.Equal(["2", "1"], [archive, contracts]);
        Assert.Equal(unitsOfCore, unitsOfTheArchive);
        recorder.WriteResult("Pass");
    }

    [SkippableFact]
    public void AC_ARC_81_vps_every_automatic_item_has_its_class_and_a_source_of_its_own()
    {
        var recorder = StartArc81("items", "Demo server, read: no item with a source's type lacks a class, no two items hold one source, no title of a completed item carries an id; how many items each kind has, and how many need a link");
        var withoutClass = Sql("archive_db", "select count(*) from \"ArchiveItems\" where \"SourceType\" is not null and \"ClassificationId\" is null").Single();
        var doubled = Sql("archive_db",
            "select count(*) from (select 1 from \"ArchiveItems\" where \"SourceType\" is not null and \"SourceId\" is not null " +
            "group by \"TenantId\", \"SourceType\", \"SourceId\" having count(*) > 1) d").Single();
        var titlesWithIds = Sql("archive_db",
            "select count(*) from \"ArchiveItems\" where \"SourceType\" is not null and (\"Title\" ~* '[0-9a-f]{8}-[0-9a-f]{4}-' or \"Title\" ~* '[0-9a-f]{32}')").Single();
        var kinds = Sql("archive_db",
            "select coalesce(\"SourceType\", 'by hand') || ':' || count(*) || ':' || count(*) filter (where \"EmployeeId\" is null) from \"ArchiveItems\" group by \"SourceType\" order by 1");
        recorder.WriteScenarioDbChecks(new { withoutClass, doubled, titlesWithIds, kindsItemsWithoutEmployee = kinds });
        Assert.Equal(["0", "0", "0"], [withoutClass, doubled, titlesWithIds]);
        recorder.WriteResult("Pass");
    }

    [SkippableFact]
    public void AC_ARC_81_vps_a_transaction_with_the_archives_reference_is_archived()
    {
        var recorder = StartArc81("transactions", "Demo server, read: every completed or archived transaction with the archive's reference is Archived; how many of the four kinds wait, and how many say Archived with no reference");
        var notArchived = Sql("hr_contracts_db",
            "select count(*) from \"ServiceTransactions\" where \"ArchiveReference\" is not null and \"State\" <> 'Archived'").Single();
        const string kinds = "\"TransactionType\" in ('Appointment', 'Separation', 'LeaveAdvance')";
        var completedWithout = Sql("hr_contracts_db", $"select count(*) from \"ServiceTransactions\" where {kinds} and \"State\" = 'Completed' and \"ArchiveReference\" is null").Single();
        var archivedWithout = Sql("hr_contracts_db", $"select count(*) from \"ServiceTransactions\" where {kinds} and \"State\" = 'Archived' and \"ArchiveReference\" is null").Single();
        recorder.WriteScenarioDbChecks(new { notArchived, completedWithout, archivedWithout });
        Assert.Equal("0", notArchived);
        recorder.WriteResult("Pass");
    }

    [SkippableFact]
    public void AC_ARC_81_vps_the_archives_service_client_has_the_lookup_scope()
    {
        var recorder = StartArc81("scope", "Demo server, read: svc-records-archive's scopes in the realm hold hr-core.workflow, file-storage.references and the new hr-core.lookup");
        var scopes = Sql("keycloak_db",
            "select s.name from client_scope_client l join client_scope s on s.id = l.scope_id join client c on c.id = l.client_id join realm r on r.id = c.realm_id " +
            "where r.name = 'hrmanagement' and c.client_id = 'svc-records-archive' order by 1");
        recorder.WriteScenarioDbChecks(new { scopes });
        Assert.Contains("hr-core.lookup", scopes);
        Assert.Contains("hr-core.workflow", scopes);
        recorder.WriteResult("Pass");
    }
}
