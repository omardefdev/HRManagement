# PLAN-69 — the bypass inventory and every piece of system work (P-3, 0.3)

Read on `4668ae29` (2026-12-09, P0). Recounted call sites of `IgnoreTenantFilterForSystem` outside the tests: 112 lines; by purpose
(the purpose on the call line or a local constant): `PublicCareersPortal` 37, `SeedInitialization` 31, `BackgroundQueueProcessing` 27
(+ 11 through a local `const purpose` in `CandidateNotificationDispatcher`), `OrganizationMaintenance` 2, `TenantProvisioning` 1,
`NationalSharedRead` 3 (inside `NationalScopeQueryExtensions`). `IgnoreTenantFilter(` (platform admin in an entered agency): no call
site. `IgnoreTenantFilterForPlatformReconciliation(`: one (`TenantQuarantineController.Resolve`). No `IgnoreQueryFilters()` outside
`TenantFilterBypass`. Unused purposes in the enum: `PolicyResolution`, `NationalReferenceLookup`.

Key: **EMPTY** = silently returns nothing under RLS; **TODAY-EMPTY** = already returns nothing today (EF filter with no agency is
`Guid.Empty`); **READY** = loops over agencies with `TenantIdFlow` and a new scope; **LOUD** = refused, errors logged.
Each line ends with the phase that closes it (filled as the work goes).

## A. Hosted services that touch the database

