using System.Diagnostics;
using System.Security.Cryptography;
using HRManagement.TestSupport;

namespace HRManagement.IntegrationTests;

/// <summary>
/// PLAN-37 (§6, risk "Content via project references does not reach publish"): a real <c>dotnet publish</c> of the two
/// services that did not ship the SYR-003 pack (HR.Contracts, HR.Movements) puts
/// <c>seed-packs/syr003-service-regimes-v1/regimes.json</c> in the publish folder with the repository's SHA-256. The
/// images copy only the publish folder (docker/DotnetService.Dockerfile), so this is what reaches the containers.
/// </summary>
public class Int037PublishOutputTests
{
    public static TheoryData<string> Projects() => new()
    {
        "src/Services/HRContracts/HR.Contracts.Web/HR.Contracts.Web.csproj",
        "src/Services/HRMovements/HR.Movements.Web/HR.Movements.Web.csproj"
    };

    [Theory]
    [MemberData(nameof(Projects))]
    public void Publish_output_contains_the_legal_pack_with_the_repository_fingerprint(string project)
    {
        var outDir = Path.Combine(Path.GetTempPath(), "int037-publish-" + Guid.NewGuid().ToString("N"));
        try
        {
            // A configuration of its own keeps obj/bin of this publish apart from the solution build the tests run from.
            // PLAN-68 (P-8): no build server and no reused MSBuild node. One left behind by the publish inherited its output pipe, so
            // reading the output to its end waited for a server that never exits, past the 5-minute blame limit (nightly 47807852623).
            var psi = new ProcessStartInfo("dotnet",
                $"publish \"{Path.Combine(RepoPaths.Root, project)}\" -c Int037Publish -o \"{outDir}\" --nologo -v q -p:UseAppHost=false " +
                "--disable-build-servers -nodeReuse:false -p:UseSharedCompilation=false -p:UseRazorBuildServer=false")
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                WorkingDirectory = RepoPaths.Root
            };
            psi.Environment["MSBUILDDISABLENODEREUSE"] = "1";
            psi.Environment["DOTNET_CLI_USE_MSBUILD_SERVER"] = "0";
            using var process = Process.Start(psi)!;
            var stdout = process.StandardOutput.ReadToEndAsync();
            var stderr = process.StandardError.ReadToEndAsync();
            // Every wait stays under the blame limit: a stuck publish fails here with its output instead of taking the host down.
            if (!process.WaitForExit(TimeSpan.FromMinutes(4)))
            {
                process.Kill(entireProcessTree: true);
                Assert.Fail("dotnet publish did not end within 4 minutes");
            }
            var output = Task.WhenAll(stdout, stderr).Wait(TimeSpan.FromSeconds(30))
                ? stdout.Result + stderr.Result
                : "(the publish ended, and something it started still holds its output)";
            Assert.True(process.ExitCode == 0, output);

            var shipped = Path.Combine(outDir, "seed-packs", "syr003-service-regimes-v1", "regimes.json");
            Assert.True(System.IO.File.Exists(shipped), $"{project}: {shipped} missing from the publish output");
            var repository = Path.Combine(RepoPaths.Root, "docs", "syr", "service-regimes.json");
            Assert.Equal(
                Convert.ToHexString(SHA256.HashData(System.IO.File.ReadAllBytes(repository))),
                Convert.ToHexString(SHA256.HashData(System.IO.File.ReadAllBytes(shipped))));
        }
        finally
        {
            if (Directory.Exists(outDir))
                Directory.Delete(outDir, recursive: true);
        }
    }
}
