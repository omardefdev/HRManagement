# PLAN-78 progress

Started (UTC): 2026-12-23T07:03:09Z
Resumed (UTC): 2026-12-23T11:22Z — the notebook powered off on an empty battery at about 11:16 (unplugged since about 10:55) and rebooted on mains power.

## Phases
- P0: done (preconditions, branch, prompt committed, readings below)
- P1: done (37d2e8a2 consent, d899a041 override)
- P2: done (a45bd7b5 director + committee, 8edbc519 decision)
- P3: done (bc4e9c60 HR.Core + HR.Movements, 1466c61f Payroll, dc2d49f9 revision)
- P4: done (4ea387cf, 9af5dca5; stack PASS 14/14)
- P5: in progress

## Preconditions (P0)
- No other session running (three idle peer sessions only). Main folder. origin/main = 5a66c0be (PR #84's merge).
- Tree clean. ssh hrm-vps → hrm; the ED25519 host fingerprint matches the prompt's. gh: owner account omardefdev has repo+workflow (active account is omar2def: push with the owner's token per command).
- Machine at start: on battery (96 %), 11 GB free on / (build cache prune needed before image builds), load 2.4, 10 GB RAM available.
- The plan file docs/acceptance-plans/PLAN-78-*.md is absent (and no wave-2A package in the tree): this prompt is the specification (P-1).
- main's last runs: the scheduled run of 2026-12-22 08:38 was red (CI: the known-vulnerabilities scan, the YamlDotNet advisory PLAN-76 fixed the same day; every other stage followed from the build). PR #84's run and main's push runs since are green: nothing to fix first.

## Readings (P-3)
- HR.Health has no application project; controllers work on HealthDbContext (bus outbox, consumerOutbox). Default route = MedicalRecommendations/Index (clinical).
- Consent: four fields of MedicalRecord; HealthPrivacyRules.HasActiveConsent(record, DateTime?) uses DateTime.UtcNow. RecordConsent has no form. Edit copies the four fields and EmployeeId from the post (mass assignment). Details' «حذف» posts to Delete (absent; Cancel exists).
- Override: bool emergencyOverride on MedicalRecommendations/Create and MedicalCommitteeReports/Create, one audit line. Recommendation Edit changes EmployeeId and type.
- Committee: MedicalCommitteeReportsController (HealthExtendedControllers.cs) — GET actions under the module policy only, POST under HrHealthWrite (non-clinical hr-health holds it). Create writes HealthRetirementRecord / HealthStatusEntry (MedicalDecisionWorkflow) and publishes IMedicalDecisionIssued for Retirement and LimitedDuties with Notes = Findings. Edit changes everything.
- Policies: ModuleHrHealth = admin|hr-health|hr-health-clinical (assertion). HrHealthClinical = RolesPolicy(admin, clinical); AdminExcludedPolicies [HrHealth.Clinical] in HR.Health appsettings.Production/Staging and docker-compose.acceptance-prodlike.yml (Iam051 tests read all three). Model of a role: commit a9628f27 (realm manifest role + demo users, HrManagementRoles + All, AcceptanceRoleCatalog, AcceptancePersonaCatalog count, personas.json).
- File attach: Compliance DisciplinaryInquiriesController.Close — IFileReferenceClient.RegisterReferenceAsync(fileId, BuildHolderKey(HrFileServices.X, entity, id, field)) before the save; refusal → message, nothing saved. AddHrFileReferenceClient needs Integration__FileStorageBaseUrl. Wiring model: hr-training (url, scope file-storage.references, registration AddHrFileReferenceClient, call file-storage.references) → service-wiring.json, docker-compose.services.yml, deploy/k8s/base/<svc>/wiring-patch.yaml, docs/SERVICE_WIRING_MATRIX.md (rendered); the realm's client scopes are rendered from the manifest at deploy.
- Consumers of IMedicalDecisionIssued: HR.Core (history + «مهام محدودة» EmploymentRecord + Active for RETURN_TO_WORK; DecisionNote copies Notes into the history row), HR.Contracts (Draft for MEDICAL_RETIREMENT, reason = Notes), Records.Archive. Of IMedicalRecommendationIssued: HR.Core (history + limited-duties record), Payroll (approved System adjustment of MedicalCompensationDefaultAmount), Compliance, Records.Archive.
- Revision model: HR.Contracts DisciplinaryDismissalAppealConsumer (Draft → CancelSeparationCommand; else ProcessIntervention once, PostCompletionIssue when Completed).
- Payroll: a regular run takes adjustments with PayrollRunId null (or its own), TargetSourceRunId null, Approved (PayrollPartitionInputLoader); a cancelled run sets PayrollRunId back to null (PayrollRepository). ManualInputApproval.RejectForCancelledSeparation is the one setter outside a person's decision; Pay054 guard: only ManualInputCommands.cs assigns ApprovalStatus/Origin (new rows default Approved/System).
- MedicalCompensationDefaultAmount: PayrollConfiguration, hash service (two places), versioning copy, field source, pack validator, view model, Edit view. Stays; the form gets the «unused» note.
- HR.Movements DistributionPlansController.Approve: HrMovementsApprove, status set, no gate.
- RLS migration models: ER076_SanctionCatalog (TenantRlsMigrationHelper.EnableRls), IDA077_CardUniqueness.DataStep (lift FORCE inside DO, restore) and its Postgres test (migrate to previous, plant, owner role non-superuser, migrate, second run).
- AC-SEP-61f: a-clinician records consent by posting RecordConsent; a-health posts MedicalCommitteeReports/Create Retirement → Draft; single recommendations + committee LimitedDuties → no record.
- Outbox: OutboxPublishArchitectureTests' controller list (MedicalCommitteeReportsController.cs, HealthExtendedControllers.cs are in it); staging goes in an HR.Health service.
- Fixture model: AC-IDA-77-report-aged.sql + scripts/acceptance-ida077-age-report.ps1 + index.json (sha256) + README + AcV1T68 list.

