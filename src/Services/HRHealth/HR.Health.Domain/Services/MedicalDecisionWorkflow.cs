using HR.Health.Domain.Entities;
using HR.Health.Domain.Enums;

namespace HR.Health.Domain.Services;

public static class MedicalDecisionWorkflow
{
    public static bool RequiresRetirement(MedicalCommitteeRecommendation recommendation) =>
        recommendation == MedicalCommitteeRecommendation.Retirement;

    public static bool RequiresStatusUpdate(MedicalCommitteeRecommendation recommendation) =>
        recommendation is MedicalCommitteeRecommendation.LimitedDuties
            or MedicalCommitteeRecommendation.ReturnToWork;

    /// <summary>PLAN-78 (P-7): a retirement, limited duties, desk work and a compensation publish their decision at its approval.</summary>
    public static bool ShouldPublishDecision(MedicalCommitteeRecommendation recommendation) =>
        MedicalCommitteeDecisionRules.HasEffect(recommendation);

    public const string RetirementReason = "قرار لجنة طبية معتمد — تقاعد صحي";

    /// <summary>PLAN-78 (P-7): the retirement file names the report whose approval made it.</summary>
    public static HealthRetirementRecord CreateRetirementRecord(
        Guid employeeId, DateOnly effectiveDate, Guid? reportId = null, string? reason = null)
    {
        return new HealthRetirementRecord
        {
            Id = Guid.NewGuid(),
            EmployeeId = employeeId,
            EffectiveDate = effectiveDate,
            Reason = reason ?? RetirementReason,
            ReportId = reportId
        };
    }

    public static HealthStatusEntry CreateStatusEntry(
        Guid employeeId, MedicalCommitteeRecommendation recommendation)
    {
        var statusCode = recommendation switch
        {
            MedicalCommitteeRecommendation.LimitedDuties => "LIMITED_DUTIES",
            MedicalCommitteeRecommendation.ReturnToWork => "FIT_FOR_DUTY",
            _ => "OTHER"
        };

        return new HealthStatusEntry
        {
            Id = Guid.NewGuid(),
            EmployeeId = employeeId,
            EntryDate = DateTime.UtcNow,
            StatusCode = statusCode,
            Notes = "بناء على قرار اللجنة الطبية المعتمد"
        };
    }

    public static string MapRecommendationToMedicalRef(MedicalCommitteeRecommendation recommendation) =>
        recommendation switch
        {
            MedicalCommitteeRecommendation.Retirement => "MEDICAL_RETIREMENT",
            MedicalCommitteeRecommendation.LimitedDuties => "LIMITED_DUTIES",
            MedicalCommitteeRecommendation.ReturnToWork => "RETURN_TO_WORK",
            MedicalCommitteeRecommendation.DeskWork => "DESK_WORK",
            MedicalCommitteeRecommendation.Compensation => "COMPENSATION",
            _ => "OTHER"
        };
}
