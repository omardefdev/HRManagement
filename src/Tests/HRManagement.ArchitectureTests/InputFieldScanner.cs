using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using HRManagement.ServiceDefaults;
using HRManagement.ServiceDefaults.Input;
using HRManagement.SharedKernel.Input;
using HRManagement.TestSupport;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace HRManagement.ArchitectureTests;

/// <summary>One defect of a form's field: its rule, the view and the line (or the action) it stands at, and the field.</summary>
public sealed record InputFinding(string Rule, string Place, string Field, int Line = 0)
{
    /// <summary>What an exception names: the line of a view moves, the field does not.</summary>
    public string Key => $"{Rule} | {Place} | {Field}";

    public override string ToString() => Line == 0 ? Key : $"{Rule} | {Place}:{Line} | {Field}";
}

/// <summary>A form of a view: where it posts, as far as the view says it, and the fields written in it and in the partials it holds.</summary>
public sealed record ViewForm(string View, int Line, string? Controller, string? Action, bool Posts, IReadOnlyList<ViewField> Fields);

/// <summary>A field: its tag and type, the name it is posted under, and the property its <c>asp-for</c> names.</summary>
public sealed record ViewField(string View, int Line, string Tag, string? Type, string Name, PropertyInfo? Property, string Markup);

/// <summary>Where a posted name arrives: the parameter or the property, and its type.</summary>
public sealed record PostedTarget(ICustomAttributeProvider Member, Type Type, string Place);

/// <summary>
/// PLAN-85 (P-13): reads the forms of every view and the actions they reach, and finds a field where an id or a code is typed, a picker that
/// says something else than the server checks, a refusal no action reads, a prefix nobody binds, a label that asks for an identifier, and a list
/// that is cut without a word. The rules are text heuristics over Razor and C#; <c>GuardSelfTests</c> plants a defect for each one.
/// </summary>
public static partial class InputFieldScanner
{
    public const string TypedId = "typed-id";
    public const string TypedCode = "typed-code";
    public const string UndeclaredCode = "undeclared-code";
    public const string UnreadRefusal = "unread-refusal";
    public const string OtherDeclaration = "other-declaration";
    public const string DeadForm = "dead-form";
    public const string AsksForAnId = "asks-for-an-id";
    public const string CutList = "cut-list";

