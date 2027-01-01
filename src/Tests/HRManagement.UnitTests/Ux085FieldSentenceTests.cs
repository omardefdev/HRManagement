using System.ComponentModel.DataAnnotations;
using HRManagement.ServiceDefaults.Localization;
using HRManagement.SharedKernel.Imports;
using HRManagement.SharedKernel.Input;
using HRManagement.Web.Shared.Models;
using HRManagement.Web.Shared.TagHelpers;
using HR.Core.Domain.Services;
using Microsoft.AspNetCore.Html;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.DataAnnotations;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.ModelBinding.Validation;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.AspNetCore.Razor.TagHelpers;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace HRManagement.UnitTests;

/// <summary>
/// PLAN-85 (P-12): the sentences of the framework in Arabic and by the field's name, the refusals a page did not show, and the limits that are
/// written once on a model and stand at the field.
/// </summary>
public sealed class Ux085FieldSentenceTests
{
    public sealed class Line
    {
        [Display(Name = "العدد")]
        [Range(1, 50)]
        public int Count { get; set; }
    }

    public sealed class Form
    {
        [Required]
        [StringLength(5)]
        [Display(Name = "الاسم")]
        public string? Name { get; set; }

        [Required(ErrorMessage = "اكتب رقم القرار.")]
        [Display(Name = "القرار")]
        public string? Decision { get; set; }

        [Display(Name = "النسبة")]
        [Range(0, 100)]
        public decimal Percent { get; set; }

        [Display(Name = "المبلغ")]
        [Range(0, double.MaxValue)]
        public decimal Amount { get; set; }

        [EmailAddress]
        [Display(Name = "البريد")]
        public string? Email { get; set; }

        [Display(Name = "من تاريخ")]
        public DateOnly From { get; set; }

        [Display(Name = "إلى تاريخ")]
        [HrDateNotBefore(nameof(From))]
        public DateOnly? To { get; set; }

        [Display(Name = "السنة")]
        [HrYear]
        public int Year { get; set; } = 2026;

        public int Unnamed { get; set; }

        public Line Line { get; set; } = new() { Count = 1 };
    }

