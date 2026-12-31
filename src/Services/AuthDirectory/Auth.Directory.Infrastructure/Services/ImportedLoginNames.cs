using System.Globalization;
using System.Text.RegularExpressions;
using Auth.Directory.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace Auth.Directory.Infrastructure.Services;

/// <summary>
/// PLAN-82 (P-9): the login name of an imported employee, one a person can type: <c>e</c> and seven digits (<c>e1000001</c>). The realm does
/// not let a name be changed, so it is given when the login is made. The number comes from a sequence of the database, which gives none
/// twice, whatever the agency: the realm is one for all of them.
/// </summary>
public interface IImportedLoginNames
{
    Task<string> NextAsync(CancellationToken ct);
}

public sealed partial class ImportedLoginNames(AuthDirectoryDbContext db) : IImportedLoginNames
{
    public const string Sequence = "ImportedLoginNumbers";
    public const long First = 1_000_001;

    public async Task<string> NextAsync(CancellationToken ct)
    {
        var numbers = await db.Database.SqlQueryRaw<long>($"SELECT nextval('\"{Sequence}\"') AS \"Value\"").ToListAsync(ct);
        return Format(numbers.Single());
    }

    public static string Format(long number) => "e" + number.ToString(CultureInfo.InvariantCulture);

    /// <summary>Whether <paramref name="username"/> is a name of this kind.</summary>
    public static bool IsOne(string? username) => username is not null && Pattern().IsMatch(username);

    [GeneratedRegex("^e[0-9]{7,}$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Pattern();
}
