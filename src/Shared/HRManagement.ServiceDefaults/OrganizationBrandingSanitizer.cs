using System.Text.RegularExpressions;

namespace HRManagement.ServiceDefaults;

public static partial class OrganizationBrandingSanitizer
{
    [GeneratedRegex("^#[0-9A-Fa-f]{6}$", RegexOptions.Compiled)]
    private static partial Regex HexColorPattern();

    [GeneratedRegex(@"^/branding/[A-Za-z0-9_-]+\.(png|jpg|jpeg|webp)$")]
    private static partial Regex LogoPattern();

    public const string DefaultPrimaryColor = "#6b1f2a";

    public static string SanitizePrimaryColor(string? value) =>
        !string.IsNullOrWhiteSpace(value) && HexColorPattern().IsMatch(value.Trim())
            ? value.Trim()
            : DefaultPrimaryColor;

    /// <summary>PLAN-82 (P-12): the logo is a picture of the site itself, from the folder the gateway serves; any other address shows none.</summary>
    public static string? LogoPath(string? value) => value?.Trim() is { } path && LogoPattern().IsMatch(path) ? path : null;
}
