using System.ComponentModel.DataAnnotations;
using System.Reflection;
using HR.Contracts.Application.Abstractions;
using HR.Contracts.Application.Features.SeparationRecords;
using HR.Contracts.Application.Services;
using HR.Contracts.Domain.Entities;
using HR.Contracts.Domain.Enums;
using HRManagement.ServiceDefaults.Localization;
using HRManagement.SharedKernel.Legal;
using HRManagement.TestSupport.Integration;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using static HRManagement.SharedKernel.Legal.ServiceRegimeSeparationRules;

namespace HRManagement.UnitTests;

/// <summary>
/// PLAN-61 (§1, P-4): the separation types catalog — the pack's v2 and v1's fallback, D-SEP-1's values, the six rules (the type of the
/// regime, the legal status, the notice in Damascus, the evidence, no invented article, fail-closed), the routing and the types list.
/// </summary>
public sealed class Sep061TypeCatalogTests
{
    private static readonly DateOnly Requested = new(2026, 12, 3);

    private static SeparationTypeCatalog Catalog(FakeHrCoreActiveRegimeClient regimes, bool allowPending = false) =>
        new(regimes,
            Options.Create(new SeparationOptions { LegalCatalog = new SeparationLegalCatalogOptions { AllowPendingLegalReview = allowPending } }),
            NullLogger<SeparationTypeCatalog>.Instance);

    private static SeparationCatalogResult Judge(
        string regime, SeparationType type, DateOnly effective, SeparationCheckPoint at, SeparationEvidence? evidence = null) =>
        SeparationTypeCatalog.Judge(regime, type, effective, Requested, evidence ?? SeparationEvidence.None, at, allowPendingLegalReview: false);

    // ── The pack: v2 for every regime, with D-SEP-1's values.

    public static TheoryData<string, string?, int> Regimes() => new()
    {
        { "law50", "SYR-LAW-50-2004", 30 },
        { "law53", "SYR-LAW-53-2021", 30 },
        { "special_banking", null, 30 },
        { "special_judiciary", null, 60 }
    };

    [Theory]
    [MemberData(nameof(Regimes))]
    public void The_shipped_pack_is_v2_with_D_SEP_1s_values(string regime, string? source, int resignationNotice)
    {
        var rules = GetRules(regime);
        Assert.NotNull(rules);
        Assert.Equal(2, rules!.FormatVersion);

        string[] expected = ["resignation", "retirement", "termination", "medical", "disciplinary", "judicial", "death"];
        if (regime == "law53")
            expected = [.. expected, "contract_end"];
        Assert.Equal(expected.Order(), rules.Types.Select(t => t.Code).Order());

        foreach (var type in rules.Types)
        {
            Assert.Equal(type.Code == "resignation" ? resignationNotice : 0, type.NoticeDays);
            Assert.Equal(type.Code is "disciplinary" or "judicial", type.IsSensitive);
            Assert.Equal(DefaultEvidence(type.Code), type.Evidence);
            Assert.Equal(source, type.LegalSourceId);
            Assert.Null(type.Article);
            Assert.Equal(LegalStatus.ApprovedInterim, type.Status);
        }
    }

    [Fact]
    public void A_v1_pack_is_read_with_its_defaults()
    {
        var rules = Parse("""
            {"separation_rules":[{"regime":"law50","allowed_types":["resignation","termination","disciplinary"],"notice_days":45,"pension_handoff":"GOSI"}]}
            """);

        var law50 = Assert.Single(rules).Value;
        Assert.Equal(1, law50.FormatVersion);
        Assert.Equal(["resignation", "termination", "disciplinary"], law50.Types.Select(t => t.Code));
        Assert.All(law50.Types, t => Assert.Equal(LegalStatus.ApprovedInterim, t.Status));
        Assert.All(law50.Types, t => Assert.Null(t.LegalSourceId));
        Assert.Equal(45, law50.Type("resignation")!.NoticeDays);
        Assert.Equal(0, law50.Type("termination")!.NoticeDays);
        Assert.True(law50.Type("disciplinary")!.IsSensitive);
        Assert.False(law50.Type("termination")!.IsSensitive);
        Assert.Equal(EvidenceKind.ResignationLetter, law50.Type("resignation")!.Evidence);
        Assert.Equal(EvidenceKind.DecisionRef, law50.Type("disciplinary")!.Evidence);
    }

