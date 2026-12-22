using System.Security.Cryptography;
using System.Text.RegularExpressions;
using HRManagement.ServiceDefaults;
using HRManagement.ServiceDefaults.Seeding;

namespace HRManagement.AcceptanceTests;

/// <summary>
/// A new employee copied from the leaver template for one scenario: his id, his contract's (<see cref="Guid.Empty"/> for a law53 copy,
/// which has none), his unit, and a label for the evidence.
/// </summary>
internal sealed record LeaverCopy(Guid EmployeeId, Guid ContractId, Guid OrgUnitId, string Label)
{
    public bool HasContract => ContractId != Guid.Empty;

    /// <summary>The contract a form names: none for a copy that has none.</summary>
    public Guid? FormContract => HasContract ? ContractId : null;
}

/// <summary>PLAN-62 (P-11): a copy's Keycloak account; its password lives in memory only and is never printed (<see cref="ToString"/>).</summary>
internal sealed record LeaverAccount(Guid LoginId, string Username, string KeycloakUserId, string Password)
{
    public override string ToString() => $"{Username} ({KeycloakUserId})";
}

/// <summary>PLAN-62 (P-11): a privileged asset in a copy's custody, and its assignment.</summary>
internal sealed record LeaverCustody(Guid AssetId, Guid AssignmentId);

/// <summary>
/// PLAN-63 (P-10): what a copy held before its separation and the separation must not touch — an old card reported lost beside an active
/// one, an old custody returned with proof, an old IT permission revoked.
/// </summary>
internal sealed record LeaverHistory(Guid LostCard, Guid ActiveCard, Guid CustodyAsset, Guid ReturnedAssignment, Guid RevokedPermission);

/// <summary>PLAN-63 (P-10): a copy's requests — a pending leave, an approved leave starting after the effective date, a pending advance.</summary>
internal sealed record LeaverRequests(Guid PendingLeave, Guid ApprovedLeave, Guid PendingAdvance, int ApprovedYear, int ApprovedDays);

/// <summary>
/// PLAN-60 (P-12): the leaver fixture. Each scenario that separates someone takes a new copy of the template persona <c>a-leaver</c>
/// (agency A, HQ), made by the screens alone — the URL and the token each page renders — and never the template itself:
/// <list type="bullet">
/// <item>an HR.Core employee by <c>Employees/Create</c> (<c>central-a</c>), in the template's unit, with a unique name marked
/// AC-SEP-60 and a hire date before the current month;</item>
/// <item>his service regime classified by the payroll classes' stated precondition
/// (<see cref="AcceptancePayrollRegime.ClassifyRecordsAddedSinceTheSeedAsync"/>): <c>Employees/Create</c> opens no regime exception, so
/// <c>ServiceRegimeExceptions/Resolve</c> has nothing to resolve, and the execution validates the employee's active regime;</item>
/// <item>a contract by <c>Contracts/Create</c> (<c>a-contracts-maker</c>), started before the current month, no probation — left
/// <b>Pending</b>: no screen sets a contract's grade or salary, and an activation without them leaves Payroll's PAY029-NOSAL review hold
/// in agency A, which AC-PAY-58's isolation rule forbids. A pending contract has no pay profile and no payroll footprint; the execution
/// ends it at the effective date as it ends an active one.</item>
/// </list>
/// It waits until HR.Contracts holds the copy's unit (the org scope of the separation pages reads it) and returns the ids. PLAN-61..64
/// extend it (PLAN-64's settlement, with a paid profile, when a screen sets the salary), and never change the shared persona.
/// </summary>
internal static partial class AcceptanceLeaverFixture
{
    public const string TemplatePersona = "a-leaver";

    /// <summary>PLAN-61 (P-10): the law53 leaver template. Its copy's own record is classified law53, and it has no contract.</summary>
    public const string Law53Template = "a-leaver-53";
    public const string Marker = "AC-SEP-60";
    public const string ContractTypeCode = "AGENCY-A-ACC-LAW50-PERM";

    private static readonly string TenantA = AcceptanceSeedIds.AgencyAId.ToString("D");
    private static readonly TimeSpan SnapshotWindow = TimeSpan.FromSeconds(60);

    /// <summary>The template's employee (the persona's seeded employee); never separated, never changed.</summary>
    public static Guid TemplateEmployee(string template = TemplatePersona) =>
        AcceptancePersonaCatalog.Get(template).Employee?.Id
        ?? throw new InvalidOperationException($"Persona {template} has no seeded employee.");

