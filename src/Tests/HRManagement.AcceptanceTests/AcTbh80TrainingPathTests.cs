using System.Globalization;
using System.Net;
using System.Text.RegularExpressions;
using HRManagement.MessageContracts.Events;
using HRManagement.ServiceDefaults;
using HRManagement.ServiceDefaults.Messaging;

namespace HRManagement.AcceptanceTests;

/// <summary>
/// AC-TBH-80 (PLAN-80, G-TBH-04, G-TBH-05, G-TBH-07) on the production-like stack, the applications on their roles under forced RLS: an
/// approved nominee completes; the approver is another person in another role and no one decides what he made; a mission is approved in two
/// steps by an administrative decision and Payroll pays nothing for it while the allowance is off; a certificate only for who passed, under a
/// random code a stranger verifies on a public page that shows no id; a revocation with its reason; nothing is erased. Every scenario hires its
/// own employees by HR.Core's form, creates its own courses, plans and missions with codes of its own, posts every step through the form its
/// page renders, builds every date from today and relies on no other. Its own evidence records ids, statuses, counts and booleans — never a
/// certificate's code or a person's name; the public page's address is recorded without its code. (The hire helper's http capture holds the
/// made-up names of the employees it hires, as for every class that hires.)
/// </summary>
[Trait("Plan", "80")]
[Trait("Wave", "2A")]
[RequiredAcceptance]
public class AcTbh80TrainingPathTests
{
    private const string Ac = "AC-TBH-80";
    private const string Organiser = "a-training";
    private const string Approver = "a-training-approver";
    private const string Admin = "a-directory-checker";
    private const string PayrollReader = "payroll-processor";
    private const string Training = "hr_training_db";
    private const string Core = "hr_core_db";
    private const string Payroll = "payroll_db";
    private const string Directory = "auth_directory_db";
    private static readonly TimeSpan Window = TimeSpan.FromSeconds(240);

    // HR.Training's fixed lines (TrainingSeparationOfDuties, TrainingEnrollmentRules, MissionRules, the public page), as the pages show them.
    private const string NominationSameActor = "لا يبتّ في الترشيح من قدّمه";
    private const string PlanSameActor = "لا يعتمد الخطة من أعدّها";
    private const string MissionSameActor = "لا يعتمد الإيفاد من أنشأه أو راجعه";
    private const string OpenEnrollmentExists = "للموظف تسجيل مفتوح في هذه الدورة";
    private const string DecisionRequired = "رقم القرار الإداري وتاريخه مطلوبان لاعتماد الإيفاد";
    private const string ValidText = "شهادة صحيحة";
    private const string RevokedText = "شهادة ملغاة";
    private const string NotFoundText = "لا توجد شهادة بهذا الرمز";
    private const string AllowanceOff = "بدل الإيفاد معطَّل على هذا الخادم حتى يثبت سنده القانوني";

    // HR.Training's stored numbers (EnrollmentStatus, MissionStatus, ApprovalStatus, CertificateStatus).
    private const int Enrolled = 0;
    private const int Completed = 2;
    private const int Failed = 4;
    private const int MissionReviewed = 4;
    private const int MissionApproved = 1;
    private const int Pending = 0;

    private static Task<Sep60Scenario> StartAsync(string key, string scenario, params string[] personas) =>
        Sep60Scenario.StartForAsync(Ac, [], key, scenario, personas);

    private static string Tag(string key) => $"{key}-{Guid.NewGuid():N}"[..14];

    private static string Upper(string tag) => tag.ToUpperInvariant().Replace("-", "", StringComparison.Ordinal);

    private static DateOnly Today() => DisciplineJourney.Today();

    private static string Iso(DateOnly day) => DisciplineJourney.Iso(day);

    private static Task<string> Db(string sql) => CustodyJourney.ScalarAsync(Training, sql);

    private static Task<long> Count(string sql) => CustodyJourney.CountAsync(Training, sql);

    private static async Task<string> PostAsync(string persona, string page, string action, IReadOnlyDictionary<string, string>? fields = null)
    {
        using var http = await AcS2s42TrustBoundaryTests.UiClientAsync(persona);
        return await CustodyJourney.PostFormAsync(http, page, action, fields);
    }

    /// <summary>A post with the antiforgery token of the module's dashboard, for a negative whose form the page does not render.</summary>
    private static Task<HttpStatusCode> PostDirectAsync(string persona, string url, IReadOnlyDictionary<string, string>? fields = null) =>
        MedicalCommitteeJourney.PostDirectAsync(persona, url, fields, tokenPage: "ui/hr-training/Dashboard");

    private static async Task<(HttpStatusCode Status, string Html)> OpenAsync(string persona, string path)
    {
        using var http = await AcS2s42TrustBoundaryTests.UiClientAsync(persona);
        return await CustodyJourney.OpenAsync(http, path);
    }

    private static string Alerts(string html) => AcS2s42TrustBoundaryTests.Alerts(html);

    private static async Task<Guid> IdAsync(string sql, string what)
    {
        var id = await Db(sql);
        Assert.True(Guid.TryParse(id, out var found), $"{what} was not recorded.");
        return found;
    }

    /// <summary>The user id (the token's subject) the directory holds for a persona.</summary>
    private static async Task<Guid> UserIdAsync(string persona)
    {
        var name = AcceptanceHarness.RequirePersona(persona).Username;
        var id = await CustodyJourney.ScalarAsync(Directory,
            $"SELECT coalesce((SELECT \"KeycloakUserId\" FROM \"AuthUsers\" WHERE lower(\"Username\")=lower('{name}') LIMIT 1), 'none');");
        Assert.True(Guid.TryParse(id, out var user), $"The directory holds no user id for {persona}.");
        return user;
    }

    // ------------------------------------------------------------------------------------------------------------------ the pages' steps