    private static ServiceProvider Services()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<IConfiguration>(new ConfigurationBuilder().Build());
        // The order of the services' own start: the localization first, MVC after it.
        services.AddHrLocalization();
        services.AddControllersWithViews();
        // A host's own: the views' helpers ask for it.
        services.AddSingleton<System.Diagnostics.DiagnosticListener>(new System.Diagnostics.DiagnosticListener("ux085"));
        services.AddSingleton<System.Diagnostics.DiagnosticSource>(sp => sp.GetRequiredService<System.Diagnostics.DiagnosticListener>());
        return services.BuildServiceProvider();
    }

    private static ModelStateDictionary Validate(ServiceProvider services, object form)
    {
        var context = new ActionContext(new DefaultHttpContext { RequestServices = services }, new RouteData(), new ActionDescriptor());
        services.GetRequiredService<IObjectModelValidator>().Validate(context, null, string.Empty, form);
        return context.ModelState;
    }

    private static string Said(ModelStateDictionary state, string field) => Assert.Single(state[field]!.Errors).ErrorMessage;

    [Fact]
    public void Every_sentence_of_the_framework_is_arabic_and_names_the_field_and_a_written_one_stays()
    {
        using var services = Services();
        var state = Validate(services, new Form
        {
            Name = "أكثر من خمسة",
            Percent = 101,
            Amount = -1,
            Email = "x",
            Year = 1999,
            From = new DateOnly(2026, 2, 1),
            To = new DateOnly(2026, 1, 31),
            Line = new Line { Count = 51 }
        });

        Assert.Equal("الاسم: 5 حرفاً على الأكثر", Said(state, "Name"));
        Assert.Equal("اكتب رقم القرار.", Said(state, "Decision"));
        Assert.Equal("النسبة: القيمة بين 0 و100", Said(state, "Percent"));
        // The end of the type is no limit anybody typed.
        Assert.Equal("المبلغ: القيمة 0 فأكثر", Said(state, "Amount"));
        Assert.Equal("البريد: البريد الإلكتروني غير صحيح", Said(state, "Email"));
        Assert.Equal("إلى تاريخ قبل من تاريخ", Said(state, "To"));
        Assert.Equal($"السنة: القيمة بين 2000 و{DateTime.UtcNow.Year + 5}", Said(state, "Year"));
        Assert.Equal("العدد: القيمة بين 1 و50", Said(state, "Line.Count"));
        Assert.Equal("الاسم مطلوب", Said(Validate(services, new Form { Decision = "1" }), "Name"));
    }

    [Fact]
    public void A_value_nobody_can_read_is_said_by_the_fields_name()
    {
        using var services = Services();
        var provider = services.GetRequiredService<IModelMetadataProvider>();
        var percent = provider.GetMetadataForProperty(typeof(Form), nameof(Form.Percent)).ModelBindingMessageProvider;
        var unnamed = provider.GetMetadataForProperty(typeof(Form), nameof(Form.Unnamed)).ModelBindingMessageProvider;

        Assert.Equal("النسبة: القيمة المكتوبة غير مقروءة", percent.AttemptedValueIsInvalidAccessor("x", "Percent"));
        Assert.Equal("النسبة: القيمة المكتوبة غير مقروءة", percent.NonPropertyAttemptedValueIsInvalidAccessor("x"));
        Assert.Equal("النسبة مطلوب", percent.ValueMustNotBeNullAccessor(""));
        Assert.Equal("النسبة: اكتب رقماً", percent.ValueMustBeANumberAccessor("Percent"));
        // What was typed is never repeated, and a field without a name is told by the name the framework has.
        Assert.Equal("Unnamed: القيمة المكتوبة غير مقروءة", unnamed.AttemptedValueIsInvalidAccessor("secret", "Unnamed"));

        // The framework's own «required» of a number: what the browser says is what the server says.
        var adapters = services.GetRequiredService<IValidationAttributeAdapterProvider>();
        var required = new RequiredAttribute();
        Assert.NotNull(adapters.GetAttributeAdapter(required, null));
        Assert.Equal("النسبة مطلوب", required.FormatErrorMessage("النسبة"));
    }

    private static ViewDataDictionary ViewData(ServiceProvider services, Form form, params (string Field, string Error)[] errors)
    {
        var state = new ModelStateDictionary();
        foreach (var (field, error) in errors)
            state.AddModelError(field, error);
        return new ViewDataDictionary<Form>(services.GetRequiredService<IModelMetadataProvider>(), state) { Model = form };
    }

    private static DefaultHttpContext Http(string method) => new() { Request = { Method = method } };

    [Fact]
    public void A_refusal_no_field_and_no_summary_shows_is_said_once_by_its_name()
    {
        using var services = Services();
        var viewData = ViewData(services, new Form(),
            ("Name", "الاسم مطلوب"), ("Percent", "غير مسموحة"), ("Line.Count", "العدد: القيمة بين 1 و50"), ("", "لا صلاحية"), ("Gone", ""), ("Gone2", ""));

        var http = Http("POST");
        RefusalsShown.Field(http, "Name");
        Assert.Equal(
            // What belongs to no field stands first.
            ["لا صلاحية", "القيمة المكتوبة غير مقروءة", "النسبة: غير مسموحة", "العدد: القيمة بين 1 و50"],
            RefusalsShown.Unsaid(http, viewData));
        // A summary of the whole form shows what belongs to no field.
        RefusalsShown.Field(http, string.Empty);
        Assert.DoesNotContain("لا صلاحية", RefusalsShown.Unsaid(http, viewData));
        RefusalsShown.All(http);
        Assert.Empty(RefusalsShown.Unsaid(http, viewData));

        // A page that is only opened saved nothing and refused nothing.
        Assert.Empty(RefusalsShown.Unsaid(Http("GET"), viewData));
        Assert.Empty(RefusalsShown.Unsaid(Http("POST"), ViewData(services, new Form())));
    }

    public sealed class Picked
    {
        [Display(Name = "الموظف")]
        [HrLookup(HrLookupKind.Employee)]
        public Guid? EmployeeId { get; set; }
    }

    [Fact]
    public void A_picker_says_its_refusal_at_the_field_and_the_page_does_not_say_it_again()
    {
        using var services = Services();
        var provider = services.GetRequiredService<IModelMetadataProvider>();
        var state = new ModelStateDictionary();
        state.AddModelError("row.EmployeeId", "الموظف: القيمة المختارة غير موجودة.");
        var viewData = new ViewDataDictionary<Picked>(provider, state) { Model = new Picked(), TemplateInfo = { HtmlFieldPrefix = "row" } };
        var http = Http("POST");
        http.RequestServices = services;
        var view = new ViewContext { ViewData = viewData, HttpContext = http, ValidationMessageElement = "span" };
        var output = new TagHelperOutput("hr-picker", [], (_, _) => Task.FromResult<TagHelperContent>(new DefaultTagHelperContent()));
        Assert.Single(RefusalsShown.Unsaid(http, viewData));

        new HrPickerTagHelper(services.GetRequiredService<IHtmlGenerator>())
        {
            For = new ModelExpression("EmployeeId", provider.GetModelExplorerForType(typeof(Picked), viewData.Model).GetExplorerForProperty("EmployeeId")),
            ViewContext = view
        }.Process(new TagHelperContext([], new Dictionary<object, object>(), "x"), output);

        using var writer = new StringWriter();
        output.PostElement.WriteTo(writer, System.Text.Encodings.Web.HtmlEncoder.Default);
        Assert.Contains("القيمة المختارة غير موجودة", System.Net.WebUtility.HtmlDecode(writer.ToString()), StringComparison.Ordinal);
        Assert.Equal("row.EmployeeId", output.Attributes["name"].Value);
        Assert.Empty(RefusalsShown.Unsaid(http, viewData));
    }

    private static TagHelperAttributeList Limits(ServiceProvider services, string property, string type, string prefix = "", params TagHelperAttribute[] written)
    {
        var provider = services.GetRequiredService<IModelMetadataProvider>();
        var explorer = provider.GetModelExplorerForType(typeof(Form), new Form()).GetExplorerForProperty(property);
        var viewData = new ViewDataDictionary<Form>(provider, new ModelStateDictionary());
        viewData.TemplateInfo.HtmlFieldPrefix = prefix;
        var output = new TagHelperOutput("input", [new("type", type), .. written], (_, _) => Task.FromResult<TagHelperContent>(new DefaultTagHelperContent()));
        new HrInputLimitsTagHelper { For = new ModelExpression(property, explorer), ViewContext = new ViewContext { ViewData = viewData } }
            .Process(new TagHelperContext([], new Dictionary<object, object>(), "x"), output);
        return output.Attributes;
    }

    private static string? Written(TagHelperAttributeList attributes, string name) => attributes[name]?.Value.ToString();

    [Fact]
    public void A_limit_of_the_model_stands_at_its_field_and_one_the_page_writes_stays()
    {
        using var services = Services();
        var percent = Limits(services, nameof(Form.Percent), "number");
        Assert.Equal(("0", "100"), (Written(percent, "min"), Written(percent, "max")));
        var amount = Limits(services, nameof(Form.Amount), "number");
        Assert.Equal(("0", null), (Written(amount, "min"), Written(amount, "max")));
        var year = Limits(services, nameof(Form.Year), "number");
        Assert.Equal(("2000", $"{DateTime.UtcNow.Year + 5}"), (Written(year, "min"), Written(year, "max")));
        Assert.Equal("10", Written(Limits(services, nameof(Form.Percent), "number", "", new TagHelperAttribute("min", "10")), "min"));
        Assert.Null(Written(Limits(services, nameof(Form.Percent), "text"), "min"));

        Assert.Equal("From", Written(Limits(services, nameof(Form.To), "date"), "data-hr-min-from"));
        Assert.Equal("Lines[2].From", Written(Limits(services, nameof(Form.To), "date", "Lines[2]"), "data-hr-min-from"));
        Assert.Null(Written(Limits(services, nameof(Form.From), "date"), "data-hr-min-from"));
    }

    [Theory]
    [InlineData("٠١٢٣٤٥٦٧٨٩٠", "01234567890")]
    [InlineData(" \u200F۰۱۲۳۴۵۶۷۸۹۰ ", "01234567890")]
    [InlineData("0123 4567890", "0123 4567890")]
    [InlineData(null, "")]
    public void A_typed_national_number_is_read_as_the_sheet_reads_it(string? typed, string read) => Assert.Equal(read, ImportNationalId.Typed(typed));

    [Fact]
    public void The_dates_of_an_employee_are_judged_by_one_rule()
    {
        var today = new DateOnly(2026, 6, 1);
        Assert.Null(EmployeeDateRules.BirthRefusal(today, today));
        Assert.Equal(EmployeeDateRules.BirthInFuture, EmployeeDateRules.BirthRefusal(today.AddDays(1), today));
        Assert.Null(EmployeeDateRules.HireRefusal(new DateOnly(2000, 6, 1), new DateOnly(2015, 6, 1), today));
        Assert.Equal(EmployeeDateRules.HireTooEarly, EmployeeDateRules.HireRefusal(new DateOnly(2000, 6, 1), new DateOnly(2015, 5, 31), today));
        // A hire to come is the form's to accept; a birth that is itself refused says nothing of the hire.
        Assert.Null(EmployeeDateRules.HireRefusal(new DateOnly(2000, 6, 1), today.AddYears(1), today));
        Assert.Null(EmployeeDateRules.HireRefusal(today.AddDays(1), today, today));
    }
}