| # | Job (file) | Service | Leader lock | Tables | Agency today | Under RLS | Closed by |
|---|---|---|---|---|---|---|---|
| 1 | `FileReferenceOutboxDispatcherJob<T>` (ServiceDefaults/FileReferenceOutboxDispatcher.cs) | HR.Core | 4_001_006, same context | `FileReferenceOutbox` R/W; HTTP to File.Storage with `X-Tenant-ID` = row's | bypass, no flow | EMPTY (+ PLAN-68's delivery defect) | P2/P4 |
| 2 | `InboxRetentionHostedService` (MassTransitExtensions.cs) | the 14 services | 4_001_005 | `ExecuteDelete` on `IntegrationMessageReceipts` | nothing | TODAY-EMPTY + EMPTY | P2 |
| 3 | `OutboxMetricsHostedService` (OutboxMetrics.cs) | 15 hosts (OTel on) | none | count/min of `FileReferenceOutbox` | nothing | TODAY-EMPTY + EMPTY (gauge 0) | P2 |
| 4 | `WorkflowApprovalSweepJob<TStore>` | IDCard, Compliance, HR.Contracts | 4_001_011/012/014 | `AuditLogs` (global) for the agencies; `CardRequests`/`DisciplinaryActions`/`SeparationRecords` | `TenantIdFlow.Set` per agency, new scope | READY | P2 (moved onto `TenantScope`) |
| 5 | `LeaveScheduleReconcilerJob` | HR.Core | 8675311 | `DailyAttendanceRecords`, `Employees`, `EmploymentStatusHistories` | nothing | TODAY-EMPTY + EMPTY | P2 |
| 6 | `RecruitmentIntakeCloseJob` → `RecruitmentIntakeCloser`, `CompetitionLifecycleService.StageIntakeCloseAsync/CloseChannelsAsync` | HR.Core | 8675312 | `RecruitmentRequisitions`, `PublicJobPostings`, `InternalVacancies`, `RecruitmentCompetitions`, `CompetitionLines` | bypass | EMPTY | P2 |
| 7 | `RecruitmentOfferExpiryJob` → `RecruitmentOfferExpirer` | HR.Core | 8675313 | `OfferLetters`, `RecruitmentApplications` (+ auto-draft) | bypass; flow set only for the auto-draft | EMPTY | P2 |
| 8 | `RecruitmentReserveExpiryJob` → `CompetitionReserveService.ExpireAsync`, `ReserveListService.ExpireReserveAsync` | HR.Core | 8675314 | `CompetitionReserveEntries`, `RecruitmentApplications` | bypass | EMPTY | P2 |
| 9 | `CandidateNotificationJob` → `CandidateNotificationDispatcher` (17 sites) | HR.Core | 8675315 | `RecruitmentApplicationEvents`, `OfferLetters`, `RecruitmentApplications`, `CitizenApplications`, `RecruitmentInterviewSlots`, `RecruitmentAppeals`, `CandidateNotifications`, `AuditLogs` | bypass, explicit TenantId on inserts | EMPTY | P2 |
| 10 | `CandidateRetentionJob` → `CandidateRetentionService` (agencies from DISTINCT TenantId over bypassed tables) | HR.Core | 8675316 | 11 candidate sets, `CandidateRetentionRuns`, `AuditLogs`, `FileReferenceOutbox` | bypass + explicit predicate | EMPTY | P2 |
| 11 | `WorkflowOutcomeReconciliationJob` | HR.Core | 8675344 | `Tenants`, then per agency the approval tables | flow per agency, new scope | READY | P2 (moved onto `TenantScope`) |
| 12 | `FileGarbageCollectorJob` → `FilePlatformService.CollectGarbageAsync/ProcessPurgeQueueAsync` (`Scoped(allTenants)`) | File.Storage | 4_001_002 | `Files`, `FileReferences`, `FilePurgeWorkItems` | bypass only with `AllTenants=true` | TODAY-EMPTY/EMPTY | P2 |
| 13 | `FileScanProcessorJob` → `FilePlatformService.ProcessScanQueueAsync` | File.Storage | 4_001_001 | `FileScanWorkItems`, `Files`, `FileScanResults` | bypass | EMPTY (uploads never scanned) | P2 |
| 14 | `PayProfileChangeActivationJob` | Payroll | 4_001_013 | `AuditLogs` for agencies; `PayProfileChangeRequests`, `EmployeePayProfiles`, `PayGrades` | flow per agency, new scope | READY | P2 (moved onto `TenantScope`) |
| 15 | `AssetApprovalStartRetryJob` | Admin.Logistics | 4_001_010 | `AuditLogs`; `AssetAssignments`, `AssetLossReports`, `Assets` | flow per agency | READY | P2 (moved onto `TenantScope`) |
| 16 | `IdentityLeaverReconciliationJob` | Auth.Directory | 4_001_015 | `AuditLogs`; `AuthUsers`, `AuthAuditLogs` | flow per agency, new scope | READY | P2 (moved onto `TenantScope`) |
| 17 | `HireCommencementWatchJob` → `HireCommencementWatcher` | HR.Contracts | 4_001_009 | `ServiceTransactions`, `CommencementRecords`; publishes `IProcessInterventionRequested` without the header | bypass | EMPTY | P2 |
| 18 | `GatewayAuditQueue` | Gateway | xact lock 4_001_008 | `gateway_audit_entries` (TenantId nullable), `gateway_audit_chain_state` | nothing; no tenant interceptor | LOUD (WITH CHECK → DLQ on hrm-leastpriv) | P2 |
| 19 | `SiemDetectorService` | Gateway | 4_001_007 | count of `security_audit_events` | nothing | EMPTY | P2 |
| 20 | `AuditWormExporter` | Gateway | 4_001_004 | `gateway_audit_entries` | nothing | EMPTY | P2 |
| 21 | `GatewayAuditRetentionService` | Gateway | 4_001_003 | `audit_legal_holds` (no TenantId), insert `security_audit_events`, DELETE `gateway_audit_entries` | nothing | EMPTY | P2 |
| 22 | `GatewayUserNameWriter` | Gateway | none | `gateway_user_names` (`AgencyId`, not a tenant table) | n/a | not affected | — |

