namespace Payroll.Application.Abstractions;

/// <summary>What HR.Core's reference answers for a grade code: there and active, not there, or it could not be asked.</summary>
public enum PayGradeReferenceAnswer
{
    InReference = 0,
    NotInReference = 1,
    Unavailable = 2
}

/// <summary>
/// PLAN-84 (P-5, D-COD-6): is this grade code in HR.Core's national reference (an entry in force today, as the lookup answers it)? Implemented by
/// Payroll.Infrastructure over <c>IHrCoreReferenceClient</c>; a host with no configuration answers <see cref="PayGradeReferenceAnswer.Unavailable"/>.
/// </summary>
public interface IPayGradeReferenceCheck
{
    Task<PayGradeReferenceAnswer> CheckAsync(string gradeCode, CancellationToken ct = default);
}

/// <summary>The check of a host that cannot ask HR.Core: it answers «could not ask», so the caller refuses (D-84-3).</summary>
public sealed class UnavailablePayGradeReferenceCheck : IPayGradeReferenceCheck
{
    public Task<PayGradeReferenceAnswer> CheckAsync(string gradeCode, CancellationToken ct = default) =>
        Task.FromResult(PayGradeReferenceAnswer.Unavailable);
}
