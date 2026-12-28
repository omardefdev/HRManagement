using System.Globalization;
using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace HRManagement.AcceptanceTests;

/// <summary>
/// AC-UX-84 (PLAN-84, G-UX-11..G-UX-13) on the production-like stack, the applications on their roles: every page of P-7 is reached by a
/// click — the link is read from the page the person is shown and followed, never built — and shown only to who may open its page; a role
/// from outside a module's door finds its page in the gateway's list and is shown, in the module, its own pages only; the unit lookup follows
/// the branch and the server still refuses a unit of another branch; a new pay grade takes its code from the reference. Every scenario makes
/// its own codes, relies on no other, and leaves no pay grade, position or draft: (d) leaves one cancelled request in Payroll and one inactive
/// grade code of its own in agency A's reference. The evidence records paths, statuses, counts and codes — never a person's name.
/// </summary>
[Trait("Plan", "84")]
[Trait("Wave", "2A")]
[RequiredAcceptance]
public class AcUx84ReachAndGradesTests
{
    private const string Ac = "AC-UX-84";
    private const string Central = "central-a";
    private const string BranchManager = "a-homs-mgr";
    private const string Reader = "a-supervisory-reader";
    private const string ContractsMaker = "a-contracts-maker";
    private const string Movements = "a-movements";
    private const string ComplianceUser = "a-compliance";
    private const string PayrollProcessor = "payroll-processor";
    private const string Employee = "a-employee-alep";
    private const string Auditor = "auditor";
    private const string Investigator = "a-er-investigator";
    private const string Authority = "a-er-authority";
    private const string TenantA = "a0000001-0000-4000-8000-000000000001";
    private const string Core = "hr_core_db";
    private const string Payroll = "payroll_db";

    private const string UnitOutsideScope = "الوحدة التنظيمية يجب أن تقع ضمن الفرع/المركزية المحدّدة.";

    private static Task<Sep60Scenario> StartAsync(string key, string scenario, params string[] personas) =>
        Sep60Scenario.StartForAsync(Ac, [], key, scenario, personas);

    private static async Task<(HttpStatusCode Status, string Html)> OpenAsync(string persona, string path)
    {
        using var http = await AcS2s42TrustBoundaryTests.UiClientAsync(persona);
        return await CustodyJourney.OpenAsync(http, path);
    }

    private static string Alerts(string html) => AcS2s42TrustBoundaryTests.Alerts(html);

    /// <summary>The hrefs of a page that end with <c>/{controller}</c> (or <c>/{controller}/Index</c>), as the page renders them.</summary>
    private static IReadOnlyList<string> LinksTo(string html, string controller) =>
        Regex.Matches(html, @"<a\b[^>]*\bhref=""(?<href>[^""]*/" + Regex.Escape(controller) + @"(?:/Index)?)""", RegexOptions.IgnoreCase)
            .Select(m => m.Groups["href"].Value)
            .Distinct(StringComparer.Ordinal)
            .ToList();

    /// <summary>
    /// Payroll's runs list is its default route (<c>{controller=PayrollRuns}</c>), so the menu's tag helper renders its link as the module's
    /// root: count both spellings.
    /// </summary>
    private static int PayrollRunsLinks(string html) =>
        LinksTo(html, "PayrollRuns").Count
        + Regex.Matches(html, @"<a\b[^>]*\bhref=""/ui/payroll/?""", RegexOptions.IgnoreCase).Count;

    /// <summary>The gateway's direct entries this person is shown (their hrefs).</summary>
    private static IReadOnlyList<string> DirectEntries(string gatewayHtml) =>
        Regex.Matches(gatewayHtml, @"<a\b[^>]*\bhref=""(?<href>[^""]+)""[^>]*\bdata-hr-direct-entry\b", RegexOptions.IgnoreCase)
            .Select(m => m.Groups["href"].Value)
            .ToList();

    private static bool Refused(HttpStatusCode status) =>
        status is HttpStatusCode.Forbidden or HttpStatusCode.Redirect or HttpStatusCode.Found or HttpStatusCode.NotFound;

