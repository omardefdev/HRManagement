using System.Linq.Expressions;
using System.Security.Cryptography;
using HR.Health.Domain.Services;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Microsoft.Extensions.DependencyInjection;

namespace HR.Health.Infrastructure.Data;

/// <summary>
/// PLAN-79 (P-9, D-TBH-4): the clinical fields of <see cref="ClinicalDataCatalog"/> are encrypted at rest with the service's own Data
/// Protection key ring, purpose <see cref="ClinicalDataCatalog.ProtectionPurpose"/>.
/// <list type="bullet">
/// <item>A context built by HR.Health's host carries <see cref="ClinicalFieldProtectionExtension"/> (<see cref="UseClinicalFieldProtection"/>):
/// its model applies <see cref="Converter"/> to every clinical field, so every read through it — an entity, a list, a projection — gives
/// the text, and every write stores a protected value. A value that is not protected yet is read as it is.</item>
/// <item>EF builds a model once per context type and options: the converter captures no protector. It reaches the one protector through
/// <see cref="Holder"/>, which the host sets at its start (<see cref="Configure"/>); the host refuses to start without it
/// (<see cref="ClinicalFieldProtectionStartupCheck"/>), and the converter refuses a write without it.</item>
/// <item>A context outside the host — the migrator, the design-time factory, a test — has no extension: its model has no converter and it
/// reads and writes what it is given.</item>
/// </list>
/// Nothing searches or sorts by a clinical field. No clinical text and no protected value is logged.
/// </summary>
public static class ClinicalFieldProtection
{
    /// <summary>A Data Protection payload starts with its magic header, which is this in base64url.</summary>
    public const string ProtectedPrefix = "CfDJ8";

    private static IDataProtector? _protector;

    /// <summary>Whether the host has set the protector.</summary>
    public static bool IsConfigured => _protector is not null;

    /// <summary>The host's protector (set once at its start, from its own key ring).</summary>
    public static IDataProtector Holder =>
        _protector ?? throw new InvalidOperationException("HR.Health's clinical field protector is not set: the host sets it at its start (ClinicalFieldProtection.Configure).");

    /// <summary>Sets the protector from the host's key ring, with the clinical purpose.</summary>
    public static void Configure(IDataProtectionProvider provider)
    {
        ArgumentNullException.ThrowIfNull(provider);
        _protector = provider.CreateProtector(ClinicalDataCatalog.ProtectionPurpose);
    }

    public static bool IsProtected(string? value) =>
        !string.IsNullOrEmpty(value) && value.StartsWith(ProtectedPrefix, StringComparison.Ordinal);

    /// <summary>The value the database stores: the protected text (an empty text stays empty).</summary>
    public static string? ToStore(string? text) => string.IsNullOrEmpty(text) ? text : Holder.Protect(text);

    /// <summary>The text the code reads: a protected value unprotected, any other value as it is.</summary>
    public static string? FromStore(string? stored)
    {
        if (!IsProtected(stored))
            return stored;
        try
        {
            return Holder.Unprotect(stored!);
        }
        catch (CryptographicException ex)
        {
            throw new CryptographicException(
                "تعذر فك تشفير بيانات سريرية محمية: حلقة مفاتيح HR.Health لا تطابق البيانات. A protected clinical value does not decrypt with HR.Health's key ring.", ex);
        }
    }

    /// <summary>The converter of every clinical field (static methods only: nothing of a context or a protector is captured).</summary>
    public static readonly ValueConverter<string?, string?> Converter = new(
        text => ToStore(text),
        stored => FromStore(stored));

    /// <summary>The host's contexts: the clinical fields are protected (HR.Health's Program.cs).</summary>
    public static DbContextOptionsBuilder UseClinicalFieldProtection(this DbContextOptionsBuilder builder)
    {
        ((IDbContextOptionsBuilderInfrastructure)builder).AddOrUpdateExtension(new ClinicalFieldProtectionExtension());
        return builder;
    }

    /// <summary>Whether a context's options ask for the protection.</summary>
    public static bool IsEnabledFor(DbContextOptions options) => options.FindExtension<ClinicalFieldProtectionExtension>() is not null;
}

/// <summary>The options' mark of a context whose clinical fields are protected; it separates its model from an unprotected context's.</summary>
public sealed class ClinicalFieldProtectionExtension : IDbContextOptionsExtension
{
    private DbContextOptionsExtensionInfo? _info;

    public DbContextOptionsExtensionInfo Info => _info ??= new ExtensionInfo(this);

    public void ApplyServices(IServiceCollection services)
    {
    }

    public void Validate(IDbContextOptions options)
    {
    }

    private sealed class ExtensionInfo(IDbContextOptionsExtension extension) : DbContextOptionsExtensionInfo(extension)
    {
        public override bool IsDatabaseProvider => false;

        public override string LogFragment => "ClinicalFieldProtection ";

        public override int GetServiceProviderHashCode() => 7979;

        public override bool ShouldUseSameServiceProvider(DbContextOptionsExtensionInfo other) => other is ExtensionInfo;

        public override void PopulateDebugInfo(IDictionary<string, string> debugInfo) => debugInfo["HR.Health:ClinicalFieldProtection"] = "1";
    }
}
