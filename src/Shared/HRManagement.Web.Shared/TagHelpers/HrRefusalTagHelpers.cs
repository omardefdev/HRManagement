using HRManagement.Web.Shared.Models;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.AspNetCore.Razor.TagHelpers;

namespace HRManagement.Web.Shared.TagHelpers;

/// <summary>PLAN-85 (P-12): notes that the page shows this field's refusals beside the field (<see cref="RefusalsShown"/>). It writes nothing.</summary>
[HtmlTargetElement("span", Attributes = ForAttribute)]
public sealed class HrShownFieldTagHelper : TagHelper
{
    private const string ForAttribute = "asp-validation-for";

    [HtmlAttributeName(ForAttribute)]
    public ModelExpression For { get; set; } = default!;

    [ViewContext]
    [HtmlAttributeNotBound]
    public ViewContext ViewContext { get; set; } = default!;

    public override void Process(TagHelperContext context, TagHelperOutput output) =>
        RefusalsShown.Field(ViewContext.HttpContext, ViewContext.ViewData.TemplateInfo.GetFullHtmlFieldName(For.Name));
}

/// <summary>PLAN-85 (P-12): notes what a summary shows: every refusal, or those of the whole form only.</summary>
[HtmlTargetElement("div", Attributes = SummaryAttribute)]
public sealed class HrShownSummaryTagHelper : TagHelper
{
    private const string SummaryAttribute = "asp-validation-summary";

    [HtmlAttributeName(SummaryAttribute)]
    public ValidationSummary Summary { get; set; }

    [ViewContext]
    [HtmlAttributeNotBound]
    public ViewContext ViewContext { get; set; } = default!;

    public override void Process(TagHelperContext context, TagHelperOutput output)
    {
        if (Summary == ValidationSummary.All)
            RefusalsShown.All(ViewContext.HttpContext);
        else if (Summary == ValidationSummary.ModelOnly)
            RefusalsShown.Field(ViewContext.HttpContext, ViewContext.ViewData.TemplateInfo.HtmlFieldPrefix);
    }
}