    /// <summary>The template's rows (HR.Core's employee and employment records, HR.Contracts' contracts and records), as one checksum.</summary>
    public static async Task<string> TemplateFingerprintAsync(string template = TemplatePersona)
    {
        var employee = TemplateEmployee(template).ToString("D");
        var core = await SeparationJourney.ReadAsync(SeparationJourney.Core,
            $"SELECT md5(COALESCE((SELECT string_agg(row_to_json(e)::text, '') FROM \"Employees\" e WHERE e.\"Id\"='{employee}'),'') || " +
            $"COALESCE((SELECT string_agg(row_to_json(r)::text, '' ORDER BY r.\"Id\") FROM \"EmploymentRecords\" r WHERE r.\"EmployeeId\"='{employee}'),''));");
        var contracts = await SeparationJourney.ReadAsync(SeparationJourney.Contracts,
            $"SELECT md5(COALESCE((SELECT string_agg(row_to_json(c)::text, '' ORDER BY c.\"Id\") FROM \"Contracts\" c WHERE c.\"EmployeeId\"='{employee}'),'') || " +
            $"COALESCE((SELECT string_agg(row_to_json(s)::text, '' ORDER BY s.\"Id\") FROM \"SeparationRecords\" s WHERE s.\"EmployeeId\"='{employee}'),''));");
        return $"{core}|{contracts}";
    }

    /// <summary>The regime a template's copy is classified: law53 for <see cref="Law53Template"/>, law50 otherwise.</summary>
    public static string RegimeOf(string template) => template == Law53Template ? "law53" : "law50";

    public static async Task<LeaverCopy> CreateAsync(string template, EvidenceRecorder recorder, string marker = Marker)
    {
        var law53 = RegimeOf(template) == "law53";
        var templateEmployee = TemplateEmployee(template);
        var unitText = await SeparationJourney.ReadAsync(SeparationJourney.Core,
            $"SELECT COALESCE(\"PrimaryOrgUnitId\"::text,'') FROM \"Employees\" WHERE \"Id\"='{templateEmployee:D}';");
        AcceptanceGate.RequireData(recorder, Guid.TryParse(unitText, out var unit),
            $"الموظف القالب للشخصية {template} غير موجود أو بلا وحدة", $"The template employee of {template} is missing or has no unit (scripts/acceptance-reset.ps1).");
        var typeText = await SeparationJourney.ReadAsync(SeparationJourney.Contracts,
            $"SELECT \"Id\" FROM \"ContractTypes\" WHERE \"Code\"='{ContractTypeCode}' AND \"TenantId\"='{TenantA}' LIMIT 1;");
        AcceptanceGate.RequireData(recorder, Guid.TryParse(typeText, out var contractType),
            $"نوع العقد {ContractTypeCode} غير موجود", $"Contract type {ContractTypeCode} is missing (scripts/acceptance-reset.ps1).");

        // Letters only: the name reaches HR.Core's approval title, which refuses a long number (no national number in a title), and a
        // hex suffix can hold six digits in a row.
        var suffix = string.Concat(Guid.NewGuid().ToString("N")[..8].Select(c => (char)('a' + Convert.ToInt32(c.ToString(), 16))));
        var label = $"{marker}-{suffix}";
        var today = SeparationJourney.TodayInDamascus();
        var start = new DateOnly(today.Year, today.Month, 1).AddMonths(-2);

        // 1. The employee, by HR.Core's form (central-a, the agency's HR): the redirect names his id.
        Guid employee;
        using (var central = await ScreenSession.OpenAsync("central-a", recorder))
        {
            var created = await central.PostAsync($"copy-employee-{suffix}", "ui/hr-core/Employees/Create", "ui/hr-core/Employees/Create",
                new Dictionary<string, string>
                {
                    ["NationalId"] = NationalId(),
                    ["FirstName"] = "مغادر",
                    ["MiddleName"] = "نسخة",
                    ["LastName"] = label,
                    ["BirthDate"] = "1990-03-15",
                    ["Gender"] = "Male",
                    ["MaritalStatus"] = "Single",
                    ["PrimaryOrgUnitId"] = unit.ToString("D"),
                    ["HireDate"] = SeparationJourney.Iso(start)
                });
            var id = Regex.Match(created.Location ?? "", @"/Employees/Details/([0-9a-fA-F-]{36})");
            Assert.True(id.Success, $"Employees/Create did not redirect to the new employee: {(int)created.Status} {created.Alerts} {SeparationJourney.ValidationErrors(created.Html)}");
            employee = Guid.Parse(id.Groups[1].Value);
        }

        // 2. His regime. A law53 copy (PLAN-61, P-10): his own record classified law53 — the fixture's second named SQL allowance, as no
        // screen classifies a new employee — and no contract (only law50 test contract types are seeded; AC-SEP-61b needs the creation
        // alone). A law50 copy: the stated precondition of the payroll classes (the regime gate is not what AC-SEP-60 proves).
        long records, exceptions = 0;
        if (law53)
        {
            records = await AcceptancePayrollRegime.ClassifyEmployeeRecordAsync(TenantA, employee, "law53");
            Assert.True(records == 1, $"{label}'s employment record could not be classified law53 ({records}).");
            await AwaitUnitAsync(employee, unit, label);
            recorder.CaptureHttp($"copy-{suffix}", "FIXTURE", "/fixture/leaver-copy", 200, new
            {
                template,
                employee,
                contract = (Guid?)null,
                unit,
                hireDate = SeparationJourney.Iso(start),
                regime = "law53"
            });
            return new LeaverCopy(employee, Guid.Empty, unit, label);
        }

        (records, exceptions) = await AcceptancePayrollRegime.ClassifyRecordsAddedSinceTheSeedAsync(TenantA);

        // 3. His contract, by HR.Contracts' form (the maker): Pending, started before the current month, no probation.
        using (var maker = await ScreenSession.OpenAsync("a-contracts-maker", recorder))
        {
            var created = await maker.PostAsync($"copy-contract-{suffix}", "ui/hr-contracts/Contracts/Create", "ui/hr-contracts/Contracts/Create",
                new Dictionary<string, string>
                {
                    ["EmployeeId"] = employee.ToString("D"),
                    ["ContractTypeId"] = contractType.ToString("D"),
                    ["StartDate"] = SeparationJourney.Iso(start),
                    ["ProbationMonths"] = "0",
                    ["Terms"] = $"{Marker}: عقد نسخة اختبار"
                });
            Assert.True((int)created.Status is >= 300 and < 400, $"Contracts/Create: {(int)created.Status} {SeparationJourney.ValidationErrors(created.Html)}");
        }

        var contractText = await SeparationJourney.ReadAsync(SeparationJourney.Contracts,
            $"SELECT \"Id\" FROM \"Contracts\" WHERE \"EmployeeId\"='{employee:D}' AND \"Status\"='Pending' ORDER BY \"CreatedAt\" DESC LIMIT 1;");
        Assert.True(Guid.TryParse(contractText, out var contract), $"No pending contract for {label}.");

        // 4. HR.Contracts holds his unit (IEmployeeCreated): the separation pages' org scope reads it. A read, within a minute.
        await AwaitUnitAsync(employee, unit, label);
        recorder.CaptureHttp($"copy-{suffix}", "FIXTURE", "/fixture/leaver-copy", 200, new
        {
            template,
            employee,
            contract,
            unit,
            hireDate = SeparationJourney.Iso(start),
            regimeClassified = new { records, exceptions }
        });
        return new LeaverCopy(employee, contract, unit, label);
    }

