using HR.Health.Domain.Entities;

namespace HR.Health.Domain.Services;

/// <summary>One entity that holds clinical text: its clinical fields, its other text fields with the reason each is administrative, and the
/// controllers that may read it.</summary>
public sealed record ClinicalEntity(
    Type EntityType,
    IReadOnlyList<string> ClinicalFields,
    IReadOnlyDictionary<string, string> AdministrativeTextFields,
    IReadOnlyList<string> Controllers,
    bool AdministrativeRecord = false);

/// <summary>
/// PLAN-79 (P-4, P-9, G-TBH-03, D-TBH-4): the one table of HR.Health's clinical data. Each entity names its clinical fields — the
/// fields the clinical policy guards on every page (Tbh079ClinicalPolicyArchitectureTests), the audit log redacts and the key ring
/// encrypts at rest (ClinicalFieldProtection) — and every other text field of it with the reason it is administrative. The
/// controllers are the only ones that read the entity; each of their actions carries the clinical policy or one of the committee's.
/// A workplace accident is an administrative record (D-79-1): its one clinical field, the medical description, is read and written by
/// its own clinical controller only, and the administrative pages never carry it.
/// </summary>
public static class ClinicalDataCatalog
{
    /// <summary>The purpose of the key ring's protector for every clinical field. Never changed: a new purpose is a lost ring.</summary>
    public const string ProtectionPurpose = "HR.Health.Clinical.v1";

    /// <summary>The controller of an accident's medical description (D-79-1).</summary>
    public const string AccidentMedicalController = "WorkplaceAccidentMedical";

    public static readonly IReadOnlyList<ClinicalEntity> Entities =
    [
        new(typeof(MedicalRecord),
            [nameof(MedicalRecord.MedicalHistory), nameof(MedicalRecord.CurrentConditions), nameof(MedicalRecord.Allergies),
             nameof(MedicalRecord.Disabilities)],
            new Dictionary<string, string>
            {
                [nameof(MedicalRecord.CancellationReason)] = "why the record was cancelled — an administrative act of the clinician, shown on his page only",
            },
            ["MedicalRecords", "MedicalCommitteeReports", "MedicalRecommendations"]),
        new(typeof(MedicalRecommendation),
            [nameof(MedicalRecommendation.Details)],
            new Dictionary<string, string>
            {
                [nameof(MedicalRecommendation.IssuedBy)] = "the clinician's name",
            },
            ["MedicalRecommendations", "MedicalCommitteeReports"]),
        new(typeof(MedicalCommitteeReport),
            [nameof(MedicalCommitteeReport.Findings), nameof(MedicalCommitteeReport.RejectionReason), nameof(MedicalCommitteeReport.RevisionReason)],
            new Dictionary<string, string>
            {
                [nameof(MedicalCommitteeReport.IssuedBy)] = "the maker's name",
                [nameof(MedicalCommitteeReport.RelatedDocuments)] = "references of the report's documents (file names), no text of them",
                [nameof(MedicalCommitteeReport.CompensationLegalReference)] = "a compensation's legal reference (a law's article), sent to Payroll",
                [nameof(MedicalCommitteeReport.DecidedByName)] = "the director's name",
            },
            ["MedicalCommitteeReports", "MedicalRecords"]),
        new(typeof(PeriodicMedicalCheck),
            [nameof(PeriodicMedicalCheck.Summary), nameof(PeriodicMedicalCheck.Vitals)],
            new Dictionary<string, string>
            {
                [nameof(PeriodicMedicalCheck.CancellationReason)] = "why the check was cancelled — an administrative act of the clinician",
            },
            ["PeriodicMedicalChecks"]),
        new(typeof(HealthStatusEntry),
            [nameof(HealthStatusEntry.Notes)],
            new Dictionary<string, string>
            {
                [nameof(HealthStatusEntry.StatusCode)] = "a short code (100 characters at most) the clinician types; not one of P-9's encrypted fields, shown on the clinical pages only and redacted from the audit log",
            },
            ["HealthStatusEntries"]),
        new(typeof(HealthRetirementRecord),
            [nameof(HealthRetirementRecord.Reason)],
            new Dictionary<string, string>
            {
                [nameof(HealthRetirementRecord.Documents)] = "references of the file's documents (file names), no text of them",
            },
            ["HealthRetirementRecords"]),
        new(typeof(EmergencyOverride),
            [nameof(EmergencyOverride.Reason), nameof(EmergencyOverride.ReviewNote)],
            new Dictionary<string, string>
            {
                [nameof(EmergencyOverride.UsedByName)] = "the clinician's name",
                [nameof(EmergencyOverride.ReviewedByName)] = "the reviewer's name",
            },
            ["EmergencyOverrides", "MedicalRecommendations"]),
        new(typeof(WorkplaceAccident),
            [nameof(WorkplaceAccident.MedicalDescription)],
            new Dictionary<string, string>
            {
                [nameof(WorkplaceAccident.EmployeeName)] = "the employee's name",
                [nameof(WorkplaceAccident.Location)] = "where it happened (D-79-1: administrative)",
                [nameof(WorkplaceAccident.Description)] = "what happened and what was done, without medical detail (D-79-1)",
                [nameof(WorkplaceAccident.InvestigationNotes)] = "the investigation and the prevention measures (D-79-1)",
                [nameof(WorkplaceAccident.CancellationReason)] = "why the accident's record was cancelled — an administrative act",
            },
            [AccidentMedicalController],
            AdministrativeRecord: true),
    ];

    /// <summary>The clinical fields of an entity type (empty for an entity that holds none).</summary>
    public static IReadOnlyList<string> ClinicalFieldsOf(Type entityType) =>
        Entities.FirstOrDefault(e => e.EntityType == entityType)?.ClinicalFields ?? [];

    /// <summary>The controllers that read clinical data: every one of their actions carries a clinical or a committee policy.</summary>
    public static IReadOnlySet<string> ClinicalControllers { get; } =
        Entities.SelectMany(e => e.Controllers).ToHashSet(StringComparer.Ordinal);
}