    [Fact]
    public void A_regime_counts_only_with_a_type_and_a_v2_type_without_a_status_is_not_reviewed()
    {
        var rules = Parse("""
            {"separation_rules":[
              {"regime":"empty","pension_handoff":"GOSI","types":[]},
              {"regime":"v2","pension_handoff":"GOSI","types":[{"code":"termination","notice_days":0}]}]}
            """);

        var v2 = Assert.Single(rules).Value;
        Assert.Equal("v2", v2.Regime);
        Assert.Equal(LegalStatus.PendingLegalReview, v2.Type("termination")!.Status);
        Assert.Equal(ApprovalPath.Standard, v2.Type("termination")!.Approval);
        Assert.Equal(4, Parse(System.IO.File.ReadAllText(System.IO.Path.Combine(RepoRoot(), "docs", "syr", "service-regimes.json"))).Count);
    }

    [Fact]
    public void Death_is_the_enums_last_value_with_its_code()
    {
        Assert.Equal(SeparationType.Death, Enum.GetValues<SeparationType>().Last());
        Assert.Equal("death", ToSeparationTypeCode(nameof(SeparationType.Death)));
        var display = typeof(SeparationType).GetField(nameof(SeparationType.Death))!.GetCustomAttribute<DisplayAttribute>()!.Name;
        Assert.Equal("وفاة", display);
        Assert.Equal("وفاة", SeparationApprovalService.TypeLabel(SeparationType.Death));
    }

    // ── Rule 1: a type the regime does not list.

    [Fact]
    public void A_type_the_regime_does_not_allow_is_refused_with_both_arabic_names()
    {
        var result = Judge("law50", SeparationType.EndOfContract, Requested, SeparationCheckPoint.Creation);

        Assert.False(result.Success);
        Assert.Equal(SeparationRefusalKind.TypeNotAllowed, result.Kind);
        Assert.Equal("نوع الإنهاء (انتهاء عقد) غير مسموح لنظام الخدمة (القانون الأساسي للعاملين في الدولة).", result.Error);
        Assert.True(Judge("law53", SeparationType.EndOfContract, Requested, SeparationCheckPoint.Creation).Success);
    }

    [Theory]
    [InlineData(SeparationType.Medical)]
    [InlineData(SeparationType.Disciplinary)]
    [InlineData(SeparationType.Judicial)]
    [InlineData(SeparationType.Death)]
    public void The_types_v1_refused_are_allowed_now(SeparationType type)
    {
        foreach (var regime in new[] { "law50", "law53", "special_banking", "special_judiciary" })
            Assert.True(Judge(regime, type, Requested, SeparationCheckPoint.Creation).Success, $"{regime}/{type}");
    }

    // ── Rule 2: the legal status, with the setting off and on.

    /// <summary>
    /// The review's case: a status or an approval path the catalog does not know fails closed — the type reads as not reviewed (refused
    /// outside Development) and routes to the sensitive chain; the known values are read in any case.
    /// </summary>
    [Fact]
    public void An_unknown_status_or_approval_path_fails_closed()
    {
        var rules = Parse("""
            {"separation_rules":[{"regime":"x","pension_handoff":"GOSI","types":[
              {"code":"termination","notice_days":0,"approval":"standard","status":"Certifed"},
              {"code":"retirement","notice_days":0,"approval":"sensitve","status":"ApprovedInterim"},
              {"code":"medical","notice_days":0,"approval":"Sensitive","status":"approvedinterim"}]}]}
            """)["x"];

        Assert.Equal((ApprovalPath.Standard, LegalStatus.PendingLegalReview), (rules.Type("termination")!.Approval, rules.Type("termination")!.Status));
        Assert.Equal((ApprovalPath.Sensitive, LegalStatus.PendingLegalReview), (rules.Type("retirement")!.Approval, rules.Type("retirement")!.Status));
        Assert.True(rules.Type("retirement")!.IsSensitive);
        Assert.Equal((ApprovalPath.Sensitive, LegalStatus.ApprovedInterim), (rules.Type("medical")!.Approval, rules.Type("medical")!.Status));
        var refused = SeparationTypeCatalog.Judge(rules, "x", SeparationType.Termination, Requested, Requested, SeparationEvidence.None,
            SeparationCheckPoint.Creation, allowPendingLegalReview: false);
        Assert.Equal(SeparationRefusalKind.PendingLegalReview, refused.Kind);
    }

