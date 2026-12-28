using HRManagement.SharedKernel.MasterData;

namespace HR.Core.Infrastructure.Services.Establishment;

public sealed class EstablishmentReferenceValidator(IReferenceDataProvider referenceData)
{
    /// <summary>PLAN-84 (P-4): the refusal names the code and says where it is added.</summary>
    public static string GradeNotInReference(string code) =>
        $"رمز الدرجة «{code}» غير موجود في المرجع الوطني أو غير نشط. يُضاف من «المرجع الوطني» ← «الدرجات».";

    /// <summary>PLAN-84 (P-4): the refusal names the code and says where it is added.</summary>
    public static string JobClassificationNotInReference(string code) =>
        $"رمز التصنيف الوظيفي «{code}» غير موجود في المرجع الوطني أو غير نشط. يُضاف من «المرجع الوطني» ← «التصنيفات الوظيفية».";

    public async Task<string?> ValidateGradeCodeAsync(
        string? code,
        DateTime? asOf = null,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(code))
            return "رمز الدرجة مطلوب.";

        var at = (asOf ?? DateTime.UtcNow).ToUniversalTime();
        var trimmed = code.Trim();
        var entry = await referenceData.ResolveEffectiveAsync(CatalogKind.Grade, trimmed, at, ct);
        if (entry is null)
            return GradeNotInReference(trimmed);

        return null;
    }

    public async Task<string?> ValidateJobClassificationAsync(
        string? code,
        DateTime? asOf = null,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(code))
            return null;

        var at = (asOf ?? DateTime.UtcNow).ToUniversalTime();
        var trimmed = code.Trim();
        var entry = await referenceData.ResolveEffectiveAsync(
            CatalogKind.JobClassification,
            trimmed,
            at,
            ct);
        if (entry is null)
            return JobClassificationNotInReference(trimmed);

        return null;
    }
}