## Decisions (with reasons)
- HrHealthCommitteeAccess = RolesPolicy(admin, hr-health-clinical, hr-health-director) and listed in HR.Health's AdminExcludedPolicies (Production, Staging, prodlike compose): the administrator's exclusion from the clinical policy holds for it (P-6).
- HrHealthDirector = RolesPolicy(hr-health-director) alone (as ComplianceAppealDecide).

- The file store's reference policy (ServicePolicies.FileStorageReferences) admits its matrix callers by client id: svc-hr-health joins that list as part of adding the one call (hr-training's call was added the same way). No other policy of the file store changes. Recorded for the report.
- EmergencyOverride folded into TBH078_Consents and the reports' columns/attendance into TBH078_Committee (both local, unpushed), so HR.Health has the two migrations the plan names.
- HrHealth.CommitteeAccess is listed in AdminExcludedPolicies of Production, Staging and the prodlike compose (hr-admin out of the committee pages outside demo mode).
- The module root (default route Home/Index) redirects a clinician to MedicalRecommendations (as before) and others to the dashboard; Views/Home/Index.cshtml removed.
- A report is proposed from the medical record's page (MedicalCommitteeReports/Create?recordId=…), so the employee is shown by name; the committee is chosen among those the clinician sits on that can sit today.
- Members' quorum counts only sitting members' attendance; attendance is written once (guard), a report is never deleted (guard).

- TerminalStatusSourceTests (PLAN-61) asserted MedicalDecisionIssuedConsumer calls the status change with «Medical»; P-8 removes the call, so it asserts the call is absent (as for the recommendation). Recorded as an adapted older test.
- HR.Core's medical consumers no longer log the employee id beside a medical event (CodeQL cs/exposure-of-sensitive-information).

