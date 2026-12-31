using Microsoft.AspNetCore.StaticFiles;
using Microsoft.Extensions.FileProviders;

namespace HRManagement.Gateway.Services;

/// <summary>
/// PLAN-82 (P-12): the agency's logo from a folder of the server, mounted read-only (<c>docker-compose.vps.yml</c>) and named by
/// <c>Organization:LogoFolder</c>. Pictures alone, by their own type; a folder that is not there serves nothing.
/// </summary>
public static class AgencyLogoFiles
{
    public const string DefaultFolder = "/var/hrm/branding";
    public const string Path = "/branding";

    public static WebApplication UseAgencyLogo(this WebApplication app)
    {
        var folder = app.Configuration["Organization:LogoFolder"] is { Length: > 0 } named ? named : DefaultFolder;
        if (!Directory.Exists(folder))
            return app;
        app.UseStaticFiles(new StaticFileOptions
        {
            RequestPath = Path,
            FileProvider = new PhysicalFileProvider(System.IO.Path.GetFullPath(folder)),
            ContentTypeProvider = new FileExtensionContentTypeProvider(new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                [".png"] = "image/png",
                [".jpg"] = "image/jpeg",
                [".jpeg"] = "image/jpeg",
                [".webp"] = "image/webp"
            })
        });
        return app;
    }
}
