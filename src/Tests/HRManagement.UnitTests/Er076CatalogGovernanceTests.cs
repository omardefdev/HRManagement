using Compliance.Domain.Entities;
using Compliance.Domain.Enums;
using Compliance.Domain.Services;
using Compliance.Infrastructure.Legal;
using HRManagement.ServiceDefaults;
using HRManagement.ServiceDefaults.LegalControl;
using HRManagement.TestSupport;

namespace HRManagement.UnitTests;

/// <summary>
/// PLAN-76 (P-4, P-5, P-6, G-ER-04, D-76-1): the catalogue of sanctions — three different people before a version is published; a type with
/// an effect only on a certified source or an active, unexpired exception; a type's coherent parameters; «modified» only to a lower rank of
/// the same version; the certifier's named paths.
/// </summary>
public sealed class Er076CatalogGovernanceTests
{
    private static readonly Guid Editor = Guid.Parse("76000000-0000-4000-8000-0000000000e1");
    private static readonly Guid Reviewer = Guid.Parse("76000000-0000-4000-8000-0000000000e2");
    private static readonly Guid Certifier = Guid.Parse("76000000-0000-4000-8000-0000000000e3");
    private static readonly Guid Outsider = Guid.Parse("76000000-0000-4000-8000-0000000000e4");

    private static DisciplinaryCatalogVersion Version(CatalogVersionState state = CatalogVersionState.Draft)
    {
        var version = new DisciplinaryCatalogVersion
        {
            LegalRegimeId = "law50",
            Number = 1,
            MonthlyDeductionCapPercent = 25m,
            State = state,
            Editors = SanctionCatalogRules.AddEditor(null, Editor)
        };
        version.Types.Add(Type("T-1", 1, SanctionCategory.Minor));
        return version;
    }

    private static DisciplinarySanctionType Type(string code, int rank, SanctionCategory category, decimal? deduction = null, int? months = null,
        int? suspension = null, decimal? kept = null, int? promotion = null, string source = "SYR-LAW-50-2004", string? exception = null) => new()
        {
            Code = code,
            Rank = rank,
            NameAr = $"عقوبة {code}",
            Category = category,
            LegalSourceId = source,
            Article = "1",
            Str002ExceptionId = exception,
            DeductionPercent = deduction,
            DeductionMonths = months,
            SuspensionDays = suspension,
            SuspensionPayPercent = kept,
            PromotionBlockMonths = promotion
        };

    // ---------------------------------------------------------------- the three people

    [Fact]
    public void The_editor_never_reviews_certifies_or_publishes_his_version()
    {
        var draft = Version();
        Assert.Equal(SanctionCatalogRules.EditorReviewsMessage, SanctionCatalogRules.CheckReview(draft, Editor));

        var reviewed = Version(CatalogVersionState.Reviewed);
        reviewed.ReviewedBy = Reviewer;
        Assert.Equal(SanctionCatalogRules.EditorReviewsMessage, SanctionCatalogRules.CheckCertify(reviewed, Editor));

        var certified = Version(CatalogVersionState.Certified);
        certified.ReviewedBy = Reviewer;
        certified.CertifiedBy = Certifier;
        Assert.Equal(SanctionCatalogRules.EditorReviewsMessage, SanctionCatalogRules.CheckPublish(certified, Editor));
    }

    [Fact]
    public void The_certifier_is_a_third_person_and_the_publisher_is_the_reviewer_or_the_certifier()
    {
        var reviewed = Version(CatalogVersionState.Reviewed);
        reviewed.ReviewedBy = Reviewer;
        Assert.Equal(SanctionCatalogRules.ReviewerCertifiesMessage, SanctionCatalogRules.CheckCertify(reviewed, Reviewer));
        Assert.Null(SanctionCatalogRules.CheckCertify(reviewed, Certifier));

        var certified = Version(CatalogVersionState.Certified);
        certified.ReviewedBy = Reviewer;
        certified.CertifiedBy = Certifier;
        Assert.Null(SanctionCatalogRules.CheckPublish(certified, Reviewer));
        Assert.Null(SanctionCatalogRules.CheckPublish(certified, Certifier));
        Assert.Equal(SanctionCatalogRules.PublisherMessage, SanctionCatalogRules.CheckPublish(certified, Outsider));
    }

