using HRManagement.ServiceDefaults.Localization;
using HRManagement.SharedKernel.Input;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.AspNetCore.Razor.TagHelpers;
using RangeAttribute = System.ComponentModel.DataAnnotations.RangeAttribute;

namespace HRManagement.Web.Shared.TagHelpers;

/// <summary>
/// PLAN-85 (P-12): a limit is written once, on the model, and stands at the field too: the <c>[Range]</c> of a number and the <c>[HrYear]</c> of a
/// year become its <c>min</c> and <c>max</c>, and a <c>[HrDateNotBefore]</c> date names the field its <c>min</c> follows (<c>shared-ui.js</c>). A limit the page writes stays.
/// </summary>
[HtmlTargetElement("input", Attributes = "asp-for", TagStructure = TagStructure.WithoutEndTag)]
public sealed class HrInputLimitsTagHelper : TagHelper
{
    /// <summary>After <c>InputTagHelper</c> (order -1000), which settles the field's type.</summary>
    public override int Order => 1000;

    [HtmlAttributeName("asp-for")]
    public ModelExpression For { get; set; } = default!;

    [ViewContext]
    [HtmlAttributeNotBound]
    public ViewContext ViewContext { get; set; } = default!;

    public override void Process(TagHelperContext context, TagHelperOutput output)
    {
        var type = output.Attributes["type"]?.Value?.ToString();
        if (type == "number")
        {
            if (For.Metadata.ValidatorMetadata.OfType<RangeAttribute>().FirstOrDefault() is { } range)
            {
                Limit(output, "min", range.Minimum);
                Limit(output, "max", range.Maximum);
            }
            else if (For.Metadata.ValidatorMetadata.OfType<HrYearAttribute>().Any())
            {
                Limit(output, "min", HrYearAttribute.First);
                Limit(output, "max", HrYearAttribute.Last);
            }
        }

        if (type is "date" or "datetime-local" && For.Metadata.ValidatorMetadata.OfType<HrDateNotBeforeAttribute>().FirstOrDefault() is { } date)
        {
            var name = ViewContext.ViewData.TemplateInfo.GetFullHtmlFieldName(For.Name);
            var dot = name.LastIndexOf('.');
            output.Attributes.SetAttribute("data-hr-min-from", dot < 0 ? date.Other : name[..(dot + 1)] + date.Other);
        }
    }

    private static void Limit(TagHelperOutput output, string attribute, object limit)
    {
        if (!output.Attributes.ContainsName(attribute) && HrFieldSentences.Limit(limit) is { } text)
            output.Attributes.SetAttribute(attribute, text);
    }
}
