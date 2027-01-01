using System.Text;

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

    /// <summary>PLAN-85 (P-12): a number typed in a form as the sheet reads it: Latin digits, no space around and no invisible direction mark.</summary>
    public static string Typed(string? value)
    {
        var result = new StringBuilder(value?.Length ?? 0);
        foreach (var ch in value ?? string.Empty)
        {
            switch (ch)
            {
                case >= '\u0660' and <= '\u0669':
                    result.Append((char)('0' + (ch - '\u0660')));
                    break;
                case >= '\u06F0' and <= '\u06F9':
                    result.Append((char)('0' + (ch - '\u06F0')));
                    break;
                case '\u200E' or '\u200F' or '\uFEFF' or (>= '\u202A' and <= '\u202E') or (>= '\u2066' and <= '\u2069'):
                    break;
                default:
                    result.Append(ch);
                    break;
            }
        }

        return result.ToString().Trim();
    }

    public static string Hash(string value) => PiiMask.Sha256Hex(value);

    /// <summary>The last four characters, or nothing of a text too short to hide the rest.</summary>
    public static string? LastFour(string? value) => value is { Length: > 6 } ? value[^4..] : null;

    /// <summary>A code as a page may show it. Eleven digits may be a national number typed in the wrong column: they are not shown.</summary>
    public static string? ShownCode(string? code) =>
        code is null || (code.Length == Length && code.All(char.IsAsciiDigit)) ? null : code.Length > 50 ? code[..50] : code;
}