    // ── PLAN-62 (P-11): a copy's options, each made on the products' own screens by the people who own them (or, for the account, by
    // provisioning itself). The templates are never changed; a copy's custody and device end returned, its Keycloak user disabled.

    private static readonly TimeSpan ProvisioningWindow = TimeSpan.FromSeconds(120);

    /// <summary>
    /// The copy's Keycloak account: provisioned by Auth.Directory from <c>IEmployeeCreated</c> (the fixture waits for <c>Succeeded</c>), then
    /// a password generated in memory and set through the admin API with the <c>directory-sync</c> client. Neither is printed or written.
    /// </summary>
    public static async Task<LeaverAccount> AccountAsync(LeaverCopy copy, EvidenceRecorder recorder)
    {
        var deadline = DateTime.UtcNow + ProvisioningWindow;
        string[] row;
        do
        {
            row = (await SeparationJourney.ReadAsync(Sep62Db.Auth,
                    "SELECT \"Id\" || '|' || \"Username\" || '|' || COALESCE(\"KeycloakUserId\",'') || '|' || COALESCE(\"IdpProvisioningStatus\",'') || '|' || " +
                    $"COALESCE(\"IdpProvisioningError\",'') FROM \"AuthUsers\" WHERE \"EmployeeId\"='{copy.EmployeeId:D}' ORDER BY \"CreatedAt\" LIMIT 1;"))
                .Split('|');
            if (row.Length >= 4 && row[3] is "Succeeded" or "Failed")
                break;
            await Task.Delay(TimeSpan.FromSeconds(2));
        } while (DateTime.UtcNow < deadline);

        Assert.True(row.Length >= 5 && row[3] == "Succeeded", $"{copy.Label}'s account is not provisioned: {string.Join('|', row.Skip(3))}");
        var password = Sep62Keycloak.NewPassword();
        using (var admin = await Sep62Keycloak.AdminAsync())
            await Sep62Keycloak.SetPasswordAsync(admin, row[2], password);
        recorder.CaptureHttp($"copy-account-{copy.Label}", "FIXTURE", "/fixture/leaver-account", 200,
            new { copy = copy.Label, login = row[0], username = row[1], keycloakUserId = row[2], provisioning = row[3], password = "(set in memory)" });
        return new LeaverAccount(Guid.Parse(row[0]), row[1], row[2], password);
    }

