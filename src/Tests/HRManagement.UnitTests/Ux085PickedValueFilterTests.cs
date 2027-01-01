using System.ComponentModel.DataAnnotations;
using System.Net;
using System.Text;
using System.Text.Json;
using HRManagement.ServiceDefaults.Input;
using HRManagement.SharedKernel.Input;
using HRManagement.SharedKernel.MasterData;
using HRManagement.TestSupport;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ApplicationParts;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using System.Reflection;

namespace HRManagement.UnitTests;

/// <summary>
/// PLAN-85 (P-6): the filter of picked values in the framework's own pipeline — routing, binding, <c>ModelState</c> — over a source the test
/// answers. Every refusal by the field's name, under the field's own key; a source that is silent refuses.
/// </summary>
public sealed class Ux085PickedValueFilterTests
{
    private static readonly Guid Person = Guid.Parse("85000000-0000-4000-8000-000000000001");
    private static readonly Guid Other = Guid.Parse("85000000-0000-4000-8000-000000000002");
    private static readonly Guid Unit = Guid.Parse("85000000-0000-4000-8000-0000000000a1");

    public sealed class PickedForm
    {
        [HrLookup(HrLookupKind.Employee, InService = true)]
        [Display(Name = "الموظف")]
        public Guid? EmployeeId { get; set; }

        [HrLookup(HrLookupKind.OrgUnit, OfEmployee = nameof(EmployeeId))]
        [Display(Name = "الوحدة الحالية")]
        public Guid? FromUnitId { get; set; }

        [HrLookup(HrLookupKind.OrgUnit, NotSameAs = nameof(FromUnitId))]
        [Display(Name = "الوحدة الجديدة")]
        public Guid? ToUnitId { get; set; }

        [HrReference(CatalogKind.Grade, AsOf = nameof(From))]
        [Display(Name = "الدرجة")]
        public string? GradeCode { get; set; }

        [Display(Name = "من تاريخ")]
        public DateOnly? From { get; set; }

        [HrLookup(HrLookupKind.RegimeTransition, OfEmployee = nameof(EmployeeId))]
        [Display(Name = "النظام الجديد")]
        public string? RegimeId { get; set; }

        [HrLookup(HrLookupKind.Contract, OfEmployee = nameof(EmployeeId))]
        [Display(Name = "العقد")]
        public Guid? ContractId { get; set; }

        public List<PickedLine> Lines { get; set; } = [];
    }

    public sealed class PickedLine
    {
        [HrReference(CatalogKind.Qualification)]
        [Display(Name = "المؤهل")]
        public string? LevelCode { get; set; }
    }

    public sealed record PickedCommand(
        [Display(Name = "المكلف"), HrLookup(HrLookupKind.Employee)] Guid AssignedTo);

    [Route("ux085/[action]")]
    public sealed class PickedController : Controller
    {
        private IActionResult Answer() => new JsonResult(new
        {
            valid = ModelState.IsValid,
            refusal = this.FormRefusal(),
            errors = ModelState.Where(e => e.Value!.Errors.Count > 0).ToDictionary(e => e.Key, e => e.Value!.Errors.Select(x => x.ErrorMessage).ToArray())
        });

        [HttpPost]
        public IActionResult Form(PickedForm form) => Answer();

        [HttpPost]
        public IActionResult Prefixed([Bind(Prefix = "Vm")] PickedForm form) => Answer();

        [HttpPost]
        public IActionResult Kept(PickedForm form)
        {
            this.KeepPicked(form, f => f.GradeCode, "G-OLD");
            this.KeepPicked(form, f => f.EmployeeId, Person);
            return Answer();
        }

        [HttpPost]
        public IActionResult Condition(PickedForm form) => new JsonResult(this.PickedCondition(form, f => f.RegimeId));

        [HttpPost]
        public IActionResult Small(
            [Display(Name = "المكلف"), HrLookup(HrLookupKind.Employee, InService = true)] Guid assignedTo,
            [Display(Name = "البديل"), HrLookup(HrLookupKind.Employee, NotSameAs = nameof(assignedTo))] Guid? substitute) => Answer();

        [HttpGet]
        public IActionResult List([HrLookup(HrLookupKind.Employee)] Guid? assignedTo) => Answer();
    }

    [ApiController]
    [Route("ux085/api")]
    public sealed class PickedApiController : ControllerBase
    {
        [HttpPost]
        public IActionResult Post([FromBody] PickedCommand command) => Ok(new { reached = true });
    }

    /// <summary>The two controllers of this file and nothing else of the assembly.</summary>
    private sealed class OnlyThese : IApplicationFeatureProvider<ControllerFeature>
    {
        public void PopulateFeature(IEnumerable<ApplicationPart> parts, ControllerFeature feature)
        {
            feature.Controllers.Clear();
            feature.Controllers.Add(typeof(PickedController).GetTypeInfo());
            feature.Controllers.Add(typeof(PickedApiController).GetTypeInfo());
        }
    }