    /// <summary>
    /// The link to <paramref name="controller"/> on <paramref name="startPage"/> as <paramref name="persona"/> sees it, followed: answers the
    /// href and the status and whether the page carries its title.
    /// </summary>
    private static async Task<object> FollowAsync(string persona, string startPage, string controller, string title)
    {
        var (startStatus, start) = await OpenAsync(persona, startPage);
        Assert.True(startStatus == HttpStatusCode.OK, $"{persona}: {startPage} answered {(int)startStatus}");
        var links = LinksTo(start, controller);
        Assert.True(links.Count > 0, $"{persona}: {startPage} shows no link to {controller}.");
        var href = links[0];
        var (status, page) = await OpenAsync(persona, href.TrimStart('/'));
        Assert.True(status == HttpStatusCode.OK, $"{persona}: the link {href} answered {(int)status}");
        Assert.True(page.Contains(title, StringComparison.Ordinal), $"{persona}: {href} does not carry its title «{title}».");
        return new { persona, startPage, controller, href, status = (int)status, titled = page.Contains(title, StringComparison.Ordinal) };
    }

    // ------------------------------------------------------------------------------------------------------------------------------ a

    [SkippableFact]
    public async Task Ac84a_Every_page_of_P7_is_reached_by_a_link_shown_only_to_who_may_open_it()
    {
        var s = await StartAsync("84a", "A link to every page: each of P-7's seventeen menu links and two portal cards, read from the page and followed, as a person who may open it; the supervisory reader sees none of the three narrower links, the branch manager sees the code policies and not the data import, and each page asked by its address by who was not shown its link is refused",
            Central, BranchManager, Reader, ContractsMaker, Movements, ComplianceUser, PayrollProcessor, Employee);
        s.Before(new { startPages = new[] { "ui/hr-core/Employees", "ui/hr-contracts/Contracts", "ui/hr-movements/TransferRequests", "ui/compliance/Complaints", "ui/payroll/PayrollRuns", "ui/hr-core/EssPortal" } });

        var followed = new List<object>();
        foreach (var (controller, title) in new[]
                 {
                     ("Delegations", "تفويضات الاعتماد المؤقتة"), ("EmployeeCorrections", "تصحيحات الموظفين"), ("BenefitPlans", "خطط المزايا"),
                     ("OfferLetters", "خطابات العرض"), ("CodePolicies", "سياسات الترميز"), ("DataImport", "استيراد البيانات الأولية"),
                     ("ServiceRegimeExceptions", "استثناءات نظام الخدمة"),
                 })
            followed.Add(await FollowAsync(Central, "ui/hr-core/Employees", controller, title));
        foreach (var (controller, title) in new[]
                 {
                     ("CommencementRecords", "أذونات المباشرة"), ("ProbationRecords", "فترات الاختبار"), ("AdministrativeDecisions", "القرارات الإدارية"),
                     ("ContractTypes", "أنواع العقود"), ("ContractTypeRegimeMaps", "ربط أنواع العقود بأنظمة الخدمة"),
                 })
            followed.Add(await FollowAsync(ContractsMaker, "ui/hr-contracts/Contracts", controller, title));
        foreach (var (controller, title) in new[] { ("PromotionRequests", "طلبات الترفيع"), ("DelegationRequests", "طلبات الندب"), ("LoanAssignmentRequests", "طلبات الإعارة") })
            followed.Add(await FollowAsync(Movements, "ui/hr-movements/TransferRequests", controller, title));
        followed.Add(await FollowAsync(ComplianceUser, "ui/compliance/Complaints", "DisciplinaryAppeals", "الاستئنافات التأديبية"));
        followed.Add(await FollowAsync(PayrollProcessor, "ui/payroll/PayrollRuns", "PayrollConfigurations", "الأطر القانونية للرواتب"));
        followed.Add(await FollowAsync(Employee, "ui/hr-core/EssPortal", "EssTalent", "سوق المواهب الداخلي"));
        followed.Add(await FollowAsync(Employee, "ui/hr-core/EssPortal", "EssLearning", "التعلّم الإلكتروني"));

        // Negatives: the supervisory reader enters HR.Core and is shown none of the three narrower links; each answers him a refusal.
        var (readerStatus, readerMenu) = await OpenAsync(Reader, "ui/hr-core/Employees");
        Assert.True(readerStatus == HttpStatusCode.OK, $"{Reader}: ui/hr-core/Employees answered {(int)readerStatus}");
        var readerLinks = new { codePolicies = LinksTo(readerMenu, "CodePolicies").Count, dataImport = LinksTo(readerMenu, "DataImport").Count, delegations = LinksTo(readerMenu, "Delegations").Count };
        var readerDirect = new
        {
            codePolicies = (int)(await OpenAsync(Reader, "ui/hr-core/CodePolicies")).Status,
            dataImport = (int)(await OpenAsync(Reader, "ui/hr-core/DataImport")).Status,
            delegations = (int)(await OpenAsync(Reader, "ui/hr-core/Delegations")).Status,
        };

        // The branch manager: the code policies are shown and open; the data import (central only) is not shown and is refused.
        var (branchStatus, branchMenu) = await OpenAsync(BranchManager, "ui/hr-core/Employees");
        Assert.True(branchStatus == HttpStatusCode.OK, $"{BranchManager}: ui/hr-core/Employees answered {(int)branchStatus}");
        var branchCodePolicies = await FollowAsync(BranchManager, "ui/hr-core/Employees", "CodePolicies", "سياسات الترميز");
        var branchDataImportShown = LinksTo(branchMenu, "DataImport").Count;
        var branchDataImport = (int)(await OpenAsync(BranchManager, "ui/hr-core/DataImport")).Status;

        s.Checks(new { followed, readerLinks, readerDirect, branchCodePolicies, branchDataImportShown, branchDataImport });
        Assert.Equal(19, followed.Count);
        Assert.Equal(new { codePolicies = 0, dataImport = 0, delegations = 0 }, readerLinks);
        Assert.True(Refused((HttpStatusCode)readerDirect.codePolicies) && Refused((HttpStatusCode)readerDirect.dataImport) && Refused((HttpStatusCode)readerDirect.delegations),
            $"The supervisory reader opened a page he is not shown: {readerDirect}");
        Assert.Equal(0, branchDataImportShown);
        Assert.True(Refused((HttpStatusCode)branchDataImport), $"The branch manager opened the data import: {branchDataImport}");
        s.Recorder.WriteResult("Pass");
    }

