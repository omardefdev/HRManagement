using System.Diagnostics;
using HR.Core.Domain.Entities;
using HR.Core.Infrastructure.Imports;
using HRManagement.Documents.Excel;
using HRManagement.MessageContracts.Events;
using HRManagement.ServiceDefaults.Imports;
using HRManagement.SharedKernel.Employment;
using HRManagement.SharedKernel.Entities;
using HRManagement.SharedKernel.Enums;
using HRManagement.SharedKernel.Imports;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit.Abstractions;
using EmployeeColumns = HRManagement.Documents.Excel.AgencySheets.Employees;
using EmploymentType = HRManagement.SharedKernel.Enums.EmploymentType;
using Host = HRManagement.IntegrationTests.Ops082CoreHost;

namespace HRManagement.IntegrationTests;

/// <summary>PLAN-82 (P-5, P-6): the import of an agency's units and employees on PostgreSQL, as HR.Core's application role under forced row security.</summary>
[Collection("PostgreSql")]
public sealed class Ops082ImportPostgresTests(PostgreSqlFixture fixture, ITestOutputHelper output)
{
    [Trait("Category", "Testcontainers")]
    [SkippableFact]
    public async Task Two_thousand_employees_come_in_five_hundred_at_a_time_and_the_same_file_adds_nothing()
    {
        Skip.IfNot(RealInfra.IsEnabled);
        await using var host = await Host.StartAsync(fixture);
        var units = new List<SheetRow> { Host.Unit(2, "ROOT", null, "المديرية العامة") };
        units.AddRange(Enumerable.Range(1, 59).Select(i => Host.Unit(i + 2, $"U{i}", i <= 9 ? "ROOT" : $"U{(i % 9) + 1}")));
        var employees = Enumerable.Range(1, 2000)
            .Select(i => Host.Employee(i + 1, Host.NationalId(i), $"U{(i % 59) + 1}", (EmployeeColumns.LoginAccount, i <= 3 ? "نعم" : null))).ToList();

        var clock = Stopwatch.StartNew();
        var batch = (await host.UploadAsync(Host.Workbook(units, employees))).Batch!;
        output.WriteLine($"upload: {clock.Elapsed.TotalSeconds:F1} s");
        clock.Restart();
        Assert.Equal(1, await host.RunAsync(batch.Id));
        output.WriteLine($"check: {clock.Elapsed.TotalSeconds:F1} s");
        Assert.Equal(ImportBatchStatus.Ready, (await host.BatchAsync(batch.Id)).Status);
        Assert.Equal(1, host.Payroll.Asked);
        Assert.Equal(0, await host.WithAsync(db => db.Employees.CountAsync()));

        Assert.Null(await host.ApplyAsync(batch.Id));
        clock.Restart();
        // The units, four parts of five hundred, and the step that finds nothing left.
        Assert.Equal(6, await host.RunAsync(batch.Id));
        output.WriteLine($"application: {clock.Elapsed.TotalSeconds:F1} s");

        var ended = await host.BatchAsync(batch.Id);
        Assert.Equal((ImportBatchStatus.Applied, host.Uploader, (Guid?)host.Applier), (ended.Status, ended.UploadedBy, ended.AppliedBy));
        Assert.NotNull(ended.EndedAt);
        Assert.Equal(0, await host.WithAsync(db => db.ImportRows.CountAsync(r => r.Content != null)));
        Assert.All((await host.RowsAsync(batch.Id, ImportRowPart.Employees)).Values, r => Assert.Equal((ImportRowResult.Made, r.SubjectId), (r.Result, r.MadeId)));

        var created = host.Created();
        Assert.Equal(2000, created.Select(m => Host.Value<Guid>(m, "EmployeeId")).Distinct().Count());
        Assert.Equal(2000, created.Count);
        Assert.Equal(3, created.Count(m => Host.Value<bool?>(m, "ProvisionIdentity") == true));
        Assert.All(created, m => Assert.Equal(((Guid?)batch.Id, "law50", "LAW_50_2004", (DateOnly?)new DateOnly(2010, 5, 1), 8),
            (Host.Value<Guid?>(m, "ImportId"), Host.Value<string>(m, "LegalRegimeId"), Host.Value<string>(m, "PayrollRegimeCode"),
                Host.Value<DateOnly?>(m, "ServiceStartDate"), Host.Value<int>(m, "SchemaVersion"))));
        // The event's hash is the number's own: it finds him in every other service.
        Assert.Contains(created, m => Host.Value<string>(m, "NationalIdHash") == ImportNationalId.Hash(Host.NationalId(1)));

        await host.WithAsync(async db =>
        {
            Assert.Equal(60, await db.OrgUnits.CountAsync());
            Assert.Equal(60, await db.OrgUnitVersions.CountAsync(v => v.ApprovedBy == host.Applier.ToString() && v.DecisionReference == "استيراد — الدفعة 1"));
            var root = await db.OrgUnits.SingleAsync(u => u.ParentId == null);
            Assert.Equal(60, await db.OrgUnits.CountAsync(u => u.MaterializedPath.StartsWith($"/{root.Id}/")));
            var hash = ImportNationalId.Hash(Host.NationalId(1));
            var employee = await db.Employees.Include(e => e.EmploymentRecords).Include(e => e.StatusHistory).SingleAsync(e => e.NationalIdHash == hash);
            Assert.Equal((Host.NationalId(1), "سامر الأحمد 2", EmploymentStatus.Active, (Guid?)host.Uploader),
                (employee.NationalId, employee.FullName, employee.CurrentStatus, employee.CreatedBy));
            var record = Assert.Single(employee.EmploymentRecords);
            Assert.Equal(("محاسب", "ACC", null, employee.PrimaryOrgUnitId, new DateTime(2010, 5, 1), EmploymentType.Permanent),
                (record.PositionTitle, record.JobClassificationCode, record.PositionCode, record.OrgUnitId, record.StartDate, record.EmploymentType));
            Assert.Equal(("law50", "G1", (DateOnly?)new DateOnly(2020, 1, 1), (Guid?)host.Applier, (DateTime?)null),
                (record.LegalRegimeId, record.PayGradeCode, record.GradeEffectiveFrom, record.ApprovedBy, record.EndDate));
            var history = Assert.Single(employee.StatusHistory);
            Assert.Equal(("استيراد — الدفعة 1", (Guid?)host.Applier), (history.Reason, history.ChangedBy));
            // What the step wrote names the one who applied, and no audit row holds what a row held.
            Assert.Equal(2000, await db.Set<EntityAuditLog>().CountAsync(a => a.EntityType == nameof(EmploymentRecord) && a.UserId == host.Applier));
            Assert.Equal(0, await db.Set<EntityAuditLog>().CountAsync(a => a.ChangedFields != null && (a.ChangedFields.Contains(employee.NationalId) || a.ChangedFields.Contains("CfDJ8"))));
            // Nothing else is made for him.
            Assert.Equal(0, await db.ServiceRegimeExceptions.CountAsync());
            Assert.Equal(0, await db.FundedPositions.CountAsync());
            return 0;
        });

        host.Messages.Clear();
        var again = (await host.UploadAsync(Host.Workbook(units, employees))).Batch!;
        Assert.Equal(2, again.Number);
        await host.RunAsync(again.Id);
        Assert.Equal(ImportBatchStatus.Rejected, (await host.BatchAsync(again.Id)).Status);
        Assert.All((await host.RowsAsync(again.Id, ImportRowPart.Employees)).Values, r => Assert.Equal((ImportRowResult.Existing, (string?)null), (r.Result, r.Content)));
        Assert.Empty(host.Messages);
        Assert.Equal(2000, await host.WithAsync(db => db.Employees.CountAsync()));
    }

