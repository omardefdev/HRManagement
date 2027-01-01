using HRManagement.ServiceDefaults.Integration;
using HRManagement.ServiceDefaults.Localization;
using Payroll.Application.Abstractions;

namespace Payroll.Infrastructure.Integration;

/// <summary>
/// PLAN-84 (P-5): a pay grade's code against HR.Core's reference of grades, through the S2S reference client; PLAN-85 (P-5): one that is in
/// force today, as the picker of the form offers it.
/// </summary>
public sealed class HrCoreGradeReferenceCheck(IHrCoreReferenceClient client) : IPayGradeReferenceCheck
{
    public async Task<PayGradeReferenceAnswer> CheckAsync(string gradeCode, CancellationToken ct = default) =>
        await client.CheckAsync("Grade", gradeCode, HrLocalTime.DayOf(DateTime.UtcNow), ct) switch
        {
            ReferenceCodeAnswer.InReference => PayGradeReferenceAnswer.InReference,
            ReferenceCodeAnswer.NotInReference => PayGradeReferenceAnswer.NotInReference,
            _ => PayGradeReferenceAnswer.Unavailable
        };
}
