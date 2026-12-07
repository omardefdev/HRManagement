using System.Security.Cryptography;
using System.Text;

namespace HRManagement.FileStorage;

/// <summary>The outcome of reading a Local provider download link.</summary>
public enum LocalFileLinkOutcome
{
    Valid,
    Invalid,
    Expired
}

/// <summary>
/// PLAN-65 (AC-29): the Local provider's download links, the counterpart of a presigned object-store URL. A link names one file and
/// the moment it expires, signed with HMAC-SHA256: File.Storage serves it (<c>GET api/files/links/{token}</c>) until then and refuses
/// it (403) after. Before, the provider returned <c>/local-files/{key}</c>, which no route served and which never expired.
/// The key is random per process: a link lives in the File.Storage process that issued it (the Local provider is a single host's
/// store), and a restart ends every link early, never late.
/// </summary>
public sealed class LocalFileLinkSigner
{
    public const string RoutePrefix = "/api/files/links/";

    private readonly byte[] _key;

    public LocalFileLinkSigner() : this(RandomNumberGenerator.GetBytes(32))
    {
    }

    /// <summary>Tests: a fixed key.</summary>
    public LocalFileLinkSigner(byte[] key) => _key = key;

    /// <summary>The link of a file, valid until <paramref name="expiresAt"/>.</summary>
    public string Create(Guid fileId, DateTimeOffset expiresAt)
    {
        var payload = Encoding.ASCII.GetBytes($"{fileId:N}.{expiresAt.ToUnixTimeSeconds()}");
        return RoutePrefix + Base64Url(payload) + "." + Base64Url(HMACSHA256.HashData(_key, payload));
    }

    /// <summary>Reads a link's token: an altered or foreign token is Invalid; a genuine one past its moment is Expired.</summary>
    public (LocalFileLinkOutcome Outcome, Guid FileId) Check(string token, DateTimeOffset now)
    {
        var parts = (token ?? "").Split('.');
        if (parts.Length != 2 || !TryFromBase64Url(parts[0], out var payload) || !TryFromBase64Url(parts[1], out var signature))
            return (LocalFileLinkOutcome.Invalid, Guid.Empty);
        if (!CryptographicOperations.FixedTimeEquals(signature, HMACSHA256.HashData(_key, payload)))
            return (LocalFileLinkOutcome.Invalid, Guid.Empty);

        var fields = Encoding.ASCII.GetString(payload).Split('.');
        if (fields.Length != 2 || !Guid.TryParseExact(fields[0], "N", out var fileId) || !long.TryParse(fields[1], out var expires))
            return (LocalFileLinkOutcome.Invalid, Guid.Empty);
        return now.ToUnixTimeSeconds() > expires ? (LocalFileLinkOutcome.Expired, fileId) : (LocalFileLinkOutcome.Valid, fileId);
    }

    private static string Base64Url(byte[] bytes) =>
        Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private static bool TryFromBase64Url(string text, out byte[] bytes)
    {
        bytes = [];
        if (text.Length == 0)
            return false;
        var padded = text.Replace('-', '+').Replace('_', '/');
        padded += new string('=', (4 - padded.Length % 4) % 4);
        try
        {
            bytes = Convert.FromBase64String(padded);
            return true;
        }
        catch (FormatException)
        {
            return false;
        }
    }
}