    /// <summary>
    /// A privileged asset in the copy's custody: entered by <c>a-logistics-maker</c> (<c>Assets/CreateLegacy</c>, a value the policy classifies
    /// privileged), handed over to the copy with evidence, and approved as AC-WF-45 approves (the logistics checker, then management).
    /// </summary>
    public static async Task<LeaverCustody> CustodyAsync(LeaverCopy copy, EvidenceRecorder recorder)
    {
        var name = $"{Sep62Db.Marker} laptop {copy.Label}";
        using (var maker = await ScreenSession.OpenAsync("a-logistics-maker", recorder))
        {
            var created = await maker.PostAsync($"custody-asset-{copy.Label}", "ui/admin-logistics/Assets/CreateLegacy", "ui/admin-logistics/Assets/CreateLegacy",
                new Dictionary<string, string>
                {
                    ["Name"] = name,
                    ["Category"] = "حواسيب",
                    ["Brand"] = "Lab",
                    ["PurchaseDate"] = SeparationJourney.Iso(SeparationJourney.TodayInDamascus().AddDays(-60)),
                    ["Value"] = "15000",
                    ["Status"] = "InStorage",
                    ["LegacyEntryReason"] = $"{Sep62Db.Marker}: أصل اختبار قبول مسند لنسخة المغادر"
                });
            Assert.True((int)created.Status is >= 300 and < 400, $"Assets/CreateLegacy: {(int)created.Status} {created.Alerts} {SeparationJourney.ValidationErrors(created.Html)}");
        }

        var assetRow = (await SeparationJourney.ReadAsync("admin_db",
            $"SELECT \"Id\" || '|' || \"IsPrivileged\"::text FROM \"Assets\" WHERE \"Name\"='{name}' ORDER BY \"CreatedAt\" DESC LIMIT 1;")).Split('|');
        Assert.True(assetRow.Length == 2 && Guid.TryParse(assetRow[0], out _), $"No asset named {name}.");
        var asset = Guid.Parse(assetRow[0]);
        Assert.True(assetRow[1] == "true", $"The asset of {copy.Label} is not privileged.");

        using (var http = await AcS2s42TrustBoundaryTests.UiClientAsync("a-logistics-maker"))
            await AcS2s42TrustBoundaryTests.AssignAsync(http, asset, copy.EmployeeId, $"{Sep62Db.Marker}-HANDOVER-{copy.Label}");
        var (assignment, instance) = await CustodyJourney.AssignmentOfAsync(asset);
        if (instance != Guid.Empty)
        {
            await CustodyJourney.ApproveFromInboxAsync("a-logistics-checker", instance, recorder);
            await CustodyJourney.ApproveFromInboxAsync("a-management-approver", instance, recorder);
        }

        Assert.Equal(CustodyJourney.Active, await CustodyJourney.PollAsync(() => CustodyJourney.AssignmentStatusAsync(assignment), CustodyJourney.Active, TimeSpan.FromSeconds(60)));
        recorder.CaptureHttp($"copy-custody-{copy.Label}", "FIXTURE", "/fixture/leaver-custody", 200, new { copy = copy.Label, asset, assignment, instance, privileged = true });
        return new LeaverCustody(asset, assignment);
    }

    /// <summary>A device assigned to the copy, registered by <c>a-it</c> (<c>UserDevices/Create</c>).</summary>
    public static async Task<Guid> DeviceAsync(LeaverCopy copy, EvidenceRecorder recorder)
    {
        var serial = $"AC62-{Guid.NewGuid():N}"[..20];
        using (var it = await ScreenSession.OpenAsync("a-it", recorder))
        {
            var created = await it.PostAsync($"device-{copy.Label}", "ui/it-infra/UserDevices/Create", "ui/it-infra/UserDevices/Create",
                new Dictionary<string, string>
                {
                    ["AssignedTo"] = copy.EmployeeId.ToString("D"),
                    ["DeviceType"] = "Laptop",
                    ["SerialNumber"] = serial,
                    ["AssetTag"] = "PENDING",
                    ["Status"] = "InUse"
                });
            Assert.True((int)created.Status is >= 300 and < 400, $"UserDevices/Create: {(int)created.Status} {created.Alerts} {SeparationJourney.ValidationErrors(created.Html)}");
        }

        var id = await SeparationJourney.ReadAsync("it_infra_db", $"SELECT \"Id\" FROM \"UserDevices\" WHERE \"SerialNumber\"='{serial}' LIMIT 1;");
        Assert.True(Guid.TryParse(id, out var device), $"No device {serial}.");
        recorder.CaptureHttp($"copy-device-{copy.Label}", "FIXTURE", "/fixture/leaver-device", 200, new { copy = copy.Label, device, serial });
        return device;
    }

    /// <summary>An active insurance card of the copy: created and activated by <c>a-health</c> (<c>InsuranceCards/Create</c>, <c>Activate</c>).</summary>
    public static async Task<Guid> InsuranceAsync(LeaverCopy copy, EvidenceRecorder recorder)
    {
        var member = $"AC62{Guid.NewGuid():N}"[..16];
        var today = SeparationJourney.TodayInDamascus();
        using var health = await ScreenSession.OpenAsync("a-health", recorder);
        var created = await health.PostAsync($"insurance-{copy.Label}", "ui/hr-health/InsuranceCards/Create", "ui/hr-health/InsuranceCards/Create",
            new Dictionary<string, string>
            {
                ["EmployeeId"] = copy.EmployeeId.ToString("D"),
                ["MemberNumber"] = member,
                ["Provider"] = "AC-SEP-62",
                ["IssueDate"] = SeparationJourney.Iso(today.AddDays(-30)),
                ["ExpiryDate"] = SeparationJourney.Iso(today.AddYears(1))
            });
        Assert.True((int)created.Status is >= 300 and < 400, $"InsuranceCards/Create: {(int)created.Status} {created.Alerts} {SeparationJourney.ValidationErrors(created.Html)}");
        var id = await SeparationJourney.ReadAsync(Sep62Db.Health, $"SELECT \"Id\" FROM \"InsuranceCards\" WHERE \"MemberNumber\"='{member}' LIMIT 1;");
        Assert.True(Guid.TryParse(id, out var card), $"No insurance card {member}.");
        var activated = await health.PostAsync($"insurance-activate-{copy.Label}", $"ui/hr-health/InsuranceCards/Details/{card:D}", $"ui/hr-health/InsuranceCards/Activate/{card:D}");
        Assert.Equal("1|false", await SeparationJourney.ReadAsync(Sep62Db.Health,
            $"SELECT \"Status\"::text || '|' || \"IsCancelled\"::text FROM \"InsuranceCards\" WHERE \"Id\"='{card:D}';"));
        recorder.CaptureHttp($"copy-insurance-{copy.Label}", "FIXTURE", "/fixture/leaver-insurance", 200, new { copy = copy.Label, card, member, activated = activated.Alerts });
        return card;
    }

