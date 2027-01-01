using HRManagement.ServiceDefaults.Tenancy;
using HR.Core.Infrastructure.Data;
using HRManagement.ServiceDefaults;
using HRManagement.ServiceDefaults.Messaging;
using HRManagement.ServiceDefaults.Policy;
using HRManagement.ServiceDefaults.Privacy;
using HRManagement.ServiceDefaults.Input;
using HRManagement.ServiceDefaults.Localization;
using HRManagement.ServiceDefaults.CodeGeneration;
using HRManagement.ServiceDefaults.NationalScope;
using HRManagement.ServiceDefaults.LegalControl;
using HRManagement.ServiceDefaults.ModuleCatalog;
using HRManagement.ServiceDefaults.NoFork;
using HRManagement.ServiceDefaults.ProgramGovernance;
using HRManagement.ServiceDefaults.Ownership;
using HRManagement.ServiceDefaults.ValueKpi;
using HRManagement.ServiceDefaults.MigInventory;
using HRManagement.ServiceDefaults.MigCanonical;
using HRManagement.ServiceDefaults.MigFactory;
using HRManagement.ServiceDefaults.MigMatch;
using HRManagement.ServiceDefaults.MigEvidence;
using HRManagement.ServiceDefaults.MigCutover;
using HRManagement.ServiceDefaults.MigOnboarding;
using HRManagement.ServiceDefaults.ExtFederation;
using HRManagement.ServiceDefaults.ExtCivil;
using HRManagement.ServiceDefaults.ExtTreasury;
using HRManagement.ServiceDefaults.ExtPki;
using HRManagement.ServiceDefaults.ExtApi;
using HRManagement.ServiceDefaults.ExtSandbox;
using HRManagement.ServiceDefaults.ExtSector;
using HRManagement.ServiceDefaults.ProdPolicy;
using HRManagement.ServiceDefaults.ProdAgency;
using HRManagement.ServiceDefaults.ProdEss;
using HRManagement.ServiceDefaults.ProdBranch;
using HRManagement.ServiceDefaults.ProdWorkbox;
using HRManagement.ServiceDefaults.ProdSemantic;
using HRManagement.ServiceDefaults.ProdExtensibility;
using HRManagement.ServiceDefaults.SovBaseline;
using HRManagement.ServiceDefaults.SovData;
using HRManagement.ServiceDefaults.SovKeys;
using HRManagement.ServiceDefaults.SovZt;
using HRManagement.ServiceDefaults.SovThreat;
using HRManagement.ServiceDefaults.SovPentest;
using HRManagement.ServiceDefaults.SovVendor;
using HRManagement.ServiceDefaults.ArcCriticality;
using HRManagement.ServiceDefaults.ArcReference;
using HRManagement.ServiceDefaults.Connectors;
using HRManagement.ServiceDefaults.Signatures;
using HRManagement.ServiceDefaults.Workflow;
using HRManagement.ServiceDefaults.Seeding;
using HRManagement.Documents.QuestPdf;
using HR.Core.Infrastructure;
using HR.Core.Infrastructure.Consumers;
using HR.Core.Infrastructure.Imports;
using HR.Core.Infrastructure.Middleware;
using HR.Core.Infrastructure.Services.Establishment;
using HRManagement.Integration.FileAdapters;

