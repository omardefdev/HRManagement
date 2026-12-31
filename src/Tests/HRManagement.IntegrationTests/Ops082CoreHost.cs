using System.Reflection;
using HR.Core.Domain.Entities;
using HR.Core.Infrastructure;
using HR.Core.Infrastructure.Data;
using HR.Core.Infrastructure.Data.Interceptors;
using HR.Core.Infrastructure.Imports;
using HR.Core.Infrastructure.Integration;
using HR.Core.Infrastructure.Onboarding;
using HR.Core.Infrastructure.Services.Establishment;
using HR.Core.Infrastructure.Services.MasterData;
using HRManagement.Documents.Excel;
using HRManagement.MessageContracts.Commands;
using HRManagement.MessageContracts.Events;
using HRManagement.ServiceDefaults;
using HRManagement.ServiceDefaults.Imports;
using HRManagement.ServiceDefaults.Privacy;
using HRManagement.SharedKernel.Imports;
using HRManagement.SharedKernel.MasterData;
using HRManagement.SharedKernel.Tenancy;
using MassTransit;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using EmployeeColumns = HRManagement.Documents.Excel.AgencySheets.Employees;
using UnitColumns = HRManagement.Documents.Excel.AgencySheets.Units;

namespace HRManagement.IntegrationTests;

/// <summary>
/// PLAN-82: HR.Core's import as the service composes it — its interceptors, its services, its database as the application role under forced row
/// security — for one agency of its own. Payroll's scale is answered here, and the messages are recorded: a test runs each step a message asks for.
/// </summary>
internal sealed class Ops082CoreHost : IAsyncDisposable
{
    private static readonly SemaphoreSlim Gate = new(1, 1);
    private static (string Admin, string App)? _database;

    private readonly ServiceProvider _services;

