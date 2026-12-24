using System.Net;
using HR.Health.Domain.Entities;
using HR.Health.Domain.Enums;
using HR.Health.Infrastructure.Data;
using HR.Health.Infrastructure.OrgScope;
using HRManagement.ServiceDefaults;
using HRManagement.SharedKernel.Entities;
using HRManagement.SharedKernel.Tenancy;
using Xunit.Abstractions;

namespace HRManagement.IntegrationTests;

/// <summary>
/// PLAN-79 (P-5, P-11, G-TBH-03): the branch scope of HR.Health over HTTP, on HR.Health.Web itself (PostgreSQL), on PLAN-52's harness.
/// First the test PLAN-52 generates from the registry: on every action of the scoped controllers a foreign record or a posted foreign
/// employee answers 404, nothing changes, and no page shows one. Then what the generator does not reach: the central-only pages — the
/// committees, their reports, the overrides, the agency's contracts and inspections when written — answer 403 to a restricted
/// clinician, the agency's reference data is read by him, and a central clinician sees both branches.
/// </summary>
[Collection("PostgreSql")]
public sealed class Tbh079HealthScopeHttpTests(PostgreSqlFixture postgres, ITestOutputHelper output)
{
    private static readonly Guid Tenant = TenantDefaults.DefaultTenantId;

    /// <summary>A clinician restricted to his branch (acc-a-clinician-br1's roles), and a central clinician (acc-a-clinician's).</summary>
    private static readonly string RestrictedRoles = $"{HrManagementRoles.BranchManager},{HrManagementRoles.HrHealth},{HrManagementRoles.HrHealthClinical}";

    private static readonly string CentralRoles = $"{HrManagementRoles.HrHealth},{HrManagementRoles.HrHealthClinical}";

    /// <summary>Per branch: an employee's snapshot and one record of every keyed type of the registry.</summary>
    private static async Task<Dictionary<Type, Guid>> SeedAsync(HealthDbContext db, Guid unit)
    {
        var employee = new EmployeeOrgUnitSnapshot { EmployeeId = Guid.NewGuid(), TenantId = Tenant, PrimaryOrgUnitId = unit };
        db.EmployeeOrgUnitSnapshots.Add(employee);
        var who = employee.EmployeeId;
        var today = new DateOnly(2026, 11, 2);
        var record = new MedicalRecord { TenantId = Tenant, EmployeeId = who };
        var consent = new MedicalConsent
        {
            TenantId = Tenant,
            MedicalRecordId = record.Id,
            Purpose = "متابعة",
            GivenAt = new DateTime(2026, 10, 1, 8, 0, 0, DateTimeKind.Utc),
            ExpiresAt = new DateTime(2027, 10, 1, 0, 0, 0, DateTimeKind.Utc),
        };
        var records = new List<BaseEntity>
        {
            record,
            consent,
            new MedicalRecommendation { TenantId = Tenant, EmployeeId = who, RecommendationType = MedicalRecommendationType.FitnessForDuty, IssuedAt = DateTime.UtcNow },
            new PeriodicMedicalCheck { TenantId = Tenant, EmployeeId = who, CheckDate = today },
            new HealthStatusEntry { TenantId = Tenant, EmployeeId = who, EntryDate = DateTime.UtcNow, StatusCode = "OK" },
            new HealthRetirementRecord { TenantId = Tenant, EmployeeId = who, EffectiveDate = today },
            new InsuranceCard { TenantId = Tenant, EmployeeId = who, MemberNumber = $"M-{Guid.NewGuid():N}"[..12], IssueDate = today, ExpiryDate = today.AddYears(1) },
            new WorkplaceAccident { TenantId = Tenant, EmployeeId = who, AccidentDate = today, Location = "المستودع", Description = "انزلاق" },
            new FirstAidTrainingRecord { TenantId = Tenant, EmployeeId = who, TrainingDate = today },
        };
        db.AddRange(records);
        await db.SaveChangesAsync();
        var result = records.ToDictionary(r => r.GetType(), r => r.Id);
        result[typeof(EmployeeOrgUnitSnapshot)] = who;
        return result;
    }