var builder = WebApplication.CreateBuilder(args);
builder.Host.UseHrManagementSerilog();
builder.AddHrProductionNetworking();
// PLAN-38: the candidate-portal one-time-code key is critical too (the guard names it before anything else starts).
builder.Services.Configure<ProductionConfigurationGuardOptions>(options =>
{
    options.CriticalKeys.Add("Recruitment:Portal:OtpHmacKey");
    options.RequiredKeys.Add("Recruitment:Portal:OtpHmacKey");
});
builder.AddHrOpenTelemetry();
builder.AddHrDataProtection("HR.Core");
builder.Services.AddHrPiiFieldEncryption();
// PLAN-39 (D-39-4, P-3): refuses to start when the key ring cannot read the stored national IDs (before migrations and seeds).
builder.Services.AddHrStartupCheck<HR.Core.Infrastructure.Data.EmployeePiiKeyRingCanary>();
builder.AddNationalScope();
builder.AddLegalControl();
builder.AddModuleCatalog();
builder.AddNoForkPolicy();
builder.AddProgramGovernance();
builder.AddOwnership();
builder.AddValueKpi();
builder.AddMigInventory();
builder.AddMigCanonical();
builder.AddMigFactory();
builder.AddMigMatch();
builder.AddMigEvidence();
builder.AddMigCutover();
builder.AddMigOnboarding();
builder.AddExtFederation();
builder.AddExtCivil();
builder.AddExtTreasury();
builder.AddExtPki();
builder.AddExtApi();
builder.AddExtSandbox();
builder.AddExtSector();
builder.AddProdPolicy();
builder.AddProdAgency();
builder.AddProdEss();
builder.AddProdBranch();
builder.AddProdWorkbox();
builder.AddProdSemantic();
builder.AddProdExtensibility();
builder.AddSovBaseline();
builder.AddSovData();
builder.AddSovKeys();
builder.AddSovZt();
builder.AddSovThreat();
builder.AddSovPentest();
builder.AddSovVendor();
builder.AddArcCriticality();
builder.AddArcReference();
builder.AddGovernmentConnectors();
builder.AddLegalSignatures();
builder.AddHrLocalization();
builder.Services.AddWorkflowEngine();

builder.Services.AddHrQuestPdfDocuments(builder.Configuration["Organization:Name"]);
// HCM-031: culture-invariant decimals from number inputs (the default request culture ar-SY uses «٫»).
builder.Services.AddControllersWithViews(options =>
    {
        options.ModelBinderProviders.Insert(0, new HR.Core.Web.ModelBinding.InvariantDecimalModelBinderProvider());
        // PLAN-48: 422 for a missing or invalid code policy, 409 for a code already issued, 403 for a national row written by an agency.
        options.Filters.Add<HR.Core.Web.Filters.NationalScopeErrorFilter>();
    })
    .AddHrModuleAuthorizeFilter(HrManagementPolicies.ModuleHrCore, HrManagementPolicies.HrCoreWrite)
    // PLAN-52 (§1, P-4): every controller declares its scope stance; the one filter resolves the ids of a restricted user's request.
    .AddOrgScopeFilter<HR.Core.Infrastructure.Data.HRCoreDbContext>(
        HR.Core.Infrastructure.OrgScope.HrCoreOrgScopeKeys.Service, HR.Core.Infrastructure.OrgScope.HrCoreOrgScopeKeys.Configure);
// PLAN-85 (P-6): a picked person, unit or code is checked against what its list offers, from this service's own database.
builder.Services.AddPickedValueFilter<HR.Core.Infrastructure.Services.MasterData.HrCorePickedValues>();
builder.Services.AddHrOpenApi("HR.Core API");

builder.Services.AddHttpContextAccessor();
builder.Services.AddTenantContext();
builder.Services.AddHrFileUrlProvider(builder.Configuration);
builder.Services.AddSingleton<AuditSaveChangesInterceptor>();
builder.Services.AddSingleton<EmployeePiiProtectionInterceptor>();
builder.Services.AddSingleton<EmployeePiiMaterializationInterceptor>();
builder.Services.AddSingleton<ArabicNameNormalizationInterceptor>();
// PLAN-47 (G-POL-07): a published policy version never changes through the application.
builder.Services.AddSingleton<HR.Core.Infrastructure.Data.Interceptors.PublishedPolicyImmutabilityInterceptor>();
// PLAN-48 (§1): a national row is written only from the national tenant; before the tenant stamp, so an agency's insert of a
// national row is refused by this guard (403), not by the stamp's generic refusal.
builder.Services.AddSingleton<NationalSharedWriteGuard>();
builder.Services.AddSignalR();

