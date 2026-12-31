using System.Net;
using System.Text.RegularExpressions;
using HRManagement.ServiceDefaults;
using HRManagement.SharedKernel.Imports;
using HRManagement.SharedKernel.Tenancy;
using HRManagement.TestSupport.Imports;

namespace HRManagement.AcceptanceTests;

/// <summary>
/// PLAN-82 (P-15, P-18) on the demo server (<c>VPS_SSH_HOST=hrm-vps</c>) after the deploy, with the AC-OPS-36 helpers: the plan's pages answer
/// the demo's administrator, and the bank's page the payroll approver alone (he holds one payroll role, the administrator all: D-PAY-20); the migrations are there and HR.Core's service client has its new scope; a person is found by the hash of his
/// number; and <b>one dry run</b> of a file of five made-up units and twenty made-up people, cancelled. Nothing is applied, proposed, approved,
/// verified, provisioned or signed here, and no number of a person is written down. Evidence under <c>artifacts/plan82/vps</c>, never committed.
/// </summary>
[Trait("Plan", "82")]
[Trait("Wave", "2A")]
public partial class AcOps36VpsBootTests
{
    private const string Ops82Admin = "hradmin";
    private const string Ops82BankPages = "/ui/payroll/BankConfirmations";
    private static readonly string Ops82Out = Path.Combine(AcceptanceHarness.RepoRoot, "artifacts", "plan82", "vps");

    private static EvidenceRecorder StartOps82(string key, string scenario)
    {
        var recorder = new EvidenceRecorder("vps", $"ops82-{key}-{Guid.NewGuid():N}", Ops82Out) { ScenarioKey = key };
        recorder.WriteMetadata(scenario, "demo server (the demo administrator with the password read into memory only)");
        AcceptanceGate.RequireEnabled(recorder);
        AcceptanceGate.RequireData(recorder, Remote, "خادم العرض غير محدد", "Set VPS_SSH_HOST=hrm-vps: this check is for the demo server.");
        return recorder;
    }

    [SkippableFact]
    [VpsWrites(VpsWriteKind.AuditOnly, "one page refused (403) with the conflict of roles audited", "gateway_audit_db.gateway_audit_entries", "gateway_audit_db.security_audit_events")]
    public async Task AC_OPS_82_vps_each_page_of_the_import_answers_200_to_who_may_open_it()
    {
        var recorder = StartOps82("pages", $"Demo server: the pages of the import, the regimes, the accounts and the logins answer 200 to {Ops82Admin}, each with its title and the agency's name; the bank's page does to {Iam53Approver} and not to {Ops82Admin}, whose payroll roles conflict (D-PAY-20)");
        var pages = new (string Path, string Title)[]
        {
            ("/ui/hr-core/DataImport", "استيراد البيانات الأولية"),
            ("/ui/hr-core/ServiceRegimeExceptions", "استثناءات نظام الخدمة"),
            ("/ui/hr-core/ServiceRegimeRequests", "طلبات نظام الخدمة"),
            ("/ui/payroll/PayImports", "استيراد الرواتب والحسابات"),
            ("/ui/payroll/EmployeeBankAccounts/Pending", "حسابات مصرفية بانتظار التحقق"),
            ("/ui/auth-directory/AuthUsers", "مستخدمو الدليل"),
            ("/ui/auth-directory/ProvisioningBatches", "دفعات تزويد الحسابات"),
        };
        (string Path, string Title) bank = (Ops82BankPages, "تحقق بملف المصرف");
        var answers = new List<(string Page, int Status, bool Titled, bool Named)>();
        int bankToTheAdministrator;
        var (client, _) = await SignInAsync(Ops82Admin, DemoPassword(), pages[0].Path);
        using (client)
        {
            foreach (var page in pages)
                answers.Add(await OpenAsync(client, page));
            bankToTheAdministrator = (await OpenAsync(client, bank)).Status;
        }

        var (approver, _) = await SignInAsync(Iam53Approver, DemoPassword(), "/ui/payroll/");
        using (approver)
            answers.Add(await OpenAsync(approver, bank));

        recorder.WriteScenarioDbChecks(new { pages = answers.Select(a => new { a.Page, a.Status, a.Titled, a.Named }), bankToTheAdministrator });
        Assert.All(answers, a => Assert.True(a is { Status: 200, Titled: true, Named: true }, $"{a.Page} answered {a.Status}, titled: {a.Titled}, with the agency's name: {a.Named}"));
        Assert.Equal(403, bankToTheAdministrator);
        recorder.WriteResult("Pass");

        static async Task<(string Page, int Status, bool Titled, bool Named)> OpenAsync(HttpClient client, (string Path, string Title) asked)
        {
            using var page = await client.GetAsync($"https://{AppDomain}{asked.Path}");
            var html = WebUtility.HtmlDecode(await page.Content.ReadAsStringAsync());
            return (asked.Path, (int)page.StatusCode, html.Contains(asked.Title, StringComparison.Ordinal), Regex.IsMatch(html, "data-organization-name[^>]*>\\s*[^<\\s]"));
        }
    }

