using System.Text.Json;
using Compliance.Domain.Entities;
using Compliance.Domain.Enums;
using Compliance.Domain.Services;
using HR.Health.Domain.Entities;
using HR.Health.Domain.Enums;
using HR.Health.Domain.Services;
using HR.Training.Domain.Entities;
using HR.Training.Domain.Enums;
using HR.Training.Domain.Services;

namespace HRManagement.UnitTests;

public class Fun004JourneyMatrixTests
{
    private static string ResolveMatrixPath()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            var candidate = Path.Combine(dir.FullName, "docs", "fun-htc", "journey-matrix.json");
            if (System.IO.File.Exists(candidate))
                return candidate;
            dir = dir.Parent;
        }
        throw new FileNotFoundException("docs/fun-htc/journey-matrix.json");
    }

    [Fact]
    public void Matrix_includes_health_training_compliance()
    {
        using var doc = JsonDocument.Parse(System.IO.File.ReadAllText(ResolveMatrixPath()));
        var ids = doc.RootElement.GetProperty("journeys").EnumerateArray()
            .Select(j => j.GetProperty("id").GetString())
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        Assert.Contains("Health", ids);
        Assert.Contains("Training", ids);
        Assert.Contains("Compliance", ids);
    }
}

public class Fun004HealthPrivacyTests
{
    [Fact]
    public void Consent_required_for_clinical_action()
    {
        // PLAN-78 (P-4): the consent is a record of its own; the rule reads the record's consents, never four fields of the record.
        var now = DateTime.UtcNow;
        var record = new MedicalRecord { EmployeeId = Guid.NewGuid() };
        Assert.False(HealthPrivacyRules.HasActiveConsent(record, [], now));

        var consent = new MedicalConsent
        {
            MedicalRecordId = record.Id,
            Purpose = "فحص دوري",
            GivenAt = now.AddDays(-1),
            ExpiresAt = now.AddDays(30),
            DocumentFileId = Guid.NewGuid()
        };
        Assert.True(HealthPrivacyRules.HasActiveConsent(record, [consent], now));
    }

    [Fact]
    public void SoftCancel_medical_blocks_purge_until_retention()
    {
        var record = new MedicalRecord { EmployeeId = Guid.NewGuid() };
        HealthPrivacyRules.SoftCancel(record, "اختبار");
        Assert.True(record.IsCancelled);
        Assert.False(HealthPrivacyRules.CanPurgeAfterRetention(record));
        Assert.True(HealthPrivacyRules.CanPurgeAfterRetention(record, record.CancelledAt!.Value.AddDays(3651)));
    }

    [Fact]
    public void Insurance_lifecycle_transitions()
    {
        var card = new InsuranceCard
        {
            EmployeeId = Guid.NewGuid(),
            MemberNumber = "M1",
            IssueDate = DateOnly.FromDateTime(DateTime.UtcNow),
            ExpiryDate = DateOnly.FromDateTime(DateTime.UtcNow.AddYears(1)),
            Status = InsuranceCardStatus.Draft
        };
        Assert.True(InsuranceLifecycleRules.CanActivate(card));
        card.Status = InsuranceCardStatus.Active;
        Assert.True(InsuranceLifecycleRules.CanSuspend(card));
        Assert.True(InsuranceLifecycleRules.CanRevoke(card));
    }
}

public class Fun004TrainingCertTests
{
    [Fact]
    public void Checklist_precomplete_requires_enrolled_evidence()
    {
        var id = Guid.NewGuid();
        var items = TrainingChecklistDefaults.CreateFor(id).ToList();
        Assert.False(TrainingChecklistDefaults.PreCompleteGate(items));
        TrainingChecklistDefaults.Mark(items.First(i => i.Step == TrainingChecklistStep.Enrolled), null, "e1");
        Assert.True(TrainingChecklistDefaults.PreCompleteGate(items));
    }

    /// <summary>PLAN-80 (P-8): the number built from the course, the day and the employee gave way to a random code a lookup reads back.</summary>
    [Fact]
    public void Certificate_number_and_verify_format()
    {
        var code = CertificateCode.New();
        Assert.True(CertificateCode.TryNormalize(CertificateCode.Format(code).ToLowerInvariant(), out var typed));
        Assert.Equal(code, typed);
        Assert.False(CertificateCode.TryNormalize("bad", out _));
        Assert.False(CertificateCode.TryNormalize("CERT-ABC-20260612-111111", out _));
    }
}

public class Fun004ComplianceProtectionTests
{
    [Fact]
    public void Anonymous_hides_reporter_from_non_investigator()
    {
        var c = new Complaint
        {
            FiledBy = "secret",
            Subject = "x",
            IsAnonymous = true,
            AssignedTo = Guid.NewGuid(),
            ReporterProtectedId = Guid.NewGuid()
        };
        Assert.False(ComplaintProtectionRules.CanSeeReporter(c, new ComplaintActor(Guid.NewGuid(), Guid.NewGuid()), isInvestigatorRole: false));
        Assert.True(ComplaintProtectionRules.CanSeeReporter(c, new ComplaintActor(Guid.NewGuid(), c.AssignedTo), isInvestigatorRole: true));
    }

    [Fact]
    public void Cannot_assign_reporter_as_investigator()
    {
        var reporter = Guid.NewGuid();
        var c = new Complaint
        {
            FiledBy = "a",
            Subject = "s",
            ReporterProtectedId = reporter
        };
        Assert.False(ComplaintProtectionRules.CanAssignInvestigator(c, reporter, new ComplaintActor(Guid.NewGuid(), Guid.NewGuid())));
        Assert.True(ComplaintProtectionRules.CanAssignInvestigator(c, Guid.NewGuid(), new ComplaintActor(Guid.NewGuid(), Guid.NewGuid())));
    }

    [Fact]
    public void CanIssue_blocks_pending_appeal()
    {
        Assert.True(DisciplinaryWorkflowRules.CanIssue(AppealStatus.None));
        Assert.False(DisciplinaryWorkflowRules.CanIssue(AppealStatus.Pending));
    }
}