    // ── PLAN-63 (P-10): the leaver's history and requests, each on the products' own screens by the people who own them, and the reads of
    // a funded position. The fixture writes no SQL (PLAN-60/61's rule): the position allowance and the hire-made copy, which reaches
    // AC-HCM-29's test-only preconditions, live in AcSep63SagaCompensationTests. The templates are never changed.

    public const string Marker63 = "AC-SEP-63";
    private const string Idcard = "idcard_db";
    private const int CardLost = 1;
    private const int AssignmentReturned = 2;

    /// <summary>
    /// A card issued to the copy through IDCard's approval, as AC-WF-46 drives it: a-idcard's request (Create, Submit), a-idcard-2's approval
    /// from the inbox, a-idcard's processing into an active card. Answers the card.
    /// </summary>
    public static async Task<Guid> CardAsync(LeaverCopy copy, EvidenceRecorder recorder)
    {
        using var http = await AcS2s42TrustBoundaryTests.UiClientAsync("a-idcard");
        var request = await CrossServiceJourney.CardDraftAsync(http, copy.EmployeeId);
        var submitted = await CustodyJourney.PostFormAsync(http, CrossServiceJourney.CardPage(request), "Submit");
        var instance = await CrossServiceJourney.CardInstanceAsync(request);
        Assert.True(instance != Guid.Empty, $"The card request of {copy.Label} has no instance: {AcS2s42TrustBoundaryTests.Alerts(submitted)}");
        await CustodyJourney.ApproveFromInboxAsync("a-idcard-2", instance, recorder);
        Assert.Equal(CrossServiceJourney.CardApproved,
            await CustodyJourney.PollAsync(() => CrossServiceJourney.CardStatusAsync(request), CrossServiceJourney.CardApproved));
        var processed = await CustodyJourney.PostFormAsync(http, CrossServiceJourney.CardPage(request), "ProcessRequest", await CrossServiceJourney.DesignChoiceAsync());
        var row = (await CustodyJourney.ScalarAsync(Idcard,
            "SELECT COALESCE(c.\"Id\"::text,'') || '|' || COALESCE(c.\"Status\"::text,'') FROM \"CardRequests\" r " +
            $"LEFT JOIN \"IssuedCards\" c ON c.\"Id\"=r.\"IssuedCardId\" WHERE r.\"Id\"='{request:D}';")).Split('|');
        Assert.True(row.Length == 2 && Guid.TryParse(row[0], out _) && row[1] == CrossServiceJourney.CardActive.ToString(System.Globalization.CultureInfo.InvariantCulture),
            $"No active card for {copy.Label}: {string.Join('|', row)} {AcS2s42TrustBoundaryTests.Alerts(processed)}");
        recorder.CaptureHttp($"copy-card-{copy.Label}-{row[0][..8]}", "FIXTURE", "/fixture/leaver-card", 200, new { copy = copy.Label, request, instance, card = row[0] });
        return Guid.Parse(row[0]);
    }

    /// <summary>A card's status (IDCard's CardStatus: Active 0, Lost 1, Expired 2, Revoked 3).</summary>
    public static Task<string> CardStatusAsync(Guid card) =>
        CustodyJourney.ScalarAsync(Idcard, $"SELECT \"Status\"::text FROM \"IssuedCards\" WHERE \"Id\"='{card:D}';");