    private Task<Iam052PgServiceHost<HR.Health.Web.Controllers.DashboardController, HealthDbContext>> StartAsync() =>
        Iam052PgServiceHost<HR.Health.Web.Controllers.DashboardController, HealthDbContext>.StartAsync(
            postgres, "HealthDb", HealthOrgScopeKeys.Registry, RestrictedRoles, CentralRoles, "/PeriodicMedicalChecks/Create", SeedAsync,
            settings: new Dictionary<string, string?> { ["Seed:Profile"] = "None" });

    [Trait("Category", "Testcontainers")]
    [SkippableFact]
    public async Task Health_a_foreign_record_is_404_on_every_scoped_action_and_no_list_shows_one()
    {
        Skip.IfNot(RealInfra.IsEnabled);
        await using var host = await StartAsync();
        var outcome = await Iam052ScopeHttp.RunAsync(host);
        foreach (var line in outcome.Exercised)
            output.WriteLine("ok   " + line);
        foreach (var line in outcome.Skipped)
            output.WriteLine("skip " + line);
        var unseeded = host.Registry.Keys.Keys.Where(t => !host.Records.ContainsKey(t)).Select(t => t.Name).ToList();
        Assert.True(unseeded.Count == 0, "No seed for: " + string.Join(", ", unseeded));
        Assert.True(outcome.Offenders.Count == 0, string.Join("\n", outcome.Offenders));
        foreach (var controller in new[]
                 {
                     "MedicalRecordsController", "MedicalRecommendationsController", "PeriodicMedicalChecksController", "HealthStatusEntriesController",
                     "HealthRetirementRecordsController", "InsuranceCardsController", "WorkplaceSafetyController", "WorkplaceAccidentMedicalController",
                 })
            Assert.Contains(outcome.Exercised, line => line.StartsWith(controller + ".", StringComparison.Ordinal));
    }

    [Trait("Category", "Testcontainers")]
    [SkippableFact]
    public async Task A_restricted_clinician_is_refused_the_central_pages_reads_the_agencys_reference_data_and_a_central_one_sees_both_branches()
    {
        Skip.IfNot(RealInfra.IsEnabled);
        await using var host = await StartAsync();
        using var restricted = host.Restricted();
        using var central = host.Central();

        // The committees, their reports and the overrides are central only; so are the writes of the agency's contracts and inspections.
        foreach (var path in new[] { "/MedicalCommittees", "/MedicalCommitteeReports", "/EmergencyOverrides", "/InsuranceContracts/Create" })
            Assert.Equal(HttpStatusCode.Forbidden, (await restricted.GetAsync(path)).StatusCode);

        // The agency's reference data is read by everyone of the module.
        Assert.Equal(HttpStatusCode.OK, (await restricted.GetAsync("/InsuranceContracts")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await restricted.GetAsync("/WorkplaceSafety/Inspections")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await central.GetAsync("/InsuranceContracts/Create")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await central.GetAsync("/EmergencyOverrides")).StatusCode);

        // His lists hold his branch's records only; a central clinician's hold both branches'.
        var (ownCheck, foreignCheck) = host.Records[typeof(PeriodicMedicalCheck)];
        var (ownRecord, foreignRecord) = host.Records[typeof(MedicalRecord)];
        var restrictedChecks = await restricted.GetStringAsync("/PeriodicMedicalChecks");
        Assert.Contains(ownCheck.ToString("D"), restrictedChecks, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(foreignCheck.ToString("D"), restrictedChecks, StringComparison.OrdinalIgnoreCase);
        var centralChecks = await central.GetStringAsync("/PeriodicMedicalChecks");
        Assert.Contains(ownCheck.ToString("D"), centralChecks, StringComparison.OrdinalIgnoreCase);
        Assert.Contains(foreignCheck.ToString("D"), centralChecks, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(HttpStatusCode.OK, (await restricted.GetAsync($"/MedicalRecords/Details/{ownRecord}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await restricted.GetAsync($"/MedicalRecords/Details/{foreignRecord}")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await central.GetAsync($"/MedicalRecords/Details/{foreignRecord}")).StatusCode);
    }
}
