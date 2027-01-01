namespace HRManagement.SharedKernel.Input;

/// <summary>PLAN-85 (P-4): the records a form's field picks from a list.</summary>
public enum HrLookupKind
{
    /// <summary>An employee of the agency (HR.Core).</summary>
    Employee,

    /// <summary>A unit of the agency (HR.Core).</summary>
    OrgUnit,

    /// <summary>A position of the establishment (HR.Core), by its id or by its code: checked by the action, which knows what the record held.</summary>
    FundedPosition,

    /// <summary>A contract of an employee (HR.Contracts): checked by its own service.</summary>
    Contract,

    /// <summary>A card issued to an employee (IDCard): checked by its own service.</summary>
    IssuedCard,

    /// <summary>A service regime the employee's present one may change to (HR.Core; the regime's id).</summary>
    RegimeTransition,

    /// <summary>A job of the agency's catalogue (HR.Core): checked by the service that saves it, with its grade.</summary>
    JobCatalogEntry
}
