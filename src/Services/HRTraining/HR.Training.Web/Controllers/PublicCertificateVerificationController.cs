using HR.Training.Infrastructure.Services;
using HRManagement.ServiceDefaults;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HR.Training.Web.Controllers;

/// <summary>
/// PLAN-80 (P-9, D-TBH-10): the public verification of a training certificate — anonymous, through the gateway's one exact route
/// (<c>training-certificate-verify</c>), GET only. A code of the register answers «شهادة صحيحة» or «شهادة ملغاة» with the holder's masked
/// name, the course's title as it was at the issue and the day of the issue; anything else — an unknown code, a malformed one, an old
/// number — is one answer, 404 with «لا توجد شهادة بهذا الرمز», the same in text, headers and status. No id, agency, full name or score is
/// ever in the page. The page stands alone: no layout, no link, no file and no script; its style is inline under the response's nonce.
/// The code is never logged.
/// </summary>
[AllowAnonymous]
[OrgScopeNotApplicable("the public verification answers a stranger by a certificate's code alone; it reads one certificate in the agency the global index of codes names")]
[Route("verify/training")]
public class PublicCertificateVerificationController(TrainingCertificatePublicLookup lookup) : Controller
{
    public const string NotFoundText = "لا توجد شهادة بهذا الرمز";
    public const string ValidText = "شهادة صحيحة";
    public const string RevokedText = "شهادة ملغاة";
    public const string UnrecordedHolder = "غير مسجَّل";

    [HttpGet("{code}")]
    public async Task<IActionResult> Verify(string code, CancellationToken ct)
    {
        Response.Headers.CacheControl = "no-store";
        Response.Headers["X-Robots-Tag"] = "noindex";
        // PLAN-80 (review): the page is the public route's alone. A module route (/ui/hr-training/…, /api/hr-training/…) reaches this
        // action with the staff's token and outside the public limit: a signed-in caller gets the one answer and nothing is read.
        var found = User.Identity?.IsAuthenticated == true ? null : await lookup.FindAsync(code, ct);
        if (found is null)
            Response.StatusCode = StatusCodes.Status404NotFound;
        return View("Verify", found);
    }
}
