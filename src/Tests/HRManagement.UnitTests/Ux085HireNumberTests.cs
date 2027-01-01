using HR.Core.Domain.Services;
using HR.Core.Web.ViewModels;
using HRManagement.SharedKernel.Enums;
using HRManagement.SharedKernel.Imports;
using Microsoft.AspNetCore.Mvc;
using static HRManagement.UnitTests.Hcm029TestSupport;

namespace HRManagement.UnitTests;

/// <summary>PLAN-85 (P-12): a national number typed in the recruitment has the form it has in the employee's page and in the agency's file.</summary>
public sealed class Ux085HireNumberTests
{
    [Theory]
    [InlineData("0127270001", ImportNationalId.TenDigitsMessage)]
    [InlineData("85-127270001", ImportNationalId.NotElevenDigitsMessage)]
    [InlineData(" ", "الرقم الوطني مطلوب.")]
    public async Task A_hire_refuses_a_number_that_is_no_national_number(string typed, string sentence)
    {
        await using var db = Hcm027TestSupport.CreateContext();
        var (winner, _) = await Hcm027ReserveListTests.SeedAcceptedOfferAsync(db);
        var controller = CreateHireController(db);
        Assert.IsType<ViewResult>(await controller.Hire(new RecruitmentHireViewModel
        {
            ApplicationId = winner.Id,
            Mode = RecruitmentHireMode.CreateNew,
            NationalId = typed,
            FirstName = "مرشح",
            LastName = "جديد",
            BirthDate = new DateTime(1993, 7, 1),
            ExpectedStartDate = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(30)),
            EmploymentCategory = nameof(EmploymentType.Permanent)
        }));
        Assert.Contains(controller.ModelState[nameof(RecruitmentHireViewModel.NationalId)]!.Errors, e => e.ErrorMessage == sentence);
        Assert.Empty(db.Employees);
    }

    [Fact]
    public async Task A_number_in_arabic_figures_is_the_applications_own()
    {
        await using var db = Hcm027TestSupport.CreateContext();
        var (winner, _) = await Hcm027ReserveListTests.SeedAcceptedOfferAsync(db);
        winner.NationalId = "01272700011";
        winner.NationalIdHash = null;
        await db.SaveChangesAsync();
        var controller = CreateHireController(db);
        // Another refusal keeps the form: the number itself is neither refused nor taken for another one.
        Assert.IsType<ViewResult>(await controller.Hire(new RecruitmentHireViewModel
        {
            ApplicationId = winner.Id,
            Mode = RecruitmentHireMode.CreateNew,
            NationalId = "٠١٢٧٢٧٠٠٠١١",
            FirstName = "",
            LastName = "جديد",
            BirthDate = new DateTime(1993, 7, 1),
            ExpectedStartDate = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(30)),
            EmploymentCategory = nameof(EmploymentType.Permanent)
        }));
        Assert.Equal([nameof(RecruitmentHireViewModel.FirstName)], controller.ModelState.Where(e => e.Value!.Errors.Count > 0).Select(e => e.Key));
    }
}
