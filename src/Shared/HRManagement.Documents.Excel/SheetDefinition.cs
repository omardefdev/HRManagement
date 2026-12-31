namespace HRManagement.Documents.Excel;

/// <summary>What a column holds, which decides how its cells are read and how a template formats them.</summary>
public enum SheetColumnKind
{
    /// <summary>Names, codes and numbers that are not counted (a national number, an account): a text column.</summary>
    Text,

    /// <summary>A date cell, or a text <c>yyyy-MM-dd</c> or <c>dd/MM/yyyy</c>.</summary>
    Date,

    /// <summary>An amount or a count.</summary>
    Number,
}

/// <summary>
/// One column of a sheet. <paramref name="HasList"/>: the template offers values as «الرمز — الاسم», and the reader keeps what stands
/// before « — ». <paramref name="OpenList"/>: a value outside the list may be typed (a unit the same file adds).
/// </summary>
public sealed record SheetColumn(
    string Key,
    string Heading,
    SheetColumnKind Kind = SheetColumnKind.Text,
    bool Mandatory = false,
    bool HasList = false,
    bool OpenList = false,
    double Width = 20)
{
    /// <summary>The heading as a template prints it: a mandatory column is marked.</summary>
    public string TemplateHeading => Mandatory ? Heading + "*" : Heading;
}

/// <summary>A sheet the system knows, and where it is uploaded (for the service that finds another one's sheet in a file).</summary>
public sealed record SheetDefinition(string Name, string UploadedAt, IReadOnlyList<SheetColumn> Columns)
{
    public SheetColumn Column(string key) => Columns.First(c => c.Key == key);
}

/// <summary>A value of a drop-down list: a code with its name, or a name alone.</summary>
public sealed record ListValue(string? Code, string Name)
{
    public const string Separator = " — ";

    public string Text => string.IsNullOrEmpty(Code) ? Name : Code + Separator + Name;
}
