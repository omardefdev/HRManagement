using HRManagement.ServiceDefaults.Integration;
using Payroll.Application.Abstractions;

namespace Payroll.Infrastructure.Integration;

/// <summary>PLAN-84 (P-5): a pay grade's code against HR.Core's reference of grades, through the S2S reference client.</summary>
public sealed class HrCoreGradeReferenceCheck(IHrCoreReferenceClient client) : IPayGradeReferenceCheck
{
    public async Task<PayGradeReferenceAnswer> CheckAsync(string gradeCode, CancellationToken ct = default) =>
        await client.CheckAsync("Grade", gradeCode, ct) switch
        {
            ReferenceCodeAnswer.InReference => PayGradeReferenceAnswer.InReference,
            ReferenceCodeAnswer.NotInReference => PayGradeReferenceAnswer.NotInReference,
            _ => PayGradeReferenceAnswer.Unavailable
        };
}
