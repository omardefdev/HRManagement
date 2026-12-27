using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Payroll.Application.Features.PayProfileChanges;
using Payroll.Application.Features.ReferenceChanges;
using Payroll.Application.Options;
using Payroll.Domain.Enums;
using Payroll.Infrastructure.Repositories;
using H = HRManagement.UnitTests.Iam053SalaryChangeHarness;

namespace HRManagement.UnitTests;

/// <summary>
/// PLAN-84 (P-5, P-12, D-COD-6, D-84-3): a new pay grade, or a grade whose code changes, takes its code from HR.Core's reference — refused
/// when the reference does not hold it or cannot be asked, nothing saved; an update that keeps the code asks nothing; the rule runs again at
/// the decision, so a code that left the reference refuses the approval and the request stays pending.
/// </summary>
public sealed class Ux084PayGradeReferenceTests
{
    private const string Reason = "درجة جديدة بقرار";
    private const string LegalReference = "القرار 12 لعام 2026";

    private sealed class Production : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = "Production";
        public string ApplicationName { get; set; } = "Payroll.Web";
        public string ContentRootPath { get; set; } = "";
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }

    private sealed class Fixture(H harness, Guid scaleId, GradeReferenceDouble reference)
    {
        public H Harness => harness;
        public Guid ScaleId => scaleId;
        public GradeReferenceDouble Reference => reference;

        public async Task<PayrollReferenceChangeResult> SubmitAsync(PayrollReferenceOperation operation, Guid? id, PayGradeChange grade)
        {
            await using var db = harness.Db();
            var repository = new PayrollRepository(db);
            return await new SubmitPayrollReferenceChangeHandler(
                    repository, new PayrollReferenceChangeApplier(repository, reference), harness.Calendar,
                    Microsoft.Extensions.Options.Options.Create(new PayrollMasterDataOptions()), new Production())
                .Handle(new SubmitPayrollReferenceChangeCommand(
                        PayrollReferenceEntityType.PayGrade, operation, id, grade, null, Reason, LegalReference, H.Processor, "processor"),
                    CancellationToken.None);
        }

        public async Task<PayrollReferenceChangeResult> ApproveAsync(Guid requestId)
        {
            await using var db = harness.Db();
            var repository = new PayrollRepository(db);
            return await new DecidePayrollReferenceChangeHandler(repository, new PayrollReferenceChangeApplier(repository, reference), harness.Calendar)
                .Handle(new DecidePayrollReferenceChangeCommand(requestId, PayProfileChangeDecision.Approved, null, H.Approver, "approver"),
                    CancellationToken.None);
        }

        public async Task<(int Requests, int Grades)> CountsAsync()
        {
            await using var db = harness.Db();
            return (await db.PayrollReferenceChangeRequests.CountAsync(), await db.PayGrades.CountAsync());
        }

        public async Task<PayrollReferenceChangeState> StateAsync(Guid requestId)
        {
            await using var db = harness.Db();
            return (await db.PayrollReferenceChangeRequests.AsNoTracking().SingleAsync(r => r.Id == requestId)).State;
        }

        public PayGradeChange G5(string? code = null, decimal? max = null) =>
            new(scaleId, code ?? "G5", "الخامسة", 4500m, H.GradeMin, max ?? H.GradeMax);
    }

    private static async Task<Fixture> StartAsync(GradeReferenceDouble reference)
    {
        var harness = await new H().SeedAsync();
        await using var db = harness.Db();
        return new Fixture(harness, await db.SalaryScales.Select(s => s.Id).SingleAsync(), reference);
    }

    private PayGradeChange New(Fixture f, string code) => new(f.ScaleId, code, "درجة جديدة", 8500m, 8000m, 10_000m);

    [Fact]
    public async Task A_create_whose_code_is_in_the_reference_passes()
    {
        var f = await StartAsync(GradeReferenceDouble.Holding("G8"));

        var result = await f.SubmitAsync(PayrollReferenceOperation.Create, null, New(f, "G8"));

        Assert.True(result.Success, result.Error);
        Assert.Equal(["G8"], f.Reference.Asked);
    }

    [Fact]
    public async Task A_create_whose_code_is_not_in_the_reference_is_refused_naming_the_code_and_nothing_is_saved()
    {
        var f = await StartAsync(GradeReferenceDouble.Holding("G8"));
        var before = await f.CountsAsync();

        var result = await f.SubmitAsync(PayrollReferenceOperation.Create, null, New(f, "UX84-X"));

        Assert.False(result.Success);
        Assert.Equal(
            (PayProfileChangeFailure.Invalid, "كود الدرجة «UX84-X» غير موجود في المرجع الوطني أو غير نشط. تُضاف الدرجة إلى المرجع من نواة الموارد البشرية أولاً، ثم تُسعَّر هنا."),
            (result.Failure, result.Error));
        Assert.Equal(before, await f.CountsAsync());
    }

    [Fact]
    public async Task A_create_is_refused_when_hr_core_cannot_be_asked_and_nothing_is_saved()
    {
        var f = await StartAsync(GradeReferenceDouble.Unavailable());
        var before = await f.CountsAsync();

        var result = await f.SubmitAsync(PayrollReferenceOperation.Create, null, New(f, "G8"));

        Assert.False(result.Success);
        Assert.Equal((PayProfileChangeFailure.Invalid, PayrollReferenceChangeMessages.GradeReferenceUnavailable), (result.Failure, result.Error));
        Assert.Equal(before, await f.CountsAsync());
    }

    [Fact]
    public async Task An_update_that_keeps_the_code_asks_nothing_even_when_hr_core_cannot_be_asked()
    {
        var f = await StartAsync(GradeReferenceDouble.Unavailable());

        var result = await f.SubmitAsync(PayrollReferenceOperation.Update, f.Harness.GradeId, f.G5(max: 7500m));

        Assert.True(result.Success, result.Error);
        Assert.Empty(f.Reference.Asked);
        Assert.True((await f.ApproveAsync(result.RequestId!.Value)).Success);
        Assert.Empty(f.Reference.Asked);
    }

    [Fact]
    public async Task An_update_that_changes_the_code_asks_and_is_refused_when_the_reference_lacks_it()
    {
        var f = await StartAsync(GradeReferenceDouble.Holding("G5"));

        var result = await f.SubmitAsync(PayrollReferenceOperation.Update, f.Harness.GradeId, f.G5(code: "G55"));

        Assert.False(result.Success);
        Assert.Equal(PayrollReferenceChangeMessages.GradeNotInReference("G55"), result.Error);
        Assert.Equal(["G55"], f.Reference.Asked);
    }

    [Fact]
    public async Task A_decision_after_the_code_left_the_reference_is_refused_and_the_request_stays_pending()
    {
        var f = await StartAsync(GradeReferenceDouble.Holding("G8"));
        var submitted = await f.SubmitAsync(PayrollReferenceOperation.Create, null, New(f, "G8"));
        Assert.True(submitted.Success, submitted.Error);
        var grades = (await f.CountsAsync()).Grades;

        f.Reference.Remove("G8");
        var decided = await f.ApproveAsync(submitted.RequestId!.Value);

        Assert.False(decided.Success);
        Assert.Equal(PayrollReferenceChangeMessages.GradeNotInReference("G8"), decided.Error);
        Assert.Equal(PayrollReferenceChangeState.PendingApproval, await f.StateAsync(submitted.RequestId.Value));
        Assert.Equal(grades, (await f.CountsAsync()).Grades);
    }
}