var coreConn = builder.Configuration.GetConnectionString("HRCoreDb");
builder.Services.AddDbContext<HRCoreDbContext>((sp, options) =>
    options.UseHrDatabaseProvider(
            coreConn,
            typeof(HRCoreDbContext).Assembly.GetName().Name!)
           .AddInterceptors(
               sp.GetRequiredService<AuditSaveChangesInterceptor>(),
               sp.GetRequiredService<HR.Core.Infrastructure.Data.Interceptors.PublishedPolicyImmutabilityInterceptor>(),
               sp.GetRequiredService<NationalSharedWriteGuard>(),
               sp.GetRequiredService<TenantIdStampInterceptor>(),
               sp.GetRequiredService<NpgsqlTenantSessionInterceptor>(),
               sp.GetRequiredService<SignatureImmutabilityInterceptor>(),
               sp.GetRequiredService<ArabicNameNormalizationInterceptor>(),
               sp.GetRequiredService<EmployeePiiProtectionInterceptor>(),
               sp.GetRequiredService<EmployeePiiMaterializationInterceptor>()));

builder.Services.AddRepositories<HRCoreDbContext>();
// PLAN-69 (P-5): HR.Core's registry of agencies is its Tenants table (a platform table); its system work loops over it.
builder.Services.AddTenantsTableAsKnownTenants<HRCoreDbContext>();
builder.Services.AddScoped<HR.Core.Infrastructure.Integration.EmployeeIntegrationService>();
builder.Services.AddScoped<HR.Core.Web.Services.IEmployeeDetailsViewBuilder, HR.Core.Web.Services.EmployeeDetailsViewBuilder>();
builder.Services.AddHrFileReferenceClient(builder.Configuration);
builder.Services.AddFileReferenceOutbox<HRCoreDbContext>(builder.Configuration);
builder.Services.AddScoped<HR.Core.Domain.Services.RequisitionCloseService>();
builder.Services.AddScoped<HR.Core.Infrastructure.Services.Recruitment.RecruitmentHireClosureService>();
builder.Services.AddScoped<HR.Core.Infrastructure.Services.Recruitment.HirePersonMatchService>();
builder.Services.AddScoped<HR.Core.Infrastructure.Integration.RecruitmentIntegrationService>();
builder.Services.AddScoped<HR.Core.Infrastructure.Integration.DiwanIntegrationService>();
// PLAN-57: the attendance period, its single writer and its settings (section Attendance; D-LVA-9, 11, 12, 13).
builder.Services.AddHrAttendance(builder.Configuration);
builder.Services.AddScoped<HR.Core.Infrastructure.Integration.AttendanceIntegrationService>();
// PLAN-76 (P-8): the sanction in force, its suspension's start, return and lift (Discipline:SuspensionReturn:IntervalMinutes, 60; 1 on the
// acceptance stacks), and the movement services' read of it.
builder.Services.Configure<HR.Core.Infrastructure.Services.Discipline.DisciplineSuspensionReturnOptions>(
    builder.Configuration.GetSection(HR.Core.Infrastructure.Services.Discipline.DisciplineSuspensionReturnOptions.SectionName));
builder.Services.AddScoped<HR.Core.Infrastructure.Services.Discipline.DisciplinarySanctionService>();
builder.Services.AddHostedService<HR.Core.Infrastructure.Services.Discipline.SuspensionReturnJob>();
builder.Services.AddScoped<HR.Core.Infrastructure.Services.LeaveScheduleReconciler>();
if (builder.Configuration.GetValue("LeaveScheduleReconciler:Enabled", true))
    builder.Services.AddHostedService<HR.Core.Infrastructure.Services.LeaveScheduleReconcilerJob>();
builder.Services.AddScoped<HR.Core.Infrastructure.Services.Recruitment.RecruitmentIntakeCloser>();
// HCM-026 (E4): also re-checked every cycle via IOptionsMonitor<RecruitmentOptions>.Jobs.IntakeCloseEnabled.
if (builder.Configuration.GetValue("Recruitment:Jobs:IntakeCloseEnabled", true))
    builder.Services.AddHostedService<HR.Core.Infrastructure.Services.Recruitment.RecruitmentIntakeCloseJob>();
builder.Services.AddScoped<HR.Core.Infrastructure.Services.Recruitment.RecruitmentOfferExpirer>();
// HCM-027 (D): also re-checked every cycle via IOptionsMonitor<RecruitmentOptions>.Jobs.OfferExpiryEnabled.
if (builder.Configuration.GetValue("Recruitment:Jobs:OfferExpiryEnabled", true))
    builder.Services.AddHostedService<HR.Core.Infrastructure.Services.Recruitment.RecruitmentOfferExpiryJob>();
