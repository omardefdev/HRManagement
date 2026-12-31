using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using HRManagement.ServiceDefaults;
using HRManagement.SharedKernel.Enums;
using HRManagement.SharedKernel.Imports;
using HRManagement.SharedKernel.Localization;
using HRManagement.TestSupport.Imports;
using static HRManagement.AcceptanceTests.Ops82Import;

namespace HRManagement.AcceptanceTests;

/// <summary>
/// PLAN-82 (P-15), AC-OPS-82a..f on the production-like stack: an agency of 120 units and 2,000 employees that does not exist, brought in from
/// the files the system issues (<see cref="Ops82Import"/>, one import for the class), and what each service then has of it. In a stage job of
/// its own: agency A is three times as large afterwards. psql only reads; what must not be written down (a national number, a salary, an
/// account, a holder's name, a password) is compared here or as a SHA-256, and a failure names the line by its place in the file. Nobody signs
/// a reconciliation here: the act is proved by Ops082ReconciliationHttpTests.
/// </summary>
[RequiredAcceptance]
[Trait("Plan", "82")]
[Trait("Wave", "2A")]
public sealed class AcOps82AgencyImportTests(Ops82Import import) : IClassFixture<Ops82Import>
{
    private const string SecondPerson = "central-a2";
    private const string DirectoryMaker = "a-directory-maker";
    private const string Movements = "a-movements";
    private const string Law50 = "law50", Law53 = "law53";

    /// <summary>The two whose regime 82e decides, by their place in the file. Their version of the salary may be a later one.</summary>
    private const int ToClassify = 601, ToChange = 602;

    private static Task<Sep60Scenario> StartAsync(string key, string scenario, params string[] personas) =>
        Sep60Scenario.StartForAsync(Ac, [], key, scenario, personas);

    // ------------------------------------------------------------------------------------------------ 82a