    [SkippableFact]
    public void AC_OPS_82_vps_the_migrations_ran_the_scope_is_given_and_a_number_is_found_by_its_hash()
    {
        var recorder = StartOps82("migrations", "Demo server, read: the plan's migrations of HR.Core, Payroll and Auth.Directory; svc-hr-core has payroll.agency-import.read; the demo's first employee is found by the hash of his number; nobody signed a reconciliation and nothing was applied");
        const string history = "select count(*) from \"__EFMigrationsHistory\" where \"MigrationId\" like '%OPS082%'";
        string[] migrations = [Sql("hr_core_db", history).Single(), Sql("payroll_db", history).Single(), Sql("auth_directory_db", history).Single()];
        var scopes = Sql("keycloak_db",
            "select s.name from client_scope_client l join client_scope s on s.id = l.scope_id join client c on c.id = l.client_id join realm r on r.id = c.realm_id " +
            "where r.name = 'hrmanagement' and c.client_id = 'svc-hr-core' order by 1");
        var found = Sql("hr_core_db", $"select count(*) from \"Employees\" where \"NationalIdHash\" = '{ImportNationalId.Hash(DemoNameBank.NationalId(0))}'").Single();
        var signed = Sql("hr_core_db", "select count(*) from \"AgencyImportSignatures\"").Single();
        recorder.WriteScenarioDbChecks(new { migrations, scopes, foundByHash = found, signed });
        Assert.Equal(["3", "2", "1"], migrations);
        Assert.Contains("payroll.agency-import.read", scopes);
        Assert.Contains("hr-contracts.lookup", scopes);
        Assert.Equal("1", found);
        recorder.WriteResult("Pass");
    }