    [Fact]
    public void The_steps_go_in_order_and_an_empty_version_is_never_reviewed()
    {
        Assert.Null(SanctionCatalogRules.CheckReview(Version(), Reviewer));
        Assert.Equal(SanctionCatalogRules.NotReviewedMessage, SanctionCatalogRules.CheckCertify(Version(), Certifier));
        Assert.Equal(SanctionCatalogRules.NotCertifiedMessage, SanctionCatalogRules.CheckPublish(Version(CatalogVersionState.Reviewed), Reviewer));
        var empty = Version();
        empty.Types.Clear();
        Assert.Equal(SanctionCatalogRules.EmptyVersionMessage, SanctionCatalogRules.CheckReview(empty, Reviewer));
    }

    [Fact]
    public void An_edit_of_a_reviewed_or_certified_draft_returns_it_to_a_draft_and_makes_the_reviewer_an_editor()
    {
        var certified = Version(CatalogVersionState.Certified);
        certified.ReviewedBy = Reviewer;
        certified.ReviewedAt = DateTime.UtcNow;
        certified.CertifiedBy = Certifier;
        certified.CertifiedAt = DateTime.UtcNow;

        Assert.Null(SanctionCatalogRules.ApplyEdit(certified, Reviewer));
        Assert.Equal(CatalogVersionState.Draft, certified.State);
        Assert.Null(certified.ReviewedBy);
        Assert.Null(certified.CertifiedBy);
        // He edited it: he no longer reviews it.
        Assert.Equal(SanctionCatalogRules.EditorReviewsMessage, SanctionCatalogRules.CheckReview(certified, Reviewer));
    }

    [Theory]
    [InlineData(CatalogVersionState.Published)]
    [InlineData(CatalogVersionState.Superseded)]
    public void A_published_or_superseded_version_is_never_edited(CatalogVersionState state)
    {
        var version = Version(state);
        Assert.Equal(SanctionCatalogRules.NotEditableMessage, SanctionCatalogRules.ApplyEdit(version, Outsider));
        Assert.Equal(state, version.State);
    }

    // ---------------------------------------------------------------- a type's rules

    [Fact]
    public void A_deduction_has_both_numbers_and_its_percent_is_not_above_the_cap()
    {
        Assert.Equal(SanctionCatalogRules.DeductionPairMessage, SanctionCatalogRules.CheckType(Type("D", 2, SanctionCategory.Minor, deduction: 10m), 25m));
        Assert.Null(SanctionCatalogRules.CheckType(Type("D", 2, SanctionCategory.Minor, deduction: 25m, months: 2), 25m));
        Assert.Equal(SanctionCatalogRules.DeductionCapMessage, SanctionCatalogRules.CheckType(Type("D", 2, SanctionCategory.Minor, deduction: 25.01m, months: 2), 25m));
        Assert.Equal(SanctionCatalogRules.DeductionCapMessage, SanctionCatalogRules.CheckType(Type("D", 2, SanctionCategory.Minor, deduction: 0m, months: 2), 25m));
    }

    [Theory]
    [InlineData(10, 0, true)]
    [InlineData(10, 100, true)]
    [InlineData(10, 100.01, false)]
    [InlineData(10, -1, false)]
    [InlineData(0, 0, false)]
    public void A_suspension_has_its_days_and_a_pay_percent_from_0_to_100(int days, double kept, bool valid)
    {
        var error = SanctionCatalogRules.CheckType(Type("S", 5, SanctionCategory.Major, suspension: days, kept: (decimal)kept), 25m);
        Assert.Equal(valid, error is null);
    }

    [Fact]
    public void A_dismissal_carries_no_deduction_suspension_or_block()
    {
        Assert.Null(SanctionCatalogRules.CheckType(Type("X", 6, SanctionCategory.Dismissal), 25m));
        Assert.Equal(SanctionCatalogRules.DismissalEffectMessage, SanctionCatalogRules.CheckType(Type("X", 6, SanctionCategory.Dismissal, promotion: 12), 25m));
        Assert.Equal(SanctionCatalogRules.DismissalEffectMessage, SanctionCatalogRules.CheckType(Type("X", 6, SanctionCategory.Dismissal, deduction: 5m, months: 1), 25m));
    }

