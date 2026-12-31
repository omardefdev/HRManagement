namespace HRManagement.SharedKernel.Imports;

/// <summary>PLAN-82: the national number of a row, in every sheet that names an employee by it. It is compared as its hash and shown as four digits.</summary>
public static class ImportNationalId
{
    public const int Length = 11;

    public const string TenDigitsMessage = "الرقم الوطني عشر خانات: يحذف Excel الصفر من أول العمود الرقمي. اجعل العمود نصاً واكتب الرقم كاملاً.";
    public const string NotElevenDigitsMessage = "الرقم الوطني إحدى عشرة خانة من الأرقام.";

    /// <summary>Why the text is no national number, or null.</summary>
    public static string? Refusal(string value) =>
        !value.All(char.IsAsciiDigit) ? NotElevenDigitsMessage : value.Length switch
        {
            Length => null,
            Length - 1 => TenDigitsMessage,
            _ => NotElevenDigitsMessage
        };

    public static string Hash(string value) => PiiMask.Sha256Hex(value);

    /// <summary>The last four characters, or nothing of a text too short to hide the rest.</summary>
    public static string? LastFour(string? value) => value is { Length: > 6 } ? value[^4..] : null;

    /// <summary>A code as a page may show it. Eleven digits may be a national number typed in the wrong column: they are not shown.</summary>
    public static string? ShownCode(string? code) =>
        code is null || (code.Length == Length && code.All(char.IsAsciiDigit)) ? null : code.Length > 50 ? code[..50] : code;
}