    [Fact]
    public void PendingLegalReview_is_refused_unless_the_setting_allows_it()
    {
        var rules = Parse("""
            {"separation_rules":[{"regime":"x","pension_handoff":"GOSI","types":[{"code":"termination","notice_days":0,"approval":"standard","status":"PendingLegalReview"}]}]}
            """)["x"];

        var off = SeparationTypeCatalog.Judge(rules, "x", SeparationType.Termination, Requested, Requested, SeparationEvidence.None,
            SeparationCheckPoint.Creation, allowPendingLegalReview: false);
        var on = SeparationTypeCatalog.Judge(rules, "x", SeparationType.Termination, Requested, Requested, SeparationEvidence.None,
            SeparationCheckPoint.Creation, allowPendingLegalReview: true);

        Assert.Equal((false, SeparationTypeCatalog.PendingLegalReviewMessage, SeparationRefusalKind.PendingLegalReview), (off.Success, off.Error, off.Kind));
        Assert.True(on.Success);
        Assert.Equal(LegalStatus.PendingLegalReview, on.Rule!.Status);
    }

    [Fact]
    public void The_setting_is_off_in_appsettings_json_and_on_in_development_only()
    {
        var web = Path.Combine(RepoRoot(), "src", "Services", "HRContracts", "HR.Contracts.Web");
        static bool? Read(string file)
        {
            using var doc = System.Text.Json.JsonDocument.Parse(System.IO.File.ReadAllText(file));
            return doc.RootElement.TryGetProperty("Separation", out var sep)
                   && sep.TryGetProperty("LegalCatalog", out var cat)
                   && cat.TryGetProperty("AllowPendingLegalReview", out var allow)
                ? allow.GetBoolean()
                : null;
        }

        Assert.False(Read(Path.Combine(web, "appsettings.json")));
        Assert.True(Read(Path.Combine(web, "appsettings.Development.json")));
        Assert.NotEqual(true, Read(Path.Combine(web, "appsettings.Production.json")));
        Assert.NotEqual(true, Read(Path.Combine(web, "appsettings.Staging.json")));
        Assert.False(new SeparationLegalCatalogOptions().AllowPendingLegalReview);
    }

    // ── Rule 3: the notice, from the request date, both Damascus dates.

    [Fact]
    public void A_resignation_needs_its_notice_and_a_reason_to_shorten_it()
    {
        var boundary = Requested.AddDays(30);
        Assert.True(Judge("law50", SeparationType.Resignation, boundary, SeparationCheckPoint.Creation).Success);

        var shortDay = Judge("law50", SeparationType.Resignation, boundary.AddDays(-1), SeparationCheckPoint.Creation);
        Assert.Equal(SeparationRefusalKind.NoticeTooShort, shortDay.Kind);
        Assert.Contains("2027-01-02", shortDay.Error);

        var tooShortReason = Judge("law50", SeparationType.Resignation, Requested.AddDays(5), SeparationCheckPoint.Creation,
            new SeparationEvidence(null, null, new string('س', SeparationTypeCatalog.MinimumReasonLength - 1)));
        Assert.Equal((SeparationRefusalKind.NoticeTooShort, SeparationTypeCatalog.NoticeExceptionTooShortMessage), (tooShortReason.Kind, tooShortReason.Error));

        var withReason = Judge("law50", SeparationType.Resignation, Requested.AddDays(5), SeparationCheckPoint.Creation,
            new SeparationEvidence(null, null, "ظرف عائلي طارئ موثق لدى الموارد البشرية"));
        Assert.True(withReason.Success);
        Assert.True(withReason.NoticeShortened);
    }

    [Fact]
    public void The_judiciarys_notice_is_sixty_days_and_a_type_without_notice_has_no_bound()
    {
        Assert.False(Judge("special_judiciary", SeparationType.Resignation, Requested.AddDays(59), SeparationCheckPoint.Creation).Success);
        Assert.True(Judge("special_judiciary", SeparationType.Resignation, Requested.AddDays(60), SeparationCheckPoint.Creation).Success);
        var past = Judge("law50", SeparationType.Termination, Requested.AddDays(-10), SeparationCheckPoint.Creation);
        Assert.True(past.Success);
        Assert.False(past.NoticeShortened);
    }

    [Fact]
    public void An_inbound_draft_and_the_execution_do_not_judge_the_notice_and_the_submission_does()
    {
        var soon = Requested.AddDays(3);
        Assert.True(Judge("law50", SeparationType.Resignation, soon, SeparationCheckPoint.InboundCreation).Success);
        Assert.True(Judge("law50", SeparationType.Resignation, soon, SeparationCheckPoint.Execution).Success);
        Assert.Equal(SeparationRefusalKind.NoticeTooShort,
            Judge("law50", SeparationType.Resignation, soon, SeparationCheckPoint.Edit, new SeparationEvidence("كتاب 12", null, null)).Kind);
        Assert.Equal(SeparationRefusalKind.NoticeTooShort,
            Judge("law50", SeparationType.Resignation, soon, SeparationCheckPoint.Submission, new SeparationEvidence("كتاب 12", null, null)).Kind);
    }