builder.Services.AddScoped<HR.Core.Infrastructure.Services.Recruitment.ReserveListService>();
builder.Services.AddScoped<HR.Core.Infrastructure.Services.Recruitment.RecruitmentReserveExpirer>();
// HCM-027 (F4): also re-checked every cycle via IOptionsMonitor<RecruitmentOptions>.Jobs.ReserveExpiryEnabled.
if (builder.Configuration.GetValue("Recruitment:Jobs:ReserveExpiryEnabled", true))
    builder.Services.AddHostedService<HR.Core.Infrastructure.Services.Recruitment.RecruitmentReserveExpiryJob>();
builder.Services.AddScoped<HR.Core.Infrastructure.Services.Recruitment.CandidateNotificationDispatcher>();
// COM-030 (PLAN-30 F4): also re-checked every cycle via IOptionsMonitor<RecruitmentOptions>.Jobs.CandidateNotificationsEnabled.
if (builder.Configuration.GetValue("Recruitment:Jobs:CandidateNotificationsEnabled", true))
    builder.Services.AddHostedService<HR.Core.Infrastructure.Services.Recruitment.CandidateNotificationJob>();
builder.Services.AddScoped<HR.Core.Infrastructure.Services.Recruitment.CandidateRetentionService>();
// HCM-030 (G3): weekly, a dry run unless Recruitment:Retention:Apply; also re-checked every cycle via
// IOptionsMonitor<RecruitmentOptions>.Jobs.CandidateRetentionEnabled.
if (builder.Configuration.GetValue("Recruitment:Jobs:CandidateRetentionEnabled", true))
    builder.Services.AddHostedService<HR.Core.Infrastructure.Services.Recruitment.CandidateRetentionJob>();
// PLAN-44 (G-WF-12): detects outcomes that slipped before this plan. It repairs only with Workflow:Reconciliation:AutoApply.
builder.Services.Configure<HR.Core.Infrastructure.Services.Workflow.WorkflowReconciliationOptions>(
    builder.Configuration.GetSection(HR.Core.Infrastructure.Services.Workflow.WorkflowReconciliationOptions.SectionName));
if (builder.Configuration.GetValue("Workflow:Reconciliation:Enabled", true))
    builder.Services.AddHostedService<HR.Core.Infrastructure.Services.Workflow.WorkflowOutcomeReconciliationJob>();
