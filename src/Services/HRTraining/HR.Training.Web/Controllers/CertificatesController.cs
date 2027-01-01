using HRManagement.ServiceDefaults;
using HR.Training.Domain.Entities;
using HR.Training.Domain.Enums;
using HR.Training.Domain.Services;
using HR.Training.Infrastructure.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace HR.Training.Web.Controllers;

/// <summary>FUN-004: the staff's certificate verification (no medical data). PLAN-80 (P-8): it reads the one register.</summary>
[Authorize]
[ApiController]
[ValidateRequestOriginAntiForgery]
[Route("api/certificates")]
public class CertificatesController(TrainingDbContext db) : ControllerBase
{
    public sealed record VerifyRequest(string CertificateNo);

    public sealed record VerifyResponse(
        bool Found,
        bool Valid,
        string Status,
        string? CertificateNo,
        DateTime? IssuedAt,
        Guid? EmployeeId,
        string? Source);

    /// <summary>
    /// PLAN-80 (P-8, REL-004): the same route and the same shape, now on the register — by a certificate's code (any case, spaces and
    /// hyphens ignored) or by a number from before PLAN-80. For the module's users of the caller's agency; the revocation is an action of
    /// the staff's certificate pages, not of this API.
    /// </summary>
    [Authorize(Policy = HrManagementPolicies.ModuleHrTraining)]
    [HttpPost("verify")]
    public async Task<ActionResult<VerifyResponse>> Verify([FromBody] VerifyRequest request, CancellationToken ct)
    {
        var typed = request.CertificateNo?.Trim() ?? "";
        if (typed.Length is 0 or > 100)
            return Ok(new VerifyResponse(false, false, "InvalidFormat", typed, null, null, null));

        TrainingCertificate? certificate = null;
        if (CertificateCode.TryNormalize(typed, out var code))
            certificate = await db.TrainingCertificates.AsNoTracking().FirstOrDefaultAsync(c => c.Code == code, ct);
        certificate ??= await db.TrainingCertificates.AsNoTracking()
            .Where(c => c.LegacyNumber == typed)
            .OrderByDescending(c => c.IssuedAt)
            .FirstOrDefaultAsync(ct);
        if (certificate is null)
            return Ok(new VerifyResponse(false, false, "NotFound", typed, null, null, null));

        var valid = certificate.Status == CertificateStatus.Valid;
        var shown = certificate.LegacyNumber == typed ? certificate.LegacyNumber : CertificateCode.Format(certificate.Code);
        return Ok(new VerifyResponse(true, valid, valid ? "Valid" : "Revoked", shown, certificate.IssuedAt, certificate.EmployeeId,
            certificate.Kind == CertificateKind.ELearning ? "Learning" : "Classroom"));
    }

    [HttpGet("verify")]
    public Task<ActionResult<VerifyResponse>> VerifyGet([FromQuery] string certificateNo, CancellationToken ct) =>
        Verify(new VerifyRequest(certificateNo), ct);
}
