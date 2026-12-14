namespace HR.Movements.Infrastructure.Services;

/// <summary>
/// PLAN-72 (§2, D-72-3, D-72-4): whether an employee may be moved, as the facts' owners answer it at a decision. Not allowed
/// carries the reasons (separated, suspended, an open separation record — or «تعذّر التحقق من حالة الموظف» when an owner
/// cannot be read); a running leave is a notice, never a refusal.
/// </summary>
public sealed record EmployeeMovementEligibility(bool Allowed, IReadOnlyList<string> Reasons, IReadOnlyList<string> Notices)
{
    /// <summary>D-72-4: the status could not be read — the movement is refused and nothing is executed.</summary>
    public const string Unreadable = "تعذّر التحقق من حالة الموظف";

    public const string Separated = "الموظف منتهية خدمته";
    public const string Suspended = "الموظف موقوف عن العمل";
    public const string OpenSeparation = "للموظف قيد إنهاء خدمة مفتوح";
    public const string OnLeaveNotice = "الموظف في إجازة جارية: لا تمنع الحركة، فتأكد من ترتيبها مع الإجازة";

    public static EmployeeMovementEligibility CannotRead() => new(false, [Unreadable], []);

    public static EmployeeMovementEligibility Movable(IReadOnlyList<string>? notices = null) => new(true, [], notices ?? []);

    public static EmployeeMovementEligibility NotMovable(IReadOnlyList<string> reasons) =>
        new(false, reasons.Count > 0 ? reasons : [Unreadable], []);
}

/// <summary>PLAN-72 (P-6): asks each fact's owner, at every approval, execution and activation; no cache; any failure refuses.</summary>
public interface IEmployeeMovementEligibilityCheck
{
    Task<EmployeeMovementEligibility> CheckAsync(Guid employeeId, CancellationToken ct = default);
}

/// <summary>
/// PLAN-72 (P2, replaced in P3 by the owners' routes): no owner can be asked yet, so the status cannot be read and every
/// opening decision is refused (D-72-4). Never a default of «movable».
/// </summary>
internal sealed class NoEligibilitySourceYet : IEmployeeMovementEligibilityCheck
{
    public Task<EmployeeMovementEligibility> CheckAsync(Guid employeeId, CancellationToken ct = default) =>
        Task.FromResult(EmployeeMovementEligibility.CannotRead());
}
