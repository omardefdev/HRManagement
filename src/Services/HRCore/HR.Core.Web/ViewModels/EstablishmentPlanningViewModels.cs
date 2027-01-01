using System.ComponentModel.DataAnnotations;
using HRManagement.SharedKernel.Input;
using HRManagement.SharedKernel.MasterData;
using HR.Core.Domain.Services;
using HR.Core.Infrastructure.Services.Establishment;

namespace HR.Core.Web.ViewModels;

public sealed class WorkforcePlanLineEditViewModel
{
    [HRManagement.ServiceDefaults.OrgScopeId(typeof(HR.Core.Domain.Entities.WorkforcePlan))]
    public Guid PlanId { get; set; }

    [Display(Name = "الدرجة")]
    [HrReference(CatalogKind.Grade)]
    public string? GradeCode { get; set; }

    /// <summary>PLAN-85 (P-10): a job or a grade is enough; a job brings its own grade.</summary>
    [Display(Name = "دليل الوظيفة")]
    [HrLookup(HrLookupKind.JobCatalogEntry)]
    public Guid? JobCatalogEntryId { get; set; }

    [Display(Name = "العدد المخطط")]
    [Range(0, 100_000, ErrorMessage = "العدد المخطط بين 0 و100000")]
    public int PlannedCount { get; set; } = 1;

    [Display(Name = "مكافئ الدوام الكامل المخطط (FTE)")]
    [Range(0, 100_000, ErrorMessage = "مكافئ الدوام الكامل بين 0 و100000")]
    public decimal PlannedFTE { get; set; } = 1m;

    [Display(Name = "ملاحظات")]
    public string? Notes { get; set; }
}

public sealed class WorkforcePlanApproveViewModel
{
    [HRManagement.ServiceDefaults.OrgScopeId(typeof(HR.Core.Domain.Entities.WorkforcePlan))]
    public Guid PlanId { get; set; }

    [Display(Name = "المرجع القانوني")]
    public string? LegalSourceId { get; set; }
}

public sealed class WorkforcePlanDetailsViewModel
{
    public HR.Core.Domain.Entities.WorkforcePlan Plan { get; init; } = null!;

    public EstablishmentGapSummary? GapSummary { get; init; }

    public DateTime? AsOf { get; init; }

    public bool CanEdit { get; init; }

    public WorkforcePlanLineEditViewModel NewLine { get; init; } = new();

    public WorkforcePlanApproveViewModel Approve { get; init; } = new();
}

public sealed class EstablishmentGapReportViewModel
{
    public Guid? OrgUnitId { get; init; }

    public int FiscalYear { get; init; }

    public DateTime? AsOf { get; init; }

    public Guid? WorkforcePlanId { get; init; }

    public EstablishmentGapSummary? Summary { get; init; }

    public string? OrgUnitName { get; init; }
}

public sealed class FinanceImportViewModel
{
    [Display(Name = "السنة المالية")]
    [HrYear]
    public int FiscalYear { get; set; } = DateTime.UtcNow.Year;

    public IFormFile? File { get; set; }
}

public sealed class FinanceReconciliationViewModel
{
    public int FiscalYear { get; init; }

    public Guid? BatchId { get; init; }

    public Guid? OrgUnitId { get; init; }

    public EstablishmentFinanceReconciliationResult? Result { get; init; }
}