    // ------------------------------------------------------------------------------------------------------------------------------ b

    [SkippableFact]
    public async Task Ac84b_A_role_from_outside_a_modules_door_finds_its_page_in_the_gateways_list()
    {
        var s = await StartAsync("84b", "From outside the door: the auditor finds the payroll review in the gateway's list and Payroll's menu shows him that page only; the investigator finds the inquiries; the authority finds the appeals, and Compliance's menu shows him that page and not the catalogue's list, which he cannot open; the processor, who passes Payroll's door, has no direct entry and the whole menu; the investigator is not shown the appeals",
            Auditor, Investigator, Authority, PayrollProcessor);

        async Task<(IReadOnlyList<string> Entries, string Html)> GatewayAsync(string persona)
        {
            var (status, html) = await OpenAsync(persona, "");
            Assert.True(status == HttpStatusCode.OK, $"{persona}: the gateway's home answered {(int)status}");
            return (DirectEntries(html), html);
        }

        async Task<(string Href, string Html)> EnterAsync(string persona, IReadOnlyList<string> entries, string path, string title)
        {
            var href = entries.SingleOrDefault(e => e.EndsWith(path, StringComparison.OrdinalIgnoreCase));
            Assert.True(href is not null, $"{persona}: the gateway's list shows no entry for {path} ({string.Join(", ", entries)})");
            var (status, html) = await OpenAsync(persona, href!.TrimStart('/'));
            Assert.True(status == HttpStatusCode.OK && html.Contains(title, StringComparison.Ordinal), $"{persona}: {href} answered {(int)status}");
            return (href, html);
        }

        var (auditorEntries, _) = await GatewayAsync(Auditor);
        var (_, review) = await EnterAsync(Auditor, auditorEntries, "/ui/payroll/PayrollAuditRecords", "مراجعة الرواتب");
        var auditorMenu = new { review = LinksTo(review, "PayrollAuditRecords").Count, runs = PayrollRunsLinks(review) };

        var (investigatorEntries, _) = await GatewayAsync(Investigator);
        await EnterAsync(Investigator, investigatorEntries, "/ui/compliance/DisciplinaryInquiries", "التحقيقات التأديبية");
        var investigatorAppeals = investigatorEntries.Count(e => e.EndsWith("/DisciplinaryAppeals", StringComparison.OrdinalIgnoreCase));

        var (authorityEntries, _) = await GatewayAsync(Authority);
        var (_, appeals) = await EnterAsync(Authority, authorityEntries, "/ui/compliance/DisciplinaryAppeals", "الاستئنافات التأديبية");
        var authorityCatalogEntries = authorityEntries.Count(e => e.EndsWith("/DisciplinaryCatalog", StringComparison.OrdinalIgnoreCase));
        var authorityMenu = new
        {
            appeals = LinksTo(appeals, "DisciplinaryAppeals").Count,
            catalog = LinksTo(appeals, "DisciplinaryCatalog").Count,
            complaints = LinksTo(appeals, "Complaints").Count,
            inquiries = LinksTo(appeals, "DisciplinaryInquiries").Count,
        };

        var (processorEntries, _) = await GatewayAsync(PayrollProcessor);
        var (_, runs) = await OpenAsync(PayrollProcessor, "ui/payroll/PayrollRuns");
        var processorMenu = new { review = LinksTo(runs, "PayrollAuditRecords").Count, runs = PayrollRunsLinks(runs), grades = LinksTo(runs, "PayGrades").Count };

        s.Checks(new
        {
            auditorEntries,
            auditorMenu,
            investigatorEntries,
            investigatorAppeals,
            authorityEntries,
            authorityCatalogEntries,
            authorityMenu,
            processorDirectEntries = processorEntries.Count(e => e.StartsWith("/ui/payroll/", StringComparison.OrdinalIgnoreCase)),
            processorMenu,
        });
        Assert.True(auditorMenu.review > 0 && auditorMenu.runs == 0, $"Payroll's menu for the auditor: {auditorMenu}");
        Assert.Equal(0, investigatorAppeals);
        Assert.True(authorityMenu is { appeals: > 0, catalog: 0, complaints: 0, inquiries: 0 }, $"Compliance's menu for the authority: {authorityMenu}");
        Assert.Equal(0, authorityCatalogEntries);
        Assert.DoesNotContain(processorEntries, e => e.StartsWith("/ui/payroll/", StringComparison.OrdinalIgnoreCase));
        Assert.True(processorMenu is { review: > 0, runs: > 0, grades: > 0 }, $"Payroll's menu for the processor: {processorMenu}");
        s.Recorder.WriteResult("Pass");
    }

