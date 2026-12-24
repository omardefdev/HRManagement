using HR.Core.Domain.Services;

namespace HRManagement.UnitTests;

public class MedicalEmploymentEffectRulesTests
{
    /// <summary>
    /// PLAN-61 (§2, D-TBH-1) and PLAN-78 (P-8): a medical event sets no status in HR.Core — not a committee's retirement (the separation
    /// journey does, at its end), and no longer a return to work. The history row's text is an Arabic line per code, never the code itself.
    /// </summary>
    [Theory]
    [InlineData("MEDICAL_RETIREMENT", MedicalEmploymentEffectRules.CommitteeRetirementNote)]
    [InlineData("LIMITED_DUTIES", MedicalEmploymentEffectRules.LimitedDutiesNote)]
    [InlineData("DESK_WORK", MedicalEmploymentEffectRules.DeskWorkNote)]
    [InlineData("COMPENSATION", MedicalEmploymentEffectRules.CompensationNote)]
    [InlineData("RETURN_TO_WORK", MedicalEmploymentEffectRules.ReturnToWorkNote)]
    [InlineData("OTHER", MedicalEmploymentEffectRules.OtherDecisionNote)]
    [InlineData(null, MedicalEmploymentEffectRules.OtherDecisionNote)]
    public void Each_code_has_its_Arabic_line_and_never_the_code(string? medicalRef, string expected)
    {
        var line = MedicalEmploymentEffectRules.DecisionNote(medicalRef);
        Assert.Equal(expected, line);
        if (medicalRef is not null)
            Assert.DoesNotContain(medicalRef, line, StringComparison.Ordinal);
    }

    [Fact]
    public void A_committees_retirement_and_a_recommendation_say_they_wait()
    {
        Assert.Equal("قرار طبي بالتقاعد — بانتظار إنهاء الخدمة", MedicalEmploymentEffectRules.DecisionNote("MEDICAL_RETIREMENT"));
        Assert.Equal("توصية طبية — بانتظار قرار اللجنة", MedicalEmploymentEffectRules.RecommendationHistoryNote());
    }

    [Fact]
    public void BuildReason_IncludesSourceSystem() =>
        Assert.Contains("HR.Health", MedicalEmploymentEffectRules.BuildReason("M1", "detail", "HR.Health"));
}