    /// <summary>
    /// PLAN-63 (P-10): the copy's history — a card issued and reported lost by a-idcard (IssuedCards/MarkLost, the card page's form with its
    /// reason since PLAN-77), a second
    /// card issued; a privileged custody handed over (PLAN-62's custody) and returned with proof by a-logistics-maker (the asset page's return
    /// form); an IT permission granted and revoked by a-it (SystemPermissionRecords/Create, then Revoke on its page).
    /// </summary>
    public static async Task<LeaverHistory> HistoryAsync(LeaverCopy copy, EvidenceRecorder recorder)
    {
        var lost = await CardAsync(copy, recorder);
        using (var idcard = await AcS2s42TrustBoundaryTests.UiClientAsync("a-idcard"))
        {
            // PLAN-77 (P-7): the loss through the card page's form, with its reason.
            var page = await CustodyJourney.PostFormAsync(idcard, $"ui/idcard/IssuedCards/Details/{lost:D}", "MarkLost",
                new Dictionary<string, string> { ["reason"] = $"{Marker63}: فُقدت البطاقة ({copy.Label})" });
            Assert.True(await CardStatusAsync(lost) == CardLost.ToString(System.Globalization.CultureInfo.InvariantCulture),
                $"IssuedCards/MarkLost: {AcS2s42TrustBoundaryTests.Alerts(page)}");
        }

        Assert.Equal(CardLost.ToString(System.Globalization.CultureInfo.InvariantCulture), await CardStatusAsync(lost));
        var active = await CardAsync(copy, recorder);

        var custody = await CustodyAsync(copy, recorder);
        using (var logistics = await AcS2s42TrustBoundaryTests.UiClientAsync("a-logistics-maker"))
        {
            await CustodyJourney.PostFormAsync(logistics, CustodyJourney.AssetPage(custody.AssetId), "ReturnAssignment",
                new Dictionary<string, string> { ["evidenceRef"] = $"{Marker63}-RETURN-{copy.Label}" });
        }

        Assert.Equal(AssignmentReturned, await CustodyJourney.AssignmentStatusAsync(custody.AssignmentId));

        var system = $"{Marker63}-{copy.Label}";
        Guid permission;
        using (var it = await ScreenSession.OpenAsync("a-it", recorder))
        {
            var created = await it.PostAsync($"permission-{copy.Label}", "ui/it-infra/SystemPermissionRecords/Create", "ui/it-infra/SystemPermissionRecords/Create",
                new Dictionary<string, string>
                {
                    ["UserId"] = copy.EmployeeId.ToString("D"),
                    ["System"] = system,
                    ["Roles"] = "viewer",
                    ["GrantedAt"] = DateTime.UtcNow.AddDays(-30).ToString("yyyy-MM-ddTHH:mm", System.Globalization.CultureInfo.InvariantCulture)
                });
            Assert.True((int)created.Status is >= 300 and < 400, $"SystemPermissionRecords/Create: {(int)created.Status} {created.Alerts} {SeparationJourney.ValidationErrors(created.Html)}");
            var id = await SeparationJourney.ReadAsync(Sep62Db.It, $"SELECT \"Id\" FROM \"SystemPermissionRecords\" WHERE \"UserId\"='{copy.EmployeeId:D}' AND \"System\"='{system}' LIMIT 1;");
            Assert.True(Guid.TryParse(id, out permission), $"No permission {system}.");
            var revoked = await it.PostAsync($"permission-revoke-{copy.Label}", $"ui/it-infra/SystemPermissionRecords/Details/{permission:D}",
                $"ui/it-infra/SystemPermissionRecords/Revoke/{permission:D}");
            Assert.True((int)revoked.Status < 400, $"SystemPermissionRecords/Revoke: {(int)revoked.Status} {revoked.Alerts}");
        }

        Assert.Equal("true|", await PermissionAsync(permission));
        var history = new LeaverHistory(lost, active, custody.AssetId, custody.AssignmentId, permission);
        recorder.CaptureHttp($"copy-history-{copy.Label}", "FIXTURE", "/fixture/leaver-history", 200, new { copy = copy.Label, history });
        return history;
    }

    /// <summary>An IT permission: revoked|the separation that revoked it.</summary>
    public static Task<string> PermissionAsync(Guid permission) =>
        SeparationJourney.ReadAsync(Sep62Db.It,
            $"SELECT (\"RevokedAt\" IS NOT NULL)::text || '|' || COALESCE(\"RevokedBySeparationId\"::text,'') FROM \"SystemPermissionRecords\" WHERE \"Id\"='{permission:D}';");