    // ------------------------------------------------------------------------------------------------------------------------------ c

    private static async Task<IReadOnlyList<Guid>> LookupUnderAsync(string persona, Guid under, List<int> statuses)
    {
        using var http = await AcS2s42TrustBoundaryTests.UiClientAsync(persona);
        var ids = new List<Guid>();
        for (var page = 1; page <= 50; page++)
        {
            using var response = await http.GetAsync($"ui/hr-core/api/lookup/org-units?under={under:D}&page={page}&pageSize=50");
            statuses.Add((int)response.StatusCode);
            if (response.StatusCode != HttpStatusCode.OK)
                return ids;
            using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            ids.AddRange(doc.RootElement.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("id").GetGuid()));
            if (!doc.RootElement.GetProperty("hasMore").GetBoolean())
                break;
        }

        return ids;
    }

    [SkippableFact]
    public async Task Ac84c_The_unit_lookup_follows_the_branch_and_the_server_still_refuses_a_unit_of_another_branch()
    {
        var s = await StartAsync("84c", "The unit picker follows the branch: as central-a the lookup under a branch answers exactly the units the database holds under it, page by page; the position's form renders its unit picker with the dependency; the branch manager naming another branch is refused; central-a posting a branch and a unit of another branch gets the server's sentence and no new change request",
            Central, BranchManager);

        var managerBranch = Guid.Parse(AcceptanceHarness.RequirePersona(BranchManager).ScopeOrgUnitId!);
        var otherBranchRow = await CustodyJourney.ScalarAsync(Core,
            $"SELECT coalesce((SELECT b.\"Id\"::text FROM \"OrgUnits\" b JOIN \"OrgUnits\" r ON r.\"Id\" = b.\"ParentId\" WHERE b.\"TenantId\"='{TenantA}' " +
            $"AND r.\"ParentId\" IS NULL AND b.\"Id\" <> '{managerBranch:D}' AND EXISTS (SELECT 1 FROM \"OrgUnits\" c WHERE c.\"ParentId\" = b.\"Id\") " +
            "ORDER BY b.\"Code\" LIMIT 1), 'none');");
        AcceptanceGate.RequireData(s.Recorder, otherBranchRow != "none", "لا يوجد فرع آخر فيه وحدات", "Agency A has no other branch with units below it.");
        var otherBranch = Guid.Parse(otherBranchRow);
        string UnderSql(Guid branch) =>
            $"SELECT coalesce(string_agg(u.\"Id\"::text, ',' ORDER BY u.\"Id\"), 'none') FROM \"OrgUnits\" u, \"OrgUnits\" b WHERE b.\"Id\"='{branch:D}' " +
            $"AND u.\"TenantId\"='{TenantA}' AND (u.\"Id\" = b.\"Id\" OR starts_with(u.\"MaterializedPath\", b.\"MaterializedPath\"));";
        var expected = (await CustodyJourney.ScalarAsync(Core, UnderSql(otherBranch))).Split(',').Where(v => v != "none").Select(Guid.Parse).OrderBy(g => g).ToList();
        s.Before(new { managerBranch, otherBranch, expectedUnits = expected.Count });

        var statuses = new List<int>();
        var answered = (await LookupUnderAsync(Central, otherBranch, statuses)).OrderBy(g => g).ToList();

        var (formStatus, form) = await OpenAsync(Central, "ui/hr-core/FundedPositions/Create");
        var picker = Regex.Match(form, @"<select[^>]*name=""OrgUnitId""[^>]*>", RegexOptions.IgnoreCase).Value;
        var dependency = picker.Contains("data-hr-depends-on=\"ScopeOrgUnitId\"", StringComparison.Ordinal)
                         && picker.Contains("data-hr-param=\"under\"", StringComparison.Ordinal);

        var managerStatuses = new List<int>();
        var managerAnswer = await LookupUnderAsync(BranchManager, otherBranch, managerStatuses);

        // The server's refusal stays: a branch and a unit of another branch, posted by the form central-a is shown.
        var foreignUnitRow = await CustodyJourney.ScalarAsync(Core,
            $"SELECT coalesce((SELECT u.\"Id\"::text FROM \"OrgUnits\" u, \"OrgUnits\" b WHERE b.\"Id\"='{managerBranch:D}' AND u.\"TenantId\"='{TenantA}' " +
            "AND starts_with(u.\"MaterializedPath\", b.\"MaterializedPath\") AND u.\"Id\" <> b.\"Id\" ORDER BY u.\"Code\" LIMIT 1), 'none');");
        AcceptanceGate.RequireData(s.Recorder, foreignUnitRow != "none", "لا توجد وحدة تحت فرع المدير", "The branch manager's branch has no unit below it.");
        var foreignUnit = Guid.Parse(foreignUnitRow);
        var job = await CustodyJourney.ScalarAsync(Core,
            $"SELECT coalesce((SELECT \"Id\"::text || '|' || \"GradeCode\" FROM \"JobCatalogEntries\" WHERE \"TenantId\"='{TenantA}' AND \"IsActive\" ORDER BY \"JobCode\" LIMIT 1), 'none');");
        AcceptanceGate.RequireData(s.Recorder, job != "none", "لا توجد وظيفة نشطة في دليل الوكالة", "Agency A has no active job in its catalogue.");
        var changesSql = $"SELECT count(*) FROM \"EstablishmentChangeRequests\" WHERE \"TenantId\"='{TenantA}';";
        var changesBefore = await CustodyJourney.CountAsync(Core, changesSql);
        ScreenPage posted;
        using (var central = await ScreenSession.OpenAsync(Central, s.Recorder))
        {
            posted = await central.PostAsync("84c-foreign-unit", "ui/hr-core/FundedPositions/Create", "ui/hr-core/FundedPositions/Create", new Dictionary<string, string>
            {
                ["BudgetYear"] = DateTime.UtcNow.Year.ToString(CultureInfo.InvariantCulture),
                ["FTE"] = "1",
                ["ScopeOrgUnitId"] = otherBranch.ToString("D"),
                ["OrgUnitId"] = foreignUnit.ToString("D"),
                ["JobCatalogEntryId"] = job.Split('|')[0],
                ["GradeCode"] = job.Split('|')[1],
            });
        }

        var changesAfter = await CustodyJourney.CountAsync(Core, changesSql);
        var refusedWithSentence = posted.Says(UnitOutsideScope);

        s.Checks(new
        {
            expectedUnits = expected.Count,
            answeredUnits = answered.Count,
            same = expected.SequenceEqual(answered),
            pages = statuses.Count,
            formStatus = (int)formStatus,
            dependency,
            managerStatuses,
            managerUnits = managerAnswer.Count,
            refusedWithSentence,
            changesBefore,
            changesAfter,
        });
        Assert.True(expected.Count > 1, "The other branch holds no unit below it.");
        Assert.Equal(expected, answered);
        Assert.True(dependency, $"The position's form renders no dependent unit picker: {picker}");
        Assert.Equal((int)HttpStatusCode.Forbidden, managerStatuses.Last());
        Assert.Empty(managerAnswer);
        Assert.True(refusedWithSentence, $"The server did not refuse the unit of another branch ({(int)posted.Status}): {posted.Alerts}");
        Assert.Equal(changesBefore, changesAfter);
        s.Recorder.WriteResult("Pass");
    }

    // ------------------------------------------------------------------------------------------------------------------------------ d

    [SkippableFact]
    public async Task Ac84d_A_new_pay_grade_takes_its_code_from_the_reference()
    {
        var s = await StartAsync("84d", "A pay grade from the reference: the processor's request under a code the class made and the reference does not hold is refused naming the code, and no request is made; central-a adds the code to agency A's reference by its page; the same request is accepted and pending; the processor cancels it with a reason and central-a deactivates the code. The job's answer for a seeded job carries its grade's name and no issue",
            PayrollProcessor, Central);
        var code = ("U84-" + Guid.NewGuid().ToString("N")[..6]).ToUpperInvariant();
        var reason = $"{Ac}: درجة من المرجع {code}";
        var scale = await CustodyJourney.ScalarAsync(Payroll,
            $"SELECT coalesce((SELECT \"Id\"::text FROM \"SalaryScales\" WHERE \"TenantId\"='{TenantA}' AND \"IsActive\" AND \"EffectiveFrom\" <= now() " +
            "AND (\"EffectiveTo\" IS NULL OR \"EffectiveTo\" >= now()) ORDER BY \"EffectiveFrom\" DESC LIMIT 1), 'none');");
        AcceptanceGate.RequireData(s.Recorder, scale != "none", "لا يوجد سلّم رواتب نافذ للوكالة", "Agency A has no salary scale in force.");
        var requestsSql = $"SELECT count(*) FROM \"PayrollReferenceChangeRequests\" WHERE \"TenantId\"='{TenantA}' AND \"Reason\"='{reason}';";
        s.Before(new { code, requests = await CustodyJourney.CountAsync(Payroll, requestsSql) });

        var fields = new Dictionary<string, string>
        {
            ["SalaryScaleId"] = scale,
            ["GradeCode"] = code,
            ["GradeNameAr"] = "درجة اختبار الخطة 84",
            ["BaseSalary"] = "2000000",
            ["MinSalary"] = "1500000",
            ["MaxSalary"] = "3000000",
            ["Reason"] = reason,
            ["LegalReference"] = "القرار 84 لعام 2026",
        };

        using var processor = await ScreenSession.OpenAsync(PayrollProcessor, s.Recorder);
        using var central = await ScreenSession.OpenAsync(Central, s.Recorder);
        var createPage = $"ui/payroll/PayGrades/Create?scaleId={scale}";
        var refused = await processor.PostAsync("84d-refused", createPage, "ui/payroll/PayGrades/Create", fields);
        var refusedSays = refused.Says($"كود الدرجة «{code}» غير موجود في المرجع الوطني أو غير نشط.");
        var requestsAfterRefusal = await CustodyJourney.CountAsync(Payroll, requestsSql);

        var entry = await AcceptanceReferenceGrades.AddAsync(central, "84d-reference", code, "درجة اختبار الخطة 84");
        ScreenPage accepted;
        string request = "none";
        string finalState;
        string codeActive;
        long payGrades;
        try
        {
            accepted = await processor.PostAsync("84d-accepted", createPage, "ui/payroll/PayGrades/Create", fields);
            request = await CustodyJourney.ScalarAsync(Payroll,
                $"SELECT coalesce((SELECT \"Id\"::text || '|' || \"State\"::text FROM \"PayrollReferenceChangeRequests\" WHERE \"TenantId\"='{TenantA}' AND \"Reason\"='{reason}'), 'none');");
            Assert.True(request != "none", $"The request was not made once the code was in the reference: {accepted.Alerts}");
        }
        finally
        {
            // What the scenario leaves, also when a step above failed: a cancelled request, and its code inactive in the reference.
            if (request != "none")
            {
                var open = request.Split('|')[0];
                await processor.PostAsync("84d-cancel", $"ui/payroll/PayrollReferenceChanges/Details/{open}", $"ui/payroll/PayrollReferenceChanges/Cancel/{open}",
                    new Dictionary<string, string> { ["reason"] = $"{Ac}: انتهى السيناريو" });
            }

            await AcceptanceReferenceGrades.DeactivateAsync(central, "84d-deactivate", entry);
        }

        var (requestId, pendingState) = (request.Split('|')[0], request.Split('|')[1]);
        finalState = await CustodyJourney.ScalarAsync(Payroll, $"SELECT \"State\"::text FROM \"PayrollReferenceChangeRequests\" WHERE \"Id\"='{requestId}';");
        codeActive = await CustodyJourney.ScalarAsync(Core, $"SELECT \"IsActive\"::text FROM \"ReferenceCatalogEntries\" WHERE \"Id\"='{entry:D}';");
        payGrades = await CustodyJourney.CountAsync(Payroll, $"SELECT count(*) FROM \"PayGrades\" WHERE \"TenantId\"='{TenantA}' AND \"GradeCode\"='{code}';");

        // The job's answer for a seeded job of agency A: the grade's name, and no issue.
        var job = await CustodyJourney.ScalarAsync(Core,
            $"SELECT coalesce((SELECT j.\"Id\"::text FROM \"JobCatalogEntries\" j WHERE j.\"TenantId\"='{TenantA}' AND j.\"IsActive\" AND EXISTS (SELECT 1 FROM \"ReferenceCatalogEntries\" r " +
            $"WHERE r.\"TenantId\"='{TenantA}' AND r.\"CatalogKind\"='Grade' AND r.\"Code\"=j.\"GradeCode\" AND r.\"IsActive\" AND r.\"ValidTo\" IS NULL) ORDER BY j.\"JobCode\" LIMIT 1), 'none');");
        AcceptanceGate.RequireData(s.Recorder, job != "none", "لا توجد وظيفة درجتها في المرجع", "Agency A has no active job whose grade is in its reference.");
        string? gradeName;
        bool issue;
        using (var http = await AcS2s42TrustBoundaryTests.UiClientAsync(Central))
        {
            using var response = await http.GetAsync($"ui/hr-core/api/lookup/job-catalog/{job}");
            Assert.True(response.StatusCode == HttpStatusCode.OK, $"The job's answer: {(int)response.StatusCode}");
            using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            gradeName = doc.RootElement.TryGetProperty("gradeNameAr", out var name) && name.ValueKind == JsonValueKind.String ? name.GetString() : null;
            issue = doc.RootElement.TryGetProperty("gradeIssue", out var problem) && problem.ValueKind == JsonValueKind.String;
        }

        s.Checks(new
        {
            code,
            refusedStatus = (int)refused.Status,
            refusedSays,
            requestsAfterRefusal,
            referenceEntry = entry,
            acceptedStatus = (int)accepted.Status,
            pendingState,
            finalState,
            codeActive,
            payGrades,
            jobGradeNamed = gradeName is not null,
            jobIssue = issue,
        });
        Assert.True(refusedSays, $"The refusal does not name the code: {refused.Alerts}");
        Assert.Equal(0L, requestsAfterRefusal);
        Assert.Equal("0", pendingState);
        Assert.Equal("3", finalState);
        Assert.Equal("false", codeActive);
        Assert.Equal(0L, payGrades);
        Assert.False(string.IsNullOrWhiteSpace(gradeName), "The job's answer carries no grade name.");
        Assert.False(issue, "The job's answer carries an issue for a seeded grade.");
        s.Recorder.WriteResult("Pass");
    }
}
