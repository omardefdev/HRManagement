using HRManagement.Web.Shared.Models;
using Microsoft.AspNetCore.Html;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace HRManagement.Web.Shared.Html;

/// <summary>PLAN-85 (P-12): a field's refusals for a form that writes its fields by name, noted as the validation span of a bound one is.</summary>
public static class HrRefusalHtmlExtensions
{
    public static IHtmlContent HrValidationMessage(this IHtmlHelper html, string name)
    {
        RefusalsShown.Field(html.ViewContext.HttpContext, html.ViewData.TemplateInfo.GetFullHtmlFieldName(name));
        return html.ValidationMessage(name, null, new { @class = "text-danger d-block" }, null);
    }
}
