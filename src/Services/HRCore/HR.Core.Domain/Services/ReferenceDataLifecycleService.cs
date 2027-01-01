using HRManagement.SharedKernel.MasterData;

namespace HR.Core.Domain.Services;

/// <summary>MDM-001: lifecycle rules for reference catalog entries.</summary>
public static class ReferenceDataLifecycleService
{
    public static (bool Success, string? Error) TryDeactivate(
        ReferenceCatalogEntry entry, string? replacementCode)
    {
        if (!entry.IsActive)
            return (false, "الإدخال غير فعّال بالفعل.");

        entry.IsActive = false;
        entry.ValidTo ??= DateTime.UtcNow;
        entry.ReplacedByCode = replacementCode;
        entry.Version++;

        return (true, null);
    }

    public static (bool Success, string? Error) TryReactivate(ReferenceCatalogEntry entry)
    {
        if (entry.IsActive)
            return (false, "الإدخال فعّال بالفعل.");

        entry.IsActive = true;
        entry.ValidTo = null;
        entry.ReplacedByCode = null;
        entry.Version++;

        return (true, null);
    }

    public static (bool Success, string? Error) ValidateEffectiveDates(ReferenceCatalogEntry entry)
    {
        if (entry.ValidFrom.HasValue && entry.ValidTo.HasValue && entry.ValidFrom > entry.ValidTo)
            return (false, "تاريخ البداية يجب أن يسبق تاريخ النهاية.");

        return (true, null);
    }

    /// <summary>
    /// PLAN-85 (P-5): what «in force» means, everywhere: an active code, on every day from its first to its last, both included. It is read
    /// by days; the time of day of the question or of a stored date says nothing.
    /// </summary>
    public static bool IsEffectiveOn(ReferenceCatalogEntry entry, DateOnly day) =>
        entry.IsActive
        && (entry.ValidFrom is not { } first || day >= DateOnly.FromDateTime(first))
        && (entry.ValidTo is not { } last || day <= DateOnly.FromDateTime(last));

    public static bool IsEffectiveAt(ReferenceCatalogEntry entry, DateTime asOf) => IsEffectiveOn(entry, DateOnly.FromDateTime(asOf));
}