    /// <summary>The names a code of the reference goes by, each with its kind (<c>CatalogKind</c>).</summary>
    public static readonly IReadOnlyDictionary<string, string> CodeNames = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        ["JobClassificationCode"] = "JobClassification",
        ["ClassificationCode"] = "JobClassification",
        ["GradeCode"] = "Grade",
        ["GeographyCode"] = "Geography",
        ["GovernorateCode"] = "Geography",
        ["LocationCode"] = "Geography",
        ["AgencyCode"] = "Agency",
        ["QualificationCode"] = "Qualification",
        ["EducationLevelCode"] = "Qualification",
        ["BankCode"] = "Bank",
        ["Currency"] = "Currency",
        ["CurrencyCode"] = "Currency",
        ["SalaryComponentCode"] = "SalaryComponent",
        ["ComponentCode"] = "SalaryComponent",
        ["DocumentTypeCode"] = "DocumentType",
        ["DocTypeCode"] = "DocumentType",
        ["ContractTypeCode"] = "ContractType",
        ["MovementTypeCode"] = "MovementType",
        ["ServiceTypeCode"] = "ServiceType"
    };

    /// <summary>A reader of views: the repository's, or a planted one.</summary>
    public sealed record Views(Func<string, string?> Read)
    {
        public static readonly Views Repository = new(path =>
        {
            var full = global::System.IO.Path.Combine(RepoPaths.Root, path);
            return global::System.IO.File.Exists(full) ? global::System.IO.File.ReadAllText(full, Encoding.UTF8) : null;
        });
    }

    // ---- The forms of a view ----------------------------------------------------------------------------------------------------------

    /// <summary>Every form of a view with its fields; a field that stands in no form comes in a form without a line.</summary>
    public static IReadOnlyList<ViewForm> Forms(string view, Views views, Type? modelType = null)
    {
        if (views.Read(view) is not { } raw)
            return [];
        var text = InterfaceTextScanner.StripComments(raw);
        var forms = new List<ViewForm>();
        var loose = new List<ViewField>();
        (int Index, string Attributes, List<ViewField> Fields)? open = null;
        modelType ??= InterfaceTextScanner.ResolveModelType(text);
        foreach (Match tag in TagRegex().Matches(text))
        {
            var (closing, name, attributes) = (tag.Groups["close"].Length > 0, tag.Groups["name"].Value.ToLowerInvariant(), tag.Groups["attributes"].Value);
            if (name == "form")
            {
                if (open is { } done)
                    forms.Add(FormOf(view, text, done.Index, done.Attributes, done.Fields));
                open = closing ? null : (tag.Index, attributes, []);
                continue;
            }

            if (!closing)
                (open?.Fields ?? loose).AddRange(FieldsOf(view, text, tag.Index, name, attributes, modelType, string.Empty, views, 0));
        }

        if (open is { } last)
            forms.Add(FormOf(view, text, last.Index, last.Attributes, last.Fields));
        foreach (Match call in PartialCallRegex().Matches(text))
        {
            // Html.PartialAsync("_Fields", …): of the form it stands in.
            var inner = PartialFields(view, call.Groups["name"].Value, string.Empty, views, 0);
            var form = forms.FindIndex(f => f.Line <= LineOf(text, call.Index) && LineOf(text, Math.Max(0, text.IndexOf("</form", OffsetOf(text, f.Line), StringComparison.OrdinalIgnoreCase))) >= LineOf(text, call.Index));
            if (form >= 0)
                forms[form] = forms[form] with { Fields = [.. forms[form].Fields, .. inner] };
        }

        if (loose.Count > 0)
            forms.Add(new ViewForm(view, 0, null, null, true, loose));
        return forms;
    }

    private static IEnumerable<ViewField> FieldsOf(
        string view, string text, int index, string tag, string attributes, Type? modelType, string prefix, Views views, int depth)
    {
        if (tag == "partial")
            return Attribute(attributes, "name") is { } partial && depth < 3
                ? PartialFields(view, partial, Join(prefix, Attribute(attributes, "for")), views, depth + 1)
                : [];
        var bound = Attribute(attributes, "asp-for");
        var property = bound is null ? null : modelType is null ? null : InterfaceTextScanner.WalkProperty(modelType, FieldPath(bound));
        var name = Attribute(attributes, "name") ?? (bound is null ? null : Join(prefix, FieldPath(bound)));
        return name is null
            ? []
            : [new ViewField(view, LineOf(text, index), tag, Attribute(attributes, "type")?.ToLowerInvariant(), name, property, attributes)];
    }

    /// <summary>The fields a partial adds to the form that holds it: those outside its own forms, and those of the partials inside it.</summary>
    private static List<ViewField> PartialFields(string view, string partial, string prefix, Views views, int depth)
    {
        if (depth > 3 || PartialPath(view, partial, views) is not { } path || views.Read(path) is not { } raw)
            return [];
        var text = InterfaceTextScanner.StripComments(raw);
        var modelType = InterfaceTextScanner.ResolveModelType(text);
        var fields = new List<ViewField>();
        var inForm = false;
        foreach (Match tag in TagRegex().Matches(text))
        {
            var name = tag.Groups["name"].Value.ToLowerInvariant();
            if (name == "form")
                inForm = tag.Groups["close"].Length == 0;
            else if (!inForm && tag.Groups["close"].Length == 0)
                fields.AddRange(FieldsOf(path, text, tag.Index, name, tag.Groups["attributes"].Value, modelType, prefix, views, depth));
        }

        return fields;
    }

    private static string? PartialPath(string view, string partial, Views views)
    {
        var project = view[..(view.IndexOf("/Views/", StringComparison.Ordinal) is var at and >= 0 ? at : 0)];
        if (partial.StartsWith("~/", StringComparison.Ordinal) || partial.StartsWith('/'))
            return $"{project}/{partial.TrimStart('~').TrimStart('/')}";
        string[] places = [$"{view[..view.LastIndexOf('/')]}/{partial}.cshtml", $"{project}/Views/Shared/{partial}.cshtml", $"src/Shared/HRManagement.Web.Shared/Views/Shared/{partial}.cshtml"];
        return places.FirstOrDefault(p => views.Read(p) is not null);
    }

    private static ViewForm FormOf(string view, string text, int index, string attributes, IReadOnlyList<ViewField> fields)
    {
        var (controller, action) = (Attribute(attributes, "asp-controller"), Attribute(attributes, "asp-action"));
        var address = Attribute(attributes, "action");
        var method = Attribute(attributes, "method");
        // The tag helper posts a form that says neither its method nor a plain address.
        var posts = method is null ? address is null || attributes.Contains("asp-", StringComparison.Ordinal) : method.Equals("post", StringComparison.OrdinalIgnoreCase);
        if (address is not null && UrlActionRegex().Match(attributes) is { Success: true } url)
            (action, controller) = (url.Groups["action"].Value, url.Groups["controller"].Success ? url.Groups["controller"].Value : null);
        else if (ChoiceRegex().Match(attributes) is { Success: true } choice)
            action = string.Join('|', WordRegex().Matches(choice.Groups["choice"].Value).Select(m => m.Groups["word"].Value));
        else if (address is not null && action is null)
        {
            // A plain address: /Controller/Action, or the gateway's /ui/{service}/Controller/Action.
            var parts = address.Split('?')[0].Split('/', StringSplitOptions.RemoveEmptyEntries).SkipWhile(p => p == "ui").ToList();
            (controller, action) = address.Contains('@', StringComparison.Ordinal) || parts.Count < 2 ? ("?", "?") : (parts[^2], parts[^1]);
        }

        // Without a word the form goes to the page's own address: the view's folder and name.
        controller ??= ControllerOf(view);
        if (action is null && !ViewNameOf(view).StartsWith('_'))
            action = ViewNameOf(view);
        return new ViewForm(view, LineOf(text, index), controller, action, posts, fields);
    }

    private static string? ControllerOf(string view) => view.Split('/') is { Length: >= 2 } parts && parts[^2] != "Shared" ? parts[^2] : null;

    private static string ViewNameOf(string view) => global::System.IO.Path.GetFileNameWithoutExtension(view);

    private static string Join(string prefix, string? path) => string.IsNullOrEmpty(path) ? prefix : prefix.Length == 0 ? path : $"{prefix}.{path}";

    /// <summary><c>@Model.Lines[i].Grade</c> and <c>Lines[i].Grade</c> name the same field.</summary>
    private static string FieldPath(string expression)
    {
        var path = expression.TrimStart('@').Trim('(', ')');
        return path.StartsWith("Model.", StringComparison.Ordinal) ? path["Model.".Length..] : path;
    }

    private static string? Attribute(string attributes, string name) =>
        Regex.Match(attributes, $"(?<![\\w-]){Regex.Escape(name)}\\s*=\\s*(?:\"(?<value>[^\"]*)\"|'(?<value>[^']*)')") is { Success: true } found ? found.Groups["value"].Value : null;

    private static int LineOf(string text, int index) => text.AsSpan(0, index).Count('\n') + 1;

    private static int OffsetOf(string text, int line)
    {
        var offset = 0;
        for (var at = 1; at < line; at++)
            offset = text.IndexOf('\n', offset) + 1;
        return offset;
    }

    // ---- The action behind a form -----------------------------------------------------------------------------------------------------

    /// <summary>The actions a form reaches: one, or the overloads of its name; none when the view does not say it in a way this can read.</summary>
    public static IReadOnlyList<ActionInfo> ActionsOf(ViewForm form, IReadOnlyList<ActionInfo> actions) =>
        form.Action is null ? [] : actions.Where(a =>
            a.ControllerName.Equals(form.Controller, StringComparison.OrdinalIgnoreCase)
            && form.Action.Split('|').Contains(a.Method.GetCustomAttribute<ActionNameAttribute>()?.Name ?? a.Method.Name, StringComparer.OrdinalIgnoreCase)
            && (form.Posts ? a.Verbs.Contains("POST") || a.Verbs.Count == 0 : a.Verbs.Count == 0 || a.Verbs.Contains("GET")))
            // A page's opening and its save share a name: the form posts to the one that takes a post.
            .GroupBy(a => a.Verbs.Contains("POST")).OrderByDescending(g => g.Key == form.Posts).FirstOrDefault()?.ToList() ?? [];

    private static string? ExplicitName(ParameterInfo parameter) =>
        parameter.GetCustomAttributes(inherit: true).OfType<IModelNameProvider>().FirstOrDefault(n => !string.IsNullOrEmpty(n.Name))?.Name;

    /// <summary>The parameter or the property a posted name arrives in, by MVC's own rule of prefixes.</summary>
    public static PostedTarget? TargetOf(ActionInfo action, string name)
    {
        var parts = IndexRegex().Replace(name, string.Empty).Split('.');
        // «Items.Index» tells the binder which rows of a list were posted: it arrives where the list does.
        if (parts is [.., _, "Index"])
            parts = parts[..^1];
        foreach (var parameter in action.Method.GetParameters())
        {
            var model = ElementOf(parameter.ParameterType);
            var written = ExplicitName(parameter);
            if (parts[0].Equals(written ?? parameter.Name, StringComparison.OrdinalIgnoreCase))
            {
                if (parts.Length == 1)
                    return new PostedTarget(parameter, model, $"{action.Key}({parameter.Name})");
                if (OrgScopeIds.IsModel(model) && Walk(model, parts[1..]) is { } inside)
                    return inside;
            }

            if (written is null && OrgScopeIds.IsModel(model) && Walk(model, parts) is { } found)
                return found;
        }

        return null;
    }

    private static PostedTarget? Walk(Type model, string[] parts)
    {
        PropertyInfo? property = null;
        var type = model;
        foreach (var part in parts)
        {
            property = type.GetProperties(BindingFlags.Public | BindingFlags.Instance).FirstOrDefault(p => p.Name.Equals(part, StringComparison.OrdinalIgnoreCase));
            if (property is null)
                return null;
            type = ElementOf(property.PropertyType);
        }

        return property is null ? null : new PostedTarget(property, type, $"{property.DeclaringType!.Name}.{property.Name}");
    }

    /// <summary>What a value, a nullable one or a list of them holds.</summary>
    private static Type ElementOf(Type type)
    {
        type = Nullable.GetUnderlyingType(type) ?? type;
        if (type == typeof(string) || !typeof(global::System.Collections.IEnumerable).IsAssignableFrom(type))
            return type;
        var element = type.IsArray ? type.GetElementType()! : type.IsGenericType ? type.GetGenericArguments()[0] : type;
        return Nullable.GetUnderlyingType(element) ?? element;
    }

    private static T? Declared<T>(ICustomAttributeProvider member) where T : Attribute =>
        member is PropertyInfo property ? PickedFieldSlots.AttributeOf<T>(property) : member.GetCustomAttributes(typeof(T), inherit: true).OfType<T>().FirstOrDefault();

    // ---- The rules of a field ---------------------------------------------------------------------------------------------------------

    /// <summary>The defects of one view's fields, and its forms whose action could not be found.</summary>
    public static (IReadOnlyList<InputFinding> Findings, IReadOnlyList<ViewForm> Unresolved) ScanView(
        string view, Views views, IReadOnlyList<ActionInfo> actions, Type? modelType = null)
    {
        var findings = new List<InputFinding>();
        var unresolved = new List<ViewForm>();
        foreach (var form in Forms(view, views, modelType))
        {
            var reached = form.Line == 0 ? [] : ActionsOf(form, actions);
            if (reached.Count == 0 && form.Line > 0)
                unresolved.Add(form);
            foreach (var field in form.Fields)
                findings.AddRange(Of(form, field, reached));
        }

        var text = InterfaceTextScanner.StripComments(views.Read(view) ?? string.Empty);
        foreach (Match label in LabelRegex().Matches(text))
            if (IdWordRegex().IsMatch(label.Groups["text"].Value))
                findings.Add(new InputFinding(AsksForAnId, view, InnerTagRegex().Replace(label.Groups["text"].Value, string.Empty).Trim(), LineOf(text, label.Index)));
        return (findings.DistinctBy(f => (f.Key, f.Line)).ToList(), unresolved);
    }

    private static IEnumerable<InputFinding> Of(ViewForm form, ViewField field, IReadOnlyList<ActionInfo> actions)
    {
        InputFinding Found(string rule, string what) => new(rule, field.View, what, field.Line);
        var target = actions.Select(a => TargetOf(a, field.Name)).FirstOrDefault(t => t is not null)
                     ?? (field.Property is { } own ? new PostedTarget(own, ElementOf(own.PropertyType), $"{own.DeclaringType!.Name}.{own.Name}") : null);
        var last = IndexRegex().Replace(field.Name, string.Empty).Split('.')[^1];
        var lookup = target is null ? null : Declared<HrLookupAttribute>(target.Member);
        var reference = target is null ? null : Declared<HrReferenceAttribute>(target.Member);

        if (Typed(field, target))
        {
            if (target?.Type == typeof(Guid) || IdNameRegex().IsMatch(last))
                yield return Found(TypedId, field.Name);
            else if (lookup is not null || reference is not null)
                yield return Found(TypedCode, field.Name);
            else if (CodeNameRegex().IsMatch(last))
                yield return Found(UndeclaredCode, field.Name);
        }

        if (Attribute(field.Markup, "placeholder") is { } placeholder && IdWordRegex().IsMatch(placeholder))
            yield return Found(AsksForAnId, placeholder);
        if (Attribute(field.Markup, "type") != "hidden" && (field.Property ?? target?.Member) is { } named
            && Declared<global::System.ComponentModel.DataAnnotations.DisplayAttribute>(named)?.GetName() is { } display && IdWordRegex().IsMatch(display))
            yield return Found(AsksForAnId, display);

        if (PickerOf(field) is { } picker && actions.Count > 0)
        {
            var declared = lookup is not null ? Text(lookup) : reference is not null ? Text(reference) : null;
            // A <select> of an older form on a field that declares nothing is checked by its scope alone (the prompt's P-6 leaves it so).
            if (declared is null ? form.Posts && picker.Written : form.Posts ? !picker.Agrees(lookup, reference) : !picker.SameKind(lookup, reference))
                yield return Found(OtherDeclaration, $"{field.Name}: the page offers {picker}, the server checks {declared ?? "nothing"}");
        }

        if (form.Posts && actions.Count > 0 && field.Name.Contains('.', StringComparison.Ordinal) && !field.Name.Contains('@', StringComparison.Ordinal)
            && actions.All(a => TargetOf(a, field.Name) is null))
            yield return Found(DeadForm, $"{field.Name}: no parameter of {actions[0].Key} takes it");
    }

    /// <summary>A person types the value: not a list, a date, a box or a hidden field.</summary>
    private static bool Typed(ViewField field, PostedTarget? target)
    {
        if (field.Tag == "textarea")
            return true;
        if (field.Tag != "input" || ReadOnlyRegex().IsMatch(field.Markup))
            return false;
        // Without a type the framework writes one from the property: a box for yes or no, a calendar for a day, text for the rest.
        return field.Type is "text" or "search" or "number"
               || (field.Type is null && target?.Type is var type && type != typeof(bool) && type != typeof(DateOnly) && type != typeof(DateTime));
    }

    /// <summary>What a picker of a page offers, as the page says it.</summary>
    private sealed record Picker(string Source, string? Kind, string? InService, string? OfEmployee, string? OfUnit, string? Under, string? NotSameAs, string? AsOf, bool Written)
    {
        public bool SameKind(HrLookupAttribute? lookup, HrReferenceAttribute? reference) =>
            lookup is not null ? Source == SourceOf(lookup.Kind) : reference is not null && Source == "reference" && (Kind is null || Kind == reference.Kind.ToString());

        public bool Agrees(HrLookupAttribute? lookup, HrReferenceAttribute? reference) => SameKind(lookup, reference) && (!Written || (lookup is not null
            ? (InService == "true") == lookup.InService && OfEmployee == lookup.OfEmployee && OfUnit == lookup.OfUnit && Under == lookup.Under && NotSameAs == lookup.NotSameAs
            : AsOf == reference!.AsOf));

        public override string ToString() => string.Join(", ", new[]
        {
            Kind is null ? Source : $"{Source} {Kind}", InService == "true" ? "in service" : null, OfEmployee is null ? null : $"of {OfEmployee}",
            OfUnit is null ? null : $"in {OfUnit}", Under is null ? null : $"under {Under}", NotSameAs is null ? null : $"not {NotSameAs}", AsOf is null ? null : $"as of {AsOf}"
        }.OfType<string>());
    }

    private static string SourceOf(HrLookupKind kind) => HRManagement.Web.Shared.TagHelpers.HrPickerTagHelper.SourceOf(kind);

    private static string Text(HrLookupAttribute lookup) =>
        new Picker(SourceOf(lookup.Kind), null, lookup.InService ? "true" : null, lookup.OfEmployee, lookup.OfUnit, lookup.Under, lookup.NotSameAs, null, true).ToString();

    private static string Text(HrReferenceAttribute reference) => new Picker("reference", reference.Kind.ToString(), null, null, null, null, null, reference.AsOf, true).ToString();

    private static Picker? PickerOf(ViewField field)
    {
        string? Of(string name) => Attribute(field.Markup, name);
        // <hr-picker asp-for> reads the declaration itself, and throws where there is none.
        if (field.Tag == "hr-picker" && Of("asp-for") is null)
        {
            var source = Of("lookup") is { } lookup && Enum.TryParse<HrLookupKind>(lookup.Split('.')[^1], out var kind) ? SourceOf(kind) : "reference";
            return new Picker(source, Of("reference")?.Split('.')[^1], Of("in-service"), Of("of-employee"), Of("of-unit"), Of("under"), Of("not-same-as"), Of("as-of"), true);
        }

        return field.Tag == "select" && Of("data-hr-picker") is { Length: > 0 } written && !written.Contains('@', StringComparison.Ordinal)
            ? new Picker(written, Of("data-hr-kind"), null, null, null, null, null, null, false)
            : null;
    }

    // ---- The rules of an action -------------------------------------------------------------------------------------------------------

    /// <summary>A parameter or a settable property of a write that is named as a code of the reference and says nothing of it.</summary>
    public static IEnumerable<InputFinding> UndeclaredCodes(IEnumerable<ActionInfo> actions) =>
        from action in actions
        where action.IsWrite
        from parameter in action.Method.GetParameters()
        from member in Codes(parameter.Name!, parameter, parameter.ParameterType, $"{action.Key}({parameter.Name})", 0)
        where Declared<HrReferenceAttribute>(member.Member) is null
        select new InputFinding(UndeclaredCode, member.Place, CodeNames[member.Name]);

    private static IEnumerable<(string Name, ICustomAttributeProvider Member, string Place)> Codes(string name, ICustomAttributeProvider member, Type type, string place, int depth)
    {
        var element = ElementOf(type);
        if (element == typeof(string) && CodeNames.ContainsKey(name))
            yield return (name, member, place);
        if (depth > 3 || !OrgScopeIds.IsModel(element) || member.IsDefined(typeof(FromServicesAttribute), inherit: true))
            yield break;
        // [Bind("A,B")] takes nothing else from a post.
        var taken = member.GetCustomAttributes(inherit: true).OfType<BindAttribute>().FirstOrDefault()?.Include;
        foreach (var property in element.GetProperties(BindingFlags.Public | BindingFlags.Instance)
                     .Where(p => p.SetMethod?.IsPublic == true && p.GetIndexParameters().Length == 0 && !p.IsDefined(typeof(BindNeverAttribute), inherit: true)
                                 && (taken is not { Length: > 0 } || taken.Contains(p.Name, StringComparer.OrdinalIgnoreCase))))
        {
            foreach (var found in Codes(property.Name, property, ElementOf(property.PropertyType) == element ? typeof(string) : property.PropertyType, $"{property.DeclaringType!.Name}.{property.Name}", depth + 1))
                yield return found;
        }
    }

    /// <summary>A write that takes a picked value and whose body reads no refusal: it would save what the check refused.</summary>
    /// <param name="sourceOf">The source of a controller's class.</param>
    public static IEnumerable<InputFinding> UnreadRefusals(IEnumerable<ActionInfo> actions, Func<Type, string?> sourceOf)
    {
        foreach (var action in actions.Where(a => a.IsWrite && PickedFieldSlots.Of(a.Method).Count > 0))
        {
            // [ApiController] answers an invalid request by itself.
            if (action.Controller.IsDefined(typeof(ApiControllerAttribute), inherit: true))
                continue;
            if (sourceOf(action.Controller) is not { } source || !Reads(source, action.Method.Name, action.Method.GetParameters(), 0))
                yield return new InputFinding(UnreadRefusal, action.Key, string.Join(", ", PickedFieldSlots.Of(action.Method).Select(s => s.Name).Distinct()));
        }
    }

    private static bool Reads(string source, string method, IReadOnlyList<ParameterInfo>? parameters, int depth)
    {
        foreach (Match name in Regex.Matches(source, $@"(?<=[\w>\])?]\s+){Regex.Escape(method)}\s*(?=\()"))
        {
            var open = name.Index + name.Length;
            var close = Closing(source, open);
            if (close < 0 || (parameters is not null && !parameters.All(p => Regex.IsMatch(source[open..close], $@"\b{p.Name}\b"))))
                continue;
            var rest = source.AsSpan(close + 1).TrimStart();
            var start = source.Length - rest.Length;
            var end = rest.StartsWith("{") ? Closing(source, start) : rest.StartsWith("=>") ? source.IndexOf(';', start) : -1;
            if (end < 0)
                continue;
            var body = source[start..end];
            if (body.Contains("ModelState.IsValid", StringComparison.Ordinal) || body.Contains("FormRefusal(", StringComparison.Ordinal))
                return true;
            // The save may be a private method of the same class.
            if (depth < 2 && Regex.Matches(body, @"(?<![\w.])(?<called>[A-Z]\w+)\s*\(").Select(c => c.Groups["called"].Value).Distinct()
                    .Any(called => called != method && Reads(source, called, null, depth + 1)))
                return true;
        }

        return false;
    }

    /// <summary>The place of the bracket that closes the one at <paramref name="open"/>; text in quotes is passed over.</summary>
    private static int Closing(string text, int open)
    {
        var depth = 0;
        for (var i = open; i < text.Length; i++)
        {
            switch (text[i])
            {
                case '"' when i == 0 || text[i - 1] != '\'':
                    for (i++; i < text.Length && text[i] != '"'; i++)
                        if (text[i] == '\\')
                            i++;
                    break;
                case '(' or '{' or '[':
                    depth++;
                    break;
                case ')' or '}' or ']':
                    if (--depth == 0)
                        return i;
                    break;
            }
        }

        return -1;
    }

    // ---- The lists --------------------------------------------------------------------------------------------------------------------

    /// <summary>
    /// A list of a page's options that stops at a number without a word: a <c>Take(</c> in the statement that fills a <c>SelectList</c>, or
    /// in the one that reads what the <c>SelectList</c> is made of. <c>HrOptionList</c> reads one more row than it shows, and says so.
    /// </summary>
    public static IEnumerable<InputFinding> CutLists(string path, string source)
    {
        var text = CommentRegex().Replace(source, m => new string(m.Value.Select(c => c == '\n' ? '\n' : ' ').ToArray()));
        var isLookup = global::System.IO.Path.GetFileName(path).Contains("Lookup", StringComparison.Ordinal);
        foreach (Match take in TakeRegex().Matches(text))
        {
            var statement = StatementAt(text, take.Index);
            var made = AssignedRegex().Match(statement) is { Success: true } assigned ? assigned.Groups["name"].Value : null;
            if (OptionsRegex().IsMatch(statement) || (made is not null && Regex.IsMatch(text[take.Index..], $@"SelectList\(\s*{made}\b|\b{made}\s*(?:\.\w+\([^;]*)?\.Select\([^;]*SelectListItem")))
                yield return new InputFinding(CutList, path, Whitespace().Replace(statement, " ").Trim() is { Length: > 110 } cut ? cut[..110] : Whitespace().Replace(statement, " ").Trim(), LineOf(text, take.Index));
        }

        if (!isLookup)
            foreach (Match size in LookupSizeRegex().Matches(text))
                yield return new InputFinding(CutList, path, "LookupMaxPageSize", LineOf(text, size.Index));
    }

    /// <summary>The whole statement around a place, its brackets closed.</summary>
    private static string StatementAt(string text, int index)
    {
        var depth = 0;
        var start = index;
        for (; start > 0; start--)
        {
            var c = text[start - 1];
            if (c is ')' or ']' or '}')
                depth++;
            else if (c is '(' or '[')
                depth = Math.Max(0, depth - 1);
            else if (c == '{' && depth-- <= 0)
                break;
            else if (c == ';' && depth <= 0)
                break;
        }

        depth = 0;
        var end = index;
        for (; end < text.Length; end++)
        {
            if (text[end] is '(' or '{' or '[')
                depth++;
            else if (text[end] is ')' or '}' or ']')
                depth--;
            else if (text[end] == ';' && depth <= 0)
                break;
        }

        return text[start..end];
    }

    [GeneratedRegex("""<(?<close>/?)(?<name>form|input|textarea|select|hr-picker|hr-name-picker|partial)\b(?<attributes>(?:[^>"']|"[^"]*"|'[^']*')*)>""", RegexOptions.IgnoreCase)]
    private static partial Regex TagRegex();

    [GeneratedRegex("""(?:PartialAsync|RenderPartialAsync|Partial)\(\s*"(?<name>[^"]+)"(?:\s*,\s*(?<model>[^)]*))?""")]
    private static partial Regex PartialCallRegex();

    [GeneratedRegex("""Url\.Action\(\s*"(?<action>\w+)"(?:\s*,\s*"(?<controller>\w+)")?""")]
    private static partial Regex UrlActionRegex();

    /// <summary><c>asp-action="@(editing ? "Edit" : "Create")"</c>: one form for two actions.</summary>
    [GeneratedRegex("""asp-action\s*=\s*"@\((?<choice>[^?()]*\?\s*"\w+"\s*:\s*"\w+"\s*)\)""")]
    private static partial Regex ChoiceRegex();

    [GeneratedRegex("""(?<=\?\s*|:\s*)"(?<word>\w+)"?""")]
    private static partial Regex WordRegex();

    [GeneratedRegex(@"\[[^\]]*\]")]
    private static partial Regex IndexRegex();

    [GeneratedRegex(@"^(?:id|ids)$|(?<=[a-z0-9_])Ids?$|^[a-z]\w*(?<=[a-z0-9])Ids?$", RegexOptions.CultureInvariant)]
    private static partial Regex IdNameRegex();

    [GeneratedRegex(@"(?<=^|[a-z0-9])Codes?$|^codes?$")]
    private static partial Regex CodeNameRegex();

    [GeneratedRegex(@"(?<![\w-])(?:readonly|disabled)\b")]
    private static partial Regex ReadOnlyRegex();

    [GeneratedRegex(@"<label\b(?:[^>""']|""[^""]*""|'[^']*')*>(?<text>.*?)</label>", RegexOptions.Singleline | RegexOptions.IgnoreCase)]
    private static partial Regex LabelRegex();

    [GeneratedRegex("<[^>]+>")]
    private static partial Regex InnerTagRegex();

    /// <summary>«معرّف» as a word of its own: «مصرف معرّف» is a bank that is known, and no field is called so.</summary>
    [GeneratedRegex(@"(?<![\p{L}\p{M}])معرّ?ف(?![\p{L}\p{M}])|(?i:\bguid\b)")]
    private static partial Regex IdWordRegex();

    [GeneratedRegex(@"//[^\n]*|/\*.*?\*/", RegexOptions.Singleline)]
    private static partial Regex CommentRegex();

    [GeneratedRegex(@"\.Take\(")]
    private static partial Regex TakeRegex();

    [GeneratedRegex(@"\bSelectList(?:Item)?\b")]
    private static partial Regex OptionsRegex();

    [GeneratedRegex(@"^\s*(?:var|[\w<>,\s\[\]?]+?)\s+(?<name>\w+)\s*=(?!=|>)")]
    private static partial Regex AssignedRegex();

    [GeneratedRegex(@"\bLookupMaxPageSize\b")]
    private static partial Regex LookupSizeRegex();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Whitespace();
}
