using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.Globalization;
using Microsoft.AspNetCore.Mvc.DataAnnotations;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.ModelBinding.Metadata;
using Microsoft.Extensions.Localization;

namespace HRManagement.ServiceDefaults.Localization;

/// <summary>
/// PLAN-85 (P-12): the sentence of every refusal nobody wrote one for, in Arabic and by the field's name, once for all services. The server's
/// answer and the browser's <c>data-val-*</c> read the same one. A sentence written at a field is never replaced.
/// </summary>
public static class HrFieldSentences
{
    public const string Required = "{0} مطلوب";
    public const string Unreadable = "{0}: القيمة المكتوبة غير مقروءة";
    public const string NotANumber = "{0}: اكتب رقماً";
    private const string NotValid = "{0}: القيمة غير صحيحة";

    /// <summary>What stands for a field that has no name for people.</summary>
    private const string NoName = "القيمة";

    /// <summary>Gives the attribute its Arabic sentence, when it says nothing of its own.</summary>
    public static void Give(ValidationAttribute attribute)
    {
        if (attribute.ErrorMessageResourceName is not null || attribute.ErrorMessageResourceType is not null || Spoken(attribute) || SentenceOf(attribute) is not { } sentence)
            return;
        attribute.ErrorMessage = sentence;
    }

    /// <summary>Some of the framework's attributes carry its English sentence as if it were written at the field.</summary>
    private static bool Spoken(ValidationAttribute attribute) => attribute.ErrorMessage is { } own && own != attribute switch
    {
        EmailAddressAttribute => new EmailAddressAttribute().ErrorMessage,
        PhoneAttribute => new PhoneAttribute().ErrorMessage,
        UrlAttribute => new UrlAttribute().ErrorMessage,
        CreditCardAttribute => new CreditCardAttribute().ErrorMessage,
        FileExtensionsAttribute => new FileExtensionsAttribute().ErrorMessage,
        CompareAttribute => new CompareAttribute("x").ErrorMessage,
        _ => null
    };

    private static string? SentenceOf(ValidationAttribute attribute) => attribute switch
    {
        RequiredAttribute => Required,
        StringLengthAttribute { MinimumLength: > 0 } => "{0}: بين {2} و{1} حرفاً",
        StringLengthAttribute => "{0}: {1} حرفاً على الأكثر",
        LengthAttribute => "{0}: الطول بين {1} و{2}",
        MaxLengthAttribute => "{0}: {1} حرفاً على الأكثر",
        MinLengthAttribute => "{0}: {1} أحرف على الأقل",
        RangeAttribute range => RangeSentence(range),
        RegularExpressionAttribute => "{0}: القيمة ليست بالصيغة المطلوبة",
        EmailAddressAttribute => "{0}: البريد الإلكتروني غير صحيح",
        PhoneAttribute => "{0}: رقم الهاتف غير صحيح",
        UrlAttribute => "{0}: الرابط غير صحيح",
        CompareAttribute => "{0} لا يطابق {1}",
        FileExtensionsAttribute => "{0}: الأنواع المقبولة {1}",
        AllowedValuesAttribute or DeniedValuesAttribute => "{0}: اختر من القائمة",
        // An attribute of this system says its own sentence; the framework's others get the general one.
        _ => attribute.GetType().Namespace == typeof(ValidationAttribute).Namespace ? NotValid : null
    };

    /// <summary>The limits as they are typed, in figures; a limit that is only the type's own end is not said.</summary>
    private static string RangeSentence(RangeAttribute range)
    {
        var (min, max) = (Limit(range.Minimum), Limit(range.Maximum));
        return (min, max) switch
        {
            ({ } from, { } to) => $"{{0}}: القيمة بين {from} و{to}",
            ({ } from, null) => $"{{0}}: القيمة {from} فأكثر",
            (null, { } to) => $"{{0}}: القيمة {to} فأقل",
            _ => "{0}: القيمة بين {1} و{2}"
        };
    }

    /// <summary>A limit of a <see cref="RangeAttribute"/> as a number field writes it; null for the end of a number's type, and for what is no number.</summary>
    public static string? Limit(object? limit)
    {
        var text = Convert.ToString(limit, CultureInfo.InvariantCulture);
        if (!double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var number) || Math.Abs(number) >= int.MaxValue)
            return null;
        return text;
    }

    /// <summary>The name people read for a property or a parameter, or the neutral word.</summary>
    internal static string NameOf(IReadOnlyList<object> attributes) =>
        attributes.OfType<DisplayAttribute>().Select(d => d.GetName()).FirstOrDefault(n => !string.IsNullOrWhiteSpace(n))
        ?? attributes.OfType<DisplayNameAttribute>().Select(d => d.DisplayName).FirstOrDefault(n => !string.IsNullOrWhiteSpace(n))
        ?? NoName;

    /// <summary>The eleven sentences of model binding. The framework tells some of them no name, so each field gets a set that knows its own.</summary>
    internal static void Speak(DefaultModelBindingMessageProvider messages, string name)
    {
        string Say(string sentence, string? told = null) =>
            string.Format(CultureInfo.InvariantCulture, sentence, name != NoName || string.IsNullOrWhiteSpace(told) ? name : told);

        messages.SetMissingBindRequiredValueAccessor(told => Say(Required, told));
        messages.SetMissingKeyOrValueAccessor(() => Say(Required));
        messages.SetMissingRequestBodyRequiredValueAccessor(() => "لم تصل أي بيانات مع الطلب");
        messages.SetValueMustNotBeNullAccessor(_ => Say(Required));
        messages.SetAttemptedValueIsInvalidAccessor((_, told) => Say(Unreadable, told));
        messages.SetNonPropertyAttemptedValueIsInvalidAccessor(_ => Say(Unreadable));
        messages.SetUnknownValueIsInvalidAccessor(told => Say(Unreadable, told));
        messages.SetNonPropertyUnknownValueIsInvalidAccessor(() => Say(Unreadable));
        messages.SetValueIsInvalidAccessor(_ => Say(NotValid));
        messages.SetValueMustBeANumberAccessor(told => Say(NotANumber, told));
        messages.SetNonPropertyValueMustBeANumberAccessor(() => Say(NotANumber));
    }
}

/// <summary>Runs after the framework's own provider, which has put the attributes of a field, its implicit «required» among them, where this one reads them.</summary>
internal sealed class HrFieldSentenceProvider : IValidationMetadataProvider, IBindingMetadataProvider
{
    public void CreateValidationMetadata(ValidationMetadataProviderContext context)
    {
        foreach (var attribute in context.ValidationMetadata.ValidatorMetadata.OfType<ValidationAttribute>())
            HrFieldSentences.Give(attribute);
    }

    public void CreateBindingMetadata(BindingMetadataProviderContext context)
    {
        if (context.Key.MetadataKind == ModelMetadataKind.Type)
            return;
        var messages = new DefaultModelBindingMessageProvider();
        HrFieldSentences.Speak(messages, HrFieldSentences.NameOf(context.Attributes));
        context.BindingMetadata.ModelBindingMessageProvider = messages;
    }
}

/// <summary>The «required» the framework writes into a page for a number or a date that may not be empty has no attribute at the field: it gets its sentence here.</summary>
internal sealed class HrFieldSentenceAdapters : IValidationAttributeAdapterProvider
{
    private readonly ValidationAttributeAdapterProvider _framework = new();

    public IAttributeAdapter? GetAttributeAdapter(ValidationAttribute attribute, IStringLocalizer? stringLocalizer)
    {
        HrFieldSentences.Give(attribute);
        return _framework.GetAttributeAdapter(attribute, stringLocalizer);
    }
}