    /// <summary>
    /// PLAN-63 (P-10): the copy's requests, by HR.Contracts' maker and checker — a leave starting at least fourteen days ahead (the leave
    /// policy's notice) approved by the checker, and a later one left pending (LeaveRequests/Create; two working days each, Sunday and
    /// Monday); an advance left pending (AdvanceRequests/Create). PLAN-71 (P-13): the approved leave's year has the copy's annual balance from
    /// the accrual at hire (waited for), or made on the Create page when the accrual did not open that year; when the accrual's proportion
    /// holds fewer than the leave's days, the maker records an adjustment and the checker approves it — no balance is typed by one person.
    /// </summary>
    public static async Task<LeaverRequests> RequestsAsync(LeaverCopy copy, EvidenceRecorder recorder)
    {
        var approvedStart = NextSunday(SeparationJourney.TodayInDamascus().AddDays(14));
        var pendingStart = approvedStart.AddDays(7);
        const int days = 2;
        using var maker = await ScreenSession.OpenAsync("a-contracts-maker", recorder);
        using (var balanceChecker = await ScreenSession.OpenAsync("a-contracts-checker", recorder))
        {
            var balance = await AcceptanceLeaveBalances.EnsureRemainingAsync(maker, balanceChecker, copy.EmployeeId, approvedStart.Year, days,
                $"{Marker63}: رصيد يكفي إجازة النسخة", $"balance-{copy.Label}-{approvedStart.Year}");
            Assert.True(balance is not null, $"{copy.Label} has no annual balance of {approvedStart.Year}.");
            Assert.Equal(0, balance!.Used);
        }

        var approved = await LeaveAsync(maker, copy, approvedStart, approvedStart.AddDays(days - 1), days, "approved");
        var pending = await LeaveAsync(maker, copy, pendingStart, pendingStart.AddDays(days - 1), days, "pending");
        using (var checker = await ScreenSession.OpenAsync("a-contracts-checker", recorder))
        {
            var page = await checker.PostAsync($"leave-approve-{copy.Label}", "ui/hr-contracts/LeaveRequests/Index", $"ui/hr-contracts/LeaveRequests/Approve/{approved:D}");
            Assert.True((int)page.Status < 400, $"LeaveRequests/Approve: {(int)page.Status} {page.Alerts}");
        }

        Assert.Equal("Approved", await LeaveStatusAsync(approved));
        Assert.Equal(days, await BalanceUsedAsync(copy, approvedStart.Year));

        var advance = await maker.PostAsync($"advance-{copy.Label}", "ui/hr-contracts/AdvanceRequests/Create", "ui/hr-contracts/AdvanceRequests/Create",
            new Dictionary<string, string>
            {
                ["EmployeeId"] = copy.EmployeeId.ToString("D"),
                ["Amount"] = "25000",
                ["Reason"] = $"{Marker63}: سلفة معلقة لنسخة المغادر"
            });
        Assert.True((int)advance.Status is >= 300 and < 400, $"AdvanceRequests/Create: {(int)advance.Status} {advance.Alerts} {SeparationJourney.ValidationErrors(advance.Html)}");
        var advanceId = await SeparationJourney.ReadAsync(SeparationJourney.Contracts,
            $"SELECT \"Id\" FROM \"AdvanceRequests\" WHERE \"EmployeeId\"='{copy.EmployeeId:D}' AND \"Status\"='Pending' LIMIT 1;");
        Assert.True(Guid.TryParse(advanceId, out var pendingAdvance), $"No pending advance for {copy.Label}.");

        var requests = new LeaverRequests(pending, approved, pendingAdvance, approvedStart.Year, days);
        recorder.CaptureHttp($"copy-requests-{copy.Label}", "FIXTURE", "/fixture/leaver-requests", 200,
            new { copy = copy.Label, requests, approvedStart = SeparationJourney.Iso(approvedStart), pendingStart = SeparationJourney.Iso(pendingStart) });
        return requests;
    }

    private static async Task<Guid> LeaveAsync(ScreenSession maker, LeaverCopy copy, DateOnly start, DateOnly end, int days, string kind)
    {
        var page = await maker.PostAsync($"leave-{kind}-{copy.Label}", "ui/hr-contracts/LeaveRequests/Create", "ui/hr-contracts/LeaveRequests/Create",
            new Dictionary<string, string>
            {
                ["EmployeeId"] = copy.EmployeeId.ToString("D"),
                ["LeaveType"] = "Annual",
                ["StartDate"] = SeparationJourney.Iso(start),
                ["EndDate"] = SeparationJourney.Iso(end),
                ["DurationDays"] = days.ToString(System.Globalization.CultureInfo.InvariantCulture),
                ["Notes"] = $"{Marker63}: إجازة {kind}"
            });
        Assert.True((int)page.Status is >= 300 and < 400, $"LeaveRequests/Create ({kind}): {(int)page.Status} {page.Alerts} {SeparationJourney.ValidationErrors(page.Html)}");
        var id = await SeparationJourney.ReadAsync(SeparationJourney.Contracts,
            $"SELECT \"Id\" FROM \"LeaveRequests\" WHERE \"EmployeeId\"='{copy.EmployeeId:D}' AND \"StartDate\"='{SeparationJourney.Iso(start)}' LIMIT 1;");
        Assert.True(Guid.TryParse(id, out var leave), $"No {kind} leave for {copy.Label}.");
        return leave;
    }

    /// <summary>A leave's status (stored as text).</summary>
    public static Task<string> LeaveStatusAsync(Guid leave) =>
        SeparationJourney.ReadAsync(SeparationJourney.Contracts, $"SELECT \"Status\" FROM \"LeaveRequests\" WHERE \"Id\"='{leave:D}';");

    /// <summary>The days used of the copy's annual balance of <paramref name="year"/>.</summary>
    public static Task<long> BalanceUsedAsync(LeaverCopy copy, int year) =>
        SeparationJourney.CountAsync(SeparationJourney.Contracts,
            $"SELECT COALESCE(SUM(\"Used\"),0) FROM \"LeaveBalances\" WHERE \"EmployeeId\"='{copy.EmployeeId:D}' AND \"LeaveType\"='Annual' AND \"Year\"={year};");

    private static DateOnly NextSunday(DateOnly from)
    {
        var day = from;
        while (day.DayOfWeek != DayOfWeek.Sunday)
            day = day.AddDays(1);
        return day;
    }

