namespace Records.Archive.Infrastructure.Services;

/// <summary>
/// PLAN-81 (P-5, D-81-1): the section <c>Archive</c> of the service's settings. <see cref="SourceClasses"/> maps a source's type to the code of
/// its class in the records matrix; it is written out in <c>appsettings.json</c>, and a type with no row makes no item.
/// </summary>
public sealed class ArchiveSourceClassOptions
{
    public const string SectionName = "Archive";

    public Dictionary<string, string> SourceClasses { get; set; } = new(StringComparer.Ordinal);
}
