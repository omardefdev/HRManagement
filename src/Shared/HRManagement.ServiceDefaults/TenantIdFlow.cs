namespace HRManagement.ServiceDefaults;

/// <summary>نقل TenantId من طلب HTTP أو رسالة MassTransit إلى نفس السياق غير المتزامن.</summary>
/// <remarks>
/// PLAN-69 (P-4): the same async-local also carries the declared public scope — a read that is public on purpose (the careers
/// portal's published rows, the national shared tables without a caller agency). Inside it the database session carries no
/// agency, so row-level security admits only what a permissive policy admits, and the missing-agency counter does not count it.
/// The innermost frame wins: an agency entered inside the public scope is that agency's work again.
/// </remarks>
public static class TenantIdFlow
{
    private sealed record Frame(Guid? TenantId, bool PublicScope);

    private static readonly AsyncLocal<Frame?> Current = new();

    public static void Set(Guid? tenantId) => Current.Value = tenantId is null ? null : new Frame(tenantId, false);

    public static Guid? Get() => Current.Value?.TenantId;

    /// <summary>True inside <see cref="EnterPublicScope"/> (and not inside an agency entered after it).</summary>
    public static bool IsPublicScope => Current.Value?.PublicScope == true;

    /// <summary>Runs the caller's next steps inside <paramref name="tenantId"/>; disposing restores the frame that was there before.</summary>
    public static IDisposable Enter(Guid tenantId)
    {
        if (tenantId == Guid.Empty)
            throw new ArgumentException("An agency scope needs an agency id.", nameof(tenantId));
        return Push(new Frame(tenantId, false));
    }

    /// <summary>
    /// PLAN-69: the agency of a row read from the database, entered for the work that follows (an anonymous request that found a
    /// published row). Under row-level security every row has one (WITH CHECK refuses the empty agency); a row without one exists only
    /// where no policy applies (an unstamped test database), and then there is nothing to enter.
    /// </summary>
    public static IDisposable? EnterAgencyOf(Guid tenantId) => tenantId == Guid.Empty ? null : Enter(tenantId);

    /// <summary>
    /// The declared public scope (P-4): no agency in the database session, not counted as a missing agency. Only the careers
    /// portal's public reads and the national shared reads without a caller agency use it; it never writes (the permissive policies
    /// are SELECT only, so a write in it is refused by <c>tenant_isolation</c>).
    /// </summary>
    public static IDisposable EnterPublicScope() => Push(new Frame(null, true));

    /// <summary>
    /// PLAN-69 (review): the whole current frame (its agency and whether it is the public scope), restored on dispose — for code that
    /// moves the flow with <see cref="Set"/> and must give back exactly what it found (a Get/Set pair loses the public scope).
    /// </summary>
    public static IDisposable Capture() => new Restore(Current.Value);

    private static IDisposable Push(Frame frame)
    {
        var previous = Current.Value;
        Current.Value = frame;
        return new Restore(previous);
    }

    private sealed class Restore(Frame? previous) : IDisposable
    {
        private bool _disposed;

        public void Dispose()
        {
            if (_disposed)
                return;
            _disposed = true;
            Current.Value = previous;
        }
    }
}