    [Fact]
    public void A_type_with_an_effect_and_its_four_words_and_chain()
    {
        Assert.False(SanctionCatalogRules.HasEffect(Type("W", 1, SanctionCategory.Minor)));
        Assert.True(SanctionCatalogRules.HasEffect(Type("D", 2, SanctionCategory.Minor, deduction: 10m, months: 3)));
        Assert.True(SanctionCatalogRules.HasEffect(Type("P", 4, SanctionCategory.Minor, promotion: 12)));
        Assert.True(SanctionCatalogRules.HasEffect(Type("X", 6, SanctionCategory.Dismissal)));

        Assert.Equal(ActionType.Warning, SanctionCatalogRules.ActionTypeOf(Type("W", 1, SanctionCategory.Minor)));
        Assert.Equal(ActionType.Other, SanctionCatalogRules.ActionTypeOf(Type("D", 2, SanctionCategory.Minor, deduction: 10m, months: 3)));
        Assert.Equal(ActionType.Suspension, SanctionCatalogRules.ActionTypeOf(Type("S", 5, SanctionCategory.Major, suspension: 10, kept: 0m)));
        Assert.Equal(ActionType.Dismissal, SanctionCatalogRules.ActionTypeOf(Type("X", 6, SanctionCategory.Dismissal)));

        Assert.Equal(DisciplinaryWorkflowRules.WarningWorkflowCode, SanctionCatalogRules.WorkflowCodeFor(SanctionCategory.Minor));
        Assert.Equal(DisciplinaryWorkflowRules.MajorWorkflowCode, SanctionCatalogRules.WorkflowCodeFor(SanctionCategory.Major));
        Assert.Equal(DisciplinaryWorkflowRules.DismissalWorkflowCode, SanctionCatalogRules.WorkflowCodeFor(SanctionCategory.Dismissal));
    }

    [Fact]
    public void Codes_and_ranks_are_unique_in_their_version()
    {
        var version = Version();
        Assert.Equal(SanctionCatalogRules.DuplicateCodeMessage, SanctionCatalogRules.CheckUnique(version.Types, Type("t-1", 9, SanctionCategory.Minor)));
        Assert.Equal(SanctionCatalogRules.DuplicateRankMessage, SanctionCatalogRules.CheckUnique(version.Types, Type("T-2", 1, SanctionCategory.Minor)));
        Assert.Null(SanctionCatalogRules.CheckUnique(version.Types, Type("T-2", 2, SanctionCategory.Minor)));
    }

    // ---------------------------------------------------------------- «modified» by the rank

    [Fact]
    public void A_modified_decision_takes_a_lower_rank_of_the_same_version_and_the_lowest_cannot_be_modified()
    {
        var versionId = Guid.NewGuid();
        var lighter = Type("L", 2, SanctionCategory.Minor);
        lighter.CatalogVersionId = versionId;
        var same = Type("S", 4, SanctionCategory.Minor);
        same.CatalogVersionId = versionId;
        var other = Type("O", 1, SanctionCategory.Minor);
        other.CatalogVersionId = Guid.NewGuid();

        Assert.Null(SanctionCatalogRules.CheckSubstitute(versionId, 4, 1, lighter));
        Assert.Equal(SanctionCatalogRules.SubstituteMessage, SanctionCatalogRules.CheckSubstitute(versionId, 4, 1, same));
        Assert.Equal(SanctionCatalogRules.SubstituteMessage, SanctionCatalogRules.CheckSubstitute(versionId, 4, 1, other));
        Assert.Equal(SanctionCatalogRules.SubstituteMessage, SanctionCatalogRules.CheckSubstitute(versionId, 4, 1, null));
        Assert.Equal(SanctionCatalogRules.LowestNotModifiableMessage, SanctionCatalogRules.CheckSubstitute(versionId, 1, 1, lighter));
    }

    // ---------------------------------------------------------------- the certification gate