No database, or global data only: `HrStartupChecksHostedService` (only HR.Core's `EmployeePiiKeyRingCanary` reads the database:
raw Npgsql, already lists `Tenants` and sets a transaction-local agency per tenant — RLS-ready), `FileStorageInitializer`,
`ConsumerRegistrationHostedService`, `ModulePolicyOverrideValidator`, `ServiceRegimePackStartupLog`, `ProductionConfigurationGuard`,
`ServiceIdentityStartupCheck`, `ServiceEndpointWarningLogger`, the `*StartupValidator` configuration guards (37), MassTransit's own
outbox delivery and inbox clean-up (`InboxState`/`OutboxState`/`OutboxMessage`, excluded by name).

Start-up work that is not a hosted service:
- HR.Core start-up (Program.cs, `TenantIdFlow` = national): `OrgUnitPathService.RecomputeAllAsync` and
  `OrgUnitIntegrationService.PublishAllTenantsOrgUnitsAsync` (`OrganizationMaintenance`) see only the national agency's units under
  RLS — EMPTY for every other agency → P2.
- RLS-ready: `PolicyPublishedRuleInventory` (`Tenants` + a scope per agency), `CodeCounterReseeder`, HR.Contracts'
  `SeparationStatusReconciler` (`AuditLogs` + national, a scope per agency).

## B. The bypass calls of the system purposes

