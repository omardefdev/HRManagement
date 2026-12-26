using HR.Training.Domain.Enums;
using HR.Training.Domain.Services;
using HR.Training.Infrastructure.Data;
using HRManagement.ServiceDefaults;
using Microsoft.EntityFrameworkCore;

namespace HR.Training.Infrastructure.Services;

/// <summary>
/// PLAN-80 (P-9, D-TBH-10): what the public page may show of a certificate — its status, the holder's masked name (null for one from
/// before PLAN-80), the course's title as it was at the issue and the day of the issue. Nothing else: no employee's id, no certificate's
/// id, no agency, no full name and no score.
/// </summary>
public sealed record PublicCertificateView(bool Revoked, string? HolderMaskedName, string CourseTitleAr, DateTime IssuedAt);

/// <summary>
/// PLAN-80 (P-9): the public verification's lookup. A typed code is normalised; the global index (a table of no agency) gives the
/// certificate's agency; the lookup enters that agency and reads the certificate there under the ordinary policy and filter. The agency
/// comes from the row the code found — never from the route, a form or a header. No policy is added, no filter lifted and no public scope
/// entered. Anything that is not a code of the register — malformed, unknown, an old number — is the same null.
/// </summary>
public sealed class TrainingCertificatePublicLookup(TrainingDbContext db)
{
    public async Task<PublicCertificateView?> FindAsync(string? typed, CancellationToken ct = default)
    {
        if (!CertificateCode.TryNormalize(typed, out var code))
            return null;
        var index = await db.TrainingCertificateCodes.AsNoTracking().FirstOrDefaultAsync(c => c.Code == code, ct);
        if (index is null || index.AgencyId == Guid.Empty)
            return null;

        using (TenantIdFlow.Enter(index.AgencyId))
        {
            return await db.TrainingCertificates.AsNoTracking()
                .Where(c => c.Code == code)
                .Select(c => new PublicCertificateView(c.Status == CertificateStatus.Revoked, c.HolderMaskedName, c.CourseTitleAr, c.IssuedAt))
                .FirstOrDefaultAsync(ct);
        }
    }
}
