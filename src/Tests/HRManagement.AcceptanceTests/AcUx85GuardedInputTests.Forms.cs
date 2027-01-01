using System.Globalization;
using System.Net;
using System.Text.RegularExpressions;
using HRManagement.ServiceDefaults;
using HRManagement.ServiceDefaults.Seeding;
using HRManagement.SharedKernel.Legal;

namespace HRManagement.AcceptanceTests;

public partial class AcUx85GuardedInputTests
{
    /// <summary>
    /// One converted field: who fills it, the name its refusals call it by, the name it is posted under, and the picker's declaration its
    /// control carries on the page. <see cref="Make"/> makes the record the form needs through the pages and says what to post.
    /// </summary>
    private sealed record PickedForm(string Key, string Persona, string Arabic, string Field, string[] Control, Func<Stage, Task<OpenForm>> Make);

    /// <summary>
    /// The form as the scenario posts it. <see cref="Offer"/> is the picker's own address as the script asks it (null: the page itself holds
    /// the whole list). <see cref="Stored"/> reads what the row holds ('' when no row was written). <see cref="Shown"/> is the page that
    /// shows the record, and what stands on it: the name, or the mark the shared script fills with the name.
    /// </summary>
    private sealed record OpenForm(string Page, string Action, Dictionary<string, string> Fields, string Chosen, string? Offer, string Nobody, Func<Task<string>> Stored)
    {
        public Func<Task<(string Page, string Mark)>>? Shown { get; init; }

        /// <summary>Takes back what the saved form wrote.</summary>
        public Func<Task>? PutBack { get; init; }

        /// <summary>Takes back what was made for the form, whether it was saved or refused.</summary>
        public Func<Task>? After { get; init; }

        /// <summary>The row of an update holds something before the post; a refused post leaves it.</summary>
        public string Before { get; init; } = "";
    }

    /// <summary>The sessions of one scenario, one per person, and the people of the seed it names.</summary>
    private sealed class Stage(Sep60Scenario scenario) : IDisposable
    {
        private readonly Dictionary<string, ScreenSession> _sessions = new(StringComparer.Ordinal);

        public Sep60Scenario Scenario { get; } = scenario;

        public string Tag { get; } = Guid.NewGuid().ToString("N")[..8].ToUpperInvariant();

        /// <summary>In service, at the agency's seat; no persona is these people.</summary>
        public Guid Worker { get; private set; }

        public Guid Colleague { get; private set; }

        /// <summary>The unit of <see cref="Worker"/>'s own record, and another unit of the agency.</summary>
        public Guid WorkerUnit { get; private set; }

        public Guid OtherUnit { get; private set; }

        /// <summary>A person whose service ended.</summary>
        public Guid Leaver { get; private set; }

        public static async Task<Stage> OpenAsync(Sep60Scenario scenario)
        {
            var stage = new Stage(scenario);
            var workers = (await Core(
                $"SELECT COALESCE(string_agg(x.\"Id\"::text || '|' || x.\"PrimaryOrgUnitId\"::text, ',' ORDER BY x.\"NationalId\", x.\"Id\"), '') FROM (SELECT e.\"Id\", e.\"PrimaryOrgUnitId\", e.\"NationalId\" FROM \"Employees\" e " +
                $"WHERE e.\"TenantId\"='{TenantA}' AND e.\"CurrentStatus\"=0 AND e.\"PrimaryOrgUnitId\" IS NOT NULL ORDER BY e.\"NationalId\", e.\"Id\" OFFSET 90 LIMIT 40) x;"))
                .Split(',', StringSplitOptions.RemoveEmptyEntries).Select(x => x.Split('|')).Select(x => (Id: Guid.Parse(x[0]), Unit: Guid.Parse(x[1]))).ToList();
            // A worker with a contract in force and a card in use, so one person serves every form that follows the employee.
            var ids = string.Join(",", workers.Select(w => $"'{w.Id:D}'"));
            var contracted = (await Db(Contracts, $"SELECT COALESCE(string_agg(DISTINCT \"EmployeeId\"::text, ','), '') FROM \"Contracts\" WHERE \"Status\" = 'Active' AND \"EmployeeId\" IN ({ids});")).Split(',').ToHashSet();
            var carded = (await Db(Cards, $"SELECT COALESCE(string_agg(DISTINCT \"EmployeeId\"::text, ','), '') FROM \"IssuedCards\" c WHERE {UsableCard} AND \"EmployeeId\" IN ({ids});")).Split(',').ToHashSet();
            var usable = workers.Where(w => contracted.Contains(w.Id.ToString("D")) && carded.Contains(w.Id.ToString("D"))).ToList();
            AcceptanceGate.RequireData(scenario.Recorder, usable.Count >= 2,
                "لا موظفَين على رأس العمل بعقد نافذ وبطاقة سارية", "The seed holds no two people in service with a contract in force and a card in use.");
            (stage.Worker, stage.WorkerUnit) = usable[0];
            stage.Colleague = usable[1].Id;
            stage.OtherUnit = await Id(Core, $"SELECT \"Id\" FROM \"OrgUnits\" WHERE \"TenantId\"='{TenantA}' AND \"Id\" <> '{stage.WorkerUnit:D}' ORDER BY \"Code\", \"Id\" LIMIT 1;", "another unit");
            stage.Leaver = await Id(Core, $"SELECT \"Id\" FROM \"Employees\" WHERE \"TenantId\"='{TenantA}' AND \"CurrentStatus\" IN (2, 3) ORDER BY \"NationalId\", \"Id\" LIMIT 1;", "a person whose service ended");
            return stage;
        }

        public async Task<ScreenSession> As(string persona)
        {
            if (!_sessions.TryGetValue(persona, out var session))
                _sessions[persona] = session = await ScreenSession.OpenAsync(persona, Scenario.Recorder, namesOnly: true);
            return session;
        }

        /// <summary>A post that makes what a form needs: it must go through.</summary>
        public async Task<ScreenPage> MakeAsync(string persona, string step, string page, string action, params (string Name, string Value)[] fields)
        {
            var made = await (await As(persona)).PostAsync($"{step}-{Tag}", page, action, Fields(fields));
            Assert.True(made.Status is HttpStatusCode.Redirect or HttpStatusCode.Found && !made.Html.Contains("alert-danger", StringComparison.Ordinal),
                $"{step}: {action} answered {(int)made.Status}: {made.Alerts} {Refusals(made.Html)}");
            return made;
        }

        public void Dispose()
        {
            foreach (var session in _sessions.Values)
                session.Dispose();
        }
    }

    private const string UsableCard = "c.\"Status\" = 0 AND (c.\"ExpiresAt\" IS NULL OR c.\"ExpiresAt\" > now() + interval '2 days')";

    private static Dictionary<string, string> Fields(params (string Name, string Value)[] fields) =>
        fields.ToDictionary(f => f.Name, f => f.Value, StringComparer.Ordinal);

    private static string Day(int fromToday) =>
        DateTime.UtcNow.Date.AddDays(fromToday).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static string NextMonth => new DateTime(DateTime.UtcNow.Year, DateTime.UtcNow.Month, 1).AddMonths(1).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static string Person(Guid id) => $"data-hr-person-id=\"{id:D}\"";

    private static string Employees(Guid id, bool inService = true) => $"ui/hr-core/api/lookup/employees/{id:D}{(inService ? "?inService=true" : "")}";

    private static string NewId() => Guid.NewGuid().ToString("D");

    private static readonly string[] AnEmployee = ["data-hr-picker=\"employee\""];
    private static readonly string[] InService = ["data-hr-picker=\"employee\"", "data-hr-in-service=\"true\""];
    private static readonly string[] AGrade = ["data-hr-picker=\"reference\"", "data-hr-kind=\"Grade\""];
    private static readonly string[] AList = ["data-hr-picker=\"select\""];

    /// <summary>The created record's id, read by what only this record carries.</summary>
    private static Task<Guid> Id(string database, string sql, string what) => Id(s => Db(database, s), sql, what);

