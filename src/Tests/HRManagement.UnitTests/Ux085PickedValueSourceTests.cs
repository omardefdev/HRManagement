using System.Net;
using System.Text;
using HRManagement.ServiceDefaults.Input;
using HRManagement.SharedKernel.Input;
using HRManagement.SharedKernel.MasterData;
using HRManagement.Web.Shared.TagHelpers;
using Microsoft.AspNetCore.Razor.TagHelpers;
using Moq;

namespace HRManagement.UnitTests;

/// <summary>PLAN-85 (P-6): the check of the services other than HR.Core reads the pickers' own endpoints; an answer it cannot read is a refusal.</summary>
public sealed class Ux085PickedValueSourceTests
{
    private static readonly Guid Here = Guid.Parse("85000000-0000-4000-8000-000000000001");
    private static readonly Guid Gone = Guid.Parse("85000000-0000-4000-8000-000000000002");
    private static readonly Guid Unit = Guid.Parse("85000000-0000-4000-8000-0000000000a1");

    private sealed class HrCore(Func<HttpRequestMessage, string, (HttpStatusCode, string)> answer) : HttpMessageHandler
    {
        public List<string> Asked { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var body = request.Content is null ? "" : await request.Content.ReadAsStringAsync(ct);
            lock (Asked)
                Asked.Add($"{request.Method} {request.RequestUri!.PathAndQuery} {body}".Trim());
            var (status, text) = answer(request, body);
            return new HttpResponseMessage(status) { Content = new StringContent(text, Encoding.UTF8, "application/json") };
        }
    }

    private static HrCorePickedValueSource Source(HrCore core)
    {
        var factory = new Mock<IHttpClientFactory>();
        factory.Setup(f => f.CreateClient(HrCorePickedValueSource.HttpClientName)).Returns(() => new HttpClient(core, disposeHandler: false) { BaseAddress = new Uri("http://hr-core/") });
        return new HrCorePickedValueSource(factory.Object);
    }

    private static PickedQuestion Person(Guid id, bool inService = true) => new() { Lookup = HrLookupKind.Employee, Value = id.ToString("D"), InService = inService };