    private sealed class LogLines : ILoggerProvider, ILogger
    {
        public List<string> Lines { get; } = [];
        public ILogger CreateLogger(string categoryName) => this;
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            lock (Lines)
                Lines.Add(formatter(state, exception) + exception);
        }

        public void Dispose() { }
    }

    private sealed class Fixed(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private readonly FakePickedValues _source = new();
    private readonly LogLines _log = new();

    private async Task<(int Status, JsonElement Body)> SendAsync(
        string method, string path, string body, string contentType = "application/x-www-form-urlencoded", TimeProvider? time = null)
    {
        var services = new ServiceCollection();
        services.AddSingleton<IConfiguration>(new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { [PickedValueFilter.TimeoutKey] = "1" }).Build());
        services.AddLogging(l => l.AddProvider(_log));
        services.AddSingleton(new System.Diagnostics.DiagnosticListener("ux085"));
        services.AddSingleton<System.Diagnostics.DiagnosticSource>(sp => sp.GetRequiredService<System.Diagnostics.DiagnosticListener>());
        services.AddRouting();
        services.AddControllers()
            .AddApplicationPart(typeof(PickedController).Assembly)
            .ConfigureApplicationPartManager(m => m.FeatureProviders.Add(new OnlyThese()));
        if (time is not null)
            services.AddSingleton(time);
        services.AddSingleton<IPickedValueSource>(_source);
        services.AddPickedValueFilter<UnavailablePickedValueSource>();
        await using var provider = services.BuildServiceProvider();
        var app = new ApplicationBuilder(provider);
        app.UseRouting();
        app.UseEndpoints(e => e.MapControllers());
        var pipeline = app.Build();

        await using var scope = provider.CreateAsyncScope();
        var http = new DefaultHttpContext { RequestServices = scope.ServiceProvider };
        var question = path.IndexOf('?', StringComparison.Ordinal);
        http.Request.Method = method;
        http.Request.Path = question < 0 ? path : path[..question];
        http.Request.QueryString = question < 0 ? default : new QueryString(path[question..]);
        http.Request.Scheme = "http";
        http.Request.Host = new HostString("localhost");
        var bytes = Encoding.UTF8.GetBytes(body);
        http.Request.ContentType = contentType;
        http.Request.ContentLength = bytes.Length;
        http.Request.Body = new MemoryStream(bytes);
        http.Features.Set<Microsoft.AspNetCore.Http.Features.IHttpRequestBodyDetectionFeature>(new HasBody());
        var answer = new MemoryStream();
        http.Response.Body = answer;
        await pipeline(http);
        var text = Encoding.UTF8.GetString(answer.ToArray());
        return (http.Response.StatusCode, text.Length == 0 ? default : JsonDocument.Parse(text).RootElement);
    }

    private sealed class HasBody : Microsoft.AspNetCore.Http.Features.IHttpRequestBodyDetectionFeature
    {
        public bool CanHaveBody => true;
    }

    private async Task<Dictionary<string, string[]>> ErrorsAsync(string action, params (string Name, object? Value)[] fields)
    {
        var body = string.Join("&", fields.Select(f => $"{WebUtility.UrlEncode(f.Name)}={WebUtility.UrlEncode(Convert.ToString(f.Value, System.Globalization.CultureInfo.InvariantCulture))}"));
        var (status, json) = await SendAsync("POST", $"/ux085/{action}", body);
        Assert.Equal(StatusCodes.Status200OK, status);
        return json.GetProperty("errors").Deserialize<Dictionary<string, string[]>>()!;
    }

    [Fact]
    public async Task A_value_the_list_offers_passes_and_an_empty_one_is_not_asked_about()
    {
        _source.Accept(Person);

        Assert.Empty(await ErrorsAsync("Form", ("EmployeeId", Person), ("GradeCode", ""), ("ToUnitId", "")));
        Assert.Single(_source.Asked);
    }

    [Theory]
    [InlineData(PickedVerdict.Missing)]
    [InlineData(PickedVerdict.Left)]
    [InlineData(PickedVerdict.Unavailable)]
    public async Task A_refused_person_is_refused_under_his_field_by_its_name(PickedVerdict verdict)
    {
        _source.Answer(Person, verdict);

        var error = Assert.Single(await ErrorsAsync("Form", ("EmployeeId", Person)));

        Assert.Equal("EmployeeId", error.Key);
        var sentence = Assert.Single(error.Value);
        Assert.StartsWith("الموظف: ", sentence, StringComparison.Ordinal);
        Assert.Equal(verdict switch
        {
            PickedVerdict.Left => PickedValueFilter.LeftMessage("الموظف"),
            PickedVerdict.Unavailable => PickedValueFilter.UnavailableMessage("الموظف"),
            _ => PickedValueFilter.MissingMessage("الموظف", HRManagement.ServiceDefaults.Localization.HrLocalTime.DayOf(DateTime.UtcNow))
        }, sentence);
    }

    [Fact]
    public async Task A_source_that_fails_or_stays_silent_refuses_and_never_passes()
    {
        _source.Failure = new HttpRequestException("no route");
        Assert.Equal([PickedValueFilter.UnavailableMessage("الموظف")], (await ErrorsAsync("Form", ("EmployeeId", Person)))["EmployeeId"]);

        _source.Failure = null;
        _source.Silent = true;
        Assert.Equal([PickedValueFilter.UnavailableMessage("الموظف")], (await ErrorsAsync("Form", ("EmployeeId", Person)))["EmployeeId"]);

        // An answer that leaves the question out is no answer either.
        _source.Silent = false;
        _source.Answer(Person, PickedVerdict.Unavailable);
        Assert.Equal([PickedValueFilter.UnavailableMessage("الموظف")], (await ErrorsAsync("Form", ("EmployeeId", Person)))["EmployeeId"]);
    }

    [Fact]
    public async Task The_host_without_a_configuration_refuses_every_value()
    {
        var answers = await new UnavailablePickedValueSource().AskAsync([new PickedQuestion { Lookup = HrLookupKind.Employee, Value = Person.ToString() }]);
        Assert.Empty(answers);
    }

    [Fact]
    public async Task A_code_is_asked_for_the_day_its_form_names_and_the_refusal_names_that_day()
    {
        _source.Answer("G9", PickedVerdict.Ended);

        var errors = await ErrorsAsync("Form", ("GradeCode", "G9"), ("From", "2026-03-01"));

        Assert.Equal(["الدرجة: القيمة المختارة غير موجودة أو غير نافذة في 2026-03-01."], errors["GradeCode"]);
        Assert.Equal(new DateOnly(2026, 3, 1), Assert.Single(_source.Asked).AsOf);
    }

    [Fact]
    public async Task Without_a_day_in_the_form_the_day_is_today_where_the_agency_is()
    {
        // 22:30 UTC on the last of the year is the first of January there.
        _source.Accept("G9");
        await SendAsync("POST", "/ux085/Form", "GradeCode=G9", time: new Fixed(new DateTimeOffset(2026, 12, 31, 22, 30, 0, TimeSpan.Zero)));

        Assert.Equal(new DateOnly(2027, 1, 1), Assert.Single(_source.Asked).AsOf);
    }

    [Fact]
    public async Task A_field_that_follows_another_is_asked_with_its_parent_and_refused_when_the_parent_is_empty()
    {
        _source.Accept(Person);
        _source.Answer(Unit, PickedVerdict.NotOfEmployee);

        var errors = await ErrorsAsync("Form", ("EmployeeId", Person), ("FromUnitId", Unit));
        Assert.Equal([PickedValueFilter.NotOfEmployeeMessage("الوحدة الحالية")], errors["FromUnitId"]);
        Assert.Equal(Person, _source.Asked.Single(q => q.Lookup == HrLookupKind.OrgUnit).OfEmployee);

        _source.Asked.Clear();
        errors = await ErrorsAsync("Form", ("FromUnitId", Unit));
        Assert.StartsWith("الوحدة الحالية: القيمة المختارة غير موجودة", Assert.Single(errors["FromUnitId"]), StringComparison.Ordinal);
        Assert.Empty(_source.Asked);
    }

    [Fact]
    public async Task The_same_value_in_two_fields_that_must_differ_is_refused_once_by_both_names()
    {
        _source.Accept(Person);
        _source.Accept(Unit);

        var errors = await ErrorsAsync("Form", ("EmployeeId", Person), ("FromUnitId", Unit), ("ToUnitId", Unit));

        Assert.Equal(["الوحدة الجديدة: اختر غير الوحدة الحالية."], Assert.Single(errors).Value);
    }

    [Fact]
    public async Task A_contract_is_left_to_its_action_and_not_asked_about()
    {
        _source.Accept(Person);

        Assert.Empty(await ErrorsAsync("Form", ("EmployeeId", Person), ("ContractId", Guid.NewGuid())));
        Assert.DoesNotContain(_source.Asked, q => q.Lookup == HrLookupKind.Contract);
    }

    [Fact]
    public async Task The_error_stands_under_the_key_the_form_posted_in_a_prefix_and_in_a_list()
    {
        var prefixed = await ErrorsAsync("Prefixed", ("Vm.GradeCode", "NO"));
        Assert.Equal("Vm.GradeCode", Assert.Single(prefixed).Key);

        _source.Accept("L1");
        var listed = await ErrorsAsync("Form", ("Lines[0].LevelCode", "L1"), ("Lines[1].LevelCode", "L9"));
        Assert.Equal("Lines[1].LevelCode", Assert.Single(listed).Key);
        Assert.StartsWith("المؤهل: ", listed["Lines[1].LevelCode"][0], StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_small_forms_parameters_are_read_with_their_own_names_and_said_in_one_sentence_each()
    {
        _source.Accept(Person);

        var (_, json) = await SendAsync("POST", "/ux085/Small", $"assignedTo={Person}&substitute={Person}");
        Assert.Equal("البديل: اختر غير المكلف.", json.GetProperty("refusal").GetString());

        _source.Answer(Other, PickedVerdict.Left);
        (_, json) = await SendAsync("POST", "/ux085/Small", $"assignedTo={Other}&substitute=not-an-id");
        var refusal = json.GetProperty("refusal").GetString()!;
        Assert.Contains(PickedValueFilter.LeftMessage("المكلف"), refusal, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_filter_of_a_list_is_not_checked()
    {
        var (_, json) = await SendAsync("GET", $"/ux085/List?assignedTo={Person}", "");
        Assert.True(json.GetProperty("valid").GetBoolean());
        Assert.Empty(_source.Asked);
    }

    [Fact]
    public async Task An_api_answers_400_before_its_action_and_a_records_attribute_counts()
    {
        var body = JsonSerializer.Serialize(new { assignedTo = Person });
        var (status, json) = await SendAsync("POST", "/ux085/api", body, "application/json");
        Assert.Equal(StatusCodes.Status400BadRequest, status);
        Assert.StartsWith("المكلف: ", json.GetProperty("errors").GetProperty("AssignedTo")[0].GetString(), StringComparison.Ordinal);

        _source.Accept(Person);
        (status, _) = await SendAsync("POST", "/ux085/api", body, "application/json");
        Assert.Equal(StatusCodes.Status200OK, status);
    }

    [Fact]
    public async Task What_a_record_holds_stays_acceptable_while_it_is_not_changed()
    {
        _source.Answer("G-OLD", PickedVerdict.Ended);
        _source.Answer(Person, PickedVerdict.Left);
        Assert.Empty(await ErrorsAsync("Kept", ("GradeCode", "G-OLD"), ("EmployeeId", Person)));

        // Another old code, another who has left: refused.
        _source.Answer("G-OTHER", PickedVerdict.Ended);
        _source.Answer(Other, PickedVerdict.Left);
        Assert.Equal(["EmployeeId", "GradeCode"], (await ErrorsAsync("Kept", ("GradeCode", "G-OTHER"), ("EmployeeId", Other))).Keys.Order());
    }

    [Theory]
    [InlineData(PickedVerdict.Missing)]
    [InlineData(PickedVerdict.Unavailable)]
    public async Task A_stored_value_that_names_nothing_or_was_not_answered_stays_refused(PickedVerdict verdict)
    {
        _source.Answer("G-OLD", verdict);
        Assert.Equal("GradeCode", Assert.Single(await ErrorsAsync("Kept", ("GradeCode", "G-OLD"))).Key);
    }

    [Fact]
    public async Task The_condition_of_a_regimes_change_comes_from_the_source_not_from_the_form()
    {
        _source.Accept(Person);
        _source.Answer("law53", new PickedAnswer(PickedVerdict.Accepted, "COND-1"));

        var (_, json) = await SendAsync("POST", "/ux085/Condition", $"EmployeeId={Person}&RegimeId=law53");

        Assert.Equal("COND-1", json.GetString());
    }

    [Fact]
    public async Task A_refusal_is_one_log_line_with_the_field_and_the_reason_and_no_value()
    {
        _source.Answer(Person, PickedVerdict.Left);
        await ErrorsAsync("Form", ("EmployeeId", Person), ("GradeCode", "SECRET-CODE"));

        var lines = _log.Lines.Where(l => l.StartsWith("A picked value was refused", StringComparison.Ordinal)).ToList();
        Assert.Equal(2, lines.Count);
        Assert.Contains(lines, l => l.Contains("Picked.Form EmployeeId left-service", StringComparison.Ordinal));
        Assert.DoesNotContain(_log.Lines, l => l.Contains(Person.ToString("D"), StringComparison.OrdinalIgnoreCase) || l.Contains("SECRET-CODE", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Two_fields_that_ask_the_same_are_one_question()
    {
        _source.Accept("L1");
        Assert.Empty(await ErrorsAsync("Form", ("Lines[0].LevelCode", "L1"), ("Lines[1].LevelCode", "L1")));
        Assert.Single(_source.Asked);
    }
}