    private Ops082CoreHost(string admin, string app)
    {
        Admin = admin;
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            [HRManagement.ServiceDefaults.Tenancy.TenantSession.ThrowOnMissingTenantKey] = "true",
        }).Build();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddMemoryCache();
        services.AddSingleton<IConfiguration>(configuration);
        services.AddHttpContextAccessor();
        services.AddTenantContext();
        services.AddDataProtection().UseEphemeralDataProtectionProvider();
        services.AddHrPiiFieldEncryption();
        services.AddScoped<AuditSaveChangesInterceptor>();
        services.AddSingleton<ArabicNameNormalizationInterceptor>();
        services.AddSingleton<EmployeePiiProtectionInterceptor>();
        services.AddSingleton<EmployeePiiMaterializationInterceptor>();
        services.AddDbContext<HRCoreDbContext>((sp, o) => o.UseHrDatabaseProvider(app, typeof(HRCoreDbContext).Assembly.GetName().Name!).AddInterceptors(
            sp.GetRequiredService<AuditSaveChangesInterceptor>(),
            sp.GetRequiredService<TenantIdStampInterceptor>(),
            sp.GetRequiredService<NpgsqlTenantSessionInterceptor>(),
            sp.GetRequiredService<ArabicNameNormalizationInterceptor>(),
            sp.GetRequiredService<EmployeePiiProtectionInterceptor>(),
            sp.GetRequiredService<EmployeePiiMaterializationInterceptor>()));
        var publisher = DispatchProxy.Create<IPublishEndpoint, Recorder>();
        ((Recorder)(object)publisher).Messages = Messages;
        services.AddSingleton(publisher);
        services.AddSingleton<IPayrollGradeLookup>(Payroll);
        services.AddSingleton<IOrgUnitHierarchyCache, OrgUnitHierarchyCache>();
        services.AddScoped<IReferenceDataProvider, ReferenceDataProvider>();
        services.AddScoped<EstablishmentReferenceValidator>();
        services.AddScoped<IFundedPositionVersionService, FundedPositionVersionService>();
        services.AddScoped<HR.Core.Infrastructure.Services.Recruitment.RecruitmentLegalSourceValidator>();
        services.AddScoped<OrgUnitIntegrationService>();
        services.AddScoped<AgencyOrgStructureProvisioner>();
        services.AddScoped<EmployeeIntegrationService>();
        services.AddHrOrgStructure();
        services.AddHrLegislationRegister();
        services.AddHrServiceRegimes();
        services.AddAgencyImport();
        _services = services.BuildServiceProvider();
    }

    public Guid Agency { get; } = Guid.NewGuid();
    public Guid Uploader { get; } = Guid.NewGuid();
    public Guid Applier { get; } = Guid.NewGuid();
    public string Admin { get; }
    public GradeAnswers Payroll { get; } = new();

    /// <summary>What was published, in order: the contract's name and its values.</summary>
    public List<(string Contract, object Values)> Messages { get; } = [];

    public static async Task<Ops082CoreHost> StartAsync(PostgreSqlFixture fixture)
    {
        await Gate.WaitAsync();
        try
        {
            if (_database is null)
            {
                var made = await Arc081Pg.DatabaseAsync<HRCoreDbContext>(fixture, "ops082core", o => new HRCoreDbContext(o));
                // The regimes are the nation's rows, planted beside their register.
                await Arc081Pg.PlantAsync(made.Admin, string.Concat(new[] { "law50", "law53", "special_banking" }.Select(id => $"""
                    INSERT INTO "LegalRegimes" ("LegalRegimeId", "RegimeName", "Type", "LegislationRef", "ResolvedLegalSourceId", "HasPromotionRules", "CoversPension", "EffectiveFrom", "IsActive", "CreatedAt", "UpdatedAt")
                    VALUES ('{id}', '{id}', 0, '{id}', '{id}', true, true, '2000-01-01', true, now(), now()) ON CONFLICT DO NOTHING;
                    """)));
                _database = made;
            }
        }
        finally
        {
            Gate.Release();
        }

        var host = new Ops082CoreHost(_database.Value.Admin, _database.Value.App);
        await host.WithAsync(async db =>
        {
            foreach (var grade in new[] { "G1", "G2" })
                db.ReferenceCatalogEntries.Add(new ReferenceCatalogEntry
                {
                    TenantId = host.Agency,
                    CatalogKind = CatalogKind.Grade,
                    Code = grade,
                    NameAr = grade,
                    IsActive = true
                });
            db.JobCatalogEntries.Add(new JobCatalogEntry { JobCode = "JOB", TitleAr = "محاسب", GradeCode = "G1", OccupationalGroup = "ACC" });
            await db.SaveChangesAsync();
            return 0;
        });
        return host;
    }

    public async ValueTask DisposeAsync() => await _services.DisposeAsync();

    /// <summary>One piece of work in its own scope and inside the agency, as a request or a message is.</summary>
    public async Task<T> InScopeAsync<T>(Func<IServiceProvider, Task<T>> work, Guid? agency = null)
    {
        using (TenantIdFlow.Enter(agency ?? Agency))
        {
            await using var scope = _services.CreateAsyncScope();
            return await work(scope.ServiceProvider);
        }
    }

    public Task<T> WithAsync<T>(Func<HRCoreDbContext, Task<T>> work, Guid? agency = null) =>
        InScopeAsync(sp => work(sp.GetRequiredService<HRCoreDbContext>()), agency);

    public Task<ImportUpload> UploadAsync(ExcelReadResult workbook, Guid? uploader = null) =>
        InScopeAsync(sp => sp.GetRequiredService<AgencyImport>().UploadAsync(new ImportFile("agency.xlsx", 1, new string('0', 64)), workbook, new ImportActor(uploader ?? Uploader, "رافع الاختبار"), default));

    public Task<string?> ApplyAsync(Guid batch, Guid? applier = null) =>
        InScopeAsync(sp => sp.GetRequiredService<ImportBatches>().StartApplyingAsync(batch, new ImportActor(applier ?? Applier, "مطبّق الاختبار"), default));

    public Task StepAsync(Guid batch) => InScopeAsync(async sp =>
    {
        await sp.GetRequiredService<AgencyImport>().RunStepAsync(batch, default);
        // MassTransit sends the step's events after it, each with a save on this context: nothing of the step may be left for them to look through.
        Assert.Empty(sp.GetRequiredService<HRCoreDbContext>().ChangeTracker.Entries());
        return 0;
    });

    /// <summary>Runs the steps the messages ask for until none asks for another. The number of steps.</summary>
    public async Task<int> RunAsync(Guid batch)
    {
        var steps = 0;
        while (Asked(batch) > steps)
        {
            await StepAsync(batch);
            steps++;
            Assert.True(steps < 100, "The steps do not end.");
        }

        Messages.RemoveAll(m => m.Contract == nameof(IImportStepRequested));
        return steps;
    }

    public int Asked(Guid batch) => Messages.Count(m => m.Contract == nameof(IImportStepRequested) && Value<Guid>(m.Values, "BatchId") == batch);

    public IReadOnlyList<object> Created() => [.. Messages.Where(m => m.Contract == nameof(IEmployeeCreated)).Select(m => m.Values)];

    public static T Value<T>(object values, string name) => (T)values.GetType().GetProperty(name)!.GetValue(values)!;

    public Task<ImportBatch> BatchAsync(Guid id) => WithAsync(db => db.ImportBatches.AsNoTracking().SingleAsync(b => b.Id == id));

    public Task<Dictionary<int, ImportRow>> RowsAsync(Guid id, ImportRowPart part) =>
        WithAsync(db => db.ImportRows.AsNoTracking().Where(r => r.BatchId == id && r.Part == part).ToDictionaryAsync(r => r.Number));

    // ---- Files --------------------------------------------------------------------------------------------------------------------------

    public static ExcelReadResult Workbook(IReadOnlyList<SheetRow>? units, IReadOnlyList<SheetRow>? employees) => new(null,
        [.. new[] { (UnitColumns.Sheet, units), (EmployeeColumns.Sheet, employees) }.Where(s => s.Item2 is not null).Select(s => new ReadSheet(s.Item1, s.Item2!))], []);

    public static SheetRow Unit(int number, string code, string? parent, string? name = null) =>
        Row(number, (UnitColumns.Code, code), (UnitColumns.NameAr, name ?? "وحدة " + code), (UnitColumns.ParentCode, parent));

    public static string NationalId(int number) => $"0{number:D10}";

    public static SheetRow Employee(int number, string nationalId, string unit, params (string Key, string? Value)[] cells)
    {
        var values = new Dictionary<string, string?>
        {
            [EmployeeColumns.NationalId] = nationalId,
            [EmployeeColumns.FirstName] = "سامر",
            [EmployeeColumns.FamilyName] = "الأحمد " + number,
            [EmployeeColumns.Gender] = "ذكر",
            [EmployeeColumns.BirthDate] = "1980-03-15",
            [EmployeeColumns.HireDate] = "2010-05-01",
            [EmployeeColumns.UnitCode] = unit,
            [EmployeeColumns.JobCode] = "JOB",
            [EmployeeColumns.Regime] = "law50",
            [EmployeeColumns.GradeCode] = "G1",
            [EmployeeColumns.GradeStart] = "2020-01-01",
        };
        foreach (var (key, value) in cells)
            values[key] = value;
        return Row(number, [.. values.Select(v => (v.Key, v.Value))]);
    }

    private static SheetRow Row(int number, params (string Key, string? Value)[] cells) =>
        new(number, cells.Where(c => c.Value is not null).ToDictionary(c => c.Key, c => c.Value!), []);

    /// <summary>Payroll's scale as a test sets it: the grades it holds, or silence.</summary>
    public sealed class GradeAnswers : IPayrollGradeLookup
    {
        public HashSet<string> Known { get; } = ["G1", "G2"];
        public bool Silent { get; set; }
        public int Asked { get; private set; }

        public Task<PayrollGradeLookupResult> GetAsync(string gradeCode, DateOnly asOf, CancellationToken ct = default)
        {
            Asked++;
            return Task.FromResult<PayrollGradeLookupResult>(
                Silent ? new PayrollGradeLookupResult.Unavailable("silent")
                : Known.Contains(gradeCode) ? new PayrollGradeLookupResult.Found(1, 2, 1, null)
                : new PayrollGradeLookupResult.NotFound());
        }
    }

    public class Recorder : DispatchProxy
    {
        public List<(string Contract, object Values)> Messages { get; set; } = [];

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
        {
            if (targetMethod is { Name: nameof(IPublishEndpoint.Publish), IsGenericMethod: true })
            {
                lock (Messages)
                    Messages.Add((targetMethod.GetGenericArguments()[0].Name, args![0]!));
            }

            return targetMethod?.ReturnType == typeof(Task) ? Task.CompletedTask : null;
        }
    }
}