    [Fact]
    public void The_request_date_is_damascuss_date_of_the_creation()
    {
        var calendar = new DamascusCalendarService();
        // 21:30 UTC on 2 December is already 3 December in Damascus: the notice counts from the 3rd.
        var clock = new SeparationClock(calendar, new Sep060ApprovalHarness.FixedTime(new DateTimeOffset(2026, 12, 2, 21, 30, 0, TimeSpan.Zero)));
        Assert.Equal(new DateOnly(2026, 12, 3), clock.Today);
        Assert.Equal(new DateOnly(2026, 12, 3), clock.DateOf(new DateTime(2026, 12, 2, 21, 30, 0, DateTimeKind.Utc)));
        Assert.Equal(new DateOnly(2026, 12, 2), clock.DateOf(new DateTime(2026, 12, 2, 20, 59, 0, DateTimeKind.Utc)));
    }

    // ── Rule 4: the evidence, at the submission.

    [Fact]
    public void Each_type_needs_its_evidence_at_the_submission_only()
    {
        var late = Requested.AddDays(31);
        Assert.True(Judge("law50", SeparationType.Resignation, late, SeparationCheckPoint.Creation).Success);
        Assert.Equal(SeparationRefusalKind.EvidenceMissing, Judge("law50", SeparationType.Resignation, late, SeparationCheckPoint.Submission).Kind);
        Assert.True(Judge("law50", SeparationType.Resignation, late, SeparationCheckPoint.Submission,
            new SeparationEvidence("كتاب الاستقالة 77", null, null)).Success);

        foreach (var (type, evidence) in new[]
                 {
                     (SeparationType.Disciplinary, EvidenceKind.DecisionRef), (SeparationType.Judicial, EvidenceKind.JudgmentRef),
                     (SeparationType.Medical, EvidenceKind.MedicalReportRef)
                 })
        {
            var missing = Judge("law50", type, Requested, SeparationCheckPoint.Submission);
            Assert.Equal((SeparationRefusalKind.EvidenceMissing, SeparationTypeCatalog.EvidenceMissingMessage(evidence)), (missing.Kind, missing.Error));
        }

        Assert.True(Judge("law50", SeparationType.Termination, Requested, SeparationCheckPoint.Submission).Success);
        Assert.True(Judge("law50", SeparationType.Retirement, Requested, SeparationCheckPoint.Submission).Success);
        Assert.True(Judge("law53", SeparationType.EndOfContract, Requested, SeparationCheckPoint.Submission).Success);
    }

    [Fact]
    public void A_death_needs_the_certificates_number_and_date_and_takes_the_deaths_date()
    {
        var died = new DateOnly(2026, 11, 30);
        Assert.Equal(SeparationRefusalKind.EvidenceMissing,
            Judge("law50", SeparationType.Death, died, SeparationCheckPoint.Submission, new SeparationEvidence(null, died, null)).Kind);
        Assert.Equal(SeparationRefusalKind.EvidenceMissing,
            Judge("law50", SeparationType.Death, died, SeparationCheckPoint.Submission, new SeparationEvidence("شهادة 4471", null, null)).Kind);
        var otherDay = Judge("law50", SeparationType.Death, died.AddDays(1), SeparationCheckPoint.Submission,
            new SeparationEvidence("شهادة 4471", died, null));
        Assert.Equal(SeparationTypeCatalog.DeathDateMismatchMessage, otherDay.Error);
        Assert.True(Judge("law50", SeparationType.Death, died, SeparationCheckPoint.Submission, new SeparationEvidence("شهادة 4471", died, null)).Success);
    }

    // ── Rule 5: no invented article or source.

    [Fact]
    public void A_rule_without_article_or_source_says_it_waits_for_its_certification()
    {
        Assert.Equal("المادة: بانتظار التصديق", SeparationTypeCatalog.ArticleLabel(null));
        Assert.Equal("المرجع: بانتظار التصديق", SeparationTypeCatalog.SourceLabel(null));
        Assert.Equal("المرجع: SYR-LAW-50-2004", SeparationTypeCatalog.SourceLabel("SYR-LAW-50-2004"));
        Assert.Equal("اعتماد مؤقت — بانتظار التصديق القانوني", SeparationTypeCatalog.LegalStatusLabel(LegalStatus.ApprovedInterim));
    }

    // ── Rule 6: fail-closed.

