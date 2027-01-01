using System.Globalization;
using HRManagement.SharedKernel.Input;
using HRManagement.SharedKernel.MasterData;
using HRManagement.Web.Shared.Models;
using Microsoft.AspNetCore.Mvc.ModelBinding.Metadata;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.AspNetCore.Razor.TagHelpers;

namespace HRManagement.Web.Shared.TagHelpers;

/// <summary>
/// PLAN-85 (P-4): the picker of a field that holds a record or a code. <c>&lt;hr-picker asp-for="LeadInspectorId" /&gt;</c> reads the field's
/// <see cref="HrLookupAttribute"/> or <see cref="HrReferenceAttribute"/> — the declaration the server's check reads — and writes the
/// <c>select</c> that <c>entity-pickers.js</c> knows, the present value as its chosen option, and the field's validation message.
/// A small form or a filter, whose field is a parameter of the action, says the same by attributes:
/// <c>&lt;hr-picker name="assignedTo" lookup="Employee" in-service="true" /&gt;</c>. Without a script the select keeps its present value.
/// </summary>
[HtmlTargetElement("hr-picker", TagStructure = TagStructure.NormalOrSelfClosing)]
public sealed class HrPickerTagHelper(IHtmlGenerator generator) : TagHelper
{
    /// <summary>What a stored value reads before the script has asked for its name; the script knows it by this text.</summary>
    public const string StoredValue = "قيمة محفوظة";

    [HtmlAttributeName("asp-for")]
    public ModelExpression? For { get; set; }

    /// <summary>The posted name, for a parameter of a small form.</summary>
    [HtmlAttributeName("name")]
    public string? Name { get; set; }

    /// <summary>The name other pickers find this one by, for a picker that posts nothing.</summary>
    [HtmlAttributeName("field")]
    public string? Field { get; set; }

    // Not nullable, so that a view writes the member's name alone: lookup="Employee".
    [HtmlAttributeName("lookup")]
    public HrLookupKind Lookup { get => _lookup ?? default; set => _lookup = value; }

    [HtmlAttributeName("reference")]
    public CatalogKind Reference { get => _reference ?? default; set => _reference = value; }

    private HrLookupKind? _lookup;
    private CatalogKind? _reference;

    [HtmlAttributeName("in-service")]
    public bool InService { get; set; }

    [HtmlAttributeName("of-employee")]
    public string? OfEmployee { get; set; }

    [HtmlAttributeName("of-unit")]
    public string? OfUnit { get; set; }

    [HtmlAttributeName("under")]
    public string? Under { get; set; }

    [HtmlAttributeName("not-same-as")]
    public string? NotSameAs { get; set; }

    [HtmlAttributeName("as-of")]
    public string? AsOf { get; set; }

    /// <summary>The present value of a parameter (a filter's).</summary>
    [HtmlAttributeName("value")]
    public object? Value { get; set; }

    /// <summary>How the present value reads, when the page knows it.</summary>
    [HtmlAttributeName("text")]
    public string? Text { get; set; }

    [HtmlAttributeName("placeholder")]
    public string? Placeholder { get; set; }

    /// <summary>What the field says before its parent has a value.</summary>
    [HtmlAttributeName("empty-parent")]
    public string? EmptyParent { get; set; }

    /// <summary>What the field says when nothing fits its parent.</summary>
    [HtmlAttributeName("none")]
    public string? None { get; set; }

    /// <summary>Choose the one option that fits at once; by default where the field follows another and must be filled.</summary>
    [HtmlAttributeName("choose-single")]
    public bool? ChooseSingle { get; set; }

    /// <summary>Offer the ended ones too (a list's filter).</summary>
    [HtmlAttributeName("include-ended")]
    public bool IncludeEnded { get; set; }

    [ViewContext]
    [HtmlAttributeNotBound]
    public ViewContext ViewContext { get; set; } = default!;

