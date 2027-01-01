using HRManagement.ServiceDefaults.Input;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Razor.TagHelpers;

namespace HRManagement.Web.Shared.TagHelpers;

/// <summary>
/// PLAN-85 (P-11): a <c>select</c> whose options are an <see cref="HrOptionList"/> gets a search box from fifteen options on, and says under
/// itself when the list does not hold everything. Any other <c>asp-items</c> is left as it is.
/// </summary>
[HtmlTargetElement("select", Attributes = ItemsAttribute)]
public sealed class HrOptionListTagHelper : TagHelper
{
    private const string ItemsAttribute = "asp-items";
    private const string PickerAttribute = "data-hr-picker";

    [HtmlAttributeName(ItemsAttribute)]
    public IEnumerable<SelectListItem>? Items { get; set; }

    public override void Process(TagHelperContext context, TagHelperOutput output)
    {
        if (Items is not HrOptionList list)
            return;
        if (list.Count >= HrOptionList.SearchFrom && !output.Attributes.ContainsName(PickerAttribute))
            output.Attributes.SetAttribute(PickerAttribute, "select");
        if (list.Note is null)
            return;
        var note = new TagBuilder("div");
        note.AddCssClass("form-text");
        note.InnerHtml.Append(list.Note);
        output.PostElement.AppendHtml(note);
    }
}