    /// <summary>The organiser creates a course with a code of the class's own; answers its id.</summary>
    private static async Task<Guid> CourseAsync(string tag, string title, int? passMark = null, string persona = Organiser)
    {
        var code = $"AC80-{Upper(tag)}";
        var fields = new Dictionary<string, string> { ["Code"] = code, ["TitleAr"] = title, ["DurationDays"] = "2" };
        if (passMark is int mark)
            fields["PassMark"] = mark.ToString(CultureInfo.InvariantCulture);
        var page = await PostAsync(persona, "ui/hr-training/TrainingCourses/Create", "Create", fields);
        return await IdAsync($"SELECT coalesce((SELECT \"Id\"::text FROM \"TrainingCourses\" WHERE \"Code\"='{code}'), 'none');",
            $"The course {code} ({Alerts(page)})");
    }

    /// <summary>A nomination of the employee in the course by <paramref name="persona"/>; answers the newest one.</summary>
    private static async Task<Guid> NominateAsync(Guid employee, Guid course, string persona = Organiser)
    {
        var page = await PostAsync(persona, "ui/hr-training/TrainingNominations/Create", "Create", new Dictionary<string, string>
        {
            ["EmployeeId"] = employee.ToString("D"),
            ["CourseId"] = course.ToString("D")
        });
        return await IdAsync(
            $"SELECT coalesce((SELECT \"Id\"::text FROM \"TrainingNominations\" WHERE \"EmployeeId\"='{employee:D}' AND \"CourseId\"='{course:D}' " +
            "ORDER BY \"NominatedAt\" DESC LIMIT 1), 'none');", $"The nomination ({Alerts(page)})");
    }

    private static string NominationPage(Guid nomination) => $"ui/hr-training/TrainingNominations/Details/{nomination:D}";

    private static Task<string> ApproveNominationAsync(Guid nomination, string persona = Approver) =>
        PostAsync(persona, NominationPage(nomination), "Approve");

    private static Task<long> NominationStatusAsync(Guid nomination) =>
        Count($"SELECT \"Status\" FROM \"TrainingNominations\" WHERE \"Id\"='{nomination:D}';");

    private static Task<long> OpenEnrollmentsAsync(Guid employee, Guid course) =>
        Count($"SELECT count(*) FROM \"TrainingEnrollments\" WHERE \"EmployeeId\"='{employee:D}' AND \"CourseId\"='{course:D}' AND \"Status\" IN (0, 1);");

    private static Task<Guid> OpenEnrollmentAsync(Guid employee, Guid course) =>
        IdAsync($"SELECT coalesce((SELECT \"Id\"::text FROM \"TrainingEnrollments\" WHERE \"EmployeeId\"='{employee:D}' AND \"CourseId\"='{course:D}' " +
                "AND \"Status\" IN (0, 1) ORDER BY \"EnrolledAt\" DESC LIMIT 1), 'none');", "The open enrollment");

    /// <summary>The first step's evidence and whether it is marked: «evidence|true».</summary>
    private static Task<string> FirstStepAsync(Guid enrollment) =>
        Db($"SELECT coalesce((SELECT coalesce(\"EvidenceRef\", '-') || '|' || \"IsCompleted\"::text FROM \"TrainingChecklists\" " +
           $"WHERE \"EnrollmentId\"='{enrollment:D}' AND \"Step\" = 0), 'none');");

    private static Task<long> EnrollmentStatusAsync(Guid enrollment) =>
        Count($"SELECT \"Status\" FROM \"TrainingEnrollments\" WHERE \"Id\"='{enrollment:D}';");

    /// <summary>The organiser completes the enrollment with a score on the form the completion page renders.</summary>
    private static Task<string> CompleteAsync(Guid enrollment, int score) =>
        PostAsync(Organiser, $"ui/hr-training/TrainingEnrollments/Complete/{enrollment:D}", "Complete", new Dictionary<string, string>
        {
            ["Score"] = score.ToString(CultureInfo.InvariantCulture),
            ["EvaluationNotes"] = "تقييم اختبار القبول"
        });

    /// <summary>Nominated by the organiser, approved by the approver, completed with the score: answers the enrollment.</summary>
    private static async Task<Guid> TakeCourseAsync(Guid employee, Guid course, int score)
    {
        var nomination = await NominateAsync(employee, course);
        var approved = await ApproveNominationAsync(nomination);
        Assert.True(await OpenEnrollmentsAsync(employee, course) == 1, $"The approval enrolled nobody: {Alerts(approved)}");
        var enrollment = await OpenEnrollmentAsync(employee, course);
        var completed = await CompleteAsync(enrollment, score);
        Assert.True(await EnrollmentStatusAsync(enrollment) is Completed or Failed, $"The completion was refused: {Alerts(completed)}");
        return enrollment;
    }

    /// <summary>The register's certificate of a classroom enrollment: its id and its code (the code is never recorded).</summary>
    private static async Task<(Guid Id, string Code)?> CertificateAsync(Guid enrollment)
    {
        var row = await Db($"SELECT coalesce((SELECT \"Id\"::text || '|' || \"Code\" FROM \"TrainingCertificates\" WHERE \"Kind\" = 0 " +
                           $"AND \"EnrollmentId\"='{enrollment:D}'), 'none');");
        if (row == "none")
            return null;
        var parts = row.Split('|');
        return (Guid.Parse(parts[0]), parts[1]);
    }

    private static Task<long> QualificationsAsync(Guid employee, Guid course) =>
        CustodyJourney.CountAsync(Core, $"SELECT count(*) FROM \"Qualifications\" WHERE \"EmployeeId\"='{employee:D}' AND \"QualificationCode\"='{course:D}';");

    private static string Grouped(string code) => string.Join('-', Enumerable.Range(0, 4).Select(i => code.Substring(i * 4, 4)));

