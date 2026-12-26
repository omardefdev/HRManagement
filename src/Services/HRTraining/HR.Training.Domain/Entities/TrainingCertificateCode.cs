namespace HR.Training.Domain.Entities;

/// <summary>
/// PLAN-80 (P-8, P-9): the global index of certificate codes — a table of no agency (no <c>TenantId</c> column, as <c>KnownTenant</c>):
/// the code as its key and the agency that holds the certificate. It holds nothing else, is written in the save that writes its
/// certificate, and lets the public page find a certificate's agency with no agency in the request; the certificate itself is then read
/// inside that agency, under the ordinary policy and filter.
/// </summary>
public sealed class TrainingCertificateCode
{
    /// <summary>The certificate's code (sixteen symbols, upper case, no separators).</summary>
    public string Code { get; set; } = string.Empty;

    /// <summary>The agency of the certificate. Deliberately not named <c>TenantId</c>: the table belongs to no agency.</summary>
    public Guid AgencyId { get; set; }
}
