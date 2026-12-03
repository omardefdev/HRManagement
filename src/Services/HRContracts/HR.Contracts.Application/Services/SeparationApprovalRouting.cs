using HR.Contracts.Application.Features.SeparationRecords;
using HR.Contracts.Domain.Entities;
using HR.Contracts.Domain.Enums;
using HRManagement.SharedKernel.Legal;

namespace HR.Contracts.Application.Services;

/// <summary>
/// PLAN-60 (§2, D-SEP-4): which of HR.Core's two separation chains a record's type takes. A type listed in
/// <c>Separation:Approval:SensitiveTypes</c> (default Disciplinary, Judicial) takes the sensitive chain, with compliance in it. PLAN-61
/// (§1, §3): so does a type whose rule says <c>sensitive</c>, a record with a notice exception, and a disciplinary decision's Draft.
/// </summary>
public static class SeparationApprovalRouting
{
    public const string EntityType = "SeparationRecord";
    public const string StandardCode = "SEPARATION-APPROVAL";
    public const string SensitiveCode = "SEPARATION-APPROVAL-SENSITIVE";

    public static IReadOnlyCollection<SeparationType> SensitiveTypes(SeparationApprovalOptions options)
    {
        if (options.SensitiveTypes is null)
            return SeparationApprovalOptions.DefaultSensitiveTypes.ToHashSet();

        // A name that is not a type is ignored rather than guessed; the start-up keeps running.
        return options.SensitiveTypes
            .Select(name => Enum.TryParse<SeparationType>(name?.Trim(), ignoreCase: true, out var type) ? (SeparationType?)type : null)
            .Where(type => type is not null)
            .Select(type => type!.Value)
            .ToHashSet();
    }

    public static string CodeFor(SeparationType type, SeparationApprovalOptions options) =>
        SensitiveTypes(options).Contains(type) ? SensitiveCode : StandardCode;

    public static string CodeFor(
        SeparationRecord record, ServiceRegimeSeparationRules.SeparationTypeRule? rule, SeparationApprovalOptions options) =>
        SensitiveTypes(options).Contains(record.SeparationType)
        || rule?.IsSensitive == true
        || !string.IsNullOrWhiteSpace(record.NoticeExceptionReason)
        || record.SourceKind == SeparationSourceKind.Compliance
            ? SensitiveCode
            : StandardCode;
}
