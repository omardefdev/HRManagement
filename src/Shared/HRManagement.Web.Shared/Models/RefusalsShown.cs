using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.ViewFeatures;

namespace HRManagement.Web.Shared.Models;

/// <summary>
/// PLAN-85 (P-12): what a page says of the refusals of its form. Its validation spans and summaries are noted while it is rendered; the layout,
/// rendered after it, says what has an error and was said nowhere.
/// </summary>
public static class RefusalsShown
{
    /// <summary>The sentence of an error that carries none (a value no converter reads).</summary>
    private const string Unreadable = "القيمة المكتوبة غير مقروءة";

    private static readonly object Key = new();

    private sealed class Shown
    {
        public bool All { get; set; }

        public HashSet<string> Fields { get; } = new(StringComparer.OrdinalIgnoreCase);
    }

    private static Shown Of(HttpContext context)
    {
        if (context.Items[Key] is not Shown shown)
            context.Items[Key] = shown = new Shown();
        return shown;
    }

    /// <summary>The page shows this field's errors where the field is.</summary>
    public static void Field(HttpContext context, string name) => Of(context).Fields.Add(name);

    /// <summary>The page shows every error somewhere: a summary of them all, or a dialog.</summary>
    public static void All(HttpContext context) => Of(context).All = true;

    /// <summary>
    /// The refusals nobody showed, each a whole sentence. Nothing for a page that was only opened: a filter that could not be read saved nothing.
    /// </summary>
    public static IReadOnlyList<string> Unsaid(HttpContext context, ViewDataDictionary viewData)
    {
        if (viewData.ModelState.ErrorCount == 0 || HttpMethods.IsGet(context.Request.Method) || HttpMethods.IsHead(context.Request.Method))
            return [];
        var shown = Of(context);
        if (shown.All)
            return [];
        var sentences = new List<string>();
        foreach (var (field, entry) in viewData.ModelState)
        {
            if (entry.Errors.Count == 0 || shown.Fields.Contains(field))
                continue;
            var name = NameOf(viewData.ModelExplorer, field);
            foreach (var error in entry.Errors)
            {
                var sentence = string.IsNullOrWhiteSpace(error.ErrorMessage) ? Unreadable : error.ErrorMessage.Trim();
                sentence = name is null || sentence.Contains(name, StringComparison.Ordinal) ? sentence : $"{name}: {sentence}";
                if (!sentences.Contains(sentence))
                    sentences.Add(sentence);
            }
        }

        return sentences;
    }

    /// <summary>The name of a field for people, read from the page's model along its path; null when it has none.</summary>
    private static string? NameOf(ModelExplorer explorer, string path)
    {
        var metadata = explorer.ModelType == typeof(object) ? null : explorer.Metadata;
        foreach (var part in path.Split('.', StringSplitOptions.RemoveEmptyEntries))
        {
            var bracket = part.IndexOf('[', StringComparison.Ordinal);
            metadata = metadata?.Properties[bracket < 0 ? part : part[..bracket]];
            if (bracket >= 0)
                metadata = metadata?.ElementMetadata;
        }

        return path.Length == 0 || string.IsNullOrWhiteSpace(metadata?.DisplayName) ? null : metadata.DisplayName;
    }
}