    [Fact]
    public async Task People_are_asked_in_one_fresh_question_by_ids()
    {
        var core = new HrCore((_, _) => (HttpStatusCode.OK, $$"""{"items":[{"id":"{{Here}}","label":"a","inService":true},{"id":"{{Gone}}","label":"b","inService":false}],"hasMore":false}"""));
        var nobody = Person(Guid.NewGuid());

        var answers = await Source(core).AskAsync([Person(Here), Person(Gone), Person(Gone, inService: false), nobody]);

        Assert.Equal(PickedVerdict.Accepted, answers[Person(Here)].Verdict);
        Assert.Equal(PickedVerdict.Left, answers[Person(Gone)].Verdict);
        Assert.Equal(PickedVerdict.Accepted, answers[Person(Gone, inService: false)].Verdict);
        Assert.Equal(PickedVerdict.Missing, answers[nobody].Verdict);
        Assert.Contains("\"fresh\":true", Assert.Single(core.Asked), StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_answer_without_what_was_asked_is_no_answer()
    {
        // An HR.Core before this plan: no inService, and a list of every unit to a question it does not know.
        var core = new HrCore((request, _) => request.RequestUri!.AbsolutePath.Contains("employees", StringComparison.Ordinal)
            ? (HttpStatusCode.OK, $$"""{"items":[{"id":"{{Here}}","label":"a"}],"hasMore":false}""")
            : request.RequestUri.AbsolutePath.Contains("org-units", StringComparison.Ordinal)
                ? (HttpStatusCode.OK, $$"""{"items":[{"id":"{{Unit}}","label":"u"},{"id":"{{Gone}}","label":"v"}],"hasMore":false}""")
                : (HttpStatusCode.OK, """{"code":"G1","label":"g"}"""));
        var ofEmployee = new PickedQuestion { Lookup = HrLookupKind.OrgUnit, Value = Unit.ToString("D"), OfEmployee = Here };
        var code = new PickedQuestion { Reference = CatalogKind.Grade, Value = "G1", AsOf = new DateOnly(2026, 1, 1) };

        var answers = await Source(core).AskAsync([Person(Here), ofEmployee, code]);

        Assert.Equal(PickedVerdict.Unavailable, answers[Person(Here)].Verdict);
        Assert.False(answers.ContainsKey(ofEmployee));
        Assert.Equal(PickedVerdict.Unavailable, answers[code].Verdict);
    }

    [Fact]
    public async Task One_question_that_fails_leaves_the_others_their_answers()
    {
        var core = new HrCore((request, _) => request.RequestUri!.AbsolutePath.Contains("reference-data", StringComparison.Ordinal)
            ? (HttpStatusCode.OK, """{"code":"G1","label":"g","inForce":true}""")
            : (HttpStatusCode.ServiceUnavailable, ""));
        var code = new PickedQuestion { Reference = CatalogKind.Grade, Value = "G1", AsOf = new DateOnly(2026, 1, 1) };

        var answers = await Source(core).AskAsync([Person(Here), code]);

        Assert.False(answers.ContainsKey(Person(Here)));
        Assert.Equal(PickedVerdict.Accepted, answers[code].Verdict);
    }

    [Theory]
    [InlineData(HttpStatusCode.NotFound, "", PickedVerdict.Missing)]
    [InlineData(HttpStatusCode.OK, """{"code":"G 1/2","label":"g","inForce":false}""", PickedVerdict.Ended)]
    [InlineData(HttpStatusCode.OK, """{"code":"G 1/2","label":"g","inForce":true}""", PickedVerdict.Accepted)]
    public async Task A_code_is_asked_by_its_day_and_with_the_ended_ones(HttpStatusCode status, string body, PickedVerdict verdict)
    {
        var core = new HrCore((_, _) => (status, body));
        var question = new PickedQuestion { Reference = CatalogKind.Grade, Value = "G 1/2", AsOf = new DateOnly(2026, 1, 1) };

        Assert.Equal(verdict, (await Source(core).AskAsync([question]))[question].Verdict);
        Assert.Equal("GET /api/lookup/reference-data/Grade/G%201%2F2?asOf=2026-01-01&includeEnded=true", Assert.Single(core.Asked));
    }

    [Fact]
    public async Task The_unit_and_the_regime_of_an_employee_are_asked_with_him()
    {
        var core = new HrCore((request, _) => request.RequestUri!.AbsolutePath.Contains("regime", StringComparison.Ordinal)
            ? (HttpStatusCode.OK, """{"items":[{"id":"law53","label":"x","conditionCode":"C1"}],"hasMore":false,"presentRegime":"y"}""")
            : (HttpStatusCode.OK, $$"""{"items":[{"id":"{{Unit}}","label":"u"}],"hasMore":false}"""));
        PickedQuestion Of(HrLookupKind kind, string value) => new() { Lookup = kind, Value = value, OfEmployee = Here };

        var answers = await Source(core).AskAsync([Of(HrLookupKind.OrgUnit, Unit.ToString("D")), Of(HrLookupKind.OrgUnit, Gone.ToString("D")), Of(HrLookupKind.RegimeTransition, "law53"), Of(HrLookupKind.RegimeTransition, "law50")]);

        Assert.Equal(PickedVerdict.Accepted, answers[Of(HrLookupKind.OrgUnit, Unit.ToString("D"))].Verdict);
        Assert.Equal(PickedVerdict.NotOfEmployee, answers[Of(HrLookupKind.OrgUnit, Gone.ToString("D"))].Verdict);
        Assert.Equal(new PickedAnswer(PickedVerdict.Accepted, "C1"), answers[Of(HrLookupKind.RegimeTransition, "law53")]);
        Assert.Equal(PickedVerdict.Missing, answers[Of(HrLookupKind.RegimeTransition, "law50")].Verdict);
        Assert.All(core.Asked, a => Assert.Contains($"ofEmployee={Here:D}", a, StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_unit_under_a_branch_is_HR_Cores_own_question_and_stays_unanswered_here()
    {
        var core = new HrCore((_, _) => (HttpStatusCode.OK, """{"items":[],"hasMore":false}"""));
        var question = new PickedQuestion { Lookup = HrLookupKind.OrgUnit, Value = Unit.ToString("D"), Under = Here };
        Assert.Empty(await Source(core).AskAsync([question]));
        Assert.Empty(core.Asked);
    }

    // ----- the tag helper of a small form ------------------------------------------------------------------------------------------------

    private static (TagHelperOutput Output, string Options) Render(HrPickerTagHelper helper)
    {
        helper.ViewContext = new Microsoft.AspNetCore.Mvc.Rendering.ViewContext
        {
            ViewData = new Microsoft.AspNetCore.Mvc.ViewFeatures.ViewDataDictionary(
                new Microsoft.AspNetCore.Mvc.ModelBinding.EmptyModelMetadataProvider(), new Microsoft.AspNetCore.Mvc.ModelBinding.ModelStateDictionary())
        };
        var output = new TagHelperOutput("hr-picker", [], (_, _) => Task.FromResult<TagHelperContent>(new DefaultTagHelperContent()));
        helper.Process(new TagHelperContext([], new Dictionary<object, object>(), "x"), output);
        return (output, WebUtility.HtmlDecode(output.Content.GetContent()));
    }

    private static string? Of(TagHelperOutput output, string name) => output.Attributes.TryGetAttribute(name, out var a) ? a.Value?.ToString() : null;

    [Fact]
    public void A_small_forms_picker_says_what_its_parameter_declares()
    {
        var (output, options) = Render(new HrPickerTagHelper(null!) { Name = "assignedTo", Lookup = HrLookupKind.Employee, InService = true, NotSameAs = "requestedBy" });

        Assert.Equal("select", output.TagName);
        Assert.Equal(("assignedTo", "assignedTo", "employee", "true", "requestedBy"),
            (Of(output, "name"), Of(output, "id"), Of(output, "data-hr-picker"), Of(output, "data-hr-in-service"), Of(output, "data-hr-not-same-as")));
        Assert.Equal("""<option value=""></option>""", options);
    }

    [Fact]
    public void A_picker_that_follows_another_names_it_and_what_to_say_before_it_has_a_value()
    {
        var (output, _) = Render(new HrPickerTagHelper(null!) { Name = "row.ContractId", Lookup = HrLookupKind.Contract, OfEmployee = "EmployeeId" });

        Assert.Equal(("row.EmployeeId", "ofEmployee", "اختر الموظف أولاً", "لا عقد لهذا الموظف"),
            (Of(output, "data-hr-depends-on"), Of(output, "data-hr-param"), Of(output, "data-hr-empty-parent"), Of(output, "data-hr-none")));
        Assert.Null(Of(output, "data-hr-choose-single"));
    }

    [Fact]
    public void The_present_value_is_the_chosen_option_before_any_script()
    {
        var (_, person) = Render(new HrPickerTagHelper(null!) { Name = "employeeId", Lookup = HrLookupKind.Employee, Value = Here });
        Assert.Contains($"value=\"{Here}\"", person, StringComparison.Ordinal);
        Assert.Contains(">" + HrPickerTagHelper.StoredValue + "<", person, StringComparison.Ordinal);

        var (code, options) = Render(new HrPickerTagHelper(null!) { Name = "grade", Reference = CatalogKind.Grade, AsOf = "from", Value = "G1" });
        Assert.Equal(("reference", "Grade", "from"), (Of(code, "data-hr-picker"), Of(code, "data-hr-kind"), Of(code, "data-hr-as-of")));
        Assert.Contains(">G1<", options, StringComparison.Ordinal);

        var (_, none) = Render(new HrPickerTagHelper(null!) { Name = "employeeId", Lookup = HrLookupKind.Employee, Value = Guid.Empty });
        Assert.DoesNotContain("selected", none, StringComparison.Ordinal);
    }

    [Fact]
    public void A_picker_that_declares_nothing_does_not_render()
    {
        Assert.Throws<InvalidOperationException>(() => Render(new HrPickerTagHelper(null!) { Name = "x" }));
        Assert.Throws<InvalidOperationException>(() => Render(new HrPickerTagHelper(null!) { Lookup = HrLookupKind.Employee }));
    }
}