    private const string Register = """
        { "register": [
          { "legalSourceId": "SRC-PLACEHOLDER", "status": "active", "certifiedTextHash": "PLACEHOLDER_HASH_PENDING_CERTIFIED_COPY", "titleAr": "أ" },
          { "legalSourceId": "SRC-CERTIFIED", "status": "active", "certifiedTextHash": "9f2c1a", "titleAr": "ب" },
          { "legalSourceId": "SRC-REPEALED", "status": "repealed", "certifiedTextHash": "9f2c1a", "titleAr": "ج" }
        ] }
        """;

    private static DisciplinaryLegalSourceValidator Gate() =>
        new(LegislationRegisterPack.Parse(Register), new Er076Sanctions.FakeControls(
            [
                new CatalogException { ExceptionId = "EXC-DISC-1", Status = "Active", ExpiresOn = "2027-01-31", LinkedRequirementIds = ["CTRL-DISC-1"] },
                new CatalogException { ExceptionId = "EXC-DISC-OFF", Status = "Closed", ExpiresOn = "2027-12-31", LinkedRequirementIds = ["CTRL-DISC-1"] },
                new CatalogException { ExceptionId = "EXC-PAY-1", Status = "Active", ExpiresOn = "2027-01-31", LinkedRequirementIds = ["CTRL-PAY-1"] },
                new CatalogException { ExceptionId = "EXC-UNLINKED", Status = "Active", ExpiresOn = "2027-01-31" },
            ],
            [
                new CatalogControl { RequirementId = "CTRL-DISC-1", Domain = DisciplinaryLegalSourceValidator.DisciplineDomain, Title = "د" },
                new CatalogControl { RequirementId = "CTRL-PAY-1", Domain = "payroll", Title = "ر" },
            ]));

    private static readonly DateOnly Today = new(2026, 12, 22);

    [Fact]
    public void A_type_with_an_effect_on_a_placeholder_hash_is_refused_and_one_without_an_effect_passes()
    {
        var gate = Gate();
        var deduction = Type("D", 2, SanctionCategory.Minor, deduction: 10m, months: 3, source: "SRC-PLACEHOLDER");
        Assert.StartsWith(DisciplinaryLegalSourceValidator.GateMessage, gate.CheckForPublish(deduction, Today));
        Assert.Null(gate.CheckForPublish(Type("W", 1, SanctionCategory.Minor, source: "SRC-PLACEHOLDER"), Today));
        Assert.StartsWith(DisciplinaryLegalSourceValidator.GateMessage, gate.CheckForPublish(Type("X", 6, SanctionCategory.Dismissal, source: "SRC-PLACEHOLDER"), Today));
        Assert.Null(gate.CheckForPublish(Type("D", 2, SanctionCategory.Minor, deduction: 10m, months: 3, source: "SRC-CERTIFIED"), Today));
    }

    [Fact]
    public void An_exception_counts_while_it_is_active_and_not_expired()
    {
        var gate = Gate();
        var cited = Type("D", 2, SanctionCategory.Minor, deduction: 10m, months: 3, source: "SRC-PLACEHOLDER", exception: "EXC-DISC-1");
        Assert.Null(gate.CheckForPublish(cited, new DateOnly(2027, 1, 31)));
        Assert.StartsWith(DisciplinaryLegalSourceValidator.GateMessage, gate.CheckForPublish(cited, new DateOnly(2027, 2, 1)));
        Assert.True(gate.EffectStands(cited, new DateOnly(2027, 1, 31)));
        Assert.False(gate.EffectStands(cited, new DateOnly(2027, 2, 1)));

        var closed = Type("D", 2, SanctionCategory.Minor, deduction: 10m, months: 3, source: "SRC-PLACEHOLDER", exception: "EXC-DISC-OFF");
        Assert.StartsWith(DisciplinaryLegalSourceValidator.GateMessage, gate.CheckForPublish(closed, Today));
    }

    [Fact]
    public void An_exception_grounds_a_sanction_only_when_it_is_linked_to_a_control_of_discipline()
    {
        // Review of PLAN-76: an active exception signed for another matter (a payroll control, or none) grounds no sanction's effect.
        var gate = Gate();
        foreach (var other in new[] { "EXC-PAY-1", "EXC-UNLINKED" })
        {
            var cited = Type("D", 2, SanctionCategory.Minor, deduction: 10m, months: 3, source: "SRC-PLACEHOLDER", exception: other);
            Assert.StartsWith(DisciplinaryLegalSourceValidator.GateMessage, gate.CheckForPublish(cited, Today));
            Assert.False(gate.EffectStands(cited, Today));
        }
    }

