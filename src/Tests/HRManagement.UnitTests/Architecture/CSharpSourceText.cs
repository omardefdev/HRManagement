namespace HRManagement.UnitTests.Architecture;

/// <summary>
/// PLAN-65: the code of a C# file without its comments (and, on request, without the content of its string and character
/// literals), with every offset and line kept: removed characters become spaces and newlines stay. A guard that reads C#
/// expressions reads this, so a shell command in a string (<c>"grep … || true"</c>) or a comment is not taken for code.
/// An interpolated string is blanked with its holes: they hold formatting, and the strings inside them are skipped whole.
/// </summary>
internal static class CSharpSourceText
{
    public static string WithoutComments(string text) => Strip(text, blankStrings: false);

    public static string CodeOnly(string text) => Strip(text, blankStrings: true);

    private static string Strip(string text, bool blankStrings)
    {
        var s = text.Replace("\r\n", "\n");
        var output = s.ToCharArray();
        var i = 0;
        while (i < s.Length)
        {
            if (TryComment(s, i, out var commentEnd))
            {
                Blank(output, i, commentEnd);
                i = commentEnd;
                continue;
            }
            if (TryLiteral(s, i, out var contentStart, out var contentEnd, out var literalEnd))
            {
                if (blankStrings)
                    Blank(output, contentStart, contentEnd);
                i = literalEnd;
                continue;
            }
            i++;
        }
        return new string(output);
    }

    private static void Blank(char[] output, int from, int to)
    {
        for (var k = from; k < to && k < output.Length; k++)
        {
            if (output[k] != '\n')
                output[k] = ' ';
        }
    }

    private static bool TryComment(string s, int i, out int end)
    {
        end = i;
        if (i + 1 >= s.Length || s[i] != '/')
            return false;
        if (s[i + 1] == '/')
        {
            var nl = s.IndexOf('\n', i);
            end = nl < 0 ? s.Length : nl;
            return true;
        }
        if (s[i + 1] == '*')
        {
            var close = s.IndexOf("*/", i + 2, StringComparison.Ordinal);
            end = close < 0 ? s.Length : close + 2;
            return true;
        }
        return false;
    }

    /// <summary>
    /// A character or string literal starting at <paramref name="i"/> (prefixes <c>$</c>, <c>@</c>, <c>$@</c>, <c>@$</c>,
    /// <c>$$</c>, raw strings of three quotes or more): the span of its content and the index just after it.
    /// </summary>
    private static bool TryLiteral(string s, int i, out int contentStart, out int contentEnd, out int end)
    {
        contentStart = contentEnd = end = i;
        if (s[i] == '\'')
        {
            var j = i + 1;
            while (j < s.Length && s[j] != '\'' && s[j] != '\n')
                j += s[j] == '\\' ? 2 : 1;
            contentStart = i + 1;
            contentEnd = Math.Min(j, s.Length);
            end = Math.Min(j + 1, s.Length);
            return true;
        }

        if (s[i] != '"' && s[i] != '$' && s[i] != '@')
            return false;
        if ((s[i] == '$' || s[i] == '@') && i > 0 && (char.IsLetterOrDigit(s[i - 1]) || s[i - 1] == '_'))
            return false;

        var p = i;
        var verbatim = false;
        var dollars = 0;
        while (p < s.Length && (s[p] == '$' || s[p] == '@'))
        {
            if (s[p] == '@') verbatim = true;
            else dollars++;
            p++;
        }
        if (p >= s.Length || s[p] != '"')
            return false;

        var quotes = 0;
        while (p + quotes < s.Length && s[p + quotes] == '"')
            quotes++;

        if (quotes >= 3)
        {
            var closing = new string('"', quotes);
            var close = s.IndexOf(closing, p + quotes, StringComparison.Ordinal);
            contentStart = p + quotes;
            contentEnd = close < 0 ? s.Length : close;
            end = close < 0 ? s.Length : close + quotes;
            return true;
        }
        if (quotes == 2)
        {
            contentStart = contentEnd = p + 1;
            end = p + 2;
            return true;
        }

        var k = p + 1;
        while (k < s.Length)
        {
            var c = s[k];
            if (dollars > 0 && c == '{')
            {
                if (k + 1 < s.Length && s[k + 1] == '{')
                {
                    k += 2;
                    continue;
                }
                k = SkipHole(s, k + 1);
                continue;
            }
            if (verbatim)
            {
                if (c == '"' && k + 1 < s.Length && s[k + 1] == '"')
                {
                    k += 2;
                    continue;
                }
                if (c == '"')
                    break;
            }
            else
            {
                if (c == '\\')
                {
                    k += 2;
                    continue;
                }
                if (c == '"' || c == '\n')
                    break;
            }
            k++;
        }
        contentStart = p + 1;
        contentEnd = Math.Min(k, s.Length);
        end = Math.Min(k + 1, s.Length);
        return true;
    }

    /// <summary>The index just after the '}' that closes an interpolation hole, skipping the literals and comments inside it.</summary>
    private static int SkipHole(string s, int i)
    {
        var depth = 0;
        while (i < s.Length)
        {
            if (TryComment(s, i, out var commentEnd))
            {
                i = commentEnd;
                continue;
            }
            if (TryLiteral(s, i, out _, out _, out var literalEnd))
            {
                i = literalEnd;
                continue;
            }
            if (s[i] == '{') depth++;
            else if (s[i] == '}')
            {
                if (depth == 0)
                    return i + 1;
                depth--;
            }
            i++;
        }
        return s.Length;
    }
}
