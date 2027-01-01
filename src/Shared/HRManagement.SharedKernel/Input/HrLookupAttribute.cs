namespace HRManagement.SharedKernel.Input;

/// <summary>
/// PLAN-85 (P-4): the field holds a record chosen from a list. The picker, what it follows and the server's check read this one
/// declaration. The names it takes are those of properties of the same model, or of parameters of the same action.
/// </summary>
[AttributeUsage(AttributeTargets.Property | AttributeTargets.Parameter)]
public sealed class HrLookupAttribute(HrLookupKind kind) : Attribute
{
    public HrLookupKind Kind { get; } = kind;

    /// <summary>The person must be in service.</summary>
    public bool InService { get; set; }

    /// <summary>The field that holds the employee this one follows: his unit, his contract, his card, his regime's changes.</summary>
    public string? OfEmployee { get; set; }

    /// <summary>The field that holds the unit a position belongs to.</summary>
    public string? OfUnit { get; set; }

    /// <summary>The field that holds the unit under which this one stands (that unit itself included). HR.Core's own forms only.</summary>
    public string? Under { get; set; }

    /// <summary>The field this one must differ from.</summary>
    public string? NotSameAs { get; set; }

    /// <summary>The field it is loaded by, and loaded again when it changes.</summary>
    public string? Follows => OfEmployee ?? OfUnit ?? Under;

    /// <summary>
    /// A record of the service that owns the form, or one whose old value only the action can tell: the action or its handler checks it, and
    /// the filter checks no more than <see cref="NotSameAs"/>.
    /// </summary>
    public bool CheckedByAction => Kind is HrLookupKind.FundedPosition or HrLookupKind.Contract or HrLookupKind.IssuedCard or HrLookupKind.JobCatalogEntry;
}