    [Fact]
    public void No_exception_of_the_shipped_catalog_grounds_a_sanction_today()
    {
        // The repository's STR-002 catalog has no control of discipline: its active exceptions (Law 50's among them) ground no effect, so a
        // real catalogue publishes types without an effect only until the owner certifies the text or signs an exception about discipline.
        var path = RepoPaths.Resolve("docs", "str-legal", "control-catalog.json");
        var document = System.Text.Json.JsonSerializer.Deserialize<ControlCatalogDocument>(System.IO.File.ReadAllText(path),
            new System.Text.Json.JsonSerializerOptions { PropertyNameCaseInsensitive = true, ReadCommentHandling = System.Text.Json.JsonCommentHandling.Skip })!;
        var gate = new DisciplinaryLegalSourceValidator(LegislationRegisterPack.Load(),
            new Er076Sanctions.FakeControls([.. document.Exceptions], [.. document.Controls]));
        Assert.Contains(document.Exceptions, e => e.ExceptionId == "EX-STR2-LAW50-UNCERTIFIED" && e.Status == "Active");
        foreach (var exception in document.Exceptions)
        {
            var cited = Type("D", 2, SanctionCategory.Minor, deduction: 10m, months: 3, exception: exception.ExceptionId);
            Assert.StartsWith(DisciplinaryLegalSourceValidator.GateMessage, gate.CheckForPublish(cited, Today));
        }
    }

    [Fact]
    public void Every_type_needs_an_active_source_of_the_register()
    {
        var gate = Gate();
        Assert.StartsWith(DisciplinaryLegalSourceValidator.UnknownSourceMessage, gate.CheckForPublish(Type("W", 1, SanctionCategory.Minor, source: "SRC-NONE"), Today));
        Assert.StartsWith(DisciplinaryLegalSourceValidator.UnknownSourceMessage, gate.CheckForPublish(Type("W", 1, SanctionCategory.Minor, source: "SRC-REPEALED"), Today));
    }

    [Fact]
    public void The_shipped_register_certifies_nothing_today()
    {
        // D-76-1: every hash of the repository's register is a placeholder, so a real catalogue publishes types without an effect only.
        var register = LegislationRegisterPack.Parse(System.IO.File.ReadAllText(RepoPaths.Resolve("docs", "syr", "legislation-register.json")));
        var law50 = register.Find("SYR-LAW-50-2004");
        Assert.NotNull(law50);
        Assert.False(DisciplinaryLegalSourceValidator.IsCertified(law50!.CertifiedTextHash));
    }

    // ---------------------------------------------------------------- the certifier's reach

    [Fact]
    public void The_certifier_reaches_a_versions_details_certification_and_publication_and_not_the_list()
    {
        var id = Guid.NewGuid();
        Assert.True(GatewayComplianceErPaths.TryGetPolicy("GET", $"/ui/compliance/DisciplinaryCatalog/Details/{id}", out var details));
        Assert.Equal(HrManagementPolicies.ComplianceCatalogAccess, details);
        Assert.True(GatewayComplianceErPaths.TryGetPolicy("POST", $"/ui/compliance/DisciplinaryCatalog/Certify/{id}", out var certify));
        Assert.Equal(HrManagementPolicies.ComplianceCatalogCertify, certify);
        Assert.True(GatewayComplianceErPaths.TryGetPolicy("POST", $"/ui/compliance/DisciplinaryCatalog/Publish/{id}", out var publish));
        Assert.Equal(HrManagementPolicies.ComplianceCatalogPublish, publish);
        Assert.False(GatewayComplianceErPaths.TryGetPolicy("GET", "/ui/compliance/DisciplinaryCatalog", out _));
        Assert.False(GatewayComplianceErPaths.TryGetPolicy("POST", $"/ui/compliance/DisciplinaryCatalog/AddType/{id}", out _));
        Assert.False(GatewayComplianceErPaths.TryGetPolicy("POST", $"/ui/compliance/DisciplinaryCatalog/Review/{id}", out _));
    }
}