builder.Services.AddMemoryCache();
builder.Services.AddSingleton<HR.Core.Infrastructure.IOrgUnitHierarchyCache, HR.Core.Infrastructure.OrgUnitHierarchyCache>();
builder.Services.AddScoped<HR.Core.Infrastructure.OrgScopeService>();
builder.Services.AddScoped<IOrgScopeProvider, HR.Core.Infrastructure.OrgScope.HrCoreOrgScopeProvider>();
builder.Services.AddScoped<HR.Core.Web.Services.EstablishmentScopeService>();
builder.Services.AddScoped<HR.Core.Infrastructure.OrgUnitPathService>();
builder.Services.AddScoped<HR.Core.Domain.Services.EstablishmentService>();
builder.Services.AddScoped<HR.Core.Infrastructure.Services.Establishment.IEstablishmentChangeApplier, HR.Core.Infrastructure.Services.Establishment.EstablishmentChangeApplier>();
builder.Services.AddScoped<HR.Core.Infrastructure.Services.Establishment.EstablishmentChangeLifecycleService>();
builder.Services.AddScoped<HR.Core.Web.Services.EstablishmentChangeWorkflowUiService>();
builder.Services.AddScoped<HR.Core.Infrastructure.Services.Establishment.EstablishmentChangeWorkflowHandler>();
builder.Services.AddScoped<HR.Core.Infrastructure.Services.Establishment.EstablishmentLegalSourceValidator>();
builder.Services.AddScoped<HRManagement.SharedKernel.MasterData.IReferenceDataProvider, HR.Core.Infrastructure.Services.MasterData.ReferenceDataProvider>();
builder.Services.AddScoped<HR.Core.Infrastructure.Services.MasterData.IReferenceCatalogAdminService, HR.Core.Infrastructure.Services.MasterData.ReferenceCatalogAdminService>();
builder.Services.AddScoped<HR.Core.Infrastructure.Services.Establishment.EstablishmentReferenceValidator>();
// PLAN-84 (P-4): the grade codes in use that the reference refuses (the card on the reference's page).
builder.Services.AddScoped<HR.Core.Infrastructure.Services.Establishment.UnreferencedGradeCodeReport>();
builder.Services.AddScoped<HR.Core.Infrastructure.Services.Establishment.UnreferencedQualificationCodeReport>();
builder.Services.AddScoped<HR.Core.Web.Services.EstablishmentPayloadSummaryBuilder>();
builder.Services.AddHrEstablishmentTemporal();
builder.Services.AddHrEstablishmentPlanning();
builder.Services.AddScoped<HR.Core.Domain.Services.RecruitmentRequisitionService>();
builder.Services.AddScoped<HR.Core.Infrastructure.Services.Recruitment.RecruitmentRequisitionLifecycleService>();
builder.Services.AddScoped<HR.Core.Web.Services.RecruitmentRequisitionWorkflowUiService>();
builder.Services.AddScoped<HR.Core.Web.Services.OfferLetterWorkflowUiService>();
builder.Services.AddScoped<HR.Core.Infrastructure.Services.Recruitment.RecruitmentApplicationIntakeService>();
builder.Services.AddScoped<HR.Core.Infrastructure.Services.Recruitment.UnifiedIntakeService>();
builder.Services.AddScoped<HR.Core.Infrastructure.Services.Recruitment.CandidatePublicStatusService>();
builder.Services.AddScoped<HR.Core.Infrastructure.Services.Recruitment.RecruitmentRequisitionWorkflowHandler>();
builder.Services.AddScoped<HR.Core.Infrastructure.Services.Recruitment.RecruitmentSelectionService>();
builder.Services.AddScoped<HR.Core.Infrastructure.Services.Recruitment.RecruitmentOfferService>();
// HCM-027 (E2): Payroll grade bounds over S2S; UnavailablePayrollGradeLookup when Integration:PayrollBaseUrl is empty.
HR.Core.Infrastructure.Integration.PayrollGradeLookupExtensions.AddPayrollGradeLookup(builder.Services, builder.Configuration);
// PLAN-82 (P-11): what Payroll and HR.Contracts received of an import.
HR.Core.Infrastructure.Integration.AgencyPresenceClientExtensions.AddAgencyPresenceClient(builder.Services, builder.Configuration);
// HCM-030 (E2/E6): candidate documents relayed to File.Storage (S2S, scope file-storage.service-upload).
HR.Core.Web.Services.CandidateDocumentUploadClientExtensions.AddCandidateDocumentUploadClient(builder.Services, builder.Configuration);
builder.Services.AddScoped<HR.Core.Web.Services.CandidateDocumentService>();
builder.Services.AddScoped<HR.Core.Infrastructure.Services.Recruitment.OfferLetterDocumentService>();
// HCM-030 (PLAN-30 J): HR on-behalf offer acceptance/decline with the evidence relayed to File.Storage.
builder.Services.AddScoped<HR.Core.Web.Services.OfferOnBehalfService>();
builder.Services.AddScoped<HR.Core.Infrastructure.Services.Recruitment.OfferLetterWorkflowHandler>();
builder.Services.AddScoped<HR.Core.Infrastructure.Services.Recruitment.RecruitmentAppealService>();
builder.Services.AddScoped<HR.Core.Infrastructure.Services.Workflow.ApprovalRepairService>();
builder.Services.AddScoped<HR.Core.Infrastructure.Services.Recruitment.RecruitmentAppealWorkflowHandler>();
// HCM-031 (PLAN-31): recruitment competitions.
builder.Services.AddScoped<HR.Core.Infrastructure.Services.Recruitment.Competitions.CompetitionLifecycleService>();
builder.Services.AddScoped<HR.Core.Infrastructure.Services.Recruitment.Competitions.CompetitionWorkflowHandler>();
builder.Services.AddScoped<HR.Core.Infrastructure.Services.Recruitment.Competitions.CompetitionIntakeService>();
builder.Services.AddScoped<HR.Core.Infrastructure.Services.Recruitment.Competitions.ExamAdmissionCardDocumentService>();
builder.Services.AddScoped<HR.Core.Infrastructure.Services.Recruitment.Competitions.ExamSeatingService>();
builder.Services.AddScoped<HR.Core.Infrastructure.Services.Recruitment.Competitions.ExamMarkingService>();
builder.Services.AddScoped<HR.Core.Infrastructure.Services.Recruitment.Competitions.CompetitionResultsService>();
builder.Services.AddScoped<HR.Core.Infrastructure.Services.Recruitment.Competitions.CompetitionObjectionService>();
builder.Services.AddScoped<HR.Core.Infrastructure.Services.Recruitment.Competitions.CompetitionAllocationService>();
builder.Services.AddScoped<HR.Core.Infrastructure.Services.Recruitment.Competitions.CompetitionReserveService>();
builder.Services.AddScoped<HR.Core.Infrastructure.Services.Recruitment.Competitions.CompetitionOfferService>();
builder.Services.AddScoped<HR.Core.Web.Services.RecruitmentAppealWorkflowUiService>();
builder.Services.AddScoped<HR.Core.Infrastructure.Services.Recruitment.RecruitmentInterviewService>();
// HCM-032 (PLAN-32): recruitment reports and KPIs (read-only, org-scoped; Recruitment:Analytics:*).
builder.Services.AddScoped<HR.Core.Infrastructure.Services.Recruitment.Analytics.RecruitmentMetricsService>();
builder.Services.Configure<HR.Core.Infrastructure.Services.Recruitment.RecruitmentOptions>(
    builder.Configuration.GetSection(HR.Core.Infrastructure.Services.Recruitment.RecruitmentOptions.SectionName));
