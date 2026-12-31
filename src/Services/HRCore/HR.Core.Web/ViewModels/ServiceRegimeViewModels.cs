using System.ComponentModel.DataAnnotations;
using HR.Core.Domain.Entities;
using HR.Core.Infrastructure.Services.Legal;
using HRManagement.ServiceDefaults;
using HRManagement.SharedKernel.ViewModels;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace HR.Core.Web.ViewModels;

/// <summary>PLAN-82 (P-10): the filters of «استثناءات نظام الخدمة».</summary>
public class RegimeExceptionFilter : SearchFilterBase
{
    public ServiceRegimeExceptionType? Kind { get; set; }

    /// <summary>Only the employees without a regime for whom nobody has proposed one.</summary>
    public bool AwaitingProposal { get; set; }
}

/// <summary>An open exception. <see cref="IsUnclassified"/>: an open record of the employee has no regime, so his payroll stops.</summary>
public sealed record RegimeExceptionRow(ServiceRegimeException Exception, bool IsUnclassified, bool IsAsked)
{
    public bool CanPropose => IsUnclassified && !IsAsked && Exception.ExceptionType == ServiceRegimeExceptionType.UnclassifiedRegime;

    /// <summary>An unclassified employee's exception is closed by his classification, never by hand.</summary>
    public bool CanDismiss => Exception.ExceptionType != ServiceRegimeExceptionType.UnclassifiedRegime || !IsUnclassified;
}

public sealed record RegimeExceptionListPage(
    RegimeExceptionFilter Filter, PaginatedList<RegimeExceptionRow> Rows, IReadOnlyDictionary<string, string> LegalSources, int AwaitingApproval);

public sealed record RegimeExceptionPage(RegimeExceptionRow Row, string? LegalSource, SelectList LegalDecisions);

public class RegimeRequestFilter : SearchFilterBase
{
    public RegimeRequestStatus Status { get; set; }
}

public sealed record RegimeRequestListPage(RegimeRequestFilter Filter, PaginatedList<EmployeeRegimeClassificationRequest> Requests);

/// <summary>PLAN-82 (P-10): one regime proposed for the employees chosen, with the decision that says so.</summary>
public class RegimeProposalInput
{
    [NotOrgScopeKey("the action reads the employees in the caller's reach only; one outside it is not found")]
    public List<Guid> EmployeeIds { get; set; } = [];

    /// <summary>The regime, and for a change its condition after a «|»: one entry of the page's list.</summary>
    [Display(Name = "النظام المقترح")]
    [Required(ErrorMessage = ServiceRegimeRequests.RegimeRequiredMessage)]
    public string? Choice { get; set; }

    [Display(Name = "رقم القرار أو مرجعه")]
    [Required(ErrorMessage = "مرجع القرار مطلوب")]
    [StringLength(EmployeeRegimeClassificationRequest.ReferenceMaxLength, ErrorMessage = "المرجع أطول من 100 حرف")]
    public string? DecisionReference { get; set; }

    [Display(Name = "يسري من")]
    [DataType(DataType.Date)]
    public DateOnly? EffectiveFrom { get; set; }

    [Display(Name = "السبب")]
    [Required(ErrorMessage = ServiceRegimeRequests.ReasonRequiredMessage)]
    [StringLength(EmployeeRegimeClassificationRequest.TextMaxLength, ErrorMessage = "السبب أطول من 500 حرف")]
    public string? Reason { get; set; }

    public RegimeProposal ToProposal()
    {
        var parts = (Choice ?? string.Empty).Split('|', 2);
        return new RegimeProposal(parts[0], parts.Length > 1 ? parts[1] : null, DecisionReference, EffectiveFrom, Reason);
    }
}

public sealed record RegimeProposalEmployee(Guid Id, string FullName, string? UnitNameAr, string? RegimeId);

public sealed record RegimeProposalPage(RegimeProposalInput Input, IReadOnlyList<RegimeProposalEmployee> Employees, IReadOnlyList<SelectListItem> Choices)
{
    /// <summary>One employee who has a regime: the form asks for a change of it, and its date is required.</summary>
    public bool IsChange => Employees is [{ RegimeId: not null }];
}