- Disk: the 24-hour prune reclaimed nothing (PLAN-77's cache is ~16 h old); the old migrator image (this repo's, replaced by this build) was removed and its three build-cache records (this repo's EF-bundle steps) pruned by id: 11 → 17 GB free. Other projects' images and volumes untouched.
- Images reused from the last build are held by plan78-hold-* containers (label com.docker.compose.project=plan78-hold).
- Stillness: 09:05–09:20 UTC load 70–94 from the image build plus my own leftover MSBuild/VBCSCompiler nodes (stopped by build-server shutdown).

- Reference check (subagent): one will-fail — a compensation amount «254321.50» did not bind under HR.Health's ar-SY culture (stock decimal binder) → [ModelBinder(HrInvariantDecimalModelBinder)] on CompensationAmount (a real user's number input would fail too); two weak checks tightened.
- Independent review (subagent): must-fix — a draft could be edited after members voted (their votes would count for the new recommendation) → CheckEdit refuses once anyone attended, with a test; should-fix — clinical/free text [AuditRedact]; HR.Contracts log line without the employee id; two test-rewritten testdata reports of a45bd7b5 restored; nits — old retirement file withdrawn on revising a pre-governance report, Cancel needs its reason, no withdrawal on a cancelled record, director cannot confirm himself or on a closed committee; QUERY_EXPORT_INVENTORY regenerated. Left for the report: a revision of an old report (made under the old override path) can carry an effect without a consent — as P-10 is written.
- `pwsh -File` passes a comma list as one string: the first image batch matched no service and built the migrator only; the services were re-queued with -Command.

- Images done 10:53 UTC: hr-health, hr-core, hr-contracts, hr-movements, payroll, the gateway, file-storage (build-images-2.log) and the migrator (4,563 s). Disk kept at 11-12 GB by pruning this plan's own unused build-cache records by id.
- **Stand-still from 11:02 UTC: on battery at 17 %** (unplugged since about 10:55): no stack below 30 %; waiting for the power. Asked the owner to plug in.

- First stack (11:22-11:55 UTC, 1925 s): up and healthy, but verification failed SEED-03 (two seed fingerprints) and IDENTITY-01 (Auth.Directory lacks the three new personas): the persona file is embedded in every service, so the eight reused images (built before the personas) were stale. All eight rebuilt (build-images-3.log); then the stack again.

- Images rebuilt 11:57-12:27 UTC (a one-hour-style DNS drop at 12:21 failed records-archive-web once; retried when DNS answered). Second stack started 12:51 at a load of about 5.7: the owner's dev hrm-keycloak restart loop (320 % CPU each minute, never touched) keeps the load above 4; well under the RabbitMQ flap level (10).

- Second stack (12:51 UTC): up, but the Keycloak identity sync stalled about two hours (one admin-CLI JVM per call under a load of 10-60) until its session expired (8532 s). The stack stayed up: the sync rerun on it took 618 s; then the verification failed only DATA-AUTH (75 → 78) and DATA-DIRECTORY (66 → 69), the persona counts of scripts/acceptance-verify.ps1 (P-13 names them; missed): fixed, verification Pass. Classes run with -SkipStackUp from 15:31 UTC.

- **Stack result (15:31-15:38 UTC): acceptance-job PASS — prodLike-main 14/14 (AC-TBH-78a-f, AC-SEP-61a-h) in 421 s.** Evidence local only (artifacts/acceptance/stages/prodLike-main). Stack taken down (acceptance-reset: down -v).
- P4 done. Next: P5.

## Open issues
- none

## Next step
- P5 on release/plan-78 (037b7428 merge, ae7f85db report): Release build PASS (15:37 UTC). Unit suite whole was running at 15:42 on battery (14 % at 15:53). Then: the architecture project; RUN_TESTCONTAINERS integration subset (Tbh078, Sep060, Sep061, Fun004, Pay054, Ops069); prepush gitleaks/actionlint/forbidden/nonprod; the three CI steps (locked restore, vulnerability scan, MassTransit InMemory); push; PR; demo during CI; merge.