| Site | Purpose | Tables | Called by | Target | Closed by |
|---|---|---|---|---|---|
| `AgencyProvisioningService.ApplyManifestAsync` :64 | TenantProvisioning | `SeedPackApplications` (TenantId == new agency) | `OnboardingController.Apply` (platform admin) | inside the new agency | P2 |
| `OrgUnitPathService.RecomputeAllAsync` :17 | OrganizationMaintenance | `OrgUnits` R/W | start-up; `AgencyOrgStructureProvisioner` | loop over agencies | P2 |
| `OrgUnitIntegrationService.PublishAllTenantsOrgUnitsAsync` :59 | OrganizationMaintenance | `OrgUnits`; publishes `IOrgUnitChanged` per unit | start-up | loop over agencies | P2 |
| `FileReferenceOutboxDispatcherJob.ProcessBatchAsync` :117 | BackgroundQueueProcessing | `FileReferenceOutbox` | its job | loop | P2 |
| `FilePlatformService.ProcessScanQueueAsync` :612, :623 | BackgroundQueueProcessing | `FileScanWorkItems`, `Files` | scan job; `POST api/files/admin/process-scan` | loop | P2 |
| `FilePlatformService.Scoped(allTenants)` :887 | BackgroundQueueProcessing (allTenants only) | `Files`, `FileReferences`, `FilePurgeWorkItems` | GC job | loop | P2 |
| `RecruitmentOfferExpirer.ExpireDueAsync` :23 | BackgroundQueueProcessing | `OfferLetters` | offer-expiry job | loop | P2 |
| `ReserveListService.ExpireReserveAsync` :125 | BackgroundQueueProcessing | `RecruitmentApplications` | reserve-expiry job | loop | P2 |
| `CandidateNotificationDispatcher` :94, :97, :161, :219, :243–262 (6), :391, :400, :461–470 (3) | BackgroundQueueProcessing | the candidate notification tables | notification job | loop | P2 |
| `RecruitmentIntakeCloser` :23, :35, :39, :62 | BackgroundQueueProcessing | requisitions, postings, vacancies, competitions | intake-close job | loop | P2 |
| `CandidateRetentionService` :103, :612, :619, :622 | BackgroundQueueProcessing | runs; 11 candidate sets; DISTINCT TenantId | retention job | loop over the registry | P2 |
| `CompetitionReserveService.ExpireAsync` :165, :177, :179 | BackgroundQueueProcessing | reserve entries, applications | reserve-expiry job | loop | P2 |
| `CompetitionLifecycleService` :453, :455, :547, :554 | BackgroundQueueProcessing | lines, requisitions, postings, vacancies | intake-close job; `CompetitionsController.CloseIntake/Cancel` (inside the caller's agency) | loop / the request's agency | P2 |
| `HireCommencementWatcher.FlagOverdueAsync` :53, :67 | BackgroundQueueProcessing | `ServiceTransactions`, `CommencementRecords` | commencement-watch job | loop | P2 |
| `NationalScopeQueryExtensions` :27, :42, :50 | NationalSharedRead | the national shared tables | 63 HR.Core call sites | national extension (kept) | — |
| `TenantQuarantineController.Resolve` :95 (`IgnoreTenantFilterForPlatformReconciliation`) | platform | `Employees` (moves an orphan to the assigned agency) | `POST api/tenant-quarantine/{id}/resolve` | inside the quarantine's agency, then the assigned one | P2 |

The seeding (`SeedInitialization`, 31) and portal (`PublicCareersPortal`, 37) sites are listed in §C and §D.

## E. How a service learns which agencies exist (today)

- HR.Core: `Tenants` (`SharedKernel.Tenancy.Tenant`: Id, Code, NameAr, NameEn, IsActive, CreatedAt), global, excluded from RLS by
  name. Writers: `HRCoreDataSeeder` (national), `AcceptanceDataSeeder`, `AgencyProvisioningService`.
- No other service has a table of agencies. Six jobs and `SeparationStatusReconciler` take the agencies from DISTINCT `TenantId` of
  `AuditLogs` (global, excluded from RLS, written by `AuditSaveChangesInterceptor` for every save) — this works under RLS but only
  knows an agency once something was saved in it there.
- The gateway: `gateway_user_names.AgencyId` (not a tenant table) holds the agencies of signed-in users.
- `IAgencyOnboarded` (TenantId, AgencyId, PackId, …) is published once (`AgencyProvisioningService.ApplyAgencyAsync`, body only,
  no header) and consumed by no service.
- The national tenant: `NationalTenant.Id` = `TenantDefaults.DefaultTenantId` = `00000000-0000-4000-8000-000000000001` (`PLATFORM`);
  the demo's only agency (D-OPS-3 = D-TEN-1).

## C. Seeding (`SeedInitialization`, 31 sites) — closed by P3

`AcceptanceAuthSeeder` 3 (Auth.Directory), `AcceptanceFileStorageSeeder` 1 (File.Storage), and in HR.Core: `AcceptanceDataSeeder` 5,
`AcceptancePlanningPatch` 7, `AcceptanceCandidateExperiencePatch` 2, `AcceptanceTemporalPatch` 2, `AcceptanceCompetitionPatch` 1,
`AcceptanceRecruitmentReportsPatch` 1, `AcceptanceRecruitmentStatesPatch` 1, `HRCoreDataSeeder` 5, `BenefitPlanSeeder` 1,
`CodePolicyUpgrades` 1, `NationalSeedOrchestrator` 1. Seeders that use no bypass but write explicit `TenantId`s (every service's
`Acceptance*Seeder` and `Demo*Seeder`) are in P3's list too. Seed bookkeeping: `AcceptanceSeedReceiptStore` opens its connection
itself (no interceptor) on `SeedPackReceipts` (a table with `TenantId`, created at run time by `CREATE TABLE IF NOT EXISTS`).

## D. The public careers portal (`PublicCareersPortal`, 37 sites) — closed by P4

`CandidatePortalService` 12, `CompetitionIntakeService` 6, `CandidateOtpService` 4, `CompetitionResultsService` 4,
`UnifiedIntakeService` 3, `ExamAdmissionCardDocumentService` 2, `PublicCareersController` 2, `RecruitmentApplicationIntakeService` 2,
`CandidatePortalSession` 1, `CandidatePublicStatusService` 1. The public pages also read `RecruitmentRequisitions`,
`FundedPositions` and `OrgUnits` through the posting (Include), and `CodeGeneratorService` writes the citizen reference number under
the national tenant from an anonymous request (WITH CHECK would refuse it).

## F. Consumers and sagas (A of the consumers inventory)

- Every consumer and saga runs through `TenantIdConsumeFilter` (bus level) and, on the consumer-outbox endpoints (13 services),
  `InboxReceiptConsumeFilter`, which already throws when there is no agency (→ `_error`, but with no named reason or counter).
- Agency-bound: every consumer but two. National/platform: `PolicyPublishedCacheInvalidationConsumer` (per-instance, clears a cache,
  no table, no receipt) and `ReferenceDataChangedConsumer` (log only; no publisher). `IAgencyOnboarded` has no consumer.
- Sagas (4: separation, hire case, transfer, secondment): state tables carry `TenantId` (not `BaseEntity`), locked by MassTransit's EF
  repository through EF (the interceptor applies). Their timeouts go out by `Schedule` (a send): the publish filter is the only one that
  sets `X-Tenant-ID`, so a timeout arrives without the header and the receipt filter refuses it → P4 (a send filter).
- Receipts: `IntegrationMessageReceipts` (`TenantId`, unique on tenant+message+consumer) in every service database.
  `DbContextIntegrationMessageInbox` (empty agency + swallowed `DbUpdateException`) is registered nowhere (dead code); the same
  pattern lives in `IntegrationMessageInboxExtensions.TryRecordAsync/ShouldSkipAsync` used by Payroll's consumers, and
  `InboxConsumeFilter` swallows a unique violation by rolling back the business work → P4.
- Raw SQL in consumers: Payroll's `AttendanceSummaryHandoff.LockReceiptAsync` inserts with `message.TenantId ?? EffectiveTenantId`
  (WITH CHECK refuses a mismatch) → P4.

## G. Database access outside EF's interceptor (B of the consumers inventory)

| Site | Access | Table | Agency today | Closed by |
|---|---|---|---|---|
| `CodeGeneratorService.RecordDerivedIssuanceOnceAsync`, `IncrementPostgresSequenceAsync` | EF-opened connection + raw command | `CodeIssuances`, `CodeSequenceCounters` | session = request's; row = request's or national (citizen reference from an anonymous request) | P1 (helper) / P4 (citizen reference) |
| `CodeCounterReseeder.UpsertGreatestAsync` | same | `CodeSequenceCounters` | per tenant in a new scope | RLS-ready; P1 (helper) |
| `EmployeePiiKeyRingCanary` | own `NpgsqlConnection` | `Employees`, `Tenants` | first sample without an agency (sees nothing); then a transaction-local agency per tenant | P1 (helper) |
| `AdvisoryLeaderElection` | EF connection held open for the job | none (advisory lock) | the job's work on the same context kept the open-time agency | P1 (per-command agency) |
| `AcceptanceSeedReceiptStore.ReadAsync/ExecuteAsync` | `connection.OpenAsync` directly | `SeedPackReceipts` | none when it opens the connection | P3 |
| `DatabaseMigrationExtensions` | own connection / catalog queries / DDL | none (DDL, catalog) | n/a (migration data changes run as the owner under FORCE: PLAN-43's rule) | — |
| `AttendanceSummaryHandoff`, `PayrollRepository.JobIsRunningAsync`, `CompetitionAllocationService`, `CompetitionReserveService`, `SeparationHrCoreEffectsService.LockEmployeeAsync`, `SeparationClearanceChecklist.LockAsync` | `ExecuteSql*` on the EF connection | tenant tables (row locks) | request/consumer agency | P1 (now applied per command) |
| `CandidateRetentionService.LockPairRowsAsync/AnonymizeLegacyCitizenAsync` | `ExecuteSqlInterpolated` | `RecruitmentApplications`, `CitizenApplications` | none (job, leader connection) | P2 |
| `GatewayAuditQueue` (`pg_advisory_xact_lock` + EF insert), `GatewayAuditRetentionService` (raw DELETE) | EF, no interceptor | `gateway_audit_entries` | never | P2 |
| advisory locks (`SeparationClearanceStatusConsumer`, `PayrollRepository.LockSeparationAsync`, `AttendanceMonthLock`, `PolicySeedChangeSetApplier`, `CodePolicyUpgrades`) | `ExecuteSql*` | none | — | not tenant tables |
