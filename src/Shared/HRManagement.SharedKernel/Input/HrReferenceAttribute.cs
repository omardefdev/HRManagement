using HRManagement.SharedKernel.MasterData;

namespace HRManagement.SharedKernel.Input;

/// <summary>
/// PLAN-85 (P-4): the field holds a code of the reference. The picker offers the codes in force, and the server refuses any other
/// (<c>PickedValueFilter</c>); both read this one declaration. It stands on the model an action binds, or on the action's parameter —
/// never on a persistence entity.
/// </summary>
[AttributeUsage(AttributeTargets.Property | AttributeTargets.Parameter)]
public sealed class HrReferenceAttribute(CatalogKind kind) : Attribute
{
    public CatalogKind Kind { get; } = kind;

    /// <summary>The date property of the same model on which the code must be in force; today when absent or empty.</summary>
    public string? AsOf { get; set; }
}
