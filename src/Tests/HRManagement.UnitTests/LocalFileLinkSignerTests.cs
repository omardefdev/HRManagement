using HRManagement.FileStorage;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace HRManagement.UnitTests;

/// <summary>
/// PLAN-65 (AC-29): the Local provider's download link names one file and expires. Found on the prod-like stack: the provider returned
/// <c>/local-files/{key}</c>, which no route served (404) and which nothing would ever have expired.
/// </summary>
public class LocalFileLinkSignerTests
{
    private static readonly byte[] Key = Enumerable.Range(1, 32).Select(i => (byte)i).ToArray();

    private static string Token(string link)
    {
        Assert.StartsWith(LocalFileLinkSigner.RoutePrefix, link, StringComparison.Ordinal);
        return link[LocalFileLinkSigner.RoutePrefix.Length..];
    }

    [Fact]
    public void A_link_serves_its_file_until_its_moment_and_is_refused_after()
    {
        var signer = new LocalFileLinkSigner(Key);
        var file = Guid.NewGuid();
        var issued = DateTimeOffset.UtcNow;
        var token = Token(signer.Create(file, issued.AddSeconds(60)));

        Assert.Equal((LocalFileLinkOutcome.Valid, file), signer.Check(token, issued.AddSeconds(59)));
        Assert.Equal((LocalFileLinkOutcome.Expired, file), signer.Check(token, issued.AddSeconds(62)));
    }

    [Fact]
    public void An_altered_or_foreign_link_is_invalid()
    {
        var signer = new LocalFileLinkSigner(Key);
        var token = Token(signer.Create(Guid.NewGuid(), DateTimeOffset.UtcNow.AddMinutes(5)));
        var other = Token(signer.Create(Guid.NewGuid(), DateTimeOffset.UtcNow.AddMinutes(5)));
        var now = DateTimeOffset.UtcNow;

        // Another file's payload under this link's signature, a link of another key, and garbage.
        Assert.Equal(LocalFileLinkOutcome.Invalid, signer.Check(other.Split('.')[0] + "." + token.Split('.')[1], now).Outcome);
        Assert.Equal(LocalFileLinkOutcome.Invalid, new LocalFileLinkSigner().Check(token, now).Outcome);
        Assert.Equal(LocalFileLinkOutcome.Invalid, signer.Check("not-a-link", now).Outcome);
        Assert.Equal(LocalFileLinkOutcome.Invalid, signer.Check("", now).Outcome);
    }

    [Fact]
    public async Task The_local_provider_presigns_a_signed_link_with_the_asked_lifetime()
    {
        var signer = new LocalFileLinkSigner(Key);
        var storage = new LocalFileStorageService(Options.Create(new FileStorageOptions { Provider = "Local" }),
            NullLogger<LocalFileStorageService>.Instance, signer);
        var file = Guid.NewGuid();
        var before = DateTimeOffset.UtcNow;

        var link = await storage.GetPresignedDownloadUrlAsync(new FileReference(file, "documents", "a/b.pdf", "application/pdf", 10),
            TimeSpan.FromSeconds(60));

        Assert.Equal((LocalFileLinkOutcome.Valid, file), signer.Check(Token(link), before.AddSeconds(58)));
        Assert.Equal(LocalFileLinkOutcome.Expired, signer.Check(Token(link), before.AddSeconds(63)).Outcome);
    }
}