    public override void Process(TagHelperContext context, TagHelperOutput output)
    {
        var (lookup, reference) = Declaration();
        var fullName = For is null ? Name : ViewContext.ViewData.TemplateInfo.GetFullHtmlFieldName(For.Name);
        var present = Present();

        output.TagName = "select";
        output.TagMode = TagMode.StartTagAndEndTag;
        Merge(output, "class", "form-select");
        if (!string.IsNullOrEmpty(fullName))
        {
            output.Attributes.SetAttribute("name", fullName);
            if (!output.Attributes.ContainsName("id"))
                output.Attributes.SetAttribute("id", TagBuilder.CreateSanitizedId(fullName, "_"));
        }

        if (Field is not null)
            output.Attributes.SetAttribute("data-hr-field", Field);
        if (For is not null)
            CopyValidation(output);

        Declare(output, lookup, reference, fullName);
        if (Placeholder is not null)
            output.Attributes.SetAttribute("data-placeholder", Placeholder);
        if (IncludeEnded)
            output.Attributes.SetAttribute("data-hr-include-ended", "true");

        output.Content.AppendHtml(new TagBuilder("option") { Attributes = { ["value"] = string.Empty } });
        if (present is not null)
        {
            var option = new TagBuilder("option") { Attributes = { ["value"] = present, ["selected"] = "selected" } };
            option.InnerHtml.Append(!string.IsNullOrWhiteSpace(Text) ? Text : Guid.TryParse(present, out _) ? StoredValue : present);
            output.Content.AppendHtml(option);
        }

        if (For is null)
            return;
        output.PostElement.AppendHtml(generator.GenerateValidationMessage(
            ViewContext, For.ModelExplorer, For.Name, message: null, tag: null, new { @class = "text-danger" }));
        // P-12: said here, so the layout does not say it again.
        RefusalsShown.Field(ViewContext.HttpContext, fullName!);
    }

    private (HrLookupAttribute? Lookup, HrReferenceAttribute? Reference) Declaration()
    {
        if (For is not null)
        {
            var attributes = (For.Metadata as DefaultModelMetadata)?.Attributes.Attributes ?? [];
            var lookup = attributes.OfType<HrLookupAttribute>().FirstOrDefault();
            var reference = attributes.OfType<HrReferenceAttribute>().FirstOrDefault();
            if (lookup is null && reference is null)
                throw new InvalidOperationException(
                    $"<hr-picker asp-for=\"{For.Name}\">: {For.Metadata.ContainerType?.Name}.{For.Metadata.PropertyName} has neither [HrLookup] nor [HrReference].");
            return (lookup, reference);
        }

        if (Name is null && Field is null)
            throw new InvalidOperationException("<hr-picker> needs asp-for, name or field.");
        if (_reference is { } kind)
            return (null, new HrReferenceAttribute(kind) { AsOf = AsOf });
        return _lookup is { } record
            ? (new HrLookupAttribute(record) { InService = InService, OfEmployee = OfEmployee, OfUnit = OfUnit, Under = Under, NotSameAs = NotSameAs }, null)
            : throw new InvalidOperationException($"<hr-picker name=\"{Name ?? Field}\"> needs lookup or reference.");
    }

    private void Declare(TagHelperOutput output, HrLookupAttribute? lookup, HrReferenceAttribute? reference, string? fullName)
    {
        // The fields it names stand beside it: they carry the same prefix.
        var prefix = fullName is not null && fullName.LastIndexOf('.') is var dot and >= 0 ? fullName[..(dot + 1)] : string.Empty;
        if (reference is not null)
        {
            output.Attributes.SetAttribute("data-hr-picker", "reference");
            output.Attributes.SetAttribute("data-hr-kind", reference.Kind.ToString());
            if (reference.AsOf is not null)
                output.Attributes.SetAttribute("data-hr-as-of", prefix + reference.AsOf);
            return;
        }

        output.Attributes.SetAttribute("data-hr-picker", SourceOf(lookup!.Kind));
        if (lookup.InService)
            output.Attributes.SetAttribute("data-hr-in-service", "true");
        if (lookup.NotSameAs is not null)
            output.Attributes.SetAttribute("data-hr-not-same-as", prefix + lookup.NotSameAs);
        if (lookup.Follows is null)
            return;

        output.Attributes.SetAttribute("data-hr-depends-on", prefix + lookup.Follows);
        output.Attributes.SetAttribute("data-hr-param", lookup.OfEmployee is not null ? "ofEmployee" : lookup.OfUnit is not null ? "orgUnitId" : "under");
        output.Attributes.SetAttribute("data-hr-empty-parent",
            EmptyParent ?? (lookup.OfEmployee is not null ? "اختر الموظف أولاً" : lookup.OfUnit is not null ? "اختر الوحدة أولاً" : "اختر الفرع أولاً"));
        output.Attributes.SetAttribute("data-hr-none", None ?? NoneOf(lookup));
        if (ChooseSingle ?? For?.Metadata.IsRequired == true)
            output.Attributes.SetAttribute("data-hr-choose-single", "true");
    }