    /// <summary>
    /// A vacant, graded (G1..G10) agency-A position under BR1 with no requisition that blocks it, from HR.Core's own list of vacant positions
    /// (as AC-HCM-29 picks one); the plan's stop condition when none is left.
    /// </summary>
    public static async Task<Guid> FreePositionAsync(EvidenceRecorder recorder)
    {
        using var central = await ScreenSession.OpenAsync("central-a", recorder);
        var list = await central.GetAsync("vacant-positions", $"ui/hr-core/api/recruitment/vacant-positions?orgUnitId={AcceptanceSeedIds.Br1OrgUnitId:D}");
        Assert.True(list.Status == System.Net.HttpStatusCode.OK, $"vacant-positions: {(int)list.Status}");
        using var doc = System.Text.Json.JsonDocument.Parse(list.Html);
        foreach (var item in doc.RootElement.EnumerateArray())
        {
            var id = item.GetProperty("id").GetString()!;
            var free = await SeparationJourney.ReadAsync(SeparationJourney.Core,
                "SELECT (p.\"Status\"='Vacant' AND p.\"OccupantEmployeeId\" IS NULL AND COALESCE(p.\"GradeCode\",'') ~ '^G([1-9]|10)$' AND NOT EXISTS (" +
                "SELECT 1 FROM \"RecruitmentRequisitions\" q WHERE q.\"FundedPositionId\"=p.\"Id\" AND q.\"Status\" IN ('Draft','PendingApproval','Approved','Published')))::text " +
                $"FROM \"FundedPositions\" p WHERE p.\"Id\"='{id}';");
            if (free == "true")
                return Guid.Parse(id);
        }

        AcceptanceGate.RequireData(recorder, false,
            "لم يتبقَّ في الجهة (أ) منصب ممول شاغر مُدرَّج في الفرع الأول دون طلب شاغر يحجبه",
            "No graded vacant BR1 funded position without a blocking requisition is left in agency A (the plan's stop condition).");
        return Guid.Empty;
    }

    /// <summary>A position: Status|Occupant|the open version's OperationType|its DecisionReference.</summary>
    public static async Task<string[]> PositionAsync(Guid position) =>
        (await SeparationJourney.ReadAsync(SeparationJourney.Core,
            "SELECT p.\"Status\" || '|' || COALESCE(p.\"OccupantEmployeeId\"::text,'') || '|' || COALESCE(v.\"OperationType\",'') || '|' || " +
            "COALESCE(v.\"DecisionReference\",'') FROM \"FundedPositions\" p LEFT JOIN LATERAL (SELECT \"OperationType\", \"DecisionReference\" " +
            "FROM \"FundedPositionVersions\" WHERE \"FundedPositionId\"=p.\"Id\" AND \"ValidTo\" IS NULL ORDER BY \"ValidFrom\" DESC, \"CreatedAt\" DESC LIMIT 1) v ON true " +
            $"WHERE p.\"Id\"='{position:D}';")).Split('|');

    internal static async Task<string> PollReadAsync(string database, string sql, string expected, TimeSpan window)
    {
        var deadline = DateTime.UtcNow + window;
        var value = await SeparationJourney.ReadAsync(database, sql);
        while (value != expected && DateTime.UtcNow < deadline)
        {
            await Task.Delay(TimeSpan.FromSeconds(2));
            value = await SeparationJourney.ReadAsync(database, sql);
        }

        return value;
    }

    /// <summary>
    /// PLAN-62 (P-13): the employees whose login is linked to a Keycloak user (the personas', and copies'), as a SQL list for NOT IN. A class
    /// that executes a seeded employee's separation picks outside it: the real cut-off would disable a persona that other classes sign in as.
    /// </summary>
    public static async Task<string> LinkedEmployeesSqlListAsync()
    {
        var linked = await SeparationJourney.ReadAsync(Sep62Db.Auth,
            "SELECT COALESCE(string_agg(DISTINCT \"EmployeeId\"::text, ','), '') FROM \"AuthUsers\" WHERE \"EmployeeId\" IS NOT NULL AND \"KeycloakUserId\" IS NOT NULL;");
        return string.Join(",", linked.Split(',', StringSplitOptions.RemoveEmptyEntries).Select(id => $"'{id}'")
            .DefaultIfEmpty("'00000000-0000-0000-0000-000000000000'"));
    }

    internal static async Task AwaitUnitAsync(Guid employee, Guid unit, string label)
    {
        var deadline = DateTime.UtcNow + SnapshotWindow;
        long snapshot;
        do
        {
            snapshot = await SeparationJourney.CountAsync(SeparationJourney.Contracts,
                $"SELECT count(*) FROM \"EmployeeOrgUnitSnapshots\" WHERE \"EmployeeId\"='{employee:D}' AND \"PrimaryOrgUnitId\"='{unit:D}';");
            if (snapshot > 0)
                break;
            await Task.Delay(TimeSpan.FromSeconds(1));
        } while (DateTime.UtcNow < deadline);

        Assert.True(snapshot > 0, $"HR.Contracts does not hold {label}'s unit after {SnapshotWindow.TotalSeconds:0}s.");
    }

    /// <summary>A national number no seeded person has (the seed's begin with 99); unique per agency by its hash.</summary>
    private static string NationalId() =>
        "97" + string.Concat(Enumerable.Range(0, 9).Select(_ => RandomNumberGenerator.GetInt32(0, 10).ToString(System.Globalization.CultureInfo.InvariantCulture)));
}