    [SkippableFact]
    [VpsWrites(VpsWriteKind.Data, "one batch of a file «ops82-check.xlsx» (five units, twenty employees, all made up), checked and cancelled: its rows keep no content", "hr_core_db.ImportBatches", "hr_core_db.ImportRows")]
    public async Task AC_OPS_82_vps_one_dry_run_names_what_is_wrong_and_is_cancelled()
    {
        var recorder = StartOps82("dry-run", "Demo server: a file of five units and twenty employees, three of them wrong, is checked: the report names the three; the batch is cancelled, its rows hold nothing, and the demo has the units and the employees it had");
        const string pages = "/ui/hr-core/DataImport", employees = "الموظفون";
        var root = Sql("hr_core_db", $"select \"Code\" from \"OrgUnits\" where \"ParentId\" is null and \"TenantId\" = '{TenantDefaults.DefaultTenantId}'").Single();
        // An upload takes the place of a file that was checked and waits: somebody's own is not touched.
        Assert.True(Sql("hr_core_db", "select count(*) from \"ImportBatches\" where \"Kind\" = 0 and \"Status\" in (0, 1, 3)").Single() == "0",
            "A file of units and employees is open on the demo: this check does not run over it.");
        var before = Counts();
        string status, batch;
        IReadOnlyList<SyntheticFault> report;
        SyntheticFault[] wrong;
        byte[] bankTemplate;
        var (approver, _) = await SignInAsync(Iam53Approver, DemoPassword(), "/ui/payroll/");
        using (approver)
            bankTemplate = await BytesAsync(approver, $"{Ops82BankPages}/Template");
        var (client, _) = await SignInAsync(Ops82Admin, DemoPassword(), pages);
        using (client)
        {
            var templates = new SyntheticTemplates(
                await BytesAsync(client, $"{pages}/Template"), await BytesAsync(client, "/ui/payroll/PayImports/Template"),
                await BytesAsync(client, "/ui/hr-contracts/LeaveBalances/OpeningTemplate"), bankTemplate);
            var file = SyntheticAgency.Create(templates, new SyntheticOptions { Today = DateOnly.FromDateTime(DateTime.UtcNow), Under = root, Prefix = "CHK", Series = 8, Employees = 20, Units = 5 })
                .AgencyFile().Content;
            file = Ops82Import.Spoiled(file, employees, 4, "تاريخ الميلاد", "31-12-1990");
            file = Ops82Import.Spoiled(file, employees, 9, "رمز الوحدة", "CHK-NONE");
            file = Ops82Import.Spoiled(file, employees, 15, "رمز الوظيفة", "NO-SUCH-JOB");
            wrong =
            [
                new(employees, 4, "تاريخ الميلاد", "التاريخ غير مقروء: اكتبه بالشكل 2001-12-31 أو 31/12/2001."),
                new(employees, 9, "رمز الوحدة", "الوحدة غير موجودة في الملف ولا في الجهة."),
                new(employees, 15, "رمز الوظيفة", "الوظيفة غير موجودة في فهرس وظائف الجهة أو غير نشطة.")
            ];

            using (var form = new MultipartFormDataContent
                   {
                       { new StringContent(await TokenAsync(client, pages)), "__RequestVerificationToken" },
                       { new ByteArrayContent(file), "file", "ops82-check.xlsx" }
                   })
            using (var uploaded = await client.PostAsync($"https://{AppDomain}{pages}/Upload", form))
                batch = Regex.Match(uploaded.RequestMessage!.RequestUri!.AbsolutePath, "/Details/([0-9a-fA-F-]{36})").Groups[1].Value;
            Assert.True(batch.Length > 0, "The demo did not take the file.");

            status = await Wf45PollAsync(() => Sql("hr_core_db", $"select \"Status\" from \"ImportBatches\" where \"Id\" = '{batch}'").Single(), s => s != "0");
            report = Ops82Import.Report(await BytesAsync(client, $"{pages}/Refused/{batch}"));
            await Wf45PostRenderedAsync(client, $"{pages}/Details/{batch}", "Cancel");
        }

        var ended = Sql("hr_core_db", $"select \"Status\" from \"ImportBatches\" where \"Id\" = '{batch}'").Single();
        var rows = Sql("hr_core_db", $"select count(*), count(\"Content\"), count(\"MadeId\") from \"ImportRows\" where \"BatchId\" = '{batch}'").Single();
        var after = Counts();
        recorder.WriteScenarioDbChecks(new { batch, status, report = report.Select(r => new { r.Part, r.Row, r.Column, r.Reason }), ended, rowsContentsMade = rows, before, after });
        Assert.Equal(((int)ImportBatchStatus.Ready).ToString(System.Globalization.CultureInfo.InvariantCulture), status);
        Assert.Equal(wrong, report.OrderBy(r => r.Row));
        Assert.Equal(((int)ImportBatchStatus.Cancelled).ToString(System.Globalization.CultureInfo.InvariantCulture), ended);
        Assert.Equal("25|0|0", rows);
        Assert.Equal(before, after);
        recorder.WriteResult("Pass");

        static async Task<byte[]> BytesAsync(HttpClient client, string path)
        {
            using var response = await client.GetAsync($"https://{AppDomain}{path}");
            Assert.True(response.StatusCode == HttpStatusCode.OK, $"{path} answered {(int)response.StatusCode}");
            return await response.Content.ReadAsByteArrayAsync();
        }

        static string Counts() => Sql("hr_core_db", "select (select count(*) from \"OrgUnits\"), (select count(*) from \"Employees\")").Single();
    }
}
