using HR.Training.Domain.Entities;
using HR.Training.Domain.Enums;
using HR.Training.Domain.Services;
using HR.Training.Infrastructure.Data;
using HRManagement.MessageContracts.Events;
using HRManagement.ServiceDefaults.Integration;
using HRManagement.ServiceDefaults.Messaging;
using MassTransit;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace HR.Training.Infrastructure.Services;

/// <summary>What a certificate is issued for: one enrollment's pass, on one path.</summary>
public sealed record CertificateRequest(
    CertificateKind Kind,
    Guid EnrollmentId,
    Guid EmployeeId,
    Guid CourseId,
    string CourseTitleAr,
    string? CourseCode,
    decimal Score,
    DateTime CompletedAt,
    Guid? CertificateFileId = null,
    Guid? ProviderId = null,
    int? DurationDays = null,
    string SourceSystem = "HR.Training");

/// <summary>
/// PLAN-80 (P-8, G-TBH-07, D-TBH-10): the one issuing code for the classroom and the e-learning path. Before any write the holder's name is
/// read once from HR.Core and only its mask is kept; HR.Core not answering, or not knowing the employee, issues nothing. A certificate is
/// staged with its random code and its row in the global index, <see cref="ITrainingCompleted"/> is published once under the certificate's
/// deterministic id, and everything the caller staged (the enrollment's completion) is written in the same save. The message keeps its
/// shape of today, for a pass only.
/// </summary>
public sealed class TrainingCertificateService(
    TrainingDbContext db,
    IHrCoreLookupClient lookup,
    IPublishEndpoint publish,
    ILogger<TrainingCertificateService>? logger = null)
{
    public const string HolderUnavailable = "تعذّر قراءة اسم الموظف من النظام المركزي، فلم تُصدر الشهادة ولم يُحفظ شيء. أعد المحاولة لاحقاً";
    private const int CodeAttempts = 8;
    private readonly ILogger _logger = logger ?? NullLogger<TrainingCertificateService>.Instance;

    /// <summary>The holder's masked name, read once from HR.Core; null when HR.Core does not answer or does not know the employee.</summary>
    public async Task<string?> MaskedHolderAsync(Guid employeeId, CancellationToken ct = default)
    {
        try
        {
            var items = await lookup.GetEmployeesByIdsAsync([employeeId], ct);
            return CertificateCode.MaskName(items.FirstOrDefault(i => i.Id == employeeId)?.Label);
        }
        // Any failure of the lookup (a refusal, a time-out, an open circuit of the resilience pipeline) issues nothing; only the request's
        // own cancellation propagates.
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            _logger.LogWarning(ex, "HR.Core's lookup did not answer for a certificate's holder; nothing was issued.");
            return null;
        }
    }

    /// <summary>The certificate of an enrollment on a path, if one was issued.</summary>
    public Task<TrainingCertificate?> OfAsync(CertificateKind kind, Guid enrollmentId, CancellationToken ct = default) =>
        db.TrainingCertificates.AsNoTracking().FirstOrDefaultAsync(c => c.Kind == kind && c.EnrollmentId == enrollmentId, ct);

    /// <summary>
    /// Stages the certificate and its index row, publishes its completion once, and saves — with whatever the caller staged — in one save.
    /// <paramref name="holderMask"/> comes from <see cref="MaskedHolderAsync"/>, read before the caller staged anything;
    /// <paramref name="stage"/> stages what names the new certificate (the checklist's step) before the save.
    /// </summary>
    public async Task<TrainingCertificate> IssueAsync(
        CertificateRequest request, string holderMask, Action<TrainingCertificate>? stage = null, CancellationToken ct = default)
    {
        var code = await FreeCodeAsync(ct);
        var title = request.CourseTitleAr.Length > 200 ? request.CourseTitleAr[..200] : request.CourseTitleAr;
        var courseCode = request.CourseCode is { Length: > 100 } longCode ? longCode[..100] : request.CourseCode;
        var certificate = new TrainingCertificate
        {
            Code = code,
            Kind = request.Kind,
            EnrollmentId = request.EnrollmentId,
            EmployeeId = request.EmployeeId,
            CourseId = request.CourseId,
            CourseTitleAr = title,
            CourseCode = courseCode,
            Score = request.Score,
            HolderMaskedName = holderMask,
            IssuedAt = request.CompletedAt,
            Status = CertificateStatus.Valid,
        };
        db.TrainingCertificates.Add(certificate);
        db.TrainingCertificateCodes.Add(new TrainingCertificateCode { Code = code, AgencyId = db.EffectiveTenantId });
        stage?.Invoke(certificate);

        await publish.Publish<ITrainingCompleted>(new
        {
            request.EmployeeId,
            request.CourseId,
            request.Score,
            request.CertificateFileId,
            request.CompletedAt,
            CourseTitleAr = request.CourseTitleAr,
            CourseCode = request.CourseCode ?? string.Empty,
            request.ProviderId,
            request.DurationDays,
            CorrelationId = certificate.Id,
            request.SourceSystem,
            SchemaVersion = 3
        }, ctx => ctx.MessageId = DeterministicMessageId.For<ITrainingCompleted>(certificate.Id), ct);
        await db.SaveChangesAsync(ct);
        return certificate;
    }

    /// <summary>A code no certificate holds: the global index is read with no agency; on a collision another is made.</summary>
    private async Task<string> FreeCodeAsync(CancellationToken ct)
    {
        for (var attempt = 0; attempt < CodeAttempts; attempt++)
        {
            var code = CertificateCode.New();
            if (!await db.TrainingCertificateCodes.AsNoTracking().AnyAsync(c => c.Code == code, ct))
                return code;
        }
        throw new InvalidOperationException("No free certificate code after several attempts.");
    }
}