    private static async Task<Guid> Id(Func<string, Task<string>> read, string sql, string what)
    {
        var id = await read(sql);
        Assert.True(Guid.TryParse(id, out var found), $"{what} was not found: «{id}».");
        return found;
    }

    private static Func<Task<string>> Reads(string database, string sql) => () => Db(database, $"SELECT COALESCE(({sql}), '');");

    private static Func<Task<(string, string)>> On(string page, string mark) => () => Task.FromResult((page, mark));

    // ------------------------------------------------------------------------------------------------------------- the table (P-7, P-9, P-10)

    /// <summary>Every converted field that is posted; 85a and 85b walk it. The fields that left their forms and the filters are in 85a's second list.</summary>
    private static readonly IReadOnlyList<PickedForm> Forms =
    [
        new("inspection-leader", Central, "قائد التفتيش", "LeadInspectorId", InService, s =>
        {
            var title = $"AC85 زيارة {s.Tag}-{Guid.NewGuid():N}";
            const string page = "ui/hr-core/FieldInspectionVisits/Create";
            return Task.FromResult(new OpenForm(page, page, Fields(("Title", title), ("VisitDate", Day(0))), $"{s.Worker:D}", Employees(s.Worker), NewId(),
                Reads(CoreDb, $"SELECT \"LeadInspectorId\"::text FROM \"FieldInspectionVisits\" WHERE \"Title\"='{title}'"))
            {
                Shown = On("ui/hr-core/FieldInspectionVisits", Person(s.Worker)),
            });
        }),
        new("plan-goal-grade", Central, "الدرجة", "NewLine.GradeCode", AGrade, async s =>
        {
            var (plan, page) = await PlanAsync(s);
            var grade = await GradeInForceAsync();
            return new OpenForm(page, "ui/hr-core/WorkforcePlans/AddLine", Goal(plan), grade, Reference("Grade", grade), $"ZZ-{s.Tag}",
                Reads(CoreDb, $"SELECT \"GradeCode\" FROM \"WorkforcePlanLines\" WHERE \"WorkforcePlanId\"='{plan:D}' LIMIT 1")) { Shown = On(page, $"<td>{grade}</td>") };
        }),
        new("plan-goal-job", Central, "دليل الوظيفة", "NewLine.JobCatalogEntryId", ["data-hr-picker=\"job-catalog\""], async s =>
        {
            var (plan, page) = await PlanAsync(s);
            var job = (await Core($"SELECT j.\"Id\"::text || '|' || j.\"TitleAr\" FROM \"JobCatalogEntries\" j WHERE j.\"TenantId\"='{TenantA}' AND j.\"IsActive\" AND EXISTS (SELECT 1 FROM \"ReferenceCatalogEntries\" r WHERE r.\"TenantId\"=j.\"TenantId\" AND r.\"CatalogKind\"='Grade' AND r.\"Code\"=j.\"GradeCode\" AND r.\"IsActive\" AND r.\"ValidTo\" IS NULL) ORDER BY j.\"JobCode\" LIMIT 1;")).Split('|');
            return new OpenForm(page, "ui/hr-core/WorkforcePlans/AddLine", Goal(plan), job[0], $"ui/hr-core/api/lookup/job-catalog/{job[0]}", NewId(),
                Reads(CoreDb, $"SELECT \"JobCatalogEntryId\"::text FROM \"WorkforcePlanLines\" WHERE \"WorkforcePlanId\"='{plan:D}' LIMIT 1")) { Shown = On(page, $"<td>{job[1]}</td>") };
        }),
        new("plan-approval", Central, "المرجع القانوني", "Approve.LegalSourceId", AList, async s =>
        {
            var (plan, page) = await PlanAsync(s);
            await s.MakeAsync(Central, "plan-goal", page, "ui/hr-core/WorkforcePlans/AddLine", [.. Goal(plan).Select(f => (f.Key, f.Value)), ("NewLine.GradeCode", await GradeInForceAsync())]);
            return new OpenForm(page, "ui/hr-core/WorkforcePlans/Approve", Fields(("Approve.PlanId", $"{plan:D}")), Syr001LegislationIds.Law50_2004, null, $"SYR-NONE-{s.Tag}",
                Reads(CoreDb, $"SELECT \"LegalSourceId\" FROM \"WorkforcePlans\" WHERE \"Id\"='{plan:D}' AND \"Status\"='approved'")) { Shown = On(page, ">معتمد<") };
        }),
        new("competition-line", Central, "الدرجة", "GradeCode", AGrade, async s =>
        {
            var title = $"AC85 مسابقة {s.Tag}-{Guid.NewGuid():N}";
            await s.MakeAsync(Central, "competition", "ui/hr-core/Competitions/Create", "ui/hr-core/Competitions/Create",
                ("Title", title), ("LegalSourceId", Syr001LegislationIds.Law50_2004), ("ApplicationConditions", Ac), ("PublishingChannel", "PublicOnly"),
                ("ApplicationClosingDate", Day(30)), ("ObjectionWindowDays", "7"), ("ReserveValidityMonths", "6"), ("MaxLinesPerCandidate", "2"), ("PassMark", "50"),
                ("ReconcileThreshold", "10"), ("ReconcileRule", "ReconcilerDecides"), ("TieBreakOrder[0]", "ExamScore"), ("TieBreakOrder[1]", "AppliedAt"));
            var competition = await Id(CoreDb, $"SELECT \"Id\" FROM \"RecruitmentCompetitions\" WHERE \"Title\"='{title}';", "the competition");
            var grade = await GradeInForceAsync();
            return new OpenForm($"ui/hr-core/Competitions/AddLine/{competition:D}", "ui/hr-core/Competitions/SaveLine", Fields(("CompetitionId", $"{competition:D}"), ("Title", "سطر قبول")),
                grade, Reference("Grade", grade), $"ZZ-{s.Tag}", Reads(CoreDb, $"SELECT \"GradeCode\" FROM \"CompetitionLines\" WHERE \"CompetitionId\"='{competition:D}' LIMIT 1"))
            {
                Shown = On($"ui/hr-core/Competitions/Details/{competition:D}", $"الدرجة {grade}"),
            };
        }),
        new("offer-grade", Central, "الدرجة", "GradeCode", [.. AGrade, "data-hr-as-of=\"ProposedStartDate\""], async s =>
        {
            var (application, requisition, grade) = await RankedApplicationAsync(s);
            var salary = await Db(PayrollDb,
                "SELECT COALESCE((SELECT trunc((g.\"MinSalary\" + g.\"MaxSalary\") / 2)::text FROM \"PayGrades\" g JOIN \"SalaryScales\" sc ON sc.\"Id\"=g.\"SalaryScaleId\" " +
                $"WHERE g.\"TenantId\"='{TenantA}' AND g.\"GradeCode\"='{grade}' AND sc.\"IsActive\" AND sc.\"EffectiveFrom\" <= now() ORDER BY sc.\"EffectiveFrom\" DESC LIMIT 1), '');");
            AcceptanceGate.RequireData(s.Scenario.Recorder, salary.Length > 0, "لا حدود راتب لدرجة المنصب", "The position's grade has no salary bounds in the scale in force.");
            Task<string> Offer() => Core($"SELECT \"Id\" FROM \"OfferLetters\" WHERE \"RecruitmentApplicationId\"='{application:D}' ORDER BY \"CreatedAt\" DESC LIMIT 1;");
            return new OpenForm($"ui/hr-core/RecruitmentApplications/Details/{application:D}", "ui/hr-core/RecruitmentApplications/CreateOffer",
                Fields(("ApplicationId", $"{application:D}"), ("OfferedSalary", salary), ("ProposedStartDate", Day(30)), ("ValidityDays", "14")),
                grade, Reference("Grade", grade), $"ZZ-{s.Tag}", Reads(CoreDb, $"SELECT \"GradeCode\" FROM \"OfferLetters\" WHERE \"RecruitmentApplicationId\"='{application:D}' LIMIT 1"))
            {
                Shown = async () => ($"ui/hr-core/OfferLetters/Details/{await Offer()}", grade),
                PutBack = async () =>
                {
                    var offer = await Offer();
                    await s.MakeAsync(Central, "offer-revoke", $"ui/hr-core/OfferLetters/Details/{offer}", $"ui/hr-core/OfferLetters/Revoke/{offer}",
                        ("Reason", "إلغاء عرض الاختبار"), ("RevertToRanked", "true"));
                },
                After = async () => await s.MakeAsync(Central, "requisition-cancel", $"ui/hr-core/RecruitmentRequisitions/Details/{requisition:D}",
                    $"ui/hr-core/RecruitmentRequisitions/Cancel/{requisition:D}", ("reason", "إلغاء الشاغر بعد انتهاء السيناريو")),
            };
        }),
        new("qualification-code", Central, "رمز المؤهل", "QualificationCode", ["data-hr-picker=\"reference\"", "data-hr-kind=\"Qualification\""], s =>
        {
            var title = $"AC85 مؤهل {s.Tag}-{Guid.NewGuid():N}";
            return Task.FromResult(new OpenForm($"ui/hr-core/Qualifications?employeeId={s.Worker:D}&showCreate=true", "ui/hr-core/Qualifications/Create",
                Fields(("EmployeeId", $"{s.Worker:D}"), ("Title", title), ("ReturnTo", "index")), "BACH", Reference("Qualification", "BACH"), $"ZZ-{s.Tag}",
                Reads(CoreDb, $"SELECT \"QualificationCode\" FROM \"Qualifications\" WHERE \"Title\"='{title}'"))
            {
                Shown = On($"ui/hr-core/Qualifications?employeeId={s.Worker:D}", title),
                PutBack = () => DeleteQualificationAsync(s, title),
            });
        }),
        new("record-position", Central, "المنصب", "PositionCode", ["data-hr-picker=\"funded-position\"", "data-hr-depends-on=\"OrgUnitId\"", "data-hr-param=\"orgUnitId\""], async s =>
        {
            var title = $"AC85 سجل {s.Tag}-{Guid.NewGuid():N}";
            var position = (await Core($"SELECT p.\"PositionCode\" || '|' || p.\"OrgUnitId\"::text FROM \"FundedPositions\" p WHERE p.\"TenantId\"='{TenantA}' AND p.\"OrgUnitId\" IS NOT NULL ORDER BY p.\"PositionCode\" LIMIT 1;")).Split('|');
            return new OpenForm($"ui/hr-core/EmploymentRecords/Create?employeeId={s.Worker:D}", "ui/hr-core/EmploymentRecords/Create",
                Fields(("EmployeeId", $"{s.Worker:D}"), ("PositionTitle", title), ("OrgUnitId", position[1]), ("StartDate", "2001-01-01"), ("EndDate", "2001-06-30"),
                    ("EmploymentType", "0"), ("Status", "closed")),
                position[0], $"ui/hr-core/api/lookup/funded-positions?orgUnitId={position[1]}&q={Uri.EscapeDataString(position[0])}", $"ZZ-{s.Tag}",
                Reads(CoreDb, $"SELECT \"PositionCode\" FROM \"EmploymentRecords\" WHERE \"PositionTitle\"='{title}'"))
            {
                Shown = On($"ui/hr-core/EmploymentRecords?employeeId={s.Worker:D}", title),
                PutBack = async () =>
                {
                    var id = await Id(CoreDb, $"SELECT \"Id\" FROM \"EmploymentRecords\" WHERE \"PositionTitle\"='{title}';", "the employment record");
                    await s.MakeAsync(Administrator, "record-delete", $"ui/hr-core/EmploymentRecords?employeeId={s.Worker:D}", $"ui/hr-core/EmploymentRecords/Delete/{id:D}");
                },
            };
        }),
        new("commencement-notifier", ContractsMaker, "المُبلغ", "NotifiedBy", AnEmployee, async s =>
            await CommencementAsync(s, "NotifiedBy", $"{s.Colleague:D}", Employees(s.Colleague, inService: false), ("ContractId", $"{await ContractOfAsync(s.Worker):D}"))),
        new("commencement-contract", ContractsMaker, "العقد", "ContractId", ["data-hr-picker=\"contract\"", "data-hr-depends-on=\"EmployeeId\""], async s =>
            await CommencementAsync(s, "ContractId", $"{await ContractOfAsync(s.Worker):D}", ContractsOf(s.Worker))),
        new("probation-contract", ContractsMaker, "العقد", "ContractId", ["data-hr-picker=\"contract\"", "data-hr-depends-on=\"EmployeeId\""], async s =>
        {
            const string page = "ui/hr-contracts/ProbationRecords/Create";
            var notes = $"AC85 {s.Tag}-{Guid.NewGuid():N}";
            string Record() => $"SELECT \"Id\" FROM \"ProbationRecords\" WHERE \"Notes\"='{notes}'";
            return new OpenForm(page, page, Fields(("EmployeeId", $"{s.Worker:D}"), ("StartDate", Day(-20)), ("EndDate", Day(60)), ("Result", "0"), ("Notes", notes)),
                $"{await ContractOfAsync(s.Worker):D}", ContractsOf(s.Worker), NewId(), Reads(Contracts, $"SELECT \"ContractId\"::text FROM \"ProbationRecords\" WHERE \"Notes\"='{notes}'"))
            {
                Shown = async () => ($"ui/hr-contracts/ProbationRecords/Edit/{await Db(Contracts, Record() + ";")}", $"value=\"{await ContractOfAsync(s.Worker):D}\""),
                PutBack = async () => await s.MakeAsync(ContractsMaker, "probation-delete", "ui/hr-contracts/ProbationRecords",
                    $"ui/hr-contracts/ProbationRecords/Delete/{await Db(Contracts, Record() + ";")}"),
            };
        }),
        new("transfer-source", Movements, "الوحدة المصدر", "FromOrgUnitId", ["data-hr-picker=\"org-unit\"", "data-hr-depends-on=\"EmployeeId\"", "data-hr-param=\"ofEmployee\""], s =>
            Task.FromResult(Transfer(s, "FromOrgUnitId", $"{s.WorkerUnit:D}", OwnUnitOf(s.Worker), ("ToOrgUnitId", $"{s.OtherUnit:D}")))),
        new("transfer-target", Movements, "الوحدة المقصد", "ToOrgUnitId", ["data-hr-picker=\"org-unit\"", "data-hr-not-same-as=\"FromOrgUnitId\""], s =>
            Task.FromResult(Transfer(s, "ToOrgUnitId", $"{s.OtherUnit:D}", $"ui/hr-core/api/lookup/org-units/{s.OtherUnit:D}", ("FromOrgUnitId", $"{s.WorkerUnit:D}")))),
        new("transfer-regime", Movements, "نظام الخدمة الهدف", "TargetLegalRegimeId", ["data-hr-picker=\"regime-transition\"", "data-hr-depends-on=\"EmployeeId\""], async s =>
        {
            var (_, regimes) = await JsonAsync(await s.As(Movements), "regimes", RegimesOf(s.Worker));
            var allowed = Regex.Match(regimes, @"""(?:code|id)""\s*:\s*""([^""]+)""").Groups[1].Value;
            AcceptanceGate.RequireData(s.Scenario.Recorder, allowed.Length > 0, "لا انتقال مسموحاً من نظام الموظف", "The worker's regime allows no change.");
            return Transfer(s, "TargetLegalRegimeId", allowed, RegimesOf(s.Worker),
                ("FromOrgUnitId", $"{s.WorkerUnit:D}"), ("ToOrgUnitId", $"{s.OtherUnit:D}"), ("TransitionDecisionRef", $"{Ac}-{s.Tag}"));
        }),
        new("loan-lender", Movements, "الوحدة المُعيرة", "LendingOrgUnitId", ["data-hr-picker=\"org-unit\"", "data-hr-depends-on=\"EmployeeId\"", "data-hr-param=\"ofEmployee\""], s =>
            Task.FromResult(Loan(s, "LendingOrgUnitId", $"{s.WorkerUnit:D}", OwnUnitOf(s.Worker), ("BorrowingOrgUnitId", $"{s.OtherUnit:D}")))),
        new("loan-borrower", Movements, "الوحدة المستفيدة", "BorrowingOrgUnitId", ["data-hr-picker=\"org-unit\"", "data-hr-not-same-as=\"LendingOrgUnitId\""], s =>
            Task.FromResult(Loan(s, "BorrowingOrgUnitId", $"{s.OtherUnit:D}", $"ui/hr-core/api/lookup/org-units/{s.OtherUnit:D}", ("LendingOrgUnitId", $"{s.WorkerUnit:D}")))),
        new("qualification-courses", Training, "الدورات المطلوبة", "RequiredCourseIds", [.. AList, "multiple"], async s =>
        {
            const string page = "ui/hr-training/QualificationCodes/Create";
            var (course, name) = await CourseAsync(s);
            var code = $"AC85-{s.Tag}-{Guid.NewGuid().ToString("N")[..6]}";
            return new OpenForm(page, page, Fields(("Code", code), ("TitleAr", "تأهيل قبول")), $"{course:D}", null, NewId(),
                Reads(TrainingDb, $"SELECT \"RequiredCourses\"::text FROM \"QualificationCodes\" WHERE \"Code\"='{code}'"))
            {
                Shown = async () => ($"ui/hr-training/QualificationCodes/Details/{await Db(TrainingDb, $"SELECT \"Id\" FROM \"QualificationCodes\" WHERE \"Code\"='{code}';")}", name),
            };
        }),
        new("plan-courses", Training, "الدورات المخطط لها", "PlannedCourseIds", [.. AList, "multiple"], async s =>
        {
            const string page = "ui/hr-training/TrainingPlans/Create";
            var (course, name) = await CourseAsync(s);
            string Plan(string column) => $"SELECT {column} FROM \"TrainingPlans\" WHERE \"Year\"=2099 AND \"PlannedCourses\"::text LIKE '%{course:D}%'";
            return new OpenForm(page, page, Fields(("Year", "2099")), $"{course:D}", null, NewId(), Reads(TrainingDb, Plan("\"PlannedCourses\"::text")))
            {
                Shown = async () => ($"ui/hr-training/TrainingPlans/Details/{await Db(TrainingDb, Plan("\"Id\"") + ";")}", name),
            };
        }),
        new("case-edit", ComplianceUser, "مسند إلى", "AssignedTo", InService, async s =>
        {
            var legalCase = await CaseAsync(s);
            return new OpenForm($"ui/compliance/LegalCases/Edit/{legalCase:D}", $"ui/compliance/LegalCases/Edit/{legalCase:D}", Fields(("Subject", $"AC85 {s.Tag}")), $"{s.Worker:D}",
                Employees(s.Worker), NewId(), Reads(ComplianceDb, $"SELECT \"AssignedTo\"::text FROM \"LegalCases\" WHERE \"Id\"='{legalCase:D}'"))
            {
                Shown = On($"ui/compliance/LegalCases/Details/{legalCase:D}", Person(s.Worker)),
            };
        }),
        new("case-assign", ComplianceUser, "المسند إليه", "assignedTo", InService, async s =>
        {
            var legalCase = await CaseAsync(s);
            return new OpenForm($"ui/compliance/LegalCases/Details/{legalCase:D}", $"ui/compliance/LegalCases/Assign/{legalCase:D}", [], $"{s.Worker:D}", Employees(s.Worker), NewId(),
                Reads(ComplianceDb, $"SELECT \"AssignedTo\"::text FROM \"LegalCases\" WHERE \"Id\"='{legalCase:D}'"))
            {
                Shown = On($"ui/compliance/LegalCases/Details/{legalCase:D}", Person(s.Worker)),
            };
        }),
        new("complaint-investigator", ComplianceUser, "مسؤول التحقيق", "assignedTo", InService, async s =>
        {
            var complaint = await ComplaintAsync(s);
            return new OpenForm($"ui/compliance/Complaints/Details/{complaint:D}", "ui/compliance/Complaints/Assign", Fields(("id", $"{complaint:D}")), $"{s.Worker:D}", Employees(s.Worker), NewId(),
                Reads(ComplianceDb, $"SELECT \"AssignedTo\"::text FROM \"Complaints\" WHERE \"Id\"='{complaint:D}'"))
            {
                Shown = On($"ui/compliance/Complaints/Details/{complaint:D}", Person(s.Worker)),
            };
        }),
        new("sanction-source", ComplianceUser, "المرجع القانوني", "LegalSourceId", AList, async s =>
        {
            var created = await s.MakeAsync(ComplianceUser, "sanctions-draft", "ui/compliance/DisciplinaryCatalog", "ui/compliance/DisciplinaryCatalog/Create",
                ("LegalRegimeId", "special_judiciary"), ("MonthlyDeductionCapPercent", "20"));
            var draft = Regex.Match(created.Location ?? "", @"/DisciplinaryCatalog/Details/([0-9a-fA-F-]{36})").Groups[1].Value;
            var code = $"AC85-{Guid.NewGuid().ToString("N")[..8].ToUpperInvariant()}";
            var page = $"ui/compliance/DisciplinaryCatalog/Details/{draft}";
            return new OpenForm(page, $"ui/compliance/DisciplinaryCatalog/AddType/{draft}", Fields(("Code", code), ("Rank", "1"), ("NameAr", "تنبيه خطي"), ("Category", "0"), ("Article", "137")),
                Syr001LegislationIds.Law50_2004, null, $"SYR-NONE-{s.Tag}", Reads(ComplianceDb, $"SELECT \"LegalSourceId\" FROM \"DisciplinarySanctionTypes\" WHERE \"Code\"='{code}'"))
            {
                Shown = On(page, code),
                PutBack = async () => await s.MakeAsync(ComplianceUser, "sanction-remove", page,
                    $"ui/compliance/DisciplinaryCatalog/RemoveType/{await Db(ComplianceDb, $"SELECT \"Id\" FROM \"DisciplinarySanctionTypes\" WHERE \"Code\"='{code}';")}"),
            };
        }),
        new("permission-holder", It, "الموظف", "UserId", InService, s =>
        {
            const string page = "ui/it-infra/SystemPermissionRecords/Create";
            var system = $"AC85-{s.Tag}-{Guid.NewGuid().ToString("N")[..6]}";
            return Task.FromResult(new OpenForm(page, page, Fields(("System", system), ("Roles", "قراءة"), ("GrantedAt", $"{Day(-1)}T08:00"), ("RevokedAt", $"{Day(0)}T00:00")), $"{s.Worker:D}", Employees(s.Worker), NewId(),
                Reads(ItDb, $"SELECT \"UserId\"::text FROM \"SystemPermissionRecords\" WHERE \"System\"='{system}'"))
            {
                Shown = async () => ($"ui/it-infra/SystemPermissionRecords/Details/{await Db(ItDb, $"SELECT \"Id\" FROM \"SystemPermissionRecords\" WHERE \"System\"='{system}';")}", Person(s.Worker)),
            });
        }),
        new("device-holder", It, "مخصص لـ", "AssignedTo", InService, s =>
        {
            const string page = "ui/it-infra/UserDevices/Create";
            var serial = $"AC85-{s.Tag}-{Guid.NewGuid().ToString("N")[..6]}";
            Task<string> Device() => Db(ItDb, $"SELECT \"Id\" FROM \"UserDevices\" WHERE \"SerialNumber\"='{serial}';");
            return Task.FromResult(new OpenForm(page, page, Fields(("DeviceType", "0"), ("SerialNumber", serial), ("Status", "0")), $"{s.Worker:D}", Employees(s.Worker), NewId(),
                Reads(ItDb, $"SELECT \"AssignedTo\"::text FROM \"UserDevices\" WHERE \"SerialNumber\"='{serial}'"))
            {
                Shown = async () => ($"ui/it-infra/UserDevices/Details/{await Device()}", Person(s.Worker)),
                PutBack = async () => await ReturnDeviceAsync(s, await Device(), serial),
            });
        }),
        new("ticket-reporter", It, "مُبلغ بواسطة", "ReportedBy", AnEmployee, async s =>
        {
            var ticket = await TicketAsync(s);
            return new OpenForm($"ui/it-infra/SupportTickets/Edit/{ticket:D}", $"ui/it-infra/SupportTickets/Edit/{ticket:D}", Fields(("IssueSummary", $"AC85 {s.Tag}")), $"{s.Worker:D}",
                Employees(s.Worker, inService: false), NewId(), Reads(ItDb, $"SELECT \"ReportedBy\"::text FROM \"ITSupportTickets\" WHERE \"Id\"='{ticket:D}'"))
            {
                Shown = On($"ui/it-infra/SupportTickets/Details/{ticket:D}", Person(s.Worker)),
            };
        }),
        new("ticket-assignee", It, "المسند إليه", "assignedTo", InService, async s =>
        {
            var ticket = await TicketAsync(s);
            return new OpenForm($"ui/it-infra/SupportTickets/Details/{ticket:D}", "ui/it-infra/SupportTickets/Assign", Fields(("id", $"{ticket:D}")), $"{s.Worker:D}", Employees(s.Worker), NewId(),
                Reads(ItDb, $"SELECT \"AssignedTo\"::text FROM \"ITSupportTickets\" WHERE \"Id\"='{ticket:D}'"))
            {
                Shown = On($"ui/it-infra/SupportTickets/Details/{ticket:D}", Person(s.Worker)),
            };
        }),
        new("receipt-receiver", Logistics, "استلم بواسطة", "ReceivedBy", AnEmployee, async s =>
        {
            var receipt = await ReceiptAsync(s, Logistics, null);
            return new OpenForm($"ui/admin-logistics/ReceiptRecords/Edit/{receipt.Id:D}", $"ui/admin-logistics/ReceiptRecords/Edit/{receipt.Id:D}",
                Fields(("Id", $"{receipt.Id:D}"), ("SupplyOrderId", $"{receipt.Order:D}"), ("ReceivedAt", $"{Day(0)}T08:00"), ("ItemsReceived", receipt.Items)),
                $"{s.Worker:D}", Employees(s.Worker, inService: false), NewId(), Reads(LogisticsDb, $"SELECT \"ReceivedBy\"::text FROM \"ReceiptRecords\" WHERE \"Id\"='{receipt.Id:D}'"))
            {
                Before = await Db(LogisticsDb, $"SELECT COALESCE(\"ReceivedBy\"::text, '') FROM \"ReceiptRecords\" WHERE \"Id\"='{receipt.Id:D}';"),
                Shown = async () => ($"ui/admin-logistics/ReceiptRecords/Details/{receipt.Id:D}", await NameOfAsync(s.Worker)),
            };
        }),
        new("directory-unit", Directory, "الوحدة التنظيمية الرئيسية", "PrimaryOrgUnitId", ["data-hr-picker=\"org-unit\"", "data-hr-depends-on=\"EmployeeId\"", "data-hr-choose-single=\"true\""], s =>
        {
            const string page = "ui/auth-directory/DirectoryEntries/Create";
            var name = $"AC85 {s.Tag}-{Guid.NewGuid():N}";
            return Task.FromResult(new OpenForm(page, page, Fields(("EmployeeId", $"{s.Worker:D}"), ("DisplayName", name)), $"{s.WorkerUnit:D}", OwnUnitOf(s.Worker), NewId(),
                Reads(DirectoryDb, $"SELECT \"PrimaryOrgUnitId\"::text FROM \"DirectoryEntries\" WHERE \"DisplayName\"='{name}'"))
            {
                Shown = On("ui/auth-directory/DirectoryEntries", $"data-hr-org-unit-id=\"{s.WorkerUnit:D}\""),
            });
        }),
        new("access-card", CardOfficer, "البطاقة", "IssuedCardId", ["data-hr-picker=\"issued-card\"", "data-hr-depends-on=\"HolderId\""], async s =>
        {
            const string page = "ui/idcard/AccessPermissions/Create";
            var resource = $"AC85 {s.Tag}-{Guid.NewGuid():N}";
            var card = (await Db(Cards, $"SELECT c.\"Id\"::text || '|' || c.\"SerialNumber\" FROM \"IssuedCards\" c WHERE {UsableCard} AND c.\"EmployeeId\"='{s.Worker:D}' ORDER BY c.\"IssuedAt\" DESC LIMIT 1;")).Split('|');
            Task<string> Permission() => Db(Cards, $"SELECT \"Id\" FROM \"AccessPermissions\" WHERE \"Resource\"='{resource}';");
            return new OpenForm(page, page, Fields(("Resource", resource), ("ValidFrom", Day(0)), ("ValidTo", Day(1))), card[0], CardsOf(s.Worker), NewId(),
                Reads(Cards, $"SELECT \"IssuedCardId\"::text FROM \"AccessPermissions\" WHERE \"Resource\"='{resource}'"))
            {
                Shown = async () => ($"ui/idcard/AccessPermissions/Details/{await Permission()}", card[1]),
                PutBack = async () => { var id = await Permission(); await s.MakeAsync(CardOfficer, "access-delete", $"ui/idcard/AccessPermissions/Details/{id}", $"ui/idcard/AccessPermissions/Delete/{id}"); },
            };
        }),
        new("alert-owner", PayrollProcessor, "المسؤول عن المتابعة", "ownerId", InService, async s =>
        {
            // No page makes an alert (the payroll run's controls do): one of the seed's, its owner put back after.
            var alert = (await Db(PayrollDb, $"SELECT \"Id\"::text || '|' || COALESCE(\"OwnerId\"::text, '') FROM \"FraudAlerts\" WHERE \"TenantId\"='{TenantA}' AND \"Status\"='UnderReview' ORDER BY \"DetectedAtUtc\", \"Id\" LIMIT 1;")).Split('|');
            AcceptanceGate.RequireData(s.Scenario.Recorder, alert.Length == 2, "لا تنبيه قيد المراجعة", "The seed holds no alert under review.");
            var page = $"ui/payroll/FraudAlerts/Details/{alert[0]}";
            return new OpenForm(page, $"ui/payroll/FraudAlerts/Assign/{alert[0]}", [], $"{s.Worker:D}", Employees(s.Worker), NewId(), Reads(PayrollDb, $"SELECT \"OwnerId\"::text FROM \"FraudAlerts\" WHERE \"Id\"='{alert[0]}'"))
            {
                Before = alert[1],
                Shown = On(page, Person(s.Worker)),
                PutBack = async () => await s.MakeAsync(PayrollProcessor, "alert-owner-back", page, $"ui/payroll/FraudAlerts/Assign/{alert[0]}", ("ownerId", alert[1])),
            };
        }),
        new("deduction-type", PayrollProcessor, "نوع الخصم", "DeductionType", [], s =>
        {
            const string page = "ui/payroll/DeductionRecords/Create";
            var reason = $"AC85 {s.Tag}-{Guid.NewGuid():N}";
            return Task.FromResult(new OpenForm(page, page, Fields(("EmployeeId", $"{s.Worker:D}"), ("Amount", "1"), ("DueDate", "2099-01-01"), ("Reason", reason)), "خصم آخر", null, $"نوع {s.Tag}",
                Reads(PayrollDb, $"SELECT \"DeductionType\" FROM \"DeductionRecords\" WHERE \"Reason\"='{reason}'"))
            {
                Shown = On($"ui/payroll/DeductionRecords?employeeId={s.Worker:D}", "خصم آخر"),
                // It was never approved, so no run took it; the second person refuses it.
                PutBack = async () =>
                {
                    var id = await Id(PayrollDb, $"SELECT \"Id\" FROM \"DeductionRecords\" WHERE \"Reason\"='{reason}';", "the deduction");
                    await s.MakeAsync(PayrollApprover, "deduction-reject", "ui/payroll/DeductionRecords", $"ui/payroll/DeductionRecords/Reject/{id:D}", ("note", Ac));
                },
            });
        }),
        new("pay-change-grade", PayrollProcessor, "الدرجة المقترحة", "ProposedPayGradeId", ["data-hr-picker=\"pay-grade\"", "data-hr-as-of=\"EffectiveFrom\""], async s =>
        {
            const string page = "ui/payroll/EmployeePayProfiles/Create";
            var employee = await WithoutOpenPayRequestAsync(s);
            var grade = (await Db(PayrollDb,
                "SELECT COALESCE((SELECT g.\"Id\"::text || '|' || g.\"GradeNameAr\" || '|' || g.\"BaseSalary\"::text FROM \"PayGrades\" g JOIN \"SalaryScales\" sc ON sc.\"Id\"=g.\"SalaryScaleId\" " +
                $"WHERE g.\"TenantId\"='{TenantA}' AND sc.\"IsActive\" AND sc.\"EffectiveFrom\" <= now() AND sc.\"EffectiveTo\" IS NULL " +
                $"AND g.\"Id\" <> COALESCE((SELECT \"PayGradeId\" FROM \"EmployeePayProfiles\" WHERE \"EmployeeId\"='{employee:D}' ORDER BY \"EffectiveFrom\" DESC LIMIT 1), '{Guid.Empty:D}') " +
                "ORDER BY g.\"GradeCode\" LIMIT 1), '');")).Split('|');
            var reason = $"AC85 {s.Tag}-{Guid.NewGuid():N}";
            Task<string> Request() => Db(PayrollDb, $"SELECT \"Id\" FROM \"PayProfileChangeRequests\" WHERE \"Reason\"='{reason}';");
            return new OpenForm(page, page, Fields(("EmployeeId", $"{employee:D}"), ("EffectiveFrom", NextMonth), ("ProposedBaseSalary", grade[2]), ("Reason", reason), ("LegalReference", Ac)), grade[0],
                $"ui/payroll/api/lookup/pay-grades?asOf={NextMonth}", NewId(), Reads(PayrollDb, $"SELECT \"ProposedPayGradeId\"::text FROM \"PayProfileChangeRequests\" WHERE \"Reason\"='{reason}'"))
            {
                Shown = async () => ($"ui/payroll/PayProfileChanges/Details/{await Request()}", grade[1]),
                PutBack = async () =>
                {
                    var id = await Request();
                    await s.MakeAsync(PayrollProcessor, "pay-change-cancel", $"ui/payroll/PayProfileChanges/Details/{id}", $"ui/payroll/PayProfileChanges/Cancel/{id}", ("reason", Ac));
                },
            };
        }),
        new("framework-currency", PayrollProcessor, "العملة", "CurrencyCode", ["data-hr-picker=\"reference\"", "data-hr-kind=\"Currency\"", "data-hr-as-of=\"EffectiveFrom\""], async s =>
        {
            // The saved version in force is never changed: the same form makes a draft from it, which nobody approves here.
            var source = await Id(PayrollDb, $"SELECT \"Id\" FROM \"PayrollConfigurations\" WHERE \"TenantId\"='{TenantA}' ORDER BY \"IsActive\" DESC, \"VersionNumber\" DESC, \"Id\" LIMIT 1;", "a payroll framework");
            var page = $"ui/payroll/PayrollConfigurations/Edit/{source:D}";
            var fields = await RenderedFieldsAsync(s, PayrollProcessor, page, "NameAr");
            var name = $"AC85 إطار {s.Tag}-{Guid.NewGuid():N}";
            fields["NameAr"] = name;
            fields.Remove("CurrencyCode");
            return new OpenForm(page, page, fields, "SYP", Reference("Currency", "SYP"), "ZZZ",
                Reads(PayrollDb, $"SELECT \"CurrencyCode\" || '/' || \"NonWorkingDays\" FROM \"PayrollConfigurations\" WHERE \"NameAr\"='{name}'"))
            {
                Shown = async () => ($"ui/payroll/PayrollConfigurations/Details/{await Db(PayrollDb, $"SELECT \"Id\" FROM \"PayrollConfigurations\" WHERE \"NameAr\"='{name}';")}", name),
            };
        }),
    ];

    // ------------------------------------------------------------------------------------------------------------- what the table's rows share

    private static string Reference(string kind, string code) => $"ui/hr-core/api/lookup/reference-data?kind={kind}&q={Uri.EscapeDataString(code)}&asOf={Day(0)}";

    private static string ContractsOf(Guid employee) => $"ui/hr-contracts/api/lookup/contracts?ofEmployee={employee:D}";

    private static string CardsOf(Guid employee) => $"ui/idcard/api/lookup/issued-cards?ofEmployee={employee:D}";

    private static string OwnUnitOf(Guid employee) => $"ui/hr-core/api/lookup/org-units?ofEmployee={employee:D}";

    private static string RegimesOf(Guid employee) => $"ui/hr-core/api/lookup/regime-transitions?ofEmployee={employee:D}";

    /// <summary>A grade of agency A's reference in force today that the employees' grades use (G1..G10 of the seed).</summary>
    private static async Task<string> GradeInForceAsync()
    {
        var code = await Core($"SELECT COALESCE((SELECT \"Code\" FROM \"ReferenceCatalogEntries\" WHERE \"TenantId\"='{TenantA}' AND \"CatalogKind\"='Grade' AND \"IsActive\" " +
                              "AND (\"ValidTo\" IS NULL OR \"ValidTo\" > now() + interval '90 days') ORDER BY \"Code\" LIMIT 1), '');");
        Assert.False(string.IsNullOrEmpty(code), "Agency A's reference holds no grade in force.");
        return code;
    }

    /// <summary>
    /// A requisition of its own on a vacant position of the first branch, approved by its two people and published, and its one application,
    /// assessed and ranked first: every step through the pages. Its criterion is an exam, so no interview has to be over.
    /// </summary>
    private static async Task<(Guid Application, Guid Requisition, string Grade)> RankedApplicationAsync(Stage s)
    {
        const string requisitions = "ui/hr-core/RecruitmentRequisitions";
        const string applications = "ui/hr-core/RecruitmentApplications";
        var branch = AcceptanceSeedIds.Br1OrgUnitId.ToString("D");
        var (_, vacant) = await AskAsync(Central, $"ui/hr-core/api/recruitment/vacant-positions?orgUnitId={branch}&budgetYear={AcceptanceSeedCatalog.ReferenceDate.Year}");
        var ids = System.Text.Json.JsonDocument.Parse(vacant).RootElement.EnumerateArray().Select(p => p.GetProperty("id").GetString()!).ToList();
        var position = ids.Count == 0 ? [] : (await Core(
            $"SELECT COALESCE((SELECT p.\"Id\"::text || '|' || p.\"GradeCode\" FROM \"FundedPositions\" p WHERE p.\"Id\" IN ({string.Join(",", ids.Select(i => $"'{i}'"))}) AND p.\"GradeCode\" ~ '^G([1-9]|10)$' " +
            "AND NOT EXISTS (SELECT 1 FROM \"RecruitmentRequisitions\" r WHERE r.\"FundedPositionId\"=p.\"Id\" AND r.\"Status\" NOT IN ('Closed', 'Cancelled', 'Rejected')) ORDER BY p.\"PositionCode\" LIMIT 1), '');")).Split('|');
        AcceptanceGate.RequireData(s.Scenario.Recorder, position.Length == 2, "لم يتبقَّ منصب شاغر مُدرَّج في الفرع الأول دون طلب شاغر", "No graded vacant position of the first branch is left without a requisition.");

        // The title is the job's own, whatever is posted; the position has no other requisition under way.
        await s.MakeAsync(Central, "requisition", $"{requisitions}/Create", $"{requisitions}/Create", ("ScopeOrgUnitId", branch), ("FundedPositionId", position[0]), ("JobTitle", Ac),
            ("JustificationNotes", Ac), ("LegalSourceId", Syr001LegislationIds.Law50_2004), ("BudgetYear", AcceptanceSeedCatalog.ReferenceDate.Year.ToString(CultureInfo.InvariantCulture)), ("PublishingChannel", "PublicOnly"));
        var requisition = await Id(CoreDb, $"SELECT \"Id\" FROM \"RecruitmentRequisitions\" WHERE \"FundedPositionId\"='{position[0]}' ORDER BY \"CreatedAt\" DESC LIMIT 1;", "the requisition");
        var page = $"{requisitions}/Details/{requisition:D}";
        await s.MakeAsync(Central, "requisition-submit", page, $"{requisitions}/Submit/{requisition:D}");
        foreach (var approver in new[] { BranchStore, ManagementApprover })
            await s.MakeAsync(approver, "requisition-approve", page, $"{requisitions}/ApproveWorkflow/{requisition:D}", ("RequisitionId", $"{requisition:D}"), ("Comments", Ac));
        await s.MakeAsync(Central, "criteria", page, "ui/hr-core/RecruitmentAssessmentCriteria/Create", ("RequisitionId", $"{requisition:D}"), ("Title", Ac), ("Items.Index", "r0"),
            ("Items[r0].Key", "exam"), ("Items[r0].NameAr", "الاختبار"), ("Items[r0].Weight", "100"), ("Items[r0].MaxScore", "100"), ("Items[r0].Stage", "Exam"), ("Items[r0].IsMandatory", "true"));
        await s.MakeAsync(Central, "publish", page, $"{requisitions}/Publish/{requisition:D}", ("applicationClosingDate", Day(10)));

        var name = $"AC85 {Guid.NewGuid():N}"[..24];
        await s.MakeAsync(Central, "application", applications, $"{applications}/Create", ("ApplicantFullName", name), ("RequisitionId", $"{requisition:D}"), ("Notes", Ac));
        var application = await Id(CoreDb, $"SELECT \"Id\" FROM \"RecruitmentApplications\" WHERE \"RequisitionId\"='{requisition:D}';", "the application");
        var details = $"{applications}/Details/{application:D}";
        (string, string) own = ("id", $"{application:D}"), applicationId = ("ApplicationId", $"{application:D}");
        await s.MakeAsync(Central, "screen", details, $"{applications}/SetStatus", own, ("status", "UnderReview"));
        await s.MakeAsync(Central, "no-conflict", details, $"{applications}/DeclareCoi", own);
        await s.MakeAsync(Central, "shortlist", details, $"{applications}/SetStatus", own, ("status", "Shortlisted"));
        await s.MakeAsync(Central, "interview", details, $"{applications}/ScheduleInterview", applicationId, ("ScheduledAt", $"{Day(2)}T09:00"), ("Mode", "InPerson"), ("Location", Ac), ("PanelEmployeeIds", $"{s.Worker:D}"));
        await s.MakeAsync(Central, "scores", details, $"{applications}/SubmitScores", applicationId, ("Scores[exam]", "80"), ("Notes", Ac), ("NoConflictDeclared", "true"));
        await s.MakeAsync(Central, "rank", details, $"{applications}/AssignRank", applicationId, ("Rank", "1"));
        Assert.Equal($"{RankedApplication}", await Core($"SELECT \"Status\"::text FROM \"RecruitmentApplications\" WHERE \"Id\"='{application:D}';"));
        return (application, requisition, position[1]);
    }

    private static async Task<(Guid Plan, string Page)> PlanAsync(Stage s)
    {
        var title = $"AC85 خطة {s.Tag}-{Guid.NewGuid():N}";
        await s.MakeAsync(Central, "plan", "ui/hr-core/WorkforcePlans/Create", "ui/hr-core/WorkforcePlans/Create",
            ("Title", title), ("FiscalYear", "2031"), ("OrgUnitId", $"{s.WorkerUnit:D}"));
        var plan = await Id(CoreDb, $"SELECT \"Id\" FROM \"WorkforcePlans\" WHERE \"Title\"='{title}';", "the workforce plan");
        return (plan, $"ui/hr-core/WorkforcePlans/Details/{plan:D}");
    }

    private static Dictionary<string, string> Goal(Guid plan) =>
        Fields(("NewLine.PlanId", $"{plan:D}"), ("NewLine.PlannedCount", "1"), ("NewLine.PlannedFTE", "1"));

    private static Task<Guid> ContractOfAsync(Guid employee) =>
        Id(Contracts, $"SELECT \"Id\" FROM \"Contracts\" WHERE \"EmployeeId\"='{employee:D}' AND \"Status\"='Active' ORDER BY \"StartDate\" DESC, \"Id\" LIMIT 1;", "the worker's contract in force");

    private static async Task<OpenForm> CommencementAsync(Stage s, string field, string chosen, string offer, params (string Name, string Value)[] others)
    {
        const string page = "ui/hr-contracts/CommencementRecords/Create";
        // A date of its own names the record: the table has no free text.
        var start = Day(-Random.Shared.Next(4000, 9000));
        string Record(string column) => $"SELECT {column} FROM \"CommencementRecords\" WHERE \"EmployeeId\"='{s.Worker:D}' AND \"StartDate\"='{start}'";
        await Task.CompletedTask;
        return new OpenForm(page, page, Fields([("EmployeeId", $"{s.Worker:D}"), ("StartDate", start), .. others]), chosen, offer, NewId(), Reads(Contracts, Record($"\"{field}\"::text")))
        {
            Shown = async () => ($"ui/hr-contracts/CommencementRecords/Edit/{await Db(Contracts, Record("\"Id\"") + ";")}", $"value=\"{chosen}\""),
            PutBack = async () => await s.MakeAsync(ContractsMaker, "commencement-delete", "ui/hr-contracts/CommencementRecords",
                $"ui/hr-contracts/CommencementRecords/Delete/{await Db(Contracts, Record("\"Id\"") + ";")}"),
        };
    }

    private static OpenForm Transfer(Stage s, string field, string chosen, string offer, params (string Name, string Value)[] others)
    {
        const string page = "ui/hr-movements/TransferRequests/Create";
        var reason = $"AC85 {s.Tag}-{Guid.NewGuid():N}";
        Task<string> Request() => Db(MovementsDb, $"SELECT \"Id\" FROM \"TransferRequests\" WHERE \"Reason\"='{reason}';");
        return new OpenForm(page, page, Fields([("EmployeeId", $"{s.Worker:D}"), ("RequestDate", Day(0)), ("EffectiveDate", Day(30)), ("Reason", reason), .. others]), chosen, offer, NewId(),
            Reads(MovementsDb, $"SELECT \"{field}\"::text FROM \"TransferRequests\" WHERE \"Reason\"='{reason}'"))
        {
            Shown = async () => ($"ui/hr-movements/TransferRequests/Details/{await Request()}", field == "TargetLegalRegimeId" ? "نظام الخدمة الهدف" : $"data-hr-org-unit-id=\"{chosen}\""),
            PutBack = async () => { var id = await Request(); await s.MakeAsync(Movements, "transfer-cancel", $"ui/hr-movements/TransferRequests/Details/{id}", $"ui/hr-movements/TransferRequests/Cancel/{id}", ("reason", Ac)); },
        };
    }

    private static OpenForm Loan(Stage s, string field, string chosen, string offer, params (string Name, string Value)[] others)
    {
        const string page = "ui/hr-movements/LoanAssignmentRequests/Create";
        var terms = $"AC85 {s.Tag}-{Guid.NewGuid():N}";
        Task<string> Request() => Db(MovementsDb, $"SELECT \"Id\" FROM \"LoanAssignmentRequests\" WHERE \"Terms\"='{terms}';");
        return new OpenForm(page, page, Fields([("EmployeeId", $"{s.Worker:D}"), ("StartDate", Day(30)), ("EndDate", Day(60)), ("Terms", terms), .. others]), chosen, offer, NewId(),
            Reads(MovementsDb, $"SELECT \"{field}\"::text FROM \"LoanAssignmentRequests\" WHERE \"Terms\"='{terms}'"))
        {
            Shown = async () => ($"ui/hr-movements/LoanAssignmentRequests/Details/{await Request()}", $"data-hr-org-unit-id=\"{chosen}\""),
            PutBack = async () => { var id = await Request(); await s.MakeAsync(Movements, "loan-cancel", $"ui/hr-movements/LoanAssignmentRequests/Details/{id}", $"ui/hr-movements/LoanAssignmentRequests/Cancel/{id}", ("reason", Ac)); },
        };
    }

    private static async Task<(Guid Id, string Name)> CourseAsync(Stage s)
    {
        var code = $"AC85-{Guid.NewGuid().ToString("N")[..10].ToUpperInvariant()}";
        var title = $"دورة قبول {code}";
        await s.MakeAsync(Training, "course", "ui/hr-training/TrainingCourses/Create", "ui/hr-training/TrainingCourses/Create", ("Code", code), ("TitleAr", title), ("DurationDays", "1"));
        return (await Id(TrainingDb, $"SELECT \"Id\" FROM \"TrainingCourses\" WHERE \"Code\"='{code}';", "the course"), title);
    }

    private static async Task<Guid> CaseAsync(Stage s)
    {
        var subject = $"AC85 قضية {s.Tag}-{Guid.NewGuid():N}";
        await s.MakeAsync(ComplianceUser, "case", "ui/compliance/LegalCases/Create", "ui/compliance/LegalCases/Create", ("CaseNumber", "تلقائي"), ("Subject", subject));
        return await Id(ComplianceDb, $"SELECT \"Id\" FROM \"LegalCases\" WHERE \"Subject\"='{subject}';", "the legal case");
    }

    private static async Task<Guid> ComplaintAsync(Stage s)
    {
        var made = await s.MakeAsync(ComplianceUser, "complaint", "ui/compliance/Complaints/Create", "ui/compliance/Complaints/Create",
            ("FiledBy", Ac), ("Subject", $"AC85 {s.Tag}"), ("FiledAt", $"{Day(0)}T08:00"), ("IsAnonymous", "false"));
        return IdOf(made);
    }

    private static async Task<Guid> TicketAsync(Stage s) =>
        IdOf(await s.MakeAsync(It, "ticket", "ui/it-infra/SupportTickets/Create", "ui/it-infra/SupportTickets/Create", ("IssueSummary", $"AC85 {s.Tag}")));

    private static Guid IdOf(ScreenPage made)
    {
        var id = Regex.Match(made.Location ?? "", @"/Details/([0-9a-fA-F-]{36})");
        Assert.True(id.Success, $"Not redirected to the new record: {made.Location}");
        return Guid.Parse(id.Groups[1].Value);
    }

    /// <summary>An order of its own, approved and fulfilled, and its receipt: the receiver starts as the person who received it.</summary>
    private static async Task<(Guid Id, Guid Order, string Items)> ReceiptAsync(Stage s, string persona, string? orgUnit)
    {
        const string orders = "ui/admin-logistics/SupplyOrders";
        var items = $"AC85 توريد {s.Tag}-{Guid.NewGuid():N}";
        await s.MakeAsync(persona, "order", $"{orders}/Create", $"{orders}/Create", [("Items", items), ("OrderedAt", $"{Day(0)}T07:00"), .. orgUnit is null ? Array.Empty<(string, string)>() : [("OrgUnitId", orgUnit)]]);
        var order = await Id(LogisticsDb, $"SELECT \"Id\" FROM \"SupplyOrders\" WHERE \"Items\"='{items}';", "the order");
        await s.MakeAsync(LogisticsChecker, "order-approve", $"{orders}/Details/{order:D}", $"{orders}/Approve/{order:D}");
        await s.MakeAsync(persona, "order-fulfil", $"{orders}/Details/{order:D}", $"{orders}/Fulfill/{order:D}");
        var made = await s.MakeAsync(persona, "receipt", $"ui/admin-logistics/ReceiptRecords/CreateFromOrder?supplyOrderId={order:D}", "ui/admin-logistics/ReceiptRecords/CreateFromOrder",
            ("SupplyOrderId", $"{order:D}"), ("ReceivedAt", $"{Day(0)}T08:00"));
        return (IdOf(made), order, items);
    }

    /// <summary>A device given back by its own form: nobody holds it, and it is in the store.</summary>
    private static async Task ReturnDeviceAsync(Stage s, string device, string serial) =>
        await s.MakeAsync(It, "device-return", $"ui/it-infra/UserDevices/Edit/{device}", $"ui/it-infra/UserDevices/Edit/{device}",
            ("AssignedTo", ""), ("DeviceType", "0"), ("SerialNumber", serial), ("Status", ReturnedDevice));

    private static async Task DeleteQualificationAsync(Stage s, string title)
    {
        var id = await Id(CoreDb, $"SELECT \"Id\" FROM \"Qualifications\" WHERE \"Title\"='{title}';", "the qualification");
        await s.MakeAsync(Central, "qualification-delete", $"ui/hr-core/Qualifications?employeeId={s.Worker:D}", $"ui/hr-core/Qualifications/Delete/{id:D}");
    }

    /// <summary>A person with an active pay profile and no request waiting: two open requests for one person are refused (PLAN-53).</summary>
    private static Task<Guid> WithoutOpenPayRequestAsync(Stage s) =>
        Id(PayrollDb,
            $"SELECT p.\"EmployeeId\" FROM \"EmployeePayProfiles\" p WHERE p.\"TenantId\"='{TenantA}' AND p.\"IsActive\" " +
            $"AND NOT EXISTS (SELECT 1 FROM \"PayProfileChangeRequests\" r WHERE r.\"EmployeeId\"=p.\"EmployeeId\") ORDER BY (p.\"EmployeeId\"='{s.Worker:D}') DESC, p.\"EmployeeId\" LIMIT 1;",
            "a person with a pay profile and no request");

    /// <summary>The form of a page as it renders it (the form that holds <paramref name="holds"/>): every named control and its value.</summary>
    private static async Task<Dictionary<string, string>> RenderedFieldsAsync(Stage s, string persona, string page, string holds)
    {
        var html = (await (await s.As(persona)).GetAsync("form", page)).Html;
        var form = Regex.Matches(html, @"<form\b[^>]*>.*?</form>", RegexOptions.Singleline | RegexOptions.IgnoreCase).Select(m => m.Value)
            .FirstOrDefault(f => f.Contains($"name=\"{holds}\"", StringComparison.Ordinal));
        Assert.True(form is not null, $"{page} has no form with {holds}.");
        var fields = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (Match input in Regex.Matches(form!, @"<input\b[^>]*>", RegexOptions.IgnoreCase))
        {
            var name = Attribute(input.Value, "name");
            var type = Attribute(input.Value, "type");
            if (name.Length == 0 || name == "__RequestVerificationToken")
                continue;
            if (type is "checkbox" or "radio" && !Regex.IsMatch(input.Value, @"\bchecked\b"))
                continue;
            if (type == "checkbox" && name == "NonWorkingDays")
                fields[$"NonWorkingDays[{fields.Keys.Count(k => k.StartsWith("NonWorkingDays[", StringComparison.Ordinal))}]"] = Attribute(input.Value, "value");
            else if (!fields.ContainsKey(name) || type == "checkbox")
                fields[name] = Attribute(input.Value, "value");
        }

        foreach (Match select in Regex.Matches(form!, @"<select\b([^>]*)>(.*?)</select>", RegexOptions.Singleline | RegexOptions.IgnoreCase))
        {
            var name = Attribute(select.Groups[1].Value, "name");
            var options = Regex.Matches(select.Groups[2].Value, @"<option\b[^>]*>", RegexOptions.IgnoreCase).Select(o => o.Value).ToList();
            var chosen = options.FirstOrDefault(o => Regex.IsMatch(o, @"\bselected\b")) ?? options.FirstOrDefault();
            if (name.Length > 0 && chosen is not null)
                fields[name] = Attribute(chosen, "value");
        }

        return fields;
    }

    private static string Attribute(string tag, string name) => Regex.Match(tag, $@"\b{name}=""([^""]*)""", RegexOptions.IgnoreCase).Groups[1].Value;
}
