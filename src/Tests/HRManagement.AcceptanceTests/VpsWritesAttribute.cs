namespace HRManagement.AcceptanceTests;

/// <summary>PLAN-68 (§6, D-68-6): what a server check writes on the demo server.</summary>
public enum VpsWriteKind
{
    /// <summary>Rows of the product, inside a named scope (the check's own marker, codes, months or records).</summary>
    Data,

    /// <summary>Requests the product refuses or dry-runs: only the gateway's audit rows and the sessions they leave.</summary>
    AuditOnly,

    /// <summary>The stack itself: a one-off container, a recreated service, a one-shot job run again.</summary>
    Stack
}

/// <summary>
/// PLAN-68 (§6, D-68-6, AC-V1T-68h): the declaration of a server check that writes on the demo server — its kind, the scope it stays in,
/// and the tables (<c>database.Table</c>) or containers it touches. <c>VpsCheckWriteDeclarationArchitectureTests</c> fails a check that
/// writes without one, or writes SQL into a table it does not name; the picture tool (<c>scripts/vps/refresh-picture.ps1</c>) reads these
/// declarations to tell what moved inside a declared scope from what moved outside one.
/// </summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class VpsWritesAttribute(VpsWriteKind kind, string scope, params string[] tables) : Attribute
{
    public VpsWriteKind Kind { get; } = kind;
    public string Scope { get; } = scope;
    public IReadOnlyList<string> Tables { get; } = tables;
}
