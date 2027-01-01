using HRManagement.SharedKernel.Input;
using System.ComponentModel.DataAnnotations;
using HR.Health.Domain.Entities;
using HR.Health.Domain.Enums;
using HRManagement.ServiceDefaults.Localization;
using Microsoft.AspNetCore.Mvc;

namespace HR.Health.Web.Models;

/// <summary>
/// PLAN-78 (P-7, P-10): a committee report's proposal and its edit while it is a draft — the session's day, the findings (clinical text
/// that stays in HR.Health), the recommendation and what its type carries. The record and the committee are fixed at the proposal; the
/// maker, the status and every decision field are the server's.
/// </summary>
public class MedicalCommitteeReportInput
{
    [Display(Name = "اللجنة")]
    public Guid? CommitteeId { get; set; }

    [Display(Name = "الملف الطبي")]
    public Guid? MedicalRecordId { get; set; }

    /// <summary>A revision names the approved report it revises, with its reason (P-10).</summary>
    public Guid? RevisesReportId { get; set; }

    [Display(Name = "سبب المراجعة")]
    [MaxLength(MedicalCommitteeReport.ReasonMaxLength)]
    public string? RevisionReason { get; set; }

    [Display(Name = "تاريخ الانعقاد")]
    public DateOnly? CommitteeDate { get; set; }

    [Display(Name = "النتائج")]
    [MaxLength(8000)]
    public string? Findings { get; set; }

    [Display(Name = "التوصية")]
    public MedicalCommitteeRecommendation Recommendation { get; set; }

    [Display(Name = "تاريخ نفاذ التقاعد")]
    public DateOnly? EffectiveDate { get; set; }

    [Display(Name = "أول يوم في المهام")]
    public DateOnly? DutyFirstDay { get; set; }

    [Display(Name = "يوم المراجعة")]
    [HrDateNotBefore(nameof(DutyFirstDay))]
    public DateOnly? DutyReviewDay { get; set; }

    /// <summary>
    /// A number input posts «254321.5» whatever the page's culture; HR.Health's culture is ar-SY, whose stock binder refuses the point, so
    /// the amount binds invariantly (as Payroll's manual inputs do).
    /// </summary>
    [Display(Name = "مبلغ التعويض")]
    [Range(typeof(decimal), "0", "999999999")]
    [ModelBinder(typeof(HrInvariantDecimalModelBinder))]
    public decimal? CompensationAmount { get; set; }

    [Display(Name = "السند القانوني للتعويض")]
    [MaxLength(MedicalCommitteeReport.LegalReferenceMaxLength)]
    public string? CompensationLegalReference { get; set; }

    [Display(Name = "المستندات")]
    [MaxLength(1000)]
    public string? RelatedDocuments { get; set; }

    public static MedicalCommitteeReportInput From(MedicalCommitteeReport report) => new()
    {
        CommitteeId = report.CommitteeId,
        MedicalRecordId = report.MedicalRecordId,
        RevisesReportId = report.RevisesReportId,
        RevisionReason = report.RevisionReason,
        CommitteeDate = report.CommitteeDate,
        Findings = report.Findings,
        Recommendation = report.Recommendation,
        EffectiveDate = report.EffectiveDate,
        DutyFirstDay = report.DutyFirstDay,
        DutyReviewDay = report.DutyReviewDay,
        CompensationAmount = report.CompensationAmount,
        CompensationLegalReference = report.CompensationLegalReference,
        RelatedDocuments = report.RelatedDocuments
    };
}