// COM-030 (PLAN-30 F1): candidate email/SMS senders per Notifications:Candidate:Provider (None | FileDrop | Smtp+Sms).
HRManagement.ServiceDefaults.Notifications.CandidateNotificationChannelExtensions.AddCandidateNotificationChannels(
    builder.Services, builder.Configuration);
builder.Services.AddScoped<HR.Core.Infrastructure.Services.Recruitment.RecruitmentAssessmentCriteriaService>();
builder.Services.AddScoped<HR.Core.Infrastructure.Services.Recruitment.RecruitmentScoringService>();
builder.Services.AddScoped<HR.Core.Infrastructure.Services.Recruitment.SelectionCommitteeService>();
builder.Services.AddScoped<HR.Core.Infrastructure.Services.Recruitment.SelectionCommitteeLifecycleService>();
builder.Services.AddScoped<HR.Core.Infrastructure.Services.Recruitment.SelectionCommitteeMinutesService>();
builder.Services.AddScoped<HR.Core.Infrastructure.Services.Recruitment.SelectionCommitteeWorkflowHandler>();
builder.Services.AddScoped<HR.Core.Web.Services.SelectionCommitteeWorkflowUiService>();
builder.Services.AddScoped<HR.Core.Web.Services.WorkflowInboxEligibilityService>();
builder.Services.AddScoped<HR.Core.Web.Services.WorkflowDeepLinkResolver>();
builder.Services.AddScoped<HR.Core.Web.Services.WorkflowInboxQueryService>();
builder.Services.AddScoped<HR.Core.Web.Services.HrCoreWorkInboxService>();
builder.Services.AddScoped<IWorkInboxService, HR.Core.Web.Services.HrCoreWorkInboxService>();
builder.Services.AddPublicCareersRateLimiting(builder.Configuration);
// HCM-030 (PLAN-30 H): /careers/my one-time code (key from Recruitment:Portal:OtpHmacKey, required in Production),
// careers_session cookie and the client address used by the careers-otp limiter.
builder.Services.AddSingleton(sp => new HR.Core.Infrastructure.Services.Recruitment.CandidateOtpKeyRing(
    sp.GetRequiredService<IConfiguration>(),
    sp.GetRequiredService<ILogger<HR.Core.Infrastructure.Services.Recruitment.CandidateOtpKeyRing>>()));