    [Trait("Category", "Testcontainers")]
    [SkippableFact]
    public async Task An_upload_of_five_thousand_rows_answers_in_less_than_eight_seconds()
    {
        Skip.IfNot(RealInfra.IsEnabled);
        await using var host = await Host.StartAsync(fixture);
        var columns = EmployeeColumns.Sheet.Columns;
        byte[] File(int rows) => ExcelTemplateBuilder.BuildTable(EmployeeColumns.Sheet.Name, [.. columns.Select(c => c.Heading)],
            Enumerable.Range(1, rows).Select(i => Host.Employee(i + 1, Host.NationalId(i), "ROOT")).Select(r => (IReadOnlyList<string?>)[.. columns.Select(c => r[c.Key])]));
        var content = File(5000);
        // A server that runs has compiled its code: a small file first, as an officer tries the template.
        await host.UploadAsync(ExcelSheetReader.Read(File(200), AgencySheets.All));

        var clock = Stopwatch.StartNew();
        var workbook = ExcelSheetReader.Read(content, AgencySheets.All);
        var read = clock.Elapsed;
        var upload = await host.UploadAsync(workbook);
        output.WriteLine($"read: {read.TotalSeconds:F1} s; read and stored: {clock.Elapsed.TotalSeconds:F1} s");

        Assert.NotNull(upload.Batch);
        Assert.Equal(5000, (await host.RowsAsync(upload.Batch.Id, ImportRowPart.Employees)).Count);
        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(8), $"The upload took {clock.Elapsed.TotalSeconds:F1} s.");
    }

    [Trait("Category", "Testcontainers")]
    [SkippableFact]
    public async Task Who_uploaded_never_applies_and_one_file_is_open_at_a_time()
    {
        Skip.IfNot(RealInfra.IsEnabled);
        await using var host = await Host.StartAsync(fixture);
        var workbook = Host.Workbook([Host.Unit(2, "ROOT", null)], [Host.Employee(2, Host.NationalId(1), "ROOT")]);
        var first = (await host.UploadAsync(workbook)).Batch!;
        Assert.Equal(ImportBatches.NotReadyMessage, await host.ApplyAsync(first.Id));
        await host.RunAsync(first.Id);
        Assert.Equal(ImportBatches.OwnFileMessage, await host.ApplyAsync(first.Id, host.Uploader));
        Assert.Equal(ImportBatchStatus.Ready, (await host.BatchAsync(first.Id)).Status);

        // A new file replaces the one nobody applied, and says so.
        var second = await host.UploadAsync(workbook);
        Assert.Equal(1, second.CancelledNumber);
        Assert.Equal(ImportBatchStatus.Cancelled, (await host.BatchAsync(first.Id)).Status);
        Assert.Equal(ImportBatches.NotReadyMessage, await host.ApplyAsync(first.Id));
        await host.RunAsync(second.Batch!.Id);
        Assert.Null(await host.ApplyAsync(second.Batch.Id));

        // While one is applied, an upload is refused.
        var third = await host.UploadAsync(workbook);
        Assert.Null(third.Batch);
        Assert.Contains("رقم 2", third.Refusal);
        Assert.Equal(2, await host.WithAsync(db => db.ImportBatches.CountAsync()));
    }

    [Trait("Category", "Testcontainers")]
    [SkippableFact]
    public async Task A_faulty_row_stops_only_itself_and_what_stands_on_it()
    {
        Skip.IfNot(RealInfra.IsEnabled);
        await using var host = await Host.StartAsync(fixture);
        host.Payroll.Known.Remove("G2");
        var batch = (await host.UploadAsync(Host.Workbook(
            [Host.Unit(2, "ROOT", null), Host.Unit(3, "BAD", "NOWHERE"), Host.Unit(4, "FIN", "ROOT")],
            [
                Host.Employee(2, Host.NationalId(1), "FIN"), Host.Employee(3, "123", "FIN"), Host.Employee(4, Host.NationalId(1), "FIN"),
                Host.Employee(5, Host.NationalId(2), "BAD"), Host.Employee(6, Host.NationalId(3), "FIN", (EmployeeColumns.GradeCode, "G2")),
            ]))).Batch!;
        await host.RunAsync(batch.Id);
        Assert.Null(await host.ApplyAsync(batch.Id));
        await host.RunAsync(batch.Id);

        Assert.Equal(ImportBatchStatus.Applied, (await host.BatchAsync(batch.Id)).Status);
        var units = await host.RowsAsync(batch.Id, ImportRowPart.Units);
        Assert.Equal([ImportRowResult.Made, ImportRowResult.Refused, ImportRowResult.Made], units.OrderBy(r => r.Key).Select(r => r.Value.Result));
        var rows = await host.RowsAsync(batch.Id, ImportRowPart.Employees);
        Assert.Equal(ImportRowResult.Made, rows[2].Result);
        Assert.Equal(
            [ImportNationalId.NotElevenDigitsMessage, AgencyImportRules.NumberTwice(2), AgencyImportRules.UnitRefused(3), AgencyImportRules.GradeNotInScale],
            new[] { 3, 4, 5, 6 }.Select(n => Assert.Single(rows[n].GetNotes()).Text));
        Assert.Single(host.Created());
    }

    [Trait("Category", "Testcontainers")]
    [SkippableFact]
    public async Task Somebody_added_while_the_file_is_applied_refuses_only_his_own_row()
    {
        Skip.IfNot(RealInfra.IsEnabled);
        await using var host = await Host.StartAsync(fixture);
        var batch = (await host.UploadAsync(Host.Workbook(
            [Host.Unit(2, "ROOT", null)], [.. Enumerable.Range(1, 5).Select(i => Host.Employee(i + 1, Host.NationalId(i), "ROOT"))]))).Batch!;
        await host.RunAsync(batch.Id);
        await host.ApplyAsync(batch.Id);
        await host.StepAsync(batch.Id);

        // Another request adds the third one after the step has read who is here and before it saves: the unique index alone sees him.
        await Pol047Pg.ExecAsync(host.Admin, $"""
            CREATE OR REPLACE FUNCTION ops082_late() RETURNS trigger LANGUAGE plpgsql AS $f$
            BEGIN
                IF NEW."NationalIdHash" = '{ImportNationalId.Hash(Host.NationalId(3))}' AND NEW."TenantId" = '{host.Agency}' THEN
                    RAISE unique_violation USING CONSTRAINT = 'IX_Employees_TenantId_NationalIdHash', MESSAGE = 'late';
                END IF;
                RETURN NEW;
            END $f$;
            CREATE TRIGGER ops082_late BEFORE INSERT ON "Employees" FOR EACH ROW EXECUTE FUNCTION ops082_late();
            """);
        try
        {
            await host.RunAsync(batch.Id);
        }
        finally
        {
            await Pol047Pg.ExecAsync(host.Admin, """DROP TRIGGER ops082_late ON "Employees"; DROP FUNCTION ops082_late();""");
        }

        var rows = await host.RowsAsync(batch.Id, ImportRowPart.Employees);
        Assert.Equal(AgencyImportRules.AddedMeanwhile, Assert.Single(rows[4].GetNotes()).Text);
        Assert.Equal(4, rows.Values.Count(r => r.Result == ImportRowResult.Made));
        Assert.Equal(4, host.Created().Count);
        Assert.Equal(4, await host.WithAsync(db => db.Employees.CountAsync()));
        Assert.Equal(4, await host.WithAsync(db => db.EmploymentRecords.CountAsync()));
        Assert.Equal(ImportBatchStatus.Applied, (await host.BatchAsync(batch.Id)).Status);
    }

    [Trait("Category", "Testcontainers")]
    [SkippableFact]
    public async Task What_changed_between_the_check_and_the_application_is_seen_by_the_step()
    {
        Skip.IfNot(RealInfra.IsEnabled);
        await using var host = await Host.StartAsync(fixture);
        var batch = (await host.UploadAsync(Host.Workbook(
            [Host.Unit(2, "ROOT", null)], [Host.Employee(2, Host.NationalId(1), "ROOT"), Host.Employee(3, Host.NationalId(2), "ROOT")]))).Batch!;
        await host.RunAsync(batch.Id);
        await host.WithAsync(async db =>
        {
            (await db.JobCatalogEntries.SingleAsync()).IsActive = false;
            db.Employees.Add(new Employee { NationalId = Host.NationalId(2), FirstName = "س", LastName = "ص", FullName = "س ص", BirthDate = new DateTime(1980, 1, 1, 0, 0, 0, DateTimeKind.Utc) });
            return await db.SaveChangesAsync();
        });
        await host.ApplyAsync(batch.Id);
        await host.RunAsync(batch.Id);

        var rows = await host.RowsAsync(batch.Id, ImportRowPart.Employees);
        Assert.Equal((ImportRowResult.Refused, AgencyImportRules.JobUnknown), (rows[2].Result, Assert.Single(rows[2].GetNotes()).Text));
        Assert.Equal(ImportRowResult.Existing, rows[3].Result);
        Assert.Empty(host.Created());
    }

    [Trait("Category", "Testcontainers")]
    [SkippableFact]
    public async Task A_step_that_comes_twice_or_beside_another_adds_nobody_twice()
    {
        Skip.IfNot(RealInfra.IsEnabled);
        await using var host = await Host.StartAsync(fixture);
        var batch = (await host.UploadAsync(Host.Workbook(
            [Host.Unit(2, "ROOT", null)], [.. Enumerable.Range(1, 700).Select(i => Host.Employee(i + 1, Host.NationalId(i), "ROOT"))]))).Batch!;
        await Task.WhenAll(host.StepAsync(batch.Id), host.StepAsync(batch.Id));
        await host.ApplyAsync(batch.Id);
        await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => host.StepAsync(batch.Id)));
        await host.StepAsync(batch.Id);
        await host.StepAsync(batch.Id);

        Assert.Equal(ImportBatchStatus.Applied, (await host.BatchAsync(batch.Id)).Status);
        Assert.Equal(700, await host.WithAsync(db => db.Employees.CountAsync()));
        Assert.Equal(700, host.Created().Select(m => Host.Value<Guid>(m, "EmployeeId")).Distinct().Count());
        Assert.Equal(700, host.Created().Count);
        Assert.Equal(1, await host.WithAsync(db => db.OrgUnits.CountAsync()));
    }

    [Trait("Category", "Testcontainers")]
    [SkippableFact]
    public async Task A_cancel_holds_from_the_next_step_and_empties_the_rows()
    {
        Skip.IfNot(RealInfra.IsEnabled);
        await using var host = await Host.StartAsync(fixture);
        var batch = (await host.UploadAsync(Host.Workbook(
            [Host.Unit(2, "ROOT", null)], [.. Enumerable.Range(1, 600).Select(i => Host.Employee(i + 1, Host.NationalId(i), "ROOT"))]))).Batch!;
        await host.RunAsync(batch.Id);
        await host.ApplyAsync(batch.Id);
        await host.StepAsync(batch.Id);
        await host.StepAsync(batch.Id);
        Assert.Null(await host.InScopeAsync(sp => sp.GetRequiredService<ImportBatches>().CancelAsync(batch.Id, host.Uploader, default)));
        await host.StepAsync(batch.Id);

        var ended = await host.BatchAsync(batch.Id);
        Assert.Equal((ImportBatchStatus.Cancelled, (Guid?)host.Uploader), (ended.Status, ended.CancelledBy));
        Assert.Equal(500, await host.WithAsync(db => db.Employees.CountAsync()));
        Assert.Equal(0, await host.WithAsync(db => db.ImportRows.CountAsync(r => r.Content != null)));

        // The same file goes on from where the cancelled one stopped.
        host.Messages.Clear();
        var next = (await host.UploadAsync(Host.Workbook(null, [.. Enumerable.Range(1, 600).Select(i => Host.Employee(i + 1, Host.NationalId(i), "ROOT"))]))).Batch!;
        await host.RunAsync(next.Id);
        await host.ApplyAsync(next.Id);
        await host.RunAsync(next.Id);
        Assert.Equal(100, host.Created().Count);
        Assert.Equal(600, await host.WithAsync(db => db.Employees.CountAsync()));
    }

    [Trait("Category", "Testcontainers")]
    [SkippableFact]
    public async Task While_payroll_is_silent_the_check_stands_still_and_goes_on_when_asked()
    {
        Skip.IfNot(RealInfra.IsEnabled);
        await using var host = await Host.StartAsync(fixture);
        host.Payroll.Silent = true;
        var batch = (await host.UploadAsync(Host.Workbook([Host.Unit(2, "ROOT", null)], [Host.Employee(2, Host.NationalId(1), "ROOT")]))).Batch!;
        await host.RunAsync(batch.Id);
        var halted = await host.BatchAsync(batch.Id);
        Assert.Equal((ImportBatchStatus.Checking, AgencyImport.PayrollSilent), (halted.Status, halted.Halt));
        Assert.All((await host.RowsAsync(batch.Id, ImportRowPart.Employees)).Values, r => Assert.Equal(ImportRowResult.Unchecked, r.Result));

        host.Payroll.Silent = false;
        Assert.Null(await host.InScopeAsync(sp => sp.GetRequiredService<ImportBatches>().ContinueAsync(batch.Id, recheck: false, default)));
        await host.RunAsync(batch.Id);
        Assert.Equal((ImportBatchStatus.Ready, (string?)null), ((await host.BatchAsync(batch.Id)).Status, (await host.BatchAsync(batch.Id)).Halt));
    }

    [Trait("Category", "Testcontainers")]
    [SkippableFact]
    public async Task The_present_root_takes_the_files_name_once_and_a_batch_is_closed_to_another_agency()
    {
        Skip.IfNot(RealInfra.IsEnabled);
        await using var host = await Host.StartAsync(fixture);
        await host.WithAsync(async db =>
        {
            var root = new OrgUnit { Code = "ROOT", NameAr = "وزارة" };
            root.MaterializedPath = $"/{root.Id}/";
            db.OrgUnits.Add(root);
            return await db.SaveChangesAsync();
        });
        var batch = (await host.UploadAsync(Host.Workbook([Host.Unit(2, "ROOT", null, "المديرية العامة")], null))).Batch!;

        var other = Guid.NewGuid();
        Assert.Equal(0, await host.WithAsync(db => db.ImportBatches.IgnoreQueryFilters().CountAsync(b => b.Id == batch.Id), other));
        Assert.Equal(0, await host.WithAsync(db => db.ImportRows.IgnoreQueryFilters().CountAsync(r => r.BatchId == batch.Id), other));
        Assert.Equal(ImportBatches.EndedMessage, await host.InScopeAsync(sp => sp.GetRequiredService<ImportBatches>().CancelAsync(batch.Id, host.Uploader, default), other));

        await host.RunAsync(batch.Id);
        Assert.Equal(ImportBatchStatus.Ready, (await host.BatchAsync(batch.Id)).Status);
        await host.ApplyAsync(batch.Id);
        await host.RunAsync(batch.Id);
        await host.WithAsync(async db =>
        {
            Assert.Equal("المديرية العامة", (await db.OrgUnits.SingleAsync()).NameAr);
            Assert.Equal(OrgOperationType.Rename, (await db.OrgUnitVersions.SingleAsync()).OperationType);
            return 0;
        });
        Assert.Single(host.Messages, m => m.Contract == nameof(IOrgUnitChanged));
        Assert.Equal(ImportRowResult.Existing, (await host.RowsAsync(batch.Id, ImportRowPart.Units))[2].Result);
    }

    [Trait("Category", "Testcontainers")]
    [SkippableFact]
    public async Task Payroll_reads_each_imported_employee_with_the_grade_of_his_open_record_and_its_first_day()
    {
        Skip.IfNot(RealInfra.IsEnabled);
        await using var host = await Host.StartAsync(fixture);
        var batch = (await host.UploadAsync(Host.Workbook([Host.Unit(2, "ROOT", null)],
        [
            Host.Employee(2, Host.NationalId(1), "ROOT"),
            Host.Employee(3, Host.NationalId(2), "ROOT", (EmployeeColumns.GradeCode, "G2"), (EmployeeColumns.GradeStart, "2023-02-01"))
        ]))).Batch!;
        await host.RunAsync(batch.Id);
        await host.ApplyAsync(batch.Id);
        await host.RunAsync(batch.Id);

        Task<Dictionary<string, InServiceEmployee>> ReadAsync() => host.WithAsync(async db =>
        {
            var answer = await new HR.Core.Web.Controllers.EmployeeServiceRecordInternalController(db).InService();
            var page = Assert.IsType<InServiceEmployeesPage>(Assert.IsType<Microsoft.AspNetCore.Mvc.OkObjectResult>(answer.Result).Value);
            return page.Items.ToDictionary(e => e.NationalIdHash!);
        });
        var (first, second) = (ImportNationalId.Hash(Host.NationalId(1)), ImportNationalId.Hash(Host.NationalId(2)));
        var people = await ReadAsync();
        Assert.Equal(("G1", (DateOnly?)new DateOnly(2020, 1, 1)), (people[first].PayGradeCode, people[first].GradeEffectiveFrom));
        Assert.Equal(("G2", (DateOnly?)new DateOnly(2023, 2, 1)), (people[second].PayGradeCode, people[second].GradeEffectiveFrom));

        // The grade of a closed record is not his any more.
        await Pol047Pg.ExecAsync(host.Admin, $"""UPDATE "EmploymentRecords" SET "EndDate" = now() WHERE "EmployeeId" = '{people[second].EmployeeId}'""");
        people = await ReadAsync();
        Assert.Equal(("G1", (string?)null, (DateOnly?)null), (people[first].PayGradeCode, people[second].PayGradeCode, people[second].GradeEffectiveFrom));
    }

    [Trait("Category", "Testcontainers")]
    [SkippableFact]
    public async Task A_batch_nobody_applied_ends_after_fourteen_days_with_its_content()
    {
        Skip.IfNot(RealInfra.IsEnabled);
        await using var host = await Host.StartAsync(fixture);
        var batch = (await host.UploadAsync(Host.Workbook([Host.Unit(2, "ROOT", null)], null))).Batch!;
        await host.RunAsync(batch.Id);
        await Pol047Pg.ExecAsync(host.Admin, $"""UPDATE "ImportBatches" SET "CreatedAt" = now() - interval '15 days' WHERE "Id" = '{batch.Id}'""");

        await host.InScopeAsync(async sp =>
        {
            await sp.GetRequiredService<ImportBatches>().EndForgottenAsync(ImportBatchKind.UnitsAndEmployees, default);
            return 0;
        });

        var ended = await host.BatchAsync(batch.Id);
        Assert.Equal((ImportBatchStatus.Cancelled, ImportBatches.NobodyAppliedMessage, (Guid?)null), (ended.Status, ended.Halt, ended.CancelledBy));
        Assert.Equal(0, await host.WithAsync(db => db.ImportRows.CountAsync(r => r.Content != null)));
    }
}
