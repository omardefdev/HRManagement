namespace HRManagement.ServiceDefaults;

/// <summary>
/// A value of a request on its way to a log line: one line, of a bounded length, so a caller cannot start a forged line or flood the log
/// (cs/log-forging). A request path that may hold a secret goes through <see cref="PathSegmentRedactor.ForLog"/> instead.
/// </summary>
public static class LogText
{
    public const int MaxLength = 256;

    public static string OneLine(string? text)
    {
        var value = text ?? string.Empty;
        return (value.Length > MaxLength ? value[..MaxLength] : value).ReplaceLineEndings(" ");
    }
}