builder.Services.AddHostedService<HR.Core.Infrastructure.Services.Recruitment.CandidateOtpStartupValidator>();
builder.Services.AddScoped<HR.Core.Infrastructure.Services.Recruitment.CandidateOtpService>();
builder.Services.AddSingleton(CareersClientIpResolver.FromConfiguration(builder.Configuration));
builder.Services.AddSingleton<HR.Core.Web.Services.CandidatePortalSession>();
// HCM-030 (PLAN-30 I): /careers/my page and candidate actions (session tenant as the ambient tenant).
builder.Services.AddScoped<HR.Core.Web.Services.CandidatePortalService>();
builder.Services.AddScoped<HR.Core.Infrastructure.Integration.OrgUnitIntegrationService>();
builder.Services.AddScoped<HR.Core.Infrastructure.Services.Workflow.HrCoreMessagingRepair>();
builder.Services.AddExportJobInfrastructure(builder.Configuration);
builder.Services.AddScoped<HR.Core.Infrastructure.ExportJobs.IHRCoreExportJobService, HR.Core.Infrastructure.ExportJobs.HRCoreExportJobService>();
builder.Services.AddScoped<HR.Core.Infrastructure.Onboarding.AgencyOrgStructureProvisioner>();
builder.Services.AddScoped<HR.Core.Infrastructure.Onboarding.AgencyProvisioningService>();
builder.Services.AddScoped<HRManagement.ServiceDefaults.Tenancy.ITenantQuarantineQuery, HR.Core.Infrastructure.Tenancy.HrCoreTenantQuarantineQuery>();
builder.Services.AddScoped<HRManagement.ServiceDefaults.Tenancy.TenantQuarantineGuard>();
builder.Services.AddServiceMassTransit(
    builder.Configuration,
    configureOutbox: x => x.AddPostgresOutbox<HRCoreDbContext>(consumerOutbox: true),
    consumerAssembly: typeof(TrainingCompletedConsumer).Assembly);
builder.Services.AddHrCoreExternalIntegrations(builder.Configuration);
builder.Services.AddModuleAuthentication(builder.Configuration, builder.Environment);
builder.Services.AddHrManagementAuthorizationPolicies();
// PLAN-25 (G-04), PLAN-43: Workflow:AdminBypass (false unless set) and Workflow:StepRole:ExemptEntityTypes; registered before the
// policy engine so its TryAdd default does not apply.
builder.Services.AddSingleton(builder.Configuration.GetSection(HRManagement.ServiceDefaults.Workflow.WorkflowStepRoleOptions.SectionName)
    .Get<HRManagement.ServiceDefaults.Workflow.WorkflowStepRoleOptions>() ?? new HRManagement.ServiceDefaults.Workflow.WorkflowStepRoleOptions());
builder.Services.AddHrPolicyEngine();
builder.Services.AddHrOrgStructure();
builder.Services.AddHrLegislationRegister();
builder.Services.AddHrServiceRegimes();
builder.Services.AddAgencyImport();
builder.Services.AddHrCodeGenerationEngine(builder.Configuration, builder.Environment);
// PLAN-37: HR.Core uses its in-process policy orchestrator and code generator; it registers no HTTP client to itself.
builder.Services.AddOrganizationBranding(builder.Configuration);
builder.Services.AddHrServiceHealthChecks<HRCoreDbContext>(builder.Configuration);
// PLAN-37 (§6): the SYR-003 legal pack: readiness fails without it, one start-up fingerprint line.
builder.Services.AddServiceRegimePackCheck(builder.Configuration, builder.Environment);

var app = builder.Build();
app.UseHrProductionMiddleware(app.Configuration);