## Decisions (with reasons)
- HrHealthCommitteeAccess = RolesPolicy(admin, hr-health-clinical, hr-health-director) and listed in HR.Health's AdminExcludedPolicies (Production, Staging, prodlike compose): the administrator's exclusion from the clinical policy holds for it (P-6).
- HrHealthDirector = RolesPolicy(hr-health-director) alone (as ComplianceAppealDecide).

- The file store's reference policy (ServicePolicies.FileStorageReferences) admits its matrix callers by client id: svc-hr-health joins that list as part of adding the one call (hr-training's call was added the same way). No other policy of the file store changes. Recorded for the report.
- EmergencyOverride folded into TBH078_Consents and the reports' columns/attendance into TBH078_Committee (both local, unpushed), so HR.Health has the two migrations the plan names.
- HrHealth.CommitteeAccess is listed in AdminExcludedPolicies of Production, Staging and the prodlike compose (hr-admin out of the committee pages outside demo mode).
- The module root (default route Home/Index) redirects a clinician to MedicalRecommendations (as before) and others to the dashboard; Views/Home/Index.cshtml removed.
- A report is proposed from the medical record's page (MedicalCommitteeReports/Create?recordId=…), so the employee is shown by name; the committee is chosen among those the clinician sits on that can sit today.
- Members' quorum counts only sitting members' attendance; attendance is written once (guard), a report is never deleted (guard).

- TerminalStatusSourceTests (PLAN-61) asserted MedicalDecisionIssuedConsumer calls the status change with «Medical»; P-8 removes the call, so it asserts the call is absent (as for the recommendation). Recorded as an adapted older test.
- HR.Core's medical consumers no longer log the employee id beside a medical event (CodeQL cs/exposure-of-sensitive-information).

- Disk: the 24-hour prune reclaimed nothing (PLAN-77's cache is ~16 h old); the old migrator image (this repo's, replaced by this build) was removed and its three build-cache records (this repo's EF-bundle steps) pruned by id: 11 → 17 GB free. Other projects' images and volumes untouched.
- Images reused from the last build are held by plan78-hold-* containers (label com.docker.compose.project=plan78-hold).
- Stillness: 09:05–09:20 UTC load 70–94 from the image build plus my own leftover MSBuild/VBCSCompiler nodes (stopped by build-server shutdown).

- Reference check (subagent): one will-fail — a compensation amount «254321.50» did not bind under HR.Health's ar-SY culture (stock decimal binder) → [ModelBinder(HrInvariantDecimalModelBinder)] on CompensationAmount (a real user's number input would fail too); two weak checks tightened.
- Independent review (subagent): must-fix — a draft could be edited after members voted (their votes would count for the new recommendation) → CheckEdit refuses once anyone attended, with a test; should-fix — clinical/free text [AuditRedact]; HR.Contracts log line without the employee id; two test-rewritten testdata reports of a45bd7b5 restored; nits — old retirement file withdrawn on revising a pre-governance report, Cancel needs its reason, no withdrawal on a cancelled record, director cannot confirm himself or on a closed committee; QUERY_EXPORT_INVENTORY regenerated. Left for the report: a revision of an old report (made under the old override path) can carry an effect without a consent — as P-10 is written.
- `pwsh -File` passes a comma list as one string: the first image batch matched no service and built the migrator only; the services were re-queued with -Command.

- Images done 10:53 UTC: hr-health, hr-core, hr-contracts, hr-movements, payroll, the gateway, file-storage (build-images-2.log) and the migrator (4,563 s). Disk kept at 11-12 GB by pruning this plan's own unused build-cache records by id.
- **Stand-still from 11:02 UTC: on battery at 17 %** (unplugged since about 10:55): no stack below 30 %; waiting for the power. Asked the owner to plug in.

- First stack (11:22-11:55 UTC, 1925 s): up and healthy, but verification failed SEED-03 (two seed fingerprints) and IDENTITY-01 (Auth.Directory lacks the three new personas): the persona file is embedded in every service, so the eight reused images (built before the personas) were stale. All eight rebuilt (build-images-3.log); then the stack again.