    [SkippableFact]
    public async Task Ops82a_two_thousand_employees_and_their_units_reach_every_service_as_the_file_says()
    {
        var s = await StartAsync("82a", "Two thousand employees and 120 units from the system's own templates: what is wrong is refused with its reason and nothing is written before a second person applies; then HR.Core, Payroll and HR.Contracts have each of them as the file says",
            Uploader, Applier, Processor, Approver, Maker, Checker);
        var w = await import.MadeAsync(s);
        s.Before(new { w.Before });

        // The check: the report names exactly what was made wrong, and nothing was written; whoever uploaded does not apply.
        Assert.Equal(Sorted(w.AgencyFile.Faults), Sorted(w.Refused));
        Assert.Equal(Sorted(w.PayFile.Faults), Sorted(w.PayRefused));
        Assert.Equal(w.Before, w.AfterCheck);
        Assert.Equal(("Ready", "Ready"), (w.StatusAfterIt, w.PayStatusAfterIt));

        // The units: each under its parent, with its path and one version that names the batch.
        var root = AcceptanceSeedIds.HqOrgUnitId;
        var above = await SeparationJourney.ReadAsync(Core, $"SELECT \"MaterializedPath\" FROM \"OrgUnits\" WHERE \"Id\"='{root:D}';");
        var units = Lines(await SeparationJourney.ReadAsync(Core,
            "SELECT string_agg(concat_ws('|', u.\"Id\", u.\"Code\", u.\"NameAr\", u.\"ParentId\", u.\"MaterializedPath\", " +
            "(SELECT count(*) FROM \"OrgUnitVersions\" v WHERE v.\"OrgUnitId\"=u.\"Id\"), " +
            "(SELECT count(*) FROM \"OrgUnitVersions\" v WHERE v.\"OrgUnitId\"=u.\"Id\" AND v.\"ValidTo\" IS NULL AND v.\"ParentId\"=u.\"ParentId\" " +
            "AND v.\"Name\"=u.\"NameAr\" AND v.\"DecisionReference\" IS NOT NULL)), E'\\n') " +
            $"FROM \"OrgUnits\" u WHERE u.\"TenantId\"='{TenantA}' AND u.\"Code\" LIKE 'SYN-%';")).ToDictionary(r => r[1]);
        Assert.Equal(w.Agency.Units.Select(u => u.Code).Order(StringComparer.Ordinal), units.Keys.Order(StringComparer.Ordinal));
        var paths = new Dictionary<string, string> { [w.Agency.Under] = above };
        foreach (var unit in w.Agency.Units)
        {
            var row = units[unit.Code];
            var parent = unit.ParentCode is null || unit.ParentCode == w.Agency.Under ? w.Agency.Under : unit.ParentCode;
            paths[unit.Code] = $"{paths[parent]}{row[0]}/";
            var expected = string.Join('|', w.Units[unit.Code].ToString("D"), unit.Code, unit.NameAr,
                parent == w.Agency.Under ? root.ToString("D") : units[parent][0], paths[unit.Code], "1", "1");
            Assert.True(expected == string.Join('|', row), $"{unit.Code}: expected {expected}, found {string.Join('|', row)}");
        }

        // The people: unit and record in HR.Core, the salary in force in Payroll, the balance in HR.Contracts.
        var records = await RowsAsync(Core,
            "SELECT string_agg(concat_ws('|', e.\"Id\", e.\"PrimaryOrgUnitId\", r.\"OrgUnitId\", r.\"LegalRegimeId\", r.\"PayGradeCode\", " +
            "to_char(r.\"GradeEffectiveFrom\", 'YYYY-MM-DD'), to_char(r.\"StartDate\" AT TIME ZONE 'UTC', 'YYYY-MM-DD')), E'\\n') " +
            "FROM \"Employees\" e JOIN \"EmploymentRecords\" r ON r.\"EmployeeId\"=e.\"Id\" AND r.\"EndDate\" IS NULL AND r.\"GradeEffectiveFrom\" IS NOT NULL " +
            $"WHERE e.\"TenantId\"='{TenantA}' AND e.\"Id\" IN (SELECT \"MadeId\" FROM \"ImportRows\" WHERE \"BatchId\"='{w.Batch:D}');");
        var salaries = await RowsAsync(Payroll,
            $"SELECT string_agg(concat_ws('|', p.\"EmployeeId\", {Sha("p.\"EmployeeId\" || to_char(p.\"BaseSalary\", 'FM9999999999990.00')")}, g.\"GradeCode\", " +
            "to_char(p.\"EffectiveFrom\" AT TIME ZONE 'UTC', 'YYYY-MM-DD')), E'\\n') " +
            "FROM \"EmployeePayProfiles\" p JOIN \"PayGrades\" g ON g.\"Id\"=p.\"PayGradeId\" " +
            $"WHERE p.\"TenantId\"='{TenantA}' AND p.\"IsActive\" AND p.\"EffectiveTo\" IS NULL;");
        var balances = await RowsAsync(Contracts,
            "SELECT string_agg(concat_ws('|', \"EmployeeId\", \"TotalEntitlement\", \"Used\"), E'\\n') FROM \"LeaveBalances\" " +
            $"WHERE \"TenantId\"='{TenantA}' AND \"LeaveType\"='Annual' AND \"Year\"={w.Year};");
        var wrong = new List<string>();
        foreach (var e in w.Agency.Employees)
        {
            var id = w.Id(e);
            var unit = w.Units[e.UnitCode].ToString("D");
            if (e.Index is not (ToClassify or ToChange))
            {
                Compare(e, "record", records, string.Join('|', id.ToString("D"), unit, unit, e.Regime, e.GradeCode, Iso(e.GradeStart), Iso(e.HireDate)));
                Compare(e, "salary", salaries, string.Join('|', id.ToString("D"), Sha256(id.ToString("D") + e.BaseSalary.ToString("0.00", CultureInfo.InvariantCulture)), e.GradeCode, Iso(e.GradeStart)));
            }

            Compare(e, "balance", balances, string.Join('|', id.ToString("D"), e.Entitlement, e.Used));
        }

        Assert.True(wrong.Count == 0, $"{wrong.Count} differences between the files and the services (places in the file): {string.Join("; ", wrong.Take(20))}");

        // Five people of five units, field by field.
        var five = new[] { 15, 31, 47, 64, 77 }.Select(i => w.Agency.Employees[i]).ToList();
        Assert.Equal(5, five.Select(e => e.UnitCode).Distinct().Count());
        foreach (var e in five)
            Assert.Empty(await DifferentFieldsAsync(w, e));

        // What the files did not ask for: no ticket, no card request, no contract, no transaction, no archive item.
        var imported = w.People.Values.ToHashSet();
        var others = new Dictionary<string, int>
        {
            ["card requests"] = (await EmployeesInAsync("idcard_db", "CardRequests")).Count(imported.Contains),
            ["contracts"] = (await EmployeesInAsync(Contracts, "Contracts")).Count(imported.Contains),
            ["transactions"] = (await EmployeesInAsync(Contracts, "ServiceTransactions")).Count(imported.Contains),
            ["archive items"] = (await EmployeesInAsync("archive_db", "ArchiveItems")).Count(imported.Contains),
            ["new tickets"] = (int)((await CountAsync()).Tickets - w.Before.Tickets)
        };
        Assert.All(others, o => Assert.True(o.Value == 0, $"{o.Value} {o.Key} for imported employees"));

        s.Checks(new
        {
            batches = new { agency = w.Batch, pay = w.PayBatch, secondPay = w.SecondPayBatch },
            employees = w.People.Count,
            units = units.Count,
            refused = w.Refused.Select(Shown),
            refusedInPay = w.PayRefused.Select(Shown),
            uploaderApplies = new { answer = (int)w.UploadersApplication, w.StatusAfterIt, payAnswer = (int)w.PayUploadersApplication, w.PayStatusAfterIt },
            countsBefore = w.Before,
            countsAfterTheCheck = w.AfterCheck,
            fieldByField = five.Select(e => new { placeInFile = e.Index, unit = e.UnitCode, differences = 0 }),
            notMade = others,
            w.Seconds
        });
        s.Steps($"""
            1. {Uploader} downloads the template of «استيراد البيانات الأولية» and uploads it filled with 120 units and 2,000 employees, and with one wrong row of
               each kind → the report names exactly those {w.Refused.Count} cells, and every service has what it had.
            2. {Uploader} applies his own file → refused, the batch stays «Ready»; {Applier} applies it.
            3. {Processor} uploads the salaries and the accounts, {Approver} applies them (and not {Processor}); the lines that were wrong come right in a second file;
               {Maker} and {Checker} bring the opening balances in.
            4. HR.Core, Payroll and HR.Contracts have each unit and each employee as the files say (psql, read only; salaries compared by SHA-256).
            5. No imported employee has a ticket, a card request, a contract, a transaction or an archive item.
            """);
        s.Recorder.WriteResult("Pass");

        void Compare(SyntheticEmployee e, string what, IReadOnlyDictionary<Guid, string[]> found, string expected)
        {
            if (!found.TryGetValue(w.Id(e), out var row))
                wrong.Add($"{e.Index}: no {what}");
            else if (string.Join('|', row) != expected)
                wrong.Add($"{e.Index}: another {what}");
        }
    }

    /// <summary>The names of the fields HR.Core holds otherwise than the file. A value leaves the database only as its SHA-256.</summary>
    private static async Task<List<string>> DifferentFieldsAsync(Ops82World w, SyntheticEmployee e)
    {
        var fields = new (string Name, string Sql, string Expected)[]
        {
            ("national number's hash", "e.\"NationalIdHash\"", ImportNationalId.Hash(e.NationalId)),
            ("national number unreadable", "(left(e.\"NationalId\", 5) = 'CfDJ8')::text", "true"),
            ("first name", "e.\"FirstName\"", e.FirstName),
            ("middle name", "coalesce(e.\"MiddleName\", '')", e.MiddleName ?? string.Empty),
            ("family name", "e.\"LastName\"", e.FamilyName),
            ("gender", "e.\"Gender\"::text", Number<Gender>(e.Gender)),
            ("marital status", "e.\"MaritalStatus\"::text", Number<MaritalStatus>(e.MaritalStatus!)),
            ("birth date", "to_char(e.\"BirthDate\" AT TIME ZONE 'UTC', 'YYYY-MM-DD')", Iso(e.BirthDate)),
            ("hire date", "to_char(e.\"HireDate\" AT TIME ZONE 'UTC', 'YYYY-MM-DD')", Iso(e.HireDate)),
            ("unit", "e.\"PrimaryOrgUnitId\"::text", w.Units[e.UnitCode].ToString("D")),
            ("cadre", "e.\"Cadre\"::text", e.Cadre is null ? ((int)EmployeeCadre.Executive).ToString(CultureInfo.InvariantCulture) : Number<EmployeeCadre>(e.Cadre)),
            ("job", $"(r.\"PositionTitle\" = (SELECT j.\"TitleAr\" FROM \"JobCatalogEntries\" j WHERE j.\"TenantId\"=e.\"TenantId\" AND j.\"JobCode\"='{e.JobCode}' LIMIT 1))::text", "true"),
            ("employment type", "r.\"EmploymentType\"::text", "0"),
            ("regime", "r.\"LegalRegimeId\"", e.Regime),
            ("grade", "r.\"PayGradeCode\"", e.GradeCode),
            ("start of the grade", "to_char(r.\"GradeEffectiveFrom\", 'YYYY-MM-DD')", Iso(e.GradeStart)),
            ("start of the record", "to_char(r.\"StartDate\" AT TIME ZONE 'UTC', 'YYYY-MM-DD')", Iso(e.HireDate)),
        };
        var found = (await SeparationJourney.ReadAsync(Core,
            $"SELECT concat_ws('|', {string.Join(", ", fields.Select(f => Sha(f.Sql)))}) FROM \"Employees\" e JOIN \"EmploymentRecords\" r ON r.\"EmployeeId\"=e.\"Id\" " +
            $"WHERE e.\"Id\"='{w.Id(e):D}';")).Split('|');
        Assert.Equal(fields.Length, found.Length);
        return [.. fields.Where((f, i) => found[i] != Sha256(f.Expected)).Select(f => $"{e.Index}: {f.Name}")];

        static string Number<T>(string shown) where T : struct, Enum =>
            Convert.ToInt32(Enum.GetValues<T>().First(v => EnumDisplayExtensions.GetDisplayName(v) == shown), CultureInfo.InvariantCulture)
                .ToString(CultureInfo.InvariantCulture);
    }

    // ------------------------------------------------------------------------------------------------ 82b

    [SkippableFact]
    public async Task Ops82b_the_same_files_again_add_nothing_and_a_small_file_adds_what_is_right_in_it()
    {
        var s = await StartAsync("82b", "The three files a second time: every row «موجود», nothing new in any service, and the balances refused; then a file of ten employees, one with a date in a wrong form: nine are added and one is in the report",
            Uploader, Applier, Processor, Maker, Checker);
        var w = await import.MadeAsync(s);
        var before = await CountAsync();
        s.Before(new { before });

        using var uploader = await ScreenSession.OpenAsync(Uploader, s.Recorder);
        var again = await UploadAsync(uploader, "82b-agency-again", AgencyPages, "AC-OPS-82 agency again.xlsx", w.AgencyFile.Content);
        var agencyEnded = await Ops82Import.StatusAsync(Core, again, TimeSpan.FromMinutes(10), ImportBatchStatus.Ready, ImportBatchStatus.Rejected);
        var agency = await ResultsAsync(Core, again);
        Assert.Equal(ImportBatchStatus.Rejected, agencyEnded);
        Assert.Equal(w.Agency.Units.Count, agency[(ImportRowPart.Units, ImportRowResult.Existing)]);
        Assert.Equal(w.Agency.Employees.Count, agency[(ImportRowPart.Employees, ImportRowResult.Existing)]);
        Assert.DoesNotContain(agency.Keys, k => k.Result is not (ImportRowResult.Existing or ImportRowResult.Refused));

        Dictionary<(ImportRowPart Part, ImportRowResult Result), int> pay;
        using (var processor = await ScreenSession.OpenAsync(Processor, s.Recorder))
        {
            var payAgain = await UploadAsync(processor, "82b-pay-again", PayPages, "AC-OPS-82 pay again.xlsx", w.PayFile.Content);
            await Ops82Import.StatusAsync(Payroll, payAgain, TimeSpan.FromMinutes(10), ImportBatchStatus.Ready, ImportBatchStatus.Rejected);
            pay = await ResultsAsync(Payroll, payAgain);
            // One line waits for a person nobody added, so the batch stands and is cancelled by whoever brought it.
            await processor.PostAsync("82b-pay-cancel", $"{PayPages}/Details/{payAgain:D}", $"{PayPages}/Cancel/{payAgain:D}");
            Assert.Equal(ImportBatchStatus.Cancelled, await Ops82Import.StatusAsync(Payroll, payAgain));
            Assert.Equal(0, await SeparationJourney.CountAsync(Payroll, $"SELECT count(*) FROM \"ImportRows\" WHERE \"BatchId\"='{payAgain:D}' AND \"Content\" IS NOT NULL;"));
        }

        Assert.DoesNotContain(pay.Keys, k => k.Result is ImportRowResult.New or ImportRowResult.Made);
        var wrongSalaries = w.PayFile.Faults.Where(f => f.Part == "الراتب").Select(f => f.Row).Distinct().Count();
        // The line that repeats a person is one row more than the people; the lines that were wrong still are.
        Assert.Equal(w.Agency.Employees.Count + 1 - wrongSalaries, pay[(ImportRowPart.Pay, ImportRowResult.Existing)]);

        var (dryStatus, dry) = await AcceptanceLeaveBalances.OpeningAsync(Maker, "dry-run", w.BalancesFile, fileName: "AC-OPS-82 balances.xlsx");
        var refusal = ErrorsOf(dry);
        Assert.Contains("لا يُطبّق ملف ثانٍ", refusal, StringComparison.Ordinal);
        Assert.Equal(before, await CountAsync());

        // Ten more, one of them with a date nobody can read for certain.
        var small = SyntheticAgency.Create(w.Templates, new SyntheticOptions { Today = Today, Under = w.Agency.Under, Prefix = "SYB", Series = 1, Employees = 10, Units = 5 });
        const int badRow = 6;
        var file = Spoiled(small.AgencyFile().Content, "الموظفون", badRow, "تاريخ الميلاد", "31-12-1990");
        var ten = await UploadAsync(uploader, "82b-ten", AgencyPages, "AC-OPS-82 ten.xlsx", file);
        await Ops82Import.StatusAsync(Core, ten, TimeSpan.FromMinutes(5), ImportBatchStatus.Ready, ImportBatchStatus.Rejected);
        await ApplyAsync(s.Recorder, Applier, "82b-ten-apply", AgencyPages, "Apply", ten);
        await Ops82Import.StatusAsync(Core, ten, TimeSpan.FromMinutes(5), ImportBatchStatus.Applied);
        var tenResults = await ResultsAsync(Core, ten);
        var report = await RefusedAsync(uploader, "82b-ten-refused", AgencyPages, ten);
        Assert.Equal((5, 9, 1), (tenResults[(ImportRowPart.Units, ImportRowResult.Made)], tenResults[(ImportRowPart.Employees, ImportRowResult.Made)],
            tenResults[(ImportRowPart.Employees, ImportRowResult.Refused)]));
        Assert.Equal([new SyntheticFault("الموظفون", badRow, "تاريخ الميلاد", "التاريخ غير مقروء: اكتبه بالشكل 2001-12-31 أو 31/12/2001.")], report);
        var after = await CountAsync();
        Assert.Equal((before.Units + 5, before.Employees + 9), (after.Units, after.Employees));

        s.Checks(new { agencyAgain = Counted(agency), payAgain = Counted(pay), balancesAgain = new { answer = (int)dryStatus, refusal }, ten = Counted(tenResults), report = report.Select(Shown), before, after });
        s.Steps($"""
            1. The first import's file again by {Uploader} → every unit and every employee «موجود», the wrong rows refused as before, and the batch ends by itself.
            2. The salaries' file again by {Processor} → nothing new; the one line that waits for a person is cancelled with its batch, whose rows give up what they held.
            3. The balances again by {Maker} → refused: this agency and year have a file already. No service has more or less than before.
            4. Ten employees, one birth date written 31-12-1990 → {Applier} applies, nine are added, and «تنزيل المرفوض» names the row, the column and how to write it.
            """);
        s.Recorder.WriteResult("Pass");
    }

    // ------------------------------------------------------------------------------------------------ 82c

    [SkippableFact]
    public async Task Ops82c_a_units_logins_are_provisioned_and_a_card_opens_one_of_them_once()
    {
        var s = await StartAsync("82c", "Only the marked employees have a Keycloak user after the import; one unit with what is under it is provisioned; one login card opens the system once, for its owner alone, and its password is written nowhere",
            DirectoryMaker);
        var w = await import.MadeAsync(s);
        var logins = await LoginsAsync(w);
        var marked = w.Agency.Employees.Where(e => e.Login).ToList();
        Assert.Equal(w.Agency.Employees.Count, logins.Count);
        Assert.All(marked, e => Assert.True(logins[w.Id(e)] is { Status: "Succeeded", KeycloakId.Length: > 0 }, $"{e.Index}: marked in the file, without a Keycloak user"));
        Assert.All(w.Agency.Employees.Where(e => !e.Login), e => Assert.True(logins[w.Id(e)] is { Status: "Deferred", KeycloakId.Length: 0 }, $"{e.Index}: not deferred"));

        // A section with the sections under it.
        var unit = w.Agency.Units.First(u => u.ParentCode != w.Agency.Under && w.Agency.Units.Any(c => c.ParentCode == u.Code));
        var under = new HashSet<string> { unit.Code };
        foreach (var u in w.Agency.Units.Where(u => u.ParentCode is not null && under.Contains(u.ParentCode)))
            under.Add(u.Code);
        var chosen = w.Agency.Employees.Where(e => under.Contains(e.UnitCode) && !e.Login).ToList();
        s.Before(new { marked = marked.Count, deferred = w.Agency.Employees.Count - marked.Count, unit = unit.Code, unitsUnderIt = under.Count - 1, chosen = chosen.Count });

        using var maker = await ScreenSession.OpenAsync(DirectoryMaker, s.Recorder);
        const string pages = "ui/auth-directory/ProvisioningBatches";
        var filter = $"All=true&UnitId={w.Units[unit.Code]:D}&State=Deferred";
        var started = await maker.PostAsync("82c-provision", $"{pages}/Create?{filter}", $"{pages}/Start",
            new Dictionary<string, string> { ["All"] = "true", ["UnitId"] = w.Units[unit.Code].ToString("D"), ["State"] = "Deferred" });
        Assert.True(started.Location?.Contains("/ProvisioningBatches/Details/", StringComparison.Ordinal) == true, $"The unit's logins were not taken ({(int)started.Status}): {started.Alerts}");
        var finished = started.Html;
        Assert.True(await PollAsync(async () => Mark(finished = (await maker.GetAsync("82c-batch", started.Location!)).Html, "data-batch-waiting") == 0, TimeSpan.FromMinutes(10)),
            $"{Mark(finished, "data-batch-waiting")} logins still wait to be provisioned.");
        Assert.Equal((chosen.Count, chosen.Count, 0), (Mark(finished, "data-batch-requested"), Mark(finished, "data-batch-succeeded"), Mark(finished, "data-batch-failed")));

        logins = await LoginsAsync(w);
        using (var admin = await Sep62Keycloak.AdminAsync())
        {
            foreach (var e in chosen)
            {
                var login = logins[w.Id(e)];
                Assert.True(login is { Status: "Succeeded", KeycloakId.Length: > 0 }, $"{e.Index}: {login.Status}");
                var attributes = (Employee: await Sep62Keycloak.AttributeAsync(admin, login.KeycloakId, "employee_id"),
                    Tenant: await Sep62Keycloak.AttributeAsync(admin, login.KeycloakId, "tenant_id"),
                    Unit: await Sep62Keycloak.AttributeAsync(admin, login.KeycloakId, "scope_org_unit_id"));
                Assert.True(attributes == (w.Id(e).ToString("D"), TenantA, w.Units[e.UnitCode].ToString("D")), $"{e.Index}: other attributes in Keycloak");
            }
        }

        Assert.All(w.Agency.Employees.Where(e => !e.Login && !under.Contains(e.UnitCode)), e => Assert.True(logins[w.Id(e)].Status == "Deferred", $"{e.Index}: provisioned, though of another unit"));

        // One card.
        var owner = chosen[0];
        var ownLogin = logins[w.Id(owner)];
        var issue = new Dictionary<string, string> { ["loginIds"] = ownLogin.Id.ToString("D") };
        var card = await maker.PostAsync("82c-card", $"ui/auth-directory/LoginCards/Create?loginIds={ownLogin.Id:D}", "ui/auth-directory/LoginCards/Issue", issue);
        var temporary = WebUtility.HtmlDecode(Regex.Match(card.Html, "data-login-password[^>]*>([^<]+)<").Groups[1].Value).Trim();
        Assert.True(card.Status == HttpStatusCode.OK && temporary.Length > 0 && card.Html.Contains($"data-login-card=\"{ownLogin.Username}\"", StringComparison.Ordinal),
            $"No card was issued ({(int)card.Status}): {card.Alerts}");

        // Its owner signs in on Keycloak's page, is asked for a password of his own, and lands on his own page.
        const string own = "/ui/hr-core/EssPortal";
        var chosenPassword = Sep62Keycloak.NewPassword();
        var (browser, _) = await AcOps39KeycloakDataProtectionTests.BrowserSignInAsync(ownLogin.Username, temporary, "the card's owner", own, chosen: chosenPassword);
        int ownPage;
        using (browser)
        using (var page = await browser.GetAsync(AcOps39KeycloakDataProtectionTests.Gateway + own))
            ownPage = (int)page.StatusCode;
        var old = await Sep62Keycloak.PasswordGrantAsync(ownLogin.Username, temporary);
        var (_, token, _, error) = await Sep62Keycloak.PasswordGrantAsync(ownLogin.Username, chosenPassword);
        Assert.True(token is not null, $"The owner's own password was refused: {error}");
        var claims = Sep62Keycloak.Claims(token);
        Assert.Equal((w.Id(owner).ToString("D"), TenantA, w.Units[owner.UnitCode].ToString("D")),
            (Claim(claims, "employee_id"), Claim(claims, "tenant_id"), Claim(claims, "scope_org_unit_id")));
        int hrPage;
        using (var http = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false }))
        {
            http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
            using var answer = await http.GetAsync(AcOps39KeycloakDataProtectionTests.Gateway + "/ui/hr-core/Employees");
            hrPage = (int)answer.StatusCode;
        }

        Assert.Equal((200, 403), (ownPage, hrPage));
        Assert.Null(old.AccessToken);

        // The card's password is not shown twice, and it is in no log and in no table.
        var second = await maker.PostAsync("82c-second-card", $"ui/auth-directory/LoginCards/Create?loginIds={ownLogin.Id:D}", "ui/auth-directory/LoginCards/Issue", issue);
        Assert.Equal((0, 1), (int.Parse(Regex.Match(second.Html, "data-cards-issued=\"(\\d+)\"").Groups[1].Value, CultureInfo.InvariantCulture), Mark(second.Html, "data-cards-refused")));
        Assert.Contains("اختار صاحب الحساب كلمة مروره: تعيدها إدارة Keycloak وحدها.", second.Html, StringComparison.Ordinal);
        var written = new List<string>();
        foreach (var service in new[] { "auth-directory-web", "gateway", "keycloak" })
        {
            var (exit, log) = await AcceptanceMessagingHelper.RunProcessAsync("docker", "logs", await AcceptanceMessagingHelper.ResolveAcceptanceContainerAsync(service));
            Assert.True(exit == 0 && log.Length > 0, $"The log of {service} was not read.");
            if (log.Contains(temporary, StringComparison.Ordinal))
                written.Add($"the log of {service}");
        }

        var (dumped, dump) = await AcceptanceMessagingHelper.RunProcessAsync("docker", "exec", await AcceptanceMessagingHelper.ResolveAcceptanceContainerAsync("postgres"),
            "pg_dump", "-U", AcceptanceMessagingHelper.ReaderRole, "--data-only", Auth);
        Assert.True(dumped == 0 && dump.Contains(ownLogin.Id.ToString("D"), StringComparison.Ordinal), "The directory's tables were not read.");
        if (dump.Contains(temporary, StringComparison.Ordinal))
            written.Add("a table of the directory");
        Assert.True(written.Count == 0, $"The card's password is in {string.Join(" and in ", written)}.");

        s.Checks(new
        {
            marked = marked.Count,
            unit = unit.Code,
            units = under.Count,
            provisioned = chosen.Count,
            cardOwner = owner.Index,
            ownPage,
            hrPage,
            cardsPasswordAfterTheFirstSignIn = old.Error,
            passwordWrittenIn = written
        });
        s.Steps($"""
            1. After the import {marked.Count} logins, the ones marked in the file, have a Keycloak user; the others are «مؤجَّل».
            2. {DirectoryMaker} provisions {unit.Code} with what is under it → {chosen.Count} logins, each with its employee, its agency and its unit in Keycloak; no other login moved.
            3. One card: its owner signs in on Keycloak's page, has to choose a password, sees «بوابتي» and gets 403 from the employees' list; the card's password opens nothing more.
            4. A second card for him is refused; the card's password is in no log and in no table.
            """);
        s.Recorder.WriteResult("Pass");
    }

    private sealed record Login(Guid Id, string Username, string KeycloakId, string Status);

    private static async Task<Dictionary<Guid, Login>> LoginsAsync(Ops82World w)
    {
        var imported = w.People.Values.ToHashSet();
        return Lines(await SeparationJourney.ReadAsync(Auth,
                "SELECT string_agg(concat_ws('|', \"EmployeeId\", \"Id\", \"Username\", coalesce(\"KeycloakUserId\"::text, ''), \"IdpProvisioningStatus\"), E'\\n') " +
                $"FROM \"AuthUsers\" WHERE \"TenantId\"='{TenantA}' AND \"EmployeeId\" IS NOT NULL;"))
            .Where(r => imported.Contains(Guid.Parse(r[0]))).ToDictionary(r => Guid.Parse(r[0]), r => new Login(Guid.Parse(r[1]), r[2], r[3], r[4]));
    }

    // ------------------------------------------------------------------------------------------------ 82d

    [SkippableFact]
    public async Task Ops82d_the_banks_file_verifies_the_accounts_and_a_run_pays_into_them()
    {
        var s = await StartAsync("82d", "Every imported account waits for the bank, registered by the officer who uploaded it; the bank's file verifies them in one act by the other officer, except what the bank says otherwise; a run then carries the verified accounts and names who has none",
            Processor, Approver);
        var w = await import.MadeAsync(s);
        var registrar = await SeparationJourney.ReadAsync(Payroll, $"SELECT \"UploadedBy\" FROM \"ImportBatches\" WHERE \"Id\"='{w.PayBatch:D}';");
        Assert.Equal(await OwnIdAsync(Processor), registrar);
        var accounts = await AccountsAsync(w);
        var withAccount = w.Agency.Employees.Where(e => e.Account is not null).ToList();
        Assert.Equal(withAccount.Count, accounts.Count);
        Assert.All(withAccount, e => Assert.True(accounts.TryGetValue(w.Id(e), out var a) && a.Status == "0" && a.CreatedBy == registrar && a.VerifiedBy.Length == 0,
            $"{e.Index}: his account does not wait for the bank as its registrar left it"));
        s.Before(new { pendingAccounts = accounts.Count, withoutAccount = w.Agency.Employees.Count - withAccount.Count });

        // Forty lines: thirty-seven right, one of another holder, one the bank does not confirm, one nobody has.
        var forty = withAccount.Where(e => e.Index >= 700).Take(39).ToList();
        var (right, otherHolder, notConfirmed) = (forty[..37], forty[37], forty[38]);
        var file = w.Agency.BankFile(
        [
            .. right.Select(e => new SyntheticBankLine(e.Account!, e.FullName, Confirmed: true)),
            new SyntheticBankLine(otherHolder.Account!, "صاحب حساب آخر", Confirmed: true),
            new SyntheticBankLine(notConfirmed.Account!, notConfirmed.FullName, Confirmed: false),
            new SyntheticBankLine(w.Agency.UnknownAccount(), "لا أحد", Confirmed: true)
        ]);
        var letter = new Dictionary<string, string> { ["reference"] = "AC-OPS-82/BANK-1" };
        int page, upload;
        using (var processor = await ScreenSession.OpenAsync(Processor, s.Recorder))
        {
            page = (int)(await processor.GetAsync("82d-registrar-page", BankPages)).Status;
            upload = (int)(await processor.PostFileAsync("82d-registrar-upload", PayPages, $"{BankPages}/Upload", "AC-OPS-82 bank.xlsx", file, letter)).Status;
        }

        Assert.Equal((403, 403), (page, upload));
        Guid batch;
        IReadOnlyList<SyntheticFault> refused;
        using (var approver = await ScreenSession.OpenAsync(Approver, s.Recorder))
        {
            batch = await UploadAsync(approver, "82d-bank-upload", BankPages, "AC-OPS-82 bank.xlsx", file, letter);
            await Ops82Import.StatusAsync(Payroll, batch, TimeSpan.FromMinutes(5), ImportBatchStatus.Ready, ImportBatchStatus.Rejected);
            refused = await RefusedAsync(approver, "82d-bank-refused", BankPages, batch);
        }

        await ApplyAsync(s.Recorder, Approver, "82d-bank-confirm", BankPages, "Confirm", batch);
        await Ops82Import.StatusAsync(Payroll, batch, TimeSpan.FromMinutes(5), ImportBatchStatus.Applied);
        Assert.Equal(
        [
            (39, "اسم صاحب الحساب عند المصرف غير الاسم المسجَّل."), (40, "لم يؤكّده المصرف: يبقى بانتظار التحقق."), (41, "لا حساب بهذا الرقم بانتظار التحقق.")
        ], refused.OrderBy(r => r.Row).Select(r => (r.Row, r.Reason)));
        var verifier = await OwnIdAsync(Approver);
        accounts = await AccountsAsync(w);
        Assert.All(right, e => Assert.True(accounts[w.Id(e)] is { Status: "1" } a && a.VerifiedBy == verifier, $"{e.Index}: not verified"));
        Assert.Equal(right.Count, accounts.Values.Count(a => a.Status == "1"));
        Assert.All([otherHolder, notConfirmed], e => Assert.Equal("0", accounts[w.Id(e)].Status));

        // The run: the account of a verified employee is on his line; whoever waits for the bank is named as having none.
        using var api = await PayrollApi.PayrollAsync(s.Recorder, Processor, "82d");
        using var second = await PayrollApi.PayrollAsync(s.Recorder, Approver, "82d");
        var (month, run, _) = await AcceptancePayrollMonths.CreateRunAsync(api.Http, s.Recorder, "82d", AcceptancePayrollMonths.WindowOf(Ac));
        int lines, withoutAccount;
        double calculation;
        string cancelled;
        try
        {
            calculation = await CalculateAsync(s, api, run);
            var onLines = await RowsAsync(Payroll,
                $"SELECT string_agg(concat_ws('|', \"EmployeeId\", coalesce(\"BankAccountId\"::text, '')), E'\\n') FROM \"SalaryLines\" WHERE \"PayrollRunId\"='{run}';");
            lines = onLines.Count;
            Assert.All(w.Agency.Employees, e => Assert.True(onLines.ContainsKey(w.Id(e)), $"{e.Index}: no line in the run"));
            Assert.All(right, e => Assert.True(onLines[w.Id(e)][1] == accounts[w.Id(e)].Id, $"{e.Index}: his line does not carry his verified account"));
            var readiness = await api.ReadAsync("bank-readiness", $"api/payroll/runs/{run}/bank-readiness", capture: false);
            var none = readiness.GetProperty("employeesWithoutAccount").EnumerateArray().Select(i => i.GetGuid()).ToHashSet();
            withoutAccount = none.Count;
            Assert.Equal(lines, readiness.GetProperty("lines").GetInt32());
            Assert.True(none.Contains(w.Id(otherHolder)) && none.Contains(w.Id(notConfirmed)), "An employee whose account waits for the bank is not named as having none.");
            Assert.All(right, e => Assert.False(none.Contains(w.Id(e)), $"{e.Index}: verified, and named as having none"));
        }
        finally
        {
            cancelled = await PayrollCycleDriver.CancelUnlessPostedAsync(api, second, "82d", run, "AC-OPS-82d: a calculation to read the imported employees' lines");
        }

        s.Checks(new
        {
            batch,
            registrarOnTheBanksPages = new { page, upload },
            verified = right.Count,
            stay = refused.Select(Shown),
            month = AcceptancePayrollMonths.Ym(month),
            lines,
            withoutAccount,
            calculationSeconds = calculation,
            cancelled
        });
        s.Steps($"""
            1. Every imported account is «بانتظار التحقق» and its registrar is {Processor}, who gets 403 for the bank's file, its page and its upload.
            2. {Approver} uploads the bank's file of 40 accounts and confirms → 37 verified in one act; another holder's name, a «لا» and an unknown number stay, each with its reason.
            3. The regular run of {AcceptancePayrollMonths.Ym(month)} is calculated ({lines} lines) → a verified employee's line carries his account; the readiness names who waits for the bank
               as having none. The run is cancelled ({cancelled}).
            """);
        s.Recorder.WriteResult("Pass");
    }

    /// <summary>
    /// Three thousand lines can take longer than one answer may (the gateway's limit): the state of the run then says when it is done.
    /// </summary>
    private static async Task<double> CalculateAsync(Sep60Scenario s, PayrollApi api, string run)
    {
        var clock = System.Diagnostics.Stopwatch.StartNew();
        try
        {
            var (status, body, _) = await api.PostAsync("calculate", $"api/payroll/runs/{run}/calculate", capture: false);
            Assert.True((int)status == 200 || (int)status >= 500, $"The calculation answered {(int)status}: {PayrollApi.Error(body)}");
        }
        catch (TaskCanceledException)
        {
            // The client gave up waiting; the calculation goes on.
        }

        var state = string.Empty;
        Assert.True(await PollAsync(async () => (state = AcceptancePayrollMonths.RunStatus(await api.ReadAsync("run", $"api/payroll/runs/{run}", capture: false))) == "Calculated",
            TimeSpan.FromMinutes(10)), $"The run is {state} ten minutes after its calculation was asked for.");
        var seconds = Math.Round(clock.Elapsed.TotalSeconds, 1);
        s.Recorder.RecordTiming("82d-calculation-seconds", seconds);
        return seconds;
    }

    private sealed record Account(string Id, string Status, string CreatedBy, string VerifiedBy);

    private static async Task<Dictionary<Guid, Account>> AccountsAsync(Ops82World w)
    {
        var imported = w.People.Values.ToHashSet();
        return Lines(await SeparationJourney.ReadAsync(Payroll,
                "SELECT string_agg(concat_ws('|', \"EmployeeId\", \"Id\", \"Status\", coalesce(\"CreatedBy\"::text, ''), coalesce(\"VerifiedBy\"::text, '')), E'\\n') " +
                $"FROM \"EmployeeBankAccounts\" WHERE \"TenantId\"='{TenantA}';"))
            .Where(r => imported.Contains(Guid.Parse(r[0]))).ToDictionary(r => Guid.Parse(r[0]), r => new Account(r[1], r[2], r[3], r[4]));
    }

    // ------------------------------------------------------------------------------------------------ 82e

    [SkippableFact]
    public async Task Ops82e_a_regime_is_proposed_by_one_and_approved_by_another_and_reaches_payroll_and_the_transfer()
    {
        var s = await StartAsync("82e", "A record without a regime is on the list at once; one person proposes with a reference and another approves; the record, its history, the exception, Payroll and a transfer all have it. A change of regime opens no exception, and an employee is not added without one",
            Uploader, SecondPerson, Movements);
        var w = await import.MadeAsync(s);
        var (first, changed) = (w.Agency.Employees[ToClassify], w.Agency.Employees[ToChange]);
        Assert.Equal((Law50, Law50), (first.Regime, changed.Regime));
        var (id, other) = (w.Id(first), w.Id(changed));
        s.Before(new { toClassify = first.Index, toChange = changed.Index });
        using var proposer = await ScreenSession.OpenAsync(Uploader, s.Recorder);
        using var decider = await ScreenSession.OpenAsync(SecondPerson, s.Recorder);

        // A record of the employment page's own form, «غير مصنّف بعد».
        const string records = "ui/hr-core/EmploymentRecords/Create";
        var added = await proposer.PostAsync("82e-record", $"{records}?employeeId={id:D}", records, new Dictionary<string, string>
        {
            ["EmployeeId"] = id.ToString("D"),
            ["PositionTitle"] = "سجل بلا نظام خدمة",
            ["OrgUnitId"] = w.Units[first.UnitCode].ToString("D"),
            ["StartDate"] = Iso(Today),
            ["EmploymentType"] = "0",
            ["Status"] = "active",
            ["LegalRegimeId"] = string.Empty
        });
        Assert.True(added.Says("تم إضافة السجل الوظيفي"), $"The record was not added ({(int)added.Status}): {added.Alerts}");
        var record = Guid.Parse(await SeparationJourney.ReadAsync(Core,
            $"SELECT \"Id\" FROM \"EmploymentRecords\" WHERE \"EmployeeId\"='{id:D}' AND \"LegalRegimeId\" IS NULL AND \"EndDate\" IS NULL;"));
        Assert.Equal("0|0", await ExceptionAsync(id));
        Assert.True(await IsListedAsync(proposer, id), "He is not on «الاستثناءات المفتوحة».");

        var request = await ProposeAsync(proposer, "82e-propose", id, Law53, "AC-OPS-82/REGIME-1", effective: null);
        var own = await proposer.PostAsync("82e-approve-own", Requests, $"{Requests}/Approve/{request:D}");
        Assert.Equal("0", await RequestAsync(request));
        var approved = await decider.PostAsync("82e-approve", Requests, $"{Requests}/Approve/{request:D}");
        Assert.True(approved.Says("اعتُمد نظام الخدمة."), $"The regime was not approved ({(int)approved.Status}): {approved.Alerts}");

        Assert.Equal("1", await RequestAsync(request));
        Assert.Equal(Law53, await SeparationJourney.ReadAsync(Core, $"SELECT coalesce(\"LegalRegimeId\", '') FROM \"EmploymentRecords\" WHERE \"Id\"='{record:D}';"));
        Assert.Equal($"|{Law53}|AC-OPS-82/REGIME-1", await HistoryAsync(record));
        Assert.Equal("0|1|" + Law53, await SeparationJourney.ReadAsync(Core,
            $"SELECT concat_ws('|', \"ExceptionType\", \"Status\", \"ResolvedRegimeId\") FROM \"ServiceRegimeExceptions\" WHERE \"EmployeeId\"='{id:D}';"));
        Assert.Equal(id.ToString("D"), await SeparationJourney.ReadAsync(Core,
            $"SELECT \"EmployeeId\" FROM \"EmployeeRegimeClassificationRequests\" WHERE \"Id\"='{request:D}' AND \"DecidedBy\" <> \"RequestedBy\";"));
        Assert.True(await PollAsync(() => HasPayrollRegimeAsync(id), TimeSpan.FromMinutes(5)), "Payroll's version in force does not have the approved regime.");

        // HR.Movements asks HR.Core which regime he is under.
        Guid transfer;
        using (var movements = await ScreenSession.OpenAsync(Movements, s.Recorder))
        {
            transfer = await AcMov73FinancialEffectTests.TransferAsync(movements, "82e-transfer", id, w.Units[first.UnitCode], w.Units[w.Agency.Units[2].Code], Today.AddDays(30), grade: null);
        }

        Assert.Equal(Law53, await AcMov73FinancialEffectTests.Mov($"SELECT coalesce(\"SourceLegalRegimeId\", '') FROM \"TransferRequests\" WHERE \"Id\"='{transfer:D}';"));

        // A change from one regime to another, by the same two.
        var change = await ProposeAsync(proposer, "82e-change", other, $"{Law53}|agency_reclassification", "AC-OPS-82/REGIME-2", Today);
        var changeApproved = await decider.PostAsync("82e-change-approve", Requests, $"{Requests}/Approve/{change:D}");
        Assert.True(changeApproved.Says("اعتُمد نظام الخدمة."), $"The change was not approved ({(int)changeApproved.Status}): {changeApproved.Alerts}");
        Assert.Equal(Law53, await SeparationJourney.ReadAsync(Core,
            $"SELECT \"LegalRegimeId\" FROM \"EmploymentRecords\" WHERE \"EmployeeId\"='{other:D}' AND \"EndDate\" IS NULL;"));
        Assert.Equal(string.Empty, await ExceptionAsync(other));
        Assert.True(await PollAsync(() => HasPayrollRegimeAsync(other), TimeSpan.FromMinutes(5)), "Payroll's version in force does not have the changed regime.");

        // The employee's own form asks for it, beside the field.
        const string form = "ui/hr-core/Employees/Create";
        var person = SyntheticAgency.Create(w.Templates, new SyntheticOptions { Today = Today, Under = w.Agency.Under, Prefix = "SYC", Series = 2, Employees = 1, Units = 1 }).Employees[0];
        var refused = await proposer.PostAsync("82e-employee-without-regime", form, form, new Dictionary<string, string>
        {
            ["NationalId"] = person.NationalId,
            ["FirstName"] = person.FirstName,
            ["LastName"] = person.FamilyName,
            ["BirthDate"] = Iso(person.BirthDate),
            ["Gender"] = nameof(Gender.Male),
            ["MaritalStatus"] = nameof(MaritalStatus.Single),
            ["PrimaryOrgUnitId"] = w.Units[first.UnitCode].ToString("D"),
            ["HireDate"] = Iso(person.HireDate),
            ["Cadre"] = nameof(EmployeeCadre.Executive),
            ["LegalRegimeId"] = string.Empty
        });
        Assert.Equal(HttpStatusCode.OK, refused.Status);
        Assert.Matches("data-valmsg-for=\"LegalRegimeId\"[^>]*>\\s*نظام الخدمة مطلوب", refused.Html);
        Assert.Equal(0, await SeparationJourney.CountAsync(Core, $"SELECT count(*) FROM \"Employees\" WHERE \"NationalIdHash\"='{ImportNationalId.Hash(person.NationalId)}';"));

        s.Checks(new
        {
            record,
            request,
            ownApproval = new { answer = (int)own.Status, own.Alerts },
            approved = approved.Alerts,
            transfer,
            change,
            exceptionsOfTheChanged = 0,
            formWithoutRegime = "نظام الخدمة مطلوب"
        });
        s.Steps($"""
            1. {Uploader} adds an employment record «غير مصنّف بعد» to an imported employee → he is on «الاستثناءات المفتوحة» at once.
            2. {Uploader} proposes law 53 with a decision's reference and may not approve it; {SecondPerson} approves → the record, its history row, the resolved exception.
            3. Payroll's version in force has the regime's code, and a transfer request of his by {Movements} carries the regime.
            4. Another employee goes from law 50 to law 53 the same way → no exception was opened for him.
            5. The employee's form without a regime → «نظام الخدمة مطلوب» beside the field, and nobody is added.
            """);
        s.Recorder.WriteResult("Pass");
    }

    private const string Requests = "ui/hr-core/ServiceRegimeRequests";

    private static async Task<Guid> ProposeAsync(ScreenSession proposer, string step, Guid employee, string choice, string reference, DateOnly? effective)
    {
        var form = $"{Requests}/Create?employeeIds={employee:D}";
        var page = await proposer.GetAsync($"{step}-form", form);
        Assert.True(page.Html.Contains($"value=\"{choice}\"", StringComparison.Ordinal), $"{step}: the form does not offer {choice}.");
        var fields = new Dictionary<string, string>
        {
            ["EmployeeIds"] = employee.ToString("D"),
            ["Choice"] = choice,
            ["DecisionReference"] = reference,
            ["Reason"] = "AC-OPS-82e"
        };
        if (effective is { } from)
            fields["EffectiveFrom"] = Iso(from);
        var posted = await proposer.PostAsync(step, form, $"{Requests}/Create", fields);
        Assert.True(posted.Says("سُجّل الاقتراح، وهو بانتظار اعتماد شخص آخر."), $"{step}: not proposed ({(int)posted.Status}): {posted.Alerts}");
        return Guid.Parse(await SeparationJourney.ReadAsync(Core,
            $"SELECT \"Id\" FROM \"EmployeeRegimeClassificationRequests\" WHERE \"EmployeeId\"='{employee:D}' AND \"Status\"=0;"));
    }

    private static Task<string> RequestAsync(Guid request) =>
        SeparationJourney.ReadAsync(Core, $"SELECT \"Status\" FROM \"EmployeeRegimeClassificationRequests\" WHERE \"Id\"='{request:D}';");

    private static Task<string> ExceptionAsync(Guid employee) => SeparationJourney.ReadAsync(Core,
        $"SELECT coalesce(string_agg(\"ExceptionType\" || '|' || \"Status\", ','), '') FROM \"ServiceRegimeExceptions\" WHERE \"EmployeeId\"='{employee:D}';");

    private static Task<string> HistoryAsync(Guid record) => SeparationJourney.ReadAsync(Core,
        "SELECT string_agg(coalesce(\"FromRegimeId\", '') || '|' || \"ToRegimeId\" || '|' || \"TransitionDecisionRef\", ',') " +
        $"FROM \"EmploymentRegimeTransitions\" WHERE \"EmploymentRecordId\"='{record:D}';");

    private static async Task<bool> HasPayrollRegimeAsync(Guid employee) => await SeparationJourney.CountAsync(Payroll,
        $"SELECT count(*) FROM \"EmployeePayProfiles\" WHERE \"EmployeeId\"='{employee:D}' AND \"IsActive\" AND \"EffectiveTo\" IS NULL AND \"RegimeCode\"='LAW_53_2021';") == 1;

    private static async Task<bool> IsListedAsync(ScreenSession session, Guid employee)
    {
        for (var page = 1; page <= 20; page++)
        {
            var html = (await session.GetAsync("82e-open-exceptions", $"ui/hr-core/ServiceRegimeExceptions?PageSize=100&Page={page}")).Html;
            if (html.Contains($"data-regime-employee=\"{employee:D}\"", StringComparison.OrdinalIgnoreCase))
                return true;
            if (!html.Contains("data-regime-exception=", StringComparison.Ordinal))
                return false;
        }

        return false;
    }

    // ------------------------------------------------------------------------------------------------ 82f

    [SkippableFact]
    public async Task Ops82f_the_reconciliation_counts_what_the_services_have_and_nobody_signs_it_here()
    {
        var s = await StartAsync("82f", "The reconciliation of the import: its numbers are the services' own, it says «مطابق», its PDF is the agency's with an empty signature box, and whoever uploaded the file is not offered the signature",
            Uploader, Applier);
        var w = await import.MadeAsync(s);
        s.Before(new { w.Batch });

        // The class's own count, of the same people and units.
        var imported = w.People.Values.ToHashSet();
        var units = w.Units.Values.ToHashSet();
        var source = await ResultsAsync(Core, w.Batch);
        var verified = (await EmployeesInAsync(Payroll, "EmployeeBankAccounts", "\"Status\"=1")).Where(imported.Contains).ToHashSet();
        var pending = (await EmployeesInAsync(Payroll, "EmployeeBankAccounts", "\"Status\"=0")).Where(imported.Contains).Count(e => !verified.Contains(e));
        var counted = new Dictionary<string, int>
        {
            ["الرواتب: وحدات الدفعة"] = await UnitsInAsync(Payroll, units),
            ["الرواتب: له ملف راتب"] = (await EmployeesInAsync(Payroll, "EmployeePayProfiles")).Count(imported.Contains),
            ["الرواتب: ملف راتبه نافذ براتب ودرجة"] =
                (await EmployeesInAsync(Payroll, "EmployeePayProfiles", "\"IsActive\" AND \"BaseSalary\" > 0 AND \"PayGradeId\" IS NOT NULL")).Count(imported.Contains),
            ["الرواتب: حسابه المصرفي متحقق منه"] = verified.Count,
            ["الرواتب: حسابه المصرفي بانتظار التحقق"] = pending,
            ["الرواتب: بلا حساب مصرفي"] = imported.Count - verified.Count - pending,
            ["عقود الموارد البشرية: وحدات الدفعة"] = await UnitsInAsync(Contracts, units),
            ["عقود الموارد البشرية: وحدته معروفة"] = (await EmployeesInAsync(Contracts, "EmployeeOrgUnitSnapshots", "\"PrimaryOrgUnitId\" IS NOT NULL")).Count(imported.Contains),
            ["عقود الموارد البشرية: له رصيد إجازات في السنة الحالية"] = (await EmployeesInAsync(Contracts, "LeaveBalances", $"\"Year\"={w.Year}")).Count(imported.Contains)
        };

        var path = $"{AgencyPages}/Reconciliation/{w.Batch:D}";
        string html, director;
        byte[] pdf;
        using (var uploader = await ScreenSession.OpenAsync(Uploader, s.Recorder))
        {
            html = (await uploader.GetAsync("82f-page", path)).Html;
            (var status, var type, pdf) = await uploader.DownloadAsync("82f-pdf", $"{AgencyPages}/ReconciliationPdf/{w.Batch:D}");
            Assert.Equal((HttpStatusCode.OK, "application/pdf"), (status, type));
        }

        using (var approver = await ScreenSession.OpenAsync(Applier, s.Recorder))
            director = (await approver.GetAsync("82f-director-page", path)).Html;

        // The page: the same numbers.
        var shown = Regex.Matches(html, "<td>(?<service>الرواتب|عقود الموارد البشرية)</td>\\s*<td>(?<what>[^<]+)</td>\\s*<td>(?<count>\\d+)</td>")
            .ToDictionary(m => $"{m.Groups["service"].Value}: {m.Groups["what"].Value}", m => int.Parse(m.Groups["count"].Value, CultureInfo.InvariantCulture));
        Assert.Equal(counted.OrderBy(c => c.Key, StringComparer.Ordinal), shown.OrderBy(c => c.Key, StringComparer.Ordinal));
        foreach (var part in new[] { ImportRowPart.Units, ImportRowPart.Employees })
        {
            var row = Regex.Match(html, $"<tr data-import-part=\"{part}\">(.*?)</tr>", RegexOptions.Singleline).Groups[1].Value;
            Assert.Equal(
                new[] { source.Where(r => r.Key.Part == part).Sum(r => r.Value), Of(part, ImportRowResult.Made), Of(part, ImportRowResult.Existing), Of(part, ImportRowResult.Refused) },
                Regex.Matches(row, ">(\\d+)</a>").Select(m => int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture)));
        }

        Assert.Contains("data-reconciliation=\"matched\"", html, StringComparison.Ordinal);
        Assert.Matches("class=\"badge[^>]*>مطابق</span>", html);

        // The PDF is the agency's, and its signature is still to be given: nobody signed, and whoever uploaded is not offered it.
        var organization = Regex.Match(html, "data-organization-name[^>]*>([^<]+)<").Groups[1].Value.Trim();
        Assert.Equal("%PDF", Encoding.ASCII.GetString(pdf, 0, 4));
        Assert.True(organization.Length > 0 && Encoding.Latin1.GetString(pdf).Contains(Convert.ToHexString(Encoding.BigEndianUnicode.GetBytes(organization)), StringComparison.OrdinalIgnoreCase),
            "The PDF does not say whose it is.");
        await File.WriteAllBytesAsync(Path.Combine(s.Recorder.Folder, "82f-reconciliation.pdf"), pdf);
        Assert.Contains("data-reconciliation-signed=\"false\"", html, StringComparison.Ordinal);
        Assert.DoesNotContain("/DataImport/Sign/", html, StringComparison.Ordinal);
        Assert.Contains("/DataImport/Sign/", director, StringComparison.Ordinal);
        Assert.Equal(0, await SeparationJourney.CountAsync(Core, "SELECT count(*) FROM \"AgencyImportSignatures\";"));

        s.Checks(new { counted, shown, result = "مطابق", pdf = new { organization, bytes = pdf.Length }, signatures = 0, w.Seconds });
        s.Steps($"""
            1. {Uploader} opens «المطابقة» of the batch → each number equals the class's own count in Payroll and HR.Contracts, and the page says «مطابق».
            2. The PDF is {organization}'s, with an empty signature box (kept beside this file).
            3. {Uploader}, who uploaded the file, is not offered the signature; {Applier} is. Nobody signs in an acceptance scenario.
            """);
        s.Recorder.WriteResult("Pass");

        int Of(ImportRowPart part, ImportRowResult result) => source.GetValueOrDefault((part, result));
    }

    private static async Task<int> UnitsInAsync(string database, HashSet<Guid> units) =>
        (await SeparationJourney.ReadAsync(database, $"SELECT string_agg(\"Id\"::text, E'\\n') FROM \"OrgUnitSnapshots\" WHERE \"TenantId\"='{TenantA}';"))
        .Split('\n', StringSplitOptions.RemoveEmptyEntries).Count(u => units.Contains(Guid.Parse(u)));

    // ------------------------------------------------------------------------------------------------ shared

    private static IEnumerable<string> Sorted(IEnumerable<SyntheticFault> faults) => faults.Select(Shown).Order(StringComparer.Ordinal);

    private static string Shown(SyntheticFault f) => $"{f.Part} {f.Row.ToString(CultureInfo.InvariantCulture)} — {f.Column}: {f.Reason}";

    private static string Iso(DateOnly date) => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static string Sha(string sql) => $"encode(sha256(convert_to({sql}, 'UTF8')), 'hex')";

    private static string Sha256(string text) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)));

    private static int Mark(string html, string marker) =>
        int.TryParse(Regex.Match(html, $"{marker}[^>]*>\\s*(\\d+)\\s*<").Groups[1].Value, CultureInfo.InvariantCulture, out var value) ? value : -1;

    private static string Claim(JsonElement claims, string name) => claims.TryGetProperty(name, out var value) ? value.ToString() : string.Empty;

    /// <summary>The employee a persona is, from the persona's own token.</summary>
    private static async Task<string> OwnIdAsync(string persona) =>
        Claim(Sep62Keycloak.Claims(await AcceptanceHarness.FetchPasswordGrantTokenAsync(AcceptanceHarness.RequirePersona(persona))), "employee_id");

    /// <summary>Rows whose first column is an id, by it.</summary>
    private static async Task<Dictionary<Guid, string[]>> RowsAsync(string database, string sql) =>
        Lines(await SeparationJourney.ReadAsync(database, sql)).ToDictionary(r => Guid.Parse(r[0]));

    private static async Task<Dictionary<(ImportRowPart Part, ImportRowResult Result), int>> ResultsAsync(string database, Guid batch) =>
        Lines(await SeparationJourney.ReadAsync(database,
                "SELECT string_agg(concat_ws('|', \"Part\", \"Result\", n), E'\\n') FROM (SELECT \"Part\", \"Result\", count(*) n FROM \"ImportRows\" " +
                $"WHERE \"BatchId\"='{batch:D}' GROUP BY 1, 2) counted;"))
            .ToDictionary(r => ((ImportRowPart)int.Parse(r[0], CultureInfo.InvariantCulture), (ImportRowResult)int.Parse(r[1], CultureInfo.InvariantCulture)),
                r => int.Parse(r[2], CultureInfo.InvariantCulture));

    private static Dictionary<string, int> Counted(Dictionary<(ImportRowPart Part, ImportRowResult Result), int> results) =>
        results.ToDictionary(r => $"{r.Key.Part}/{r.Key.Result}", r => r.Value);

    private static async Task<bool> PollAsync(Func<Task<bool>> condition, TimeSpan window)
    {
        var clock = System.Diagnostics.Stopwatch.StartNew();
        while (!await condition())
        {
            if (clock.Elapsed > window)
                return false;
            await Task.Delay(TimeSpan.FromSeconds(3));
        }

        return true;
    }
}