    [Theory]
    [InlineData(FakeRegimeMode.NoRegime, SeparationRefusalKind.NoRegime)]
    [InlineData(FakeRegimeMode.Unavailable, SeparationRefusalKind.Unverified)]
    [InlineData(FakeRegimeMode.AnotherEmployee, SeparationRefusalKind.Unverified)]
    public async Task No_regime_or_a_silent_hr_core_refuses(FakeRegimeMode mode, SeparationRefusalKind kind)
    {
        var result = await Catalog(new FakeHrCoreActiveRegimeClient(mode)).ValidateAsync(
            Guid.NewGuid(), SeparationType.Termination, Requested, Requested, SeparationEvidence.None, SeparationCheckPoint.Execution);

        Assert.Equal((false, SeparationTypeCatalog.RegimeUnverifiedMessage, kind), (result.Success, result.Error, result.Kind));
        var types = await Catalog(new FakeHrCoreActiveRegimeClient(mode)).GetAllowedTypesAsync(Guid.NewGuid());
        Assert.False(types.Success);
        Assert.Empty(types.Types);
    }

    // ── The types endpoint's list.

    [Fact]
    public async Task The_allowed_types_carry_their_notice_evidence_and_legal_status()
    {
        var law50 = await Catalog(new FakeHrCoreActiveRegimeClient()).GetAllowedTypesAsync(Guid.NewGuid());
        Assert.True(law50.Success);
        Assert.Equal("law50", law50.RegimeId);
        Assert.Equal(7, law50.Types.Count);
        Assert.DoesNotContain(law50.Types, t => t.Type == SeparationType.EndOfContract);
        var resignation = law50.Types.Single(t => t.Type == SeparationType.Resignation);
        Assert.Equal((30, "مرجع كتاب الاستقالة", SeparationTypeCatalog.InterimBadge, "المرجع: SYR-LAW-50-2004", SeparationTypeCatalog.ArticlePending),
            (resignation.NoticeDays, resignation.EvidenceLabel, resignation.LegalStatusLabel, resignation.SourceLabel, resignation.ArticleLabel));
        Assert.True(law50.Types.Single(t => t.Type == SeparationType.Disciplinary).Sensitive);

        var law53 = await Catalog(new FakeHrCoreActiveRegimeClient(legalRegimeId: "law53")).GetAllowedTypesAsync(Guid.NewGuid());
        Assert.Equal(8, law53.Types.Count);
        Assert.Contains(law53.Types, t => t.Type == SeparationType.EndOfContract);

        var banking = await Catalog(new FakeHrCoreActiveRegimeClient(legalRegimeId: "special_banking")).GetAllowedTypesAsync(Guid.NewGuid());
        Assert.All(banking.Types, t => Assert.Equal(SeparationTypeCatalog.SourcePending, t.SourceLabel));
    }

    // ── The routing.

    [Fact]
    public void A_sensitive_rule_a_notice_exception_or_a_disciplinary_source_takes_the_sensitive_chain()
    {
        var options = new SeparationApprovalOptions();
        var resignation = GetTypeRule("law50", "resignation");
        Assert.Equal(SeparationApprovalRouting.StandardCode,
            SeparationApprovalRouting.CodeFor(new SeparationRecord { SeparationType = SeparationType.Resignation }, resignation, options));
        Assert.Equal(SeparationApprovalRouting.SensitiveCode, SeparationApprovalRouting.CodeFor(
            new SeparationRecord { SeparationType = SeparationType.Resignation, NoticeExceptionReason = "ظرف عائلي طارئ موثق لدى الموارد" },
            resignation, options));
        Assert.Equal(SeparationApprovalRouting.SensitiveCode, SeparationApprovalRouting.CodeFor(
            new SeparationRecord { SeparationType = SeparationType.Termination, SourceKind = SeparationSourceKind.Compliance },
            GetTypeRule("law50", "termination"), options));
        // The rule's own path counts even when the configuration lists no sensitive type.
        var none = new SeparationApprovalOptions { SensitiveTypes = [] };
        Assert.Equal(SeparationApprovalRouting.SensitiveCode, SeparationApprovalRouting.CodeFor(
            new SeparationRecord { SeparationType = SeparationType.Judicial }, GetTypeRule("law50", "judicial"), none));
        Assert.Equal(SeparationApprovalRouting.StandardCode, SeparationApprovalRouting.CodeFor(
            new SeparationRecord { SeparationType = SeparationType.Death }, GetTypeRule("law50", "death"), none));
    }

    private static string RepoRoot()
    {
        DirectoryInfo? dir = new(AppContext.BaseDirectory);
        while (dir is not null && !System.IO.File.Exists(System.IO.Path.Combine(dir.FullName, "HRManagement.slnx")))
            dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("Repository root not found.");
    }
}