- Images rebuilt 11:57-12:27 UTC (a one-hour-style DNS drop at 12:21 failed records-archive-web once; retried when DNS answered). Second stack started 12:51 at a load of about 5.7: the owner's dev hrm-keycloak restart loop (320 % CPU each minute, never touched) keeps the load above 4; well under the RabbitMQ flap level (10).

- Second stack (12:51 UTC): up, but the Keycloak identity sync stalled about two hours (one admin-CLI JVM per call under a load of 10-60) until its session expired (8532 s). The stack stayed up: the sync rerun on it took 618 s; then the verification failed only DATA-AUTH (75 → 78) and DATA-DIRECTORY (66 → 69), the persona counts of scripts/acceptance-verify.ps1 (P-13 names them; missed): fixed, verification Pass. Classes run with -SkipStackUp from 15:31 UTC.

- **Stack result (15:31-15:38 UTC): acceptance-job PASS — prodLike-main 14/14 (AC-TBH-78a-f, AC-SEP-61a-h) in 421 s.** Evidence local only (artifacts/acceptance/stages/prodLike-main). Stack taken down (acceptance-reset: down -v).
- P4 done. Next: P5.

## Open issues
- none

## Next step
- P4: committed 4ea387cf (class, helper, fixture, lists) and 9af5dca5 (review fixes). Images: migrator building (build-images-1.log); then the seven services (build-images-2.log, queued by after-first-build.sh). Then the stack: `RUN_ACCEPTANCE=true ACCEPTANCE_REQUIRE_ALL=true pwsh -NoProfile -File scripts/ci/acceptance-job.ps1 -Profile ProdLike -Classes "AcTbh78MedicalDecisionTests,AcSep61LegalTypesSingleEntryTests" -NoBuild` (load < 4), down -v, restore evidence. Then P5.

## Decisions (with reasons)
- HrHealthCommitteeAccess = RolesPolicy(admin, hr-health-clinical, hr-health-director) and listed in HR.Health's AdminExcludedPolicies (Production, Staging, prodlike compose): the administrator's exclusion from the clinical policy holds for it (P-6).
- HrHealthDirector = RolesPolicy(hr-health-director) alone (as ComplianceAppealDecide).

- The file store's reference policy (ServicePolicies.FileStorageReferences) admits its matrix callers by client id: svc-hr-health joins that list as part of adding the one call (hr-training's call was added the same way). No other policy of the file store changes. Recorded for the report.
- EmergencyOverride folded into TBH078_Consents and the reports' columns/attendance into TBH078_Committee (both local, unpushed), so HR.Health has the two migrations the plan names.
- HrHealth.CommitteeAccess is listed in AdminExcludedPolicies of Production, Staging and the prodlike compose (hr-admin out of the committee pages outside demo mode).
- The module root (default route Home/Index) redirects a clinician to MedicalRecommendations (as before) and others to the dashboard; Views/Home/Index.cshtml removed.
- A report is proposed from the medical record's page (MedicalCommitteeReports/Create?recordId=…), so the employee is shown by name; the committee is chosen among those the clinician sits on that can sit today.
- Members' quorum counts only sitting members' attendance; attendance is written once (guard), a report is never deleted (guard).

- TerminalStatusSourceTests (PLAN-61) asserted MedicalDecisionIssuedConsumer calls the status change with «Medical»; P-8 removes the call, so it asserts the call is absent (as for the recommendation). Recorded as an adapted older test.
- HR.Core's medical consumers no longer log the employee id beside a medical event (CodeQL cs/exposure-of-sensitive-information).

