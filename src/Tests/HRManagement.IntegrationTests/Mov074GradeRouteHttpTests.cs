using System.Net;
using System.Net.Http.Json;
using HRManagement.ServiceDefaults;
using HRManagement.SharedKernel.Employment;
using Microsoft.Extensions.DependencyInjection;
using Payroll.Domain.Entities;
using Payroll.Infrastructure.Data;

namespace HRManagement.IntegrationTests;

/// <summary>
/// PLAN-74 (P-4): Payroll's answer about an employee's grade (<c>api/internal/movement-pay-preview/grade-standing</c>) joins PLAN-73's
/// preview routes under <c>PayrollMovementPreviewS2S</c> — no new scope. Real service tokens on the production pipeline: HR.Movements' with
/// the route's scope gets the grade, the day it was entered and the higher grades (no pay amount of the employee); every other client, a
/// user and another audience are refused.
/// </summary>
public sealed class Mov074GradeRouteHttpTests
{
    [Fact]
    public async Task Payrolls_grade_standing_answers_HR_Movements_service_token_alone()
    {
        var (app, client) = await Mov073PreviewRouteHttpTests.HostAsync($"mov074-grade-{Guid.NewGuid():N}");
        await using var _ = app;
        var tenant = Mov073PreviewRouteHttpTests.Tenant;
        var employee = Guid.NewGuid();
        var today = DateOnly.FromDateTime(DateTime.UtcNow.AddHours(3));
        var since = new DateOnly(today.Year, today.Month, 1).AddYears(-3);
        await using (var scope = app.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<PayrollDbContext>();
            var scale = new SalaryScale { TenantId = tenant, Code = "MOV074-S", NameAr = "سلم", EffectiveFrom = since.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc), IsActive = true };
            var g5 = new PayGrade { TenantId = tenant, SalaryScale = scale, GradeCode = "G5", GradeNameAr = "الخامسة", BaseSalary = 400_000m, MinSalary = 300_000m, MaxSalary = 500_000m };
            var g4 = new PayGrade { TenantId = tenant, SalaryScale = scale, GradeCode = "G4", GradeNameAr = "الرابعة", BaseSalary = 550_000m, MinSalary = 450_000m, MaxSalary = 650_000m };
            var g6 = new PayGrade { TenantId = tenant, SalaryScale = scale, GradeCode = "G6", GradeNameAr = "السادسة", BaseSalary = 280_000m, MinSalary = 250_000m, MaxSalary = 350_000m };
            db.AddRange(scale, g5, g4, g6, new EmployeePayProfile
            {
                TenantId = tenant,
                EmployeeId = employee,
                PayGrade = g5,
                BaseSalary = 410_000m,
                EffectiveFrom = since.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc),
                IsActive = true,
            });
            await db.SaveChangesAsync();
        }

        var path = $"/api/internal/movement-pay-preview/grade-standing?employeeId={employee:D}&asOf={today:yyyy-MM-dd}";
        var movements = Mov073PreviewRouteHttpTests.Token(ServiceClientIds.HrMovements, ServiceApiAudiences.Payroll, ServiceScopes.PayrollMovementPreview);
        using (var ok = await Mov073PreviewRouteHttpTests.GetAsync(client, path, movements))
        {
            Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
            var body = await ok.Content.ReadAsStringAsync();
            // No amount of the employee's pay: his base (410,000) is not in the answer.
            Assert.DoesNotContain("410000", body, StringComparison.Ordinal);
            var answer = await ok.Content.ReadFromJsonAsync<MovementGradeStandingAnswer>();
            Assert.Equal((null, "G5", since, false), (answer!.Refusal, answer.GradeCode, answer.GradeEnteredOn, answer.GradeEnteredOnReliable));
            // «Higher» by scale value: G4 (550,000) is above G5 (400,000); G6 (280,000) is not.
            Assert.Equal(["G4"], answer.HigherGrades.Select(g => g.GradeCode));
        }

        foreach (var (name, token, expected) in new[]
                 {
                     ("HR.Core", Mov073PreviewRouteHttpTests.Token(ServiceClientIds.HrCore, ServiceApiAudiences.Payroll, ServiceScopes.PayrollMovementPreview), HttpStatusCode.Forbidden),
                     ("Compliance", Mov073PreviewRouteHttpTests.Token(ServiceClientIds.Compliance, ServiceApiAudiences.Payroll, ServiceScopes.PayrollMovementPreview), HttpStatusCode.Forbidden),
                     ("HR.Movements without the scope", Mov073PreviewRouteHttpTests.Token(ServiceClientIds.HrMovements, ServiceApiAudiences.Payroll, ServiceScopes.HrCoreLookup), HttpStatusCode.Forbidden),
                     ("a user", Mov073PreviewRouteHttpTests.Token("", ServiceApiAudiences.Payroll, ServiceScopes.PayrollMovementPreview, user: true), HttpStatusCode.Forbidden),
                     ("another audience", Mov073PreviewRouteHttpTests.Token(ServiceClientIds.HrMovements, ServiceApiAudiences.HrCore, ServiceScopes.PayrollMovementPreview), HttpStatusCode.Unauthorized),
                 })
        {
            using var refused = await Mov073PreviewRouteHttpTests.GetAsync(client, path, token);
            Assert.True(refused.StatusCode == expected, $"{name}: {(int)refused.StatusCode}");
        }
    }
}