HRManagement.ServiceDefaults.Workflow.WorkflowStepRoleOptions.WarnAboutIgnoredKey(app.Configuration, app.Logger);
await app.Services.TryMigrateAsync<HRCoreDbContext>();
var seedProfile = SeedProfileResolver.Resolve(app.Configuration, app.Environment);
// PLAN-38 (D-38-6): the national seed is mandatory (a failure stops a Production start; Seed:AllowMandatoryFailure is the
// emergency switch); demo and acceptance data are optional (warning, except in the Acceptance profile).
var seeds = new SeedRunner("HR.Core", seedProfile, app.Environment, app.Configuration, app.Logger);
using (var scope = app.Services.CreateScope())
{
    TenantIdFlow.Set(HRManagement.SharedKernel.Tenancy.TenantDefaults.DefaultTenantId);
    try
    {
        var coreDb = scope.ServiceProvider.GetRequiredService<HRCoreDbContext>();
        await seeds.RunMandatoryAsync("national-mandatory", () =>
            HR.Core.Infrastructure.Seeding.NationalSeedOrchestrator.ApplyMandatoryAsync(coreDb, scope.ServiceProvider));
        if (seedProfile == SeedProfile.Demo)
        {
            await seeds.RunOptionalAsync("demo", () =>
                HR.Core.Infrastructure.Seeding.DemoSeedOrchestrator.ApplyAsync(coreDb, scope.ServiceProvider));
        }
        if (seedProfile == SeedProfile.Acceptance)
        {
            await seeds.RunOptionalAsync("acceptance", () =>
                HR.Core.Infrastructure.Seeding.AcceptanceSeedOrchestrator.ApplyAsync(coreDb, scope.ServiceProvider));
        }
        // PLAN-47, PLAN-49: reports the published policy rules the validator refuses: the national ones, then every agency's
        // overrides, each tenant in its own session. After the seeds of the profile, so that the agencies they create are read
        // at the first start too, and after the code policies a SelectCodePolicy rule is checked against. A report: the
        // inventory catches its own failures and never stops a start.
        await seeds.RunOptionalAsync("policy-rule-inventory", () =>
            HR.Core.Infrastructure.Services.Policy.PolicyPublishedRuleInventory.LogAsync(coreDb, scope.ServiceProvider));
        // PLAN-43 (G-WF-04): reports what the validator finds in the published definitions; it never stops a start.
        await seeds.RunOptionalAsync("workflow-definition-health", () =>
            HR.Core.Infrastructure.Services.Workflow.WorkflowDefinitionHealthReport.RunAsync(coreDb, app.Logger));
        // Derived data (org-unit paths) and the org-unit publication, not seeds: a failure is a warning as before.
        // PLAN-69 (P-5): every agency's units, each inside its agency and a scope of its own (no organization-maintenance bypass).
        await seeds.RunOptionalAsync("org-unit-paths", async () =>
        {
            var run = await HRManagement.ServiceDefaults.Tenancy.TenantScope.RunForEachAsync(app.Services, "org-unit-maintenance", async (sp, _, c) =>
            {
                await sp.GetRequiredService<HR.Core.Infrastructure.OrgUnitPathService>().RecomputeAllAsync(c);
                await sp.GetRequiredService<HR.Core.Infrastructure.Integration.OrgUnitIntegrationService>().PublishAllTenantsOrgUnitsAsync(c);
                await OutboxScope.EnsureFlushedAsync(sp.GetRequiredService<HRCoreDbContext>());
            }, CancellationToken.None, app.Logger);
            if (run.Failed.Count > 0)
                throw new InvalidOperationException($"org-unit maintenance failed in {run.Failed.Count} agency(ies)");
        });
    }
    finally
    {
        TenantIdFlow.Set(null);
    }
}

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
}

app.UseHrOpenApi();

app.UseStaticFiles();
app.UseRouting();
app.UseHrOutboxFlushGuard();
app.UsePublicCareersRateLimiting();
app.UseHrLocalization();
app.UseHrCorrelationId();
app.UseAuthentication();
app.UseHrTenantId();
app.UseAuthorization();

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Dashboard}/{action=Index}/{id?}");

app.MapHrHealthChecks();
app.MapHub<NotificationHub>("/hubs/notifications");

app.MapHrOpenTelemetryEndpoints();

app.Run();

public partial class HRCoreWebProgram { }
