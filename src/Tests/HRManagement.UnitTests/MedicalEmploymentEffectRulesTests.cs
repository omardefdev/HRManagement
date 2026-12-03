using HR.Core.Domain.Services;
using HRManagement.SharedKernel.Enums;

namespace HRManagement.UnitTests;

public class MedicalEmploymentEffectRulesTests
{
    /// <summary>
    /// PLAN-61 (§2, D-TBH-1): a committee's retirement no longer sets <c>Retired</c> (the separation journey does, at its end); its
    /// return to work still sets <c>Active</c>. A single recommendation sets no status at all (its mapping is gone).
    /// </summary>
    [Theory]
    [InlineData("MEDICAL_RETIREMENT", null)]
    [InlineData("LIMITED_DUTIES", null)]
    [InlineData("RETURN_TO_WORK", EmploymentStatus.Active)]
    public void ResolveStatusFromMedicalRef_MapsExpected(string medicalRef, EmploymentStatus? expected) =>
        Assert.Equal(expected, MedicalEmploymentEffectRules.ResolveStatusFromMedicalRef(medicalRef));

    [Fact]
    public void A_committees_retirement_and_a_recommendation_say_they_wait()
    {
        Assert.Equal("قرار طبي بالتقاعد — بانتظار إنهاء الخدمة", MedicalEmploymentEffectRules.DecisionNote("MEDICAL_RETIREMENT", "MEDICAL_RETIREMENT"));
        Assert.StartsWith(MedicalEmploymentEffectRules.CommitteeRetirementNote, MedicalEmploymentEffectRules.DecisionNote("MEDICAL_RETIREMENT", "عجز دائم"));
        Assert.Equal("توصية طبية — بانتظار قرار اللجنة", MedicalEmploymentEffectRules.RecommendationHistoryNote(null));
        Assert.StartsWith(MedicalEmploymentEffectRules.RecommendationNote, MedicalEmploymentEffectRules.RecommendationHistoryNote("تقاعد"));
    }

    [Fact]
    public void RequiresLimitedDutiesRecord_TrueForLimitedDuties() =>
        Assert.True(MedicalEmploymentEffectRules.RequiresLimitedDutiesRecord("LimitedDuties"));

    [Fact]
    public void BuildReason_IncludesSourceSystem() =>
        Assert.Contains("HR.Health", MedicalEmploymentEffectRules.BuildReason("M1", "detail", "HR.Health"));
}
