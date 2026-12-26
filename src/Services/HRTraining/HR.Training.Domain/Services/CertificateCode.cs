using System.Security.Cryptography;
using System.Text;

namespace HR.Training.Domain.Services;

/// <summary>
/// PLAN-80 (P-8, D-TBH-10): a certificate's code — sixteen symbols from the system's cryptographic generator over Crockford's base 32
/// (no I, L, O, U), shown in four groups of four. Nothing of the employee, the course, the day or a counter is in it. A typed code is
/// read ignoring case, spaces and hyphens; anything else is not a code.
/// </summary>
public static class CertificateCode
{
    public const string Alphabet = "0123456789ABCDEFGHJKMNPQRSTVWXYZ";
    public const int Length = 16;
    public const int GroupLength = 4;

    /// <summary>A new random code (upper case, no separators).</summary>
    public static string New() => RandomNumberGenerator.GetString(Alphabet, Length);

    /// <summary>The code in four groups of four: <c>XXXX-XXXX-XXXX-XXXX</c>.</summary>
    public static string Format(string code)
    {
        if (code.Length != Length)
            return code;
        var sb = new StringBuilder(Length + 3);
        for (var i = 0; i < Length; i++)
        {
            if (i > 0 && i % GroupLength == 0)
                sb.Append('-');
            sb.Append(code[i]);
        }
        return sb.ToString();
    }

    /// <summary>The code a visitor typed, upper case and without spaces or hyphens; false for anything that is not a code.</summary>
    public static bool TryNormalize(string? typed, out string code)
    {
        code = string.Empty;
        if (string.IsNullOrEmpty(typed) || typed.Length > 64)
            return false;
        var sb = new StringBuilder(Length);
        foreach (var c in typed)
        {
            if (c is ' ' or '-' or '\t')
                continue;
            var upper = char.ToUpperInvariant(c);
            if (Alphabet.IndexOf(upper) < 0 || sb.Length == Length)
                return false;
            sb.Append(upper);
        }
        if (sb.Length != Length)
            return false;
        code = sb.ToString();
        return true;
    }

    /// <summary>The holder's masked name: each word's first letter followed by «***»; null for an empty name.</summary>
    public static string? MaskName(string? fullName)
    {
        if (string.IsNullOrWhiteSpace(fullName))
            return null;
        var words = fullName.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var masked = string.Join(' ', words.Select(w => new System.Globalization.StringInfo(w).SubstringByTextElements(0, 1) + "***"));
        return masked.Length > 200 ? masked[..200] : masked;
    }
}