    private sealed record PublicAnswer(int Status, string Body, string? CacheControl, string? Robots, string? ContentType);

    /// <summary>The public page asked with no session at all.</summary>
    private static async Task<PublicAnswer> PublicAsync(string typed)
    {
        using var http = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false })
        {
            BaseAddress = new Uri(HRManagement.E2E.E2eEnv.BaseUrl.TrimEnd('/') + "/"),
            Timeout = TimeSpan.FromMinutes(2)
        };
        using var response = await http.GetAsync($"verify/training/{Uri.EscapeDataString(typed)}");
        // Razor encodes Arabic as character references: compare the decoded text.
        var body = WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());
        return new PublicAnswer((int)response.StatusCode, body, response.Headers.CacheControl?.ToString(),
            response.Headers.TryGetValues("X-Robots-Tag", out var robots) ? string.Join(",", robots) : null,
            response.Content.Headers.ContentType?.MediaType);
    }

    /// <summary>The employee's full name in HR.Core — read to prove it is absent from the public page, never recorded.</summary>
    private static Task<string> FullNameAsync(Guid employee) =>
        CustodyJourney.ScalarAsync(Core, $"SELECT coalesce((SELECT \"FullName\" FROM \"Employees\" WHERE \"Id\"='{employee:D}'), 'none');");

    // ------------------------------------------------------------------------------------------------------------------------------ a

    [SkippableFact]
    public async Task Ac80a_The_governed_path_an_approved_nominee_completes_and_a_stranger_verifies_his_certificate()
    {
        var s = await StartAsync("80a", "The governed path: the organiser nominates, the approver approves, the enrollment's first step names the nomination, a pass gives a certificate HR.Core turns into a qualification and a stranger verifies; the organiser cannot approve, the administrator cannot approve his own nomination, a second open enrollment is refused, the direct enrollment is the approver's with a reason",
            Organiser, Approver, Admin, DisciplineJourney.Central);
        var tag = Tag("80a");
        var first = await DisciplineJourney.HireAsync(s.Recorder, $"{tag}-1");
        var second = await DisciplineJourney.HireAsync(s.Recorder, $"{tag}-2");
        var course = await CourseAsync(tag, $"إدارة الأداء — {tag}");
        var nomination = await NominateAsync(first, course);
        s.Before(new { first, second, course, nomination, nominationStatus = await NominationStatusAsync(nomination) });

        // The organiser's post of the approval: 403, nothing changed.
        var organiserApproval = (int)await PostDirectAsync(Organiser, $"ui/hr-training/TrainingNominations/Approve/{nomination:D}");
        var pendingAfterOrganiser = await NominationStatusAsync(nomination);
        Assert.Equal(((int)HttpStatusCode.Forbidden, (long)Pending), (organiserApproval, pendingAfterOrganiser));

        // The approver approves: one enrollment, its first step marked with the nomination as its evidence.
        var approvedPage = await ApproveNominationAsync(nomination);
        var enrollments = await OpenEnrollmentsAsync(first, course);
        Assert.True(enrollments == 1, $"The approval made {enrollments} enrollments: {Alerts(approvedPage)}");
        var enrollment = await OpenEnrollmentAsync(first, course);
        var firstStep = await FirstStepAsync(enrollment);
        Assert.Equal($"nomination:{nomination:D}|true", firstStep);

        // A second nomination of the same employee in the course, approved while his enrollment is open: refused, still pending, one enrollment.
        var again = await NominateAsync(first, course);
        var againPage = await ApproveNominationAsync(again);
        var againStatus = await NominationStatusAsync(again);
        var enrollmentsAfterAgain = await OpenEnrollmentsAsync(first, course);
        Assert.True(againPage.Contains(OpenEnrollmentExists, StringComparison.Ordinal), $"No refusal of a second open enrollment: {Alerts(againPage)}");
        Assert.Equal(((long)Pending, 1L), (againStatus, enrollmentsAfterAgain));

        // The organiser completes it with a passing score: Completed, one certificate, HR.Core's qualification within the window.
        var completedPage = await CompleteAsync(enrollment, 88);
        var status = await EnrollmentStatusAsync(enrollment);
        var certificate = await CertificateAsync(enrollment);
        Assert.True(status == Completed && certificate is not null, $"No pass and certificate: {status} — {Alerts(completedPage)}");
        var qualifications = await CustodyJourney.PollAsync(() => QualificationsAsync(first, course), 1, Window);
        Assert.Equal(1L, qualifications);

        // The public page of its code, with no session: valid, the course's title and the mask — neither the full name nor an id.
        var answer = await PublicAsync(Grouped(certificate!.Value.Code).ToLowerInvariant());
        var fullName = await FullNameAsync(first);
        var publicPage = new
        {
            answer.Status,
            valid = answer.Body.Contains(ValidText, StringComparison.Ordinal),
            title = answer.Body.Contains($"إدارة الأداء — {tag}", StringComparison.Ordinal),
            masked = answer.Body.Contains("***", StringComparison.Ordinal),
            fullName = fullName != "none" && answer.Body.Contains(fullName, StringComparison.Ordinal),
            employeeId = answer.Body.Contains(first.ToString("D"), StringComparison.OrdinalIgnoreCase),
            certificateId = answer.Body.Contains(certificate.Value.Id.ToString("D"), StringComparison.OrdinalIgnoreCase),
            noStore = answer.CacheControl?.Contains("no-store", StringComparison.OrdinalIgnoreCase) == true,
            noIndex = answer.Robots?.Contains("noindex", StringComparison.OrdinalIgnoreCase) == true,
        };
        s.Recorder.CaptureHttp("public-valid", "GET", "/verify/training/<code>", answer.Status);
        Assert.Equal((200, true, true, true, false, false, false, true, true),
            (publicPage.Status, publicPage.valid, publicPage.title, publicPage.masked, publicPage.fullName, publicPage.employeeId,
             publicPage.certificateId, publicPage.noStore, publicPage.noIndex));

        // The administrator (both policies) nominates the second employee and approves his own nomination: refused, still pending.
        var own = await NominateAsync(second, course, Admin);
        var ownPage = await ApproveNominationAsync(own, Admin);
        var ownStatus = await NominationStatusAsync(own);
        Assert.True(ownPage.Contains(NominationSameActor, StringComparison.Ordinal), $"No same-person refusal: {Alerts(ownPage)}");
        Assert.Equal((long)Pending, ownStatus);

        // The direct enrollment: the organiser's post → 403; the approver's with no reason → refused; with a reason → enrolled.
        var directFields = new Dictionary<string, string> { ["EmployeeId"] = second.ToString("D"), ["CourseId"] = course.ToString("D") };
        var organiserDirect = (int)await PostDirectAsync(Organiser, "ui/hr-training/TrainingEnrollments/Create",
            new Dictionary<string, string>(directFields) { ["Reason"] = "طلب المنظم" });
        await PostAsync(Approver, "ui/hr-training/TrainingEnrollments/Create", "Create", directFields);
        var afterNoReason = await OpenEnrollmentsAsync(second, course);
        await PostAsync(Approver, "ui/hr-training/TrainingEnrollments/Create", "Create",
            new Dictionary<string, string>(directFields) { ["Reason"] = $"حاجة العمل العاجلة — {tag}" });
        var afterReason = await OpenEnrollmentsAsync(second, course);
        var direct = await OpenEnrollmentAsync(second, course);
        var directBasis = await Db($"SELECT coalesce(\"Basis\"::text, 'none') || '|' || (\"DirectReason\" IS NOT NULL)::text FROM \"TrainingEnrollments\" WHERE \"Id\"='{direct:D}';");
        var directStep = await FirstStepAsync(direct);
        Assert.Equal(((int)HttpStatusCode.Forbidden, 0L, 1L, "1|true"), (organiserDirect, afterNoReason, afterReason, directBasis));
        Assert.StartsWith("direct:", directStep, StringComparison.Ordinal);

        s.Checks(new
        {
            first,
            second,
            course,
            nomination,
            organiserApproval,
            pendingAfterOrganiser,
            enrollment,
            enrollments,
            firstStep,
            secondNomination = new { again, status = againStatus, openEnrollments = enrollmentsAfterAgain },
            completion = new { status, certificate = certificate.Value.Id, qualifications },
            publicPage,
            publicPath = "/verify/training/<code>",
            adminOwnNomination = new { own, status = ownStatus },
            directEnrollment = new { organiser = organiserDirect, noReason = afterNoReason, withReason = afterReason, direct, basis = directBasis, step = directStep.Split(':')[0] }
        });
        s.Steps("""
            1. central-a hires two employees (HR.Core's form); acc-a-training creates a course and nominates the first.
            2. acc-a-training posts the nomination's approval → 403, still pending. acc-a-training-approver approves it on its page → one
               enrollment, its first checklist step marked with the nomination as its evidence.
            3. acc-a-training nominates the same employee again; the approver's approval → «للموظف تسجيل مفتوح في هذه الدورة», still pending, one
               enrollment.
            4. acc-a-training completes the enrollment with 88 → Completed and one certificate; within 240 s HR.Core holds the qualification.
            5. The public page of the certificate's code (typed in lower case with hyphens), asked with no session → 200, «شهادة صحيحة», the
               course's title, a masked name — neither the employee's full name nor his id nor the certificate's id; no-store, noindex.
            6. acc-a-directory-checker (hr-admin, both policies) nominates the second employee and approves his own nomination → «لا يبتّ في
               الترشيح من قدّمه», still pending.
            7. The direct enrollment of the second employee: acc-a-training's post → 403; the approver's with no reason → no enrollment; with a
               reason → enrolled, its basis direct, its first step the approver's.
            """);
        s.Recorder.WriteResult("Pass");
    }

    // ------------------------------------------------------------------------------------------------------------------------------ b

    [SkippableFact]
    public async Task Ac80b_A_plan_is_approved_by_another_person_whose_own_id_it_keeps()
    {
        var s = await StartAsync("80b", "The plan: the organiser creates a plan and the approver approves it — its ApprovedBy is the approver's own id as the directory holds it; the administrator's own plan is refused to him",
            Organiser, Approver, Admin);
        var tag = Tag("80b");
        var year = Today().Year + 1;

        // PLAN-85 (P-7): a plan names courses of the list, not a typed text; each plan here has a course of its own, which finds it.
        async Task<Guid> PlanAsync(string persona, string courseTag)
        {
            var course = await CourseAsync(courseTag, $"دورة الخطة {courseTag}");
            var page = await PostAsync(persona, "ui/hr-training/TrainingPlans/Create", "Create", new Dictionary<string, string>
            {
                ["Year"] = year.ToString(CultureInfo.InvariantCulture),
                ["PlannedCourseIds"] = course.ToString("D")
            });
            return await IdAsync($"SELECT coalesce((SELECT \"Id\"::text FROM \"TrainingPlans\" WHERE \"PlannedCourses\"::text LIKE '%{course:D}%'), 'none');",
                $"The plan of {courseTag} ({Alerts(page)})");
        }

        var plan = await PlanAsync(Organiser, tag);
        var approverId = await UserIdAsync(Approver);
        var organiserId = await UserIdAsync(Organiser);
        var makers = await Db($"SELECT (\"CreatedBy\"='{organiserId:D}')::text || '|' || (\"EditedBy\"='{organiserId:D}')::text FROM \"TrainingPlans\" WHERE \"Id\"='{plan:D}';");
        s.Before(new { plan, year, makers });
        Assert.Equal("true|true", makers);

        var approvedPage = await PostAsync(Approver, $"ui/hr-training/TrainingPlans/Details/{plan:D}", "Approve");
        var approvedBy = await Db($"SELECT coalesce((SELECT \"ApprovedBy\"::text FROM \"TrainingPlans\" WHERE \"Id\"='{plan:D}' AND \"ApprovedAt\" IS NOT NULL), 'none');");
        Assert.True(approvedBy == approverId.ToString("D"), $"The plan's ApprovedBy is {approvedBy}: {Alerts(approvedPage)}");

        // The administrator creates a plan and approves it himself: refused, not approved.
        var ownPlan = await PlanAsync(Admin, $"{tag}-adm");
        var ownPage = await PostAsync(Admin, $"ui/hr-training/TrainingPlans/Details/{ownPlan:D}", "Approve");
        var ownApproved = await Count($"SELECT count(*) FROM \"TrainingPlans\" WHERE \"Id\"='{ownPlan:D}' AND \"ApprovedAt\" IS NOT NULL;");
        Assert.True(ownPage.Contains(PlanSameActor, StringComparison.Ordinal), $"No same-person refusal: {Alerts(ownPage)}");
        Assert.Equal(0L, ownApproved);

        s.Checks(new
        {
            plan,
            approvedBy,
            directoryApproverId = approverId,
            approvedByIsTheApprover = approvedBy == approverId.ToString("D"),
            adminOwnPlan = new { ownPlan, approved = ownApproved, refused = ownPage.Contains(PlanSameActor, StringComparison.Ordinal) }
        });
        s.Steps("""
            1. acc-a-training creates a plan for next year (its course is the class's own); its creator and last editor are his user id.
            2. acc-a-training-approver approves it on its page → its ApprovedBy, read from hr_training_db, is the id auth_directory_db holds for him.
            3. acc-a-directory-checker creates a plan and approves it himself → «لا يعتمد الخطة من أعدّها», not approved.
            """);
        s.Recorder.WriteResult("Pass");
    }

    // ------------------------------------------------------------------------------------------------------------------------------ c

    [SkippableFact]
    public async Task Ac80c_A_mission_is_approved_in_two_steps_by_a_decision_and_Payroll_pays_nothing_while_the_allowance_is_off()
    {
        var s = await StartAsync("80c", "The mission: the organiser creates and reviews it; the organiser cannot approve, a decision number is required, the administrator's own mission is refused to him; the approver approves with a decision and Payroll records the message's receipt and pays nothing",
            Organiser, Approver, Admin, PayrollReader, DisciplineJourney.Central);
        var tag = Tag("80c");
        var employee = await DisciplineJourney.HireAsync(s.Recorder, tag);

        async Task<Guid> MissionAsync(string persona, string destination)
        {
            var page = await PostAsync(persona, "ui/hr-training/MissionFiles/Create", "Create", new Dictionary<string, string>
            {
                ["EmployeeId"] = employee.ToString("D"),
                ["Destination"] = destination,
                ["StartDate"] = Iso(Today().AddDays(20)),
                ["EndDate"] = Iso(Today().AddDays(30)),
                ["Purpose"] = "مؤتمر مهني لاختبار القبول"
            });
            var id = await IdAsync($"SELECT coalesce((SELECT \"Id\"::text FROM \"MissionFiles\" WHERE \"Destination\"='{destination}'), 'none');",
                $"The mission to {destination} ({Alerts(page)})");
            await PostAsync(persona, $"ui/hr-training/MissionFiles/Details/{id:D}", "Review");
            return id;
        }

        Task<long> StatusOf(Guid mission) => Count($"SELECT \"Status\" FROM \"MissionFiles\" WHERE \"Id\"='{mission:D}';");

        var mission = await MissionAsync(Organiser, $"جنيف {tag}");
        var reviewed = await StatusOf(mission);
        var adjustmentsBefore = await CustodyJourney.CountAsync(Payroll, $"SELECT count(*) FROM \"PayrollAdjustments\" WHERE \"EmployeeId\"='{employee:D}';");
        s.Before(new { employee, mission, status = reviewed, adjustmentsBefore });
        Assert.Equal((long)MissionReviewed, reviewed);

        var decision = new Dictionary<string, string> { ["DecisionNumber"] = $"{Upper(tag)[..6]}/ق", ["DecisionDate"] = Iso(Today()) };
        var organiserApproval = (int)await PostDirectAsync(Organiser, $"ui/hr-training/MissionFiles/Approve/{mission:D}", decision);
        var noNumberPage = await PostAsync(Approver, $"ui/hr-training/MissionFiles/Details/{mission:D}", "Approve",
            new Dictionary<string, string> { ["DecisionNumber"] = "", ["DecisionDate"] = Iso(Today()) });
        var afterNoNumber = await StatusOf(mission);
        Assert.Equal(((int)HttpStatusCode.Forbidden, (long)MissionReviewed), (organiserApproval, afterNoNumber));
        Assert.True(noNumberPage.Contains(DecisionRequired, StringComparison.Ordinal), $"No refusal without a decision: {Alerts(noNumberPage)}");

        // The administrator creates and reviews a mission, then approves it himself: refused.
        var own = await MissionAsync(Admin, $"فيينا {tag}");
        var ownPage = await PostAsync(Admin, $"ui/hr-training/MissionFiles/Details/{own:D}", "Approve", decision);
        var ownStatus = await StatusOf(own);
        Assert.True(ownPage.Contains(MissionSameActor, StringComparison.Ordinal), $"No same-person refusal: {Alerts(ownPage)}");
        Assert.Equal((long)MissionReviewed, ownStatus);

        // The approver approves with the decision's number and day: Approved, and Payroll records the one message's receipt, paying nothing.
        var approvedPage = await PostAsync(Approver, $"ui/hr-training/MissionFiles/Details/{mission:D}", "Approve", decision);
        var approved = await StatusOf(mission);
        Assert.True(approved == MissionApproved, $"The approval was refused: {Alerts(approvedPage)}");
        var messageId = DeterministicMessageId.For<IMissionApproved>(mission);
        var receipts = await CustodyJourney.PollAsync(() => CustodyJourney.CountAsync(Payroll,
            $"SELECT count(*) FROM \"IntegrationMessageReceipts\" WHERE \"MessageId\"='{messageId:D}' AND \"ConsumerType\"='MissionApprovedConsumer';"), 1, Window);
        var adjustmentsAfter = await CustodyJourney.CountAsync(Payroll, $"SELECT count(*) FROM \"PayrollAdjustments\" WHERE \"EmployeeId\"='{employee:D}';");
        Assert.Equal((1L, 0L, 0L), (receipts, adjustmentsBefore, adjustmentsAfter));

        // Payroll's configuration page says the allowance is off.
        var configuration = await CustodyJourney.ScalarAsync(Payroll,
            $"SELECT coalesce((SELECT \"Id\"::text FROM \"PayrollConfigurations\" WHERE \"TenantId\"='{AcceptanceSeedIds.AgencyAId:D}' AND \"IsActive\" " +
            "ORDER BY \"EffectiveFrom\" DESC LIMIT 1), 'none');");
        Assert.True(Guid.TryParse(configuration, out var configurationId), "Agency A has no active payroll configuration.");
        var (configurationStatus, configurationHtml) = await OpenAsync(PayrollReader, $"ui/payroll/PayrollConfigurations/Details/{configurationId:D}");
        var allowanceOff = configurationHtml.Contains(AllowanceOff, StringComparison.Ordinal);
        Assert.Equal(((int)HttpStatusCode.OK, true), ((int)configurationStatus, allowanceOff));

        s.Checks(new
        {
            employee,
            mission,
            reviewed,
            organiserApproval,
            withoutDecision = afterNoNumber,
            adminOwnMission = new { own, status = ownStatus },
            approved,
            payroll = new { messageId, receipts, adjustmentsBefore, adjustmentsAfter },
            configurationPage = new { status = (int)configurationStatus, allowanceOff }
        });
        s.Steps("""
            1. central-a hires an employee; acc-a-training creates a mission for him and reviews it → Reviewed (4).
            2. acc-a-training's post of the approval → 403; acc-a-training-approver's approval with no decision number → «رقم القرار الإداري
               وتاريخه مطلوبان لاعتماد الإيفاد», still Reviewed.
            3. acc-a-directory-checker creates and reviews another mission and approves it himself → «لا يعتمد الإيفاد من أنشأه أو راجعه».
            4. acc-a-training-approver approves the first with a decision's number and today → Approved (1); within 240 s Payroll holds the receipt
               of the mission's message under the id DeterministicMessageId gives for the mission, and no adjustment for the employee.
            5. e2e-payroll-processor opens the active configuration's page: «بدل الإيفاد معطَّل على هذا الخادم حتى يثبت سنده القانوني».
            """);
        s.Recorder.WriteResult("Pass");
    }

    // ------------------------------------------------------------------------------------------------------------------------------ d

    [SkippableFact]
    public async Task Ac80d_A_certificate_only_for_who_passed_and_the_public_page_gives_one_answer_to_anything_else()
    {
        var s = await StartAsync("80d", "The pass mark: a course with a mark of its own failed, another passed; only the passed one reaches HR.Core; a failed course is taken again; the public page answers 404 alike to an invented code, a malformed one and an old number",
            Organiser, Approver, DisciplineJourney.Central);
        var tag = Tag("80d");
        var employee = await DisciplineJourney.HireAsync(s.Recorder, tag);
        var hard = await CourseAsync($"{tag}h", $"التحليل المالي المتقدم — {tag}", passMark: 75);
        var easy = await CourseAsync($"{tag}e", $"مهارات التواصل — {tag}");
        var markShown = (await OpenAsync(Organiser, $"ui/hr-training/TrainingCourses/Details/{hard:D}")).Html.Contains("75 من 100", StringComparison.Ordinal);
        s.Before(new { employee, hard, easy, markShown });

        var failed = await TakeCourseAsync(employee, hard, 70);
        var failedStatus = await EnrollmentStatusAsync(failed);
        var failedCertificate = await CertificateAsync(failed);
        Assert.Equal(((long)Failed, false), (failedStatus, failedCertificate is not null));

        var passed = await TakeCourseAsync(employee, easy, 80);
        var passedStatus = await EnrollmentStatusAsync(passed);
        var certificate = await CertificateAsync(passed);
        Assert.True(passedStatus == Completed && certificate is not null, $"The pass gave no certificate: {passedStatus}");
        var easyQualification = await CustodyJourney.PollAsync(() => QualificationsAsync(employee, easy), 1, Window);
        var hardQualification = await QualificationsAsync(employee, hard);
        Assert.Equal((1L, 0L), (easyQualification, hardQualification));

        // A failed enrollment is not open: a new nomination in the failed course is approved and enrolls him again.
        var retake = await NominateAsync(employee, hard);
        await ApproveNominationAsync(retake);
        var reenrolled = await OpenEnrollmentsAsync(employee, hard);
        Assert.Equal(1L, reenrolled);

        // The public page, with no session: an invented code of the right shape, a malformed one, an old number of his passed course.
        var invented = string.Concat(Enumerable.Range(0, 16).Select(_ => "0123456789ABCDEFGHJKMNPQRSTVWXYZ"[Random.Shared.Next(32)]));
        var easyCode = await Db($"SELECT \"Code\" FROM \"TrainingCourses\" WHERE \"Id\"='{easy:D}';");
        var oldNumber = $"CERT-{easyCode.ToUpperInvariant()}-{Today():yyyyMMdd}-{employee.ToString("N")[..6].ToUpperInvariant()}";
        var answers = new[] { await PublicAsync(Grouped(invented)), await PublicAsync("not-a-code!"), await PublicAsync(oldNumber) };
        // Each response carries its own CSP nonce on the page's style: the one answer is everything else.
        var oneAnswer = answers.Select(a => (a.Status, Regex.Replace(a.Body, @"\snonce=""[^""]*""", ""), a.CacheControl, a.Robots, a.ContentType))
            .Distinct().Count();
        var negatives = new
        {
            statuses = answers.Select(a => a.Status).ToArray(),
            sameAnswer = oneAnswer == 1,
            text = answers.All(a => a.Body.Contains(NotFoundText, StringComparison.Ordinal)),
        };
        for (var i = 0; i < answers.Length; i++)
            s.Recorder.CaptureHttp($"public-negative-{i + 1}", "GET", "/verify/training/<typed>", answers[i].Status);
        Assert.Equal(new[] { 404, 404, 404 }, negatives.statuses);
        Assert.True(negatives.sameAnswer && negatives.text, "The public page's 404 differs between an invented code, a malformed one and an old number.");

        s.Checks(new
        {
            employee,
            hard,
            easy,
            markShown,
            failed = new { enrollment = failed, status = failedStatus, certificate = failedCertificate is not null },
            passed = new { enrollment = passed, status = passedStatus, certificate = certificate!.Value.Id },
            qualifications = new { easy = easyQualification, hard = hardQualification },
            retake = new { nomination = retake, openEnrollments = reenrolled },
            publicNegatives = negatives
        });
        s.Steps("""
            1. central-a hires an employee; acc-a-training creates a course with a pass mark of 75 (its page shows it) and one with the default.
            2. Nominated, approved by acc-a-training-approver and completed with 70 in the first → Failed (4), no certificate; with 80 in the
               second → Completed and a certificate. Once the second's qualification has reached HR.Core (240 s), the first's has not.
            3. A new nomination in the failed course is approved → enrolled again (a failed enrollment is not open).
            4. The public page, with no session: a made-up code of the right shape, a malformed one, and a number in the form used before
               PLAN-80 for his passed course → 404, the same text and headers, «لا توجد شهادة بهذا الرمز».
            """);
        s.Recorder.WriteResult("Pass");
    }

    // ------------------------------------------------------------------------------------------------------------------------------ e

    [SkippableFact]
    public async Task Ac80e_A_certificate_is_revoked_with_its_reason_and_nothing_of_training_is_erased()
    {
        var s = await StartAsync("80e", "Revocation and archive: the approver revokes a certificate with its reason and its public page says so; the organiser cannot revoke, a reason is required; an archived course keeps its certificate valid and takes no nomination; the four old delete addresses are gone and each row is still there",
            Organiser, Approver, DisciplineJourney.Central);
        var tag = Tag("80e");
        var employee = await DisciplineJourney.HireAsync(s.Recorder, tag);
        var revokedCourse = await CourseAsync($"{tag}r", $"أمن المعلومات — {tag}");
        var archivedTitle = $"إدارة الوثائق — {tag}";
        var archivedCourse = await CourseAsync($"{tag}a", archivedTitle);
        var first = await TakeCourseAsync(employee, revokedCourse, 90);
        var second = await TakeCourseAsync(employee, archivedCourse, 90);
        var firstCertificate = await CertificateAsync(first);
        var secondCertificate = await CertificateAsync(second);
        Assert.True(firstCertificate is not null && secondCertificate is not null, "The two passes gave no certificates.");
        s.Before(new { employee, revokedCourse, archivedCourse, first, second, firstCertificate = firstCertificate!.Value.Id, secondCertificate = secondCertificate!.Value.Id });

        var certificatePage = $"ui/hr-training/TrainingCertificates/Details/{firstCertificate.Value.Id:D}";
        Task<long> RevokedAsync(Guid id) => Count($"SELECT \"Status\" FROM \"TrainingCertificates\" WHERE \"Id\"='{id:D}';");

        // The organiser's post of the revocation → 403; the approver's with no reason → refused; with a reason → revoked.
        var organiserRevoke = (int)await PostDirectAsync(Organiser, $"ui/hr-training/TrainingCertificates/Revoke/{firstCertificate.Value.Id:D}",
            new Dictionary<string, string> { ["reason"] = "محاولة المنظم" });
        await PostAsync(Approver, certificatePage, "Revoke", new Dictionary<string, string> { ["reason"] = "" });
        var afterNoReason = await RevokedAsync(firstCertificate.Value.Id);
        var revokedPage = await PostAsync(Approver, certificatePage, "Revoke", new Dictionary<string, string> { ["reason"] = $"ثبت خطأ في النتيجة — {tag}" });
        var afterReason = await RevokedAsync(firstCertificate.Value.Id);
        var reasonKept = await Count($"SELECT count(*) FROM \"TrainingCertificates\" WHERE \"Id\"='{firstCertificate.Value.Id:D}' AND \"RevocationReason\" IS NOT NULL AND \"RevokedBy\" IS NOT NULL;");
        Assert.Equal(((int)HttpStatusCode.Forbidden, 0L, 1L, 1L), (organiserRevoke, afterNoReason, afterReason, reasonKept));
        var revokedAnswer = await PublicAsync(firstCertificate.Value.Code);
        var revokedOnPublic = revokedAnswer.Status == 200 && revokedAnswer.Body.Contains(RevokedText, StringComparison.Ordinal);
        s.Recorder.CaptureHttp("public-revoked", "GET", "/verify/training/<code>", revokedAnswer.Status);
        Assert.True(revokedOnPublic, $"The revoked certificate's public page answers {revokedAnswer.Status}: {Alerts(revokedPage)}");

        // The organiser archives the second course: its certificate still verifies with the course's title; no new nomination takes it.
        var archivedPage = await PostAsync(Organiser, $"ui/hr-training/TrainingCourses/Details/{archivedCourse:D}", "Archive");
        var archived = await Count($"SELECT count(*) FROM \"TrainingCourses\" WHERE \"Id\"='{archivedCourse:D}' AND \"ArchivedAt\" IS NOT NULL;");
        Assert.True(archived == 1, $"The course was not archived: {Alerts(archivedPage)}");
        var validAnswer = await PublicAsync(secondCertificate.Value.Code);
        var stillValid = validAnswer.Status == 200 && validAnswer.Body.Contains(ValidText, StringComparison.Ordinal)
                         && validAnswer.Body.Contains(archivedTitle, StringComparison.Ordinal);
        s.Recorder.CaptureHttp("public-archived-course", "GET", "/verify/training/<code>", validAnswer.Status);
        var (_, nominationForm) = await OpenAsync(Organiser, "ui/hr-training/TrainingNominations/Create");
        var offered = nominationForm.Contains(archivedCourse.ToString("D"), StringComparison.OrdinalIgnoreCase);
        var nominationsBefore = await Count($"SELECT count(*) FROM \"TrainingNominations\" WHERE \"CourseId\"='{archivedCourse:D}';");
        await PostDirectAsync(Organiser, "ui/hr-training/TrainingNominations/Create", new Dictionary<string, string>
        {
            ["EmployeeId"] = employee.ToString("D"),
            ["CourseId"] = archivedCourse.ToString("D")
        });
        var nominationsAfter = await Count($"SELECT count(*) FROM \"TrainingNominations\" WHERE \"CourseId\"='{archivedCourse:D}';");
        Assert.Equal((true, false, nominationsBefore), (stillValid, offered, nominationsAfter));

        // The four old Delete addresses: 404 or 405, and each row is still there (a provider, a code and an e-learning course of the class's own).
        var provider = $"AC80 مزوّد {tag}";
        await PostAsync(Organiser, "ui/hr-training/TrainingProviders/Create", "Create", new Dictionary<string, string> { ["Name"] = provider });
        var providerId = await IdAsync($"SELECT coalesce((SELECT \"Id\"::text FROM \"TrainingProviders\" WHERE \"Name\"='{provider}'), 'none');", "The provider");
        var qualificationCode = $"AC80Q-{Upper(tag)}";
        await PostAsync(Organiser, "ui/hr-training/QualificationCodes/Create", "Create",
            new Dictionary<string, string> { ["Code"] = qualificationCode, ["TitleAr"] = "مؤهل اختبار القبول" });
        var qualificationId = await IdAsync($"SELECT coalesce((SELECT \"Id\"::text FROM \"QualificationCodes\" WHERE \"Code\"='{qualificationCode}'), 'none');", "The qualification code");
        var eCode = $"AC80E-{Upper(tag)}";
        await PostAsync(Organiser, "ui/hr-training/ELearningCourses/Create", "Create",
            new Dictionary<string, string> { ["Code"] = eCode, ["TitleAr"] = "دورة إلكترونية لاختبار القبول", ["EstimatedHours"] = "2" });
        var eCourseId = await IdAsync($"SELECT coalesce((SELECT \"Id\"::text FROM \"ELearningCourses\" WHERE \"Code\"='{eCode}'), 'none');", "The e-learning course");
        var deletes = new Dictionary<string, (string Table, Guid Id)>
        {
            ["TrainingCourses"] = ("TrainingCourses", revokedCourse),
            ["ELearningCourses"] = ("ELearningCourses", eCourseId),
            ["QualificationCodes"] = ("QualificationCodes", qualificationId),
            ["TrainingProviders"] = ("TrainingProviders", providerId),
        };
        var deleteStatuses = new Dictionary<string, int>();
        var stillThere = new Dictionary<string, long>();
        foreach (var (controller, (table, id)) in deletes)
        {
            deleteStatuses[controller] = (int)await PostDirectAsync(Organiser, $"ui/hr-training/{controller}/Delete/{id:D}");
            stillThere[controller] = await Count($"SELECT count(*) FROM \"{table}\" WHERE \"Id\"='{id:D}';");
        }
        Assert.All(deleteStatuses, kv => Assert.True(kv.Value is 404 or 405, $"POST {kv.Key}/Delete answered {kv.Value}"));
        Assert.All(stillThere, kv => Assert.True(kv.Value == 1, $"{kv.Key}: the row is gone"));

        s.Checks(new
        {
            employee,
            revocation = new { organiser = organiserRevoke, noReason = afterNoReason, withReason = afterReason, reasonKept, publicRevoked = revokedOnPublic },
            archive = new { archivedCourse, archived, certificateStillValid = stillValid, offeredInNomination = offered, nominationsBefore, nominationsAfter },
            oldDeletes = deleteStatuses,
            rowsStillThere = stillThere,
            publicPath = "/verify/training/<code>"
        });
        s.Steps("""
            1. central-a hires an employee; acc-a-training creates two courses; nominated, approved and completed with 90 in each → two certificates.
            2. acc-a-training's post of the first certificate's revocation → 403; acc-a-training-approver's with no reason → still valid; with a
               reason → revoked (who and why kept); its public page, with no session → «شهادة ملغاة».
            3. acc-a-training archives the second course on its page → the second certificate's public page still «شهادة صحيحة» with the course's
               title; the new nomination's page offers no archived course; a nomination posted with its id adds no row.
            4. acc-a-training creates a provider, a qualification code and an e-learning course; a post to each of the four old Delete addresses
               (the first course, the e-learning course, the code, the provider) → 404 or 405, and each row is still there.
            """);
        s.Recorder.WriteResult("Pass");
    }
}