- Disk: the 24-hour prune reclaimed nothing (PLAN-77's cache is ~16 h old); the old migrator image (this repo's, replaced by this build) was removed and its three build-cache records (this repo's EF-bundle steps) pruned by id: 11 → 17 GB free. Other projects' images and volumes untouched.
- Images reused from the last build are held by plan78-hold-* containers (label com.docker.compose.project=plan78-hold).
- Stillness: 09:05–09:20 UTC load 70–94 from the image build plus my own leftover MSBuild/VBCSCompiler nodes (stopped by build-server shutdown).

- Reference check (subagent): one will-fail — a compensation amount «254321.50» did not bind under HR.Health's ar-SY culture (stock decimal binder) → [ModelBinder(HrInvariantDecimalModelBinder)] on CompensationAmount (a real user's number input would fail too); two weak checks tightened.
- Independent review (subagent): must-fix — a draft could be edited after members voted (their votes would count for the new recommendation) → CheckEdit refuses once anyone attended, with a test; should-fix — clinical/free text [AuditRedact]; HR.Contracts log line without the employee id; two test-rewritten testdata reports of a45bd7b5 restored; nits — old retirement file withdrawn on revising a pre-governance report, Cancel needs its reason, no withdrawal on a cancelled record, director cannot confirm himself or on a closed committee; QUERY_EXPORT_INVENTORY regenerated. Left for the report: a revision of an old report (made under the old override path) can carry an effect without a consent — as P-10 is written.
- `pwsh -File` passes a comma list as one string: the first image batch matched no service and built the migrator only; the services were re-queued with -Command.

- Images done 10:53 UTC: hr-health, hr-core, hr-contracts, hr-movements, payroll, the gateway, file-storage (build-images-2.log) and the migrator (4,563 s). Disk kept at 11-12 GB by pruning this plan's own unused build-cache records by id.
- **Stand-still from 11:02 UTC: on battery at 17 %** (unplugged since about 10:55): no stack below 30 %; waiting for the power. Asked the owner to plug in.

- First stack (11:22-11:55 UTC, 1925 s): up and healthy, but verification failed SEED-03 (two seed fingerprints) and IDENTITY-01 (Auth.Directory lacks the three new personas): the persona file is embedded in every service, so the eight reused images (built before the personas) were stale. All eight rebuilt (build-images-3.log); then the stack again.

- Images rebuilt 11:57-12:27 UTC (a one-hour-style DNS drop at 12:21 failed records-archive-web once; retried when DNS answered). Second stack started 12:51 at a load of about 5.7: the owner's dev hrm-keycloak restart loop (320 % CPU each minute, never touched) keeps the load above 4; well under the RabbitMQ flap level (10).

- Second stack (12:51 UTC): up, but the Keycloak identity sync stalled about two hours (one admin-CLI JVM per call under a load of 10-60) until its session expired (8532 s). The stack stayed up: the sync rerun on it took 618 s; then the verification failed only DATA-AUTH (75 → 78) and DATA-DIRECTORY (66 → 69), the persona counts of scripts/acceptance-verify.ps1 (P-13 names them; missed): fixed, verification Pass. Classes run with -SkipStackUp from 15:31 UTC.

- **Stack result (15:31-15:38 UTC): acceptance-job PASS — prodLike-main 14/14 (AC-TBH-78a-f, AC-SEP-61a-h) in 421 s.** Evidence local only (artifacts/acceptance/stages/prodLike-main). Stack taken down (acceptance-reset: down -v).
- P4 done. Next: P5.

## Open issues
- none

## Next step
- P4 (uncommitted, in the tree): AcTbh78MedicalDecisionTests + helper + fixture/script/index/README/AcV1T68 + months + ci-scope + ac-ownership + ci.yml limits (prodlike 170/145) + AcTbh78VpsChecks + Tbh078DecisionEffectsTests + docs (OPS section, G-TBH status lines, wave2a-deferred, final report draft). Reference-check subagent running. Images building in the background (artifacts/plan78/build-images-1.log: hr-health, hr-core, hr-contracts, hr-movements, payroll, gateway, then the migrator; then build-images-2.log: file-storage-web, whose reference policy changed). Then: Testcontainers Tbh078 tests, the stack (AcTbh78 + AcSep61, once each), down -v, review, P4 commit.