    /// <summary>The names <c>entity-pickers.js</c> knows the sources by.</summary>
    public static string SourceOf(HrLookupKind kind) => kind switch
    {
        HrLookupKind.Employee => "employee",
        HrLookupKind.OrgUnit => "org-unit",
        HrLookupKind.FundedPosition => "funded-position",
        HrLookupKind.Contract => "contract",
        HrLookupKind.IssuedCard => "issued-card",
        HrLookupKind.RegimeTransition => "regime-transition",
        HrLookupKind.JobCatalogEntry => "job-catalog",
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null)
    };

    private static string NoneOf(HrLookupAttribute lookup) => lookup.Kind switch
    {
        HrLookupKind.OrgUnit when lookup.OfEmployee is not null => "ليس للموظف وحدة في سجله",
        HrLookupKind.OrgUnit => "لا وحدة تحت هذا الفرع",
        HrLookupKind.FundedPosition => "لا منصب في هذه الوحدة",
        HrLookupKind.Contract => "لا عقد لهذا الموظف",
        HrLookupKind.IssuedCard => "لا بطاقة سارية لهذا الموظف",
        HrLookupKind.RegimeTransition => "لا يسمح نظامه الحالي بالانتقال إلى نظام آخر",
        _ => "لا شيء مطابقاً"
    };

    /// <summary>What the form sends back after an error, else what the model holds; an empty one is none.</summary>
    private string? Present()
    {
        var value = For is null
            ? AsText(Value)
            : generator.GetCurrentValues(ViewContext, For.ModelExplorer, For.Name, allowMultiple: false)?.FirstOrDefault() ?? AsText(For.Model);
        return string.IsNullOrWhiteSpace(value) || value == Guid.Empty.ToString("D") ? null : value;
    }

    private static string? AsText(object? value) => Convert.ToString(value, CultureInfo.InvariantCulture);

    /// <summary>The attributes the framework writes on a select of this field: its validation, and the mark of a refused one.</summary>
    private void CopyValidation(TagHelperOutput output)
    {
        var select = generator.GenerateSelect(ViewContext, For!.ModelExplorer, optionLabel: null, For.Name, selectList: [], currentValues: null, allowMultiple: false, htmlAttributes: null);
        foreach (var (name, value) in select.Attributes)
        {
            if (name == "class")
                Merge(output, "class", value);
            else if (!output.Attributes.ContainsName(name))
                output.Attributes.SetAttribute(name, value);
        }
    }

    private static void Merge(TagHelperOutput output, string name, string? value)
    {
        var present = output.Attributes.TryGetAttribute(name, out var attribute) ? Convert.ToString(attribute.Value, CultureInfo.InvariantCulture) : null;
        output.Attributes.SetAttribute(name, string.IsNullOrWhiteSpace(present) ? value : $"{present} {value}");
    }
}

/// <summary>
/// PLAN-85 (D-85-1): beside a text field that holds a name, a picker of employees that posts nothing and writes the chosen name into the
/// field: <c>&lt;hr-name-picker for="FiledBy" /&gt;</c>. A name of somebody who is no employee is still typed.
/// </summary>
[HtmlTargetElement("hr-name-picker", TagStructure = TagStructure.NormalOrSelfClosing)]
public sealed class HrNamePickerTagHelper : TagHelper
{
    /// <summary>The name of the text field.</summary>
    [HtmlAttributeName("for")]
    public string For { get; set; } = string.Empty;

    [HtmlAttributeName("label")]
    public string Label { get; set; } = "اختيار الاسم من الموظفين";

    public override void Process(TagHelperContext context, TagHelperOutput output)
    {
        output.TagName = "select";
        output.TagMode = TagMode.StartTagAndEndTag;
        if (!output.Attributes.ContainsName("class"))
            output.Attributes.SetAttribute("class", "form-select");
        output.Attributes.SetAttribute("data-hr-picker", "employee");
        output.Attributes.SetAttribute("data-hr-fills", For);
        output.Attributes.SetAttribute("data-placeholder", "أو اختر موظفاً ليُكتب اسمه...");
        output.Attributes.SetAttribute("aria-label", Label);
        output.Content.AppendHtml(new TagBuilder("option") { Attributes = { ["value"] = string.Empty } });
    }
}
