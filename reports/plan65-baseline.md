# PLAN-65 baseline — wave 1 before its closure run (P0, 2026-12-06)

Taken on `feature/plan-65-wave1-verification-docs` from `origin/main` `87c19e26` (PLAN-64 merged). Long outputs under
`artifacts/plan65/baseline/` (not committed).

## 0.2 — The wave-1 classes

Every acceptance class now names its plan (`[Trait("Plan", "NN")]`) and the classes of PLAN-34..65 their wave
(`[Trait("Wave", "1")]`); PLAN-66/67 and the plans before PLAN-34 carry the Plan trait only (P1 adds them; the guard of rule (d)
keeps them). The plan of a class is the owner of its AC in `tests/acceptance/ac-ownership.json`; for an AC owned by a wave-2 group
(QA-G, COD-G) it is the plan that wrote the class (AC-14 → PLAN-04, AC-17/18 → PLAN-05, AC-22 → PLAN-06, AC-34/35/36 → PLAN-13);
the server checks of each plan are files of the partial class `AcOps36VpsBootTests` and carry their own plan.
"Tests" counts the test methods of the file; the last CI result is the AC's status in the latest `Acceptance` artifact of `main`
(scheduled run 47636563212 on `8e99e0c9`, 2026-12-06 10:05Z), whose one red was the known AC-WF-46j s2s42 flake (FIX-WF46J, PR #68).
AC-SEP-64 (PLAN-64) was not yet on that commit: its last CI result is PR #67's run 47602890227 (attempt 2), green.

| Plan | Wave | Class | Tests | File | ci-scope.json | Last CI result (main run 47636563212) |
|---|---|---|---|---|---|---|
| 00 | - | AcceptanceCoverageTests | 2 | AcceptanceCoverageTests.cs | lab:main req | - |
| 00 | - | AcceptanceTenantConsistencyTests | 2 | AcceptanceTenantConsistencyTests.cs | lab:main req | - |
| 04 | - | Ac14TemporalOrgStructureTests | 1 | Ac14TemporalOrgStructureTests.cs | excluded (COD-G) | AC-14 NotRun |
| 05 | - | Ac17OutboxSurvivesRabbitDownTests | 1 | Ac17OutboxSurvivesRabbitDownTests.cs | excluded (QA-G) | AC-17 Stale |
| 05 | - | Ac18ConsumerCatchUpTests | 1 | Ac18ConsumerCatchUpTests.cs | excluded (QA-G) | AC-18 Stale |
| 06 | - | Ac22PayrollResumeAfterKillTests | 1 | Ac22PayrollResumeAfterKillTests.cs | excluded (QA-G) | AC-22 NotRun |
| 13 | - | Ac34BackupRestoreLiveTests | 1 | Ac34BackupRestoreLiveTests.cs | excluded (QA-G) | AC-34 NotRun |
| 13 | - | Ac35ScopedLookupPerfLiveTests | 1 | Ac35ScopedLookupPerfLiveTests.cs | excluded (QA-G) | AC-35 NotRun |
| 13 | - | Ac36ArabicPdfLiveTests | 1 | Ac36ArabicPdfLiveTests.cs | excluded (QA-G) | AC-36 NotRun |
| 17 | - | AcEst10EstablishmentGapTests | 1 | AcEst10EstablishmentGapTests.cs | lab:main req | AC-EST-10 Pass |
| 17 | - | AcEst11BranchGapScopeTests | 1 | AcEst11BranchGapScopeTests.cs | lab:main req | AC-EST-11 Pass |
| 17 | - | AcEst12FinanceReconciliationTests | 1 | AcEst12FinanceReconciliationTests.cs | lab:main req | AC-EST-12 Pass |
| 18 | - | AcEst13EstablishmentMdmLookupTests | 1 | AcEst13EstablishmentMdmLookupTests.cs | lab:main req | AC-EST-13 Pass |
| 19 | - | AcEst15JobCatalogBulkImportTests | 1 | AcEst15JobCatalogBulkImportTests.cs | lab:main req | AC-EST-15 Pass |
| 19 | - | AcEst16JobCatalogImportValidationTests | 1 | AcEst16JobCatalogImportValidationTests.cs | lab:main req | AC-EST-16 Pass |
| 19 | - | AcEst17JobCatalogMigrationLegacyTests | 2 | AcEst17JobCatalogMigrationLegacyTests.cs | lab:main req | AC-EST-17 Pass |
| 20 | - | AcEst18ReferenceCatalogAdminTests | 4 | AcEst18ReferenceCatalogAdminTests.cs | lab:main req | AC-EST-18 Pass |
| 21 | - | AcHcm21RequisitionApprovalUiTests | 4 | AcHcm21RequisitionApprovalUiTests.cs | lab:main req | AC-HCM-21 Pass |
| 22 | - | AcHcm22RecruitmentWorkflowsUiTests | 5 | AcHcm22RecruitmentWorkflowsUiTests.cs | lab:main req | AC-HCM-22 Pass |
| 23 | - | AcWf23WorkInboxUiTests | 6 | AcWf23WorkInboxUiTests.cs | lab:main req | AC-WF-23 Pass |
| 24 | - | AcEst24EstablishmentWorkflowUiTests | 3 | AcEst24EstablishmentWorkflowUiTests.cs | lab:main req | - |
| 25 | - | AcHcm25ProductionApprovalTests | 8 | AcHcm25ProductionApprovalTests.cs | prodLike:main req | AC-HCM-25 Pass |
| 26 | - | AcHcm26AssessmentInterviewTests | 5 | AcHcm26AssessmentInterviewTests.cs | lab:isolated req | AC-HCM-26 Pass |
| 27 | - | AcHcm27OfferMeritTests | 4 | AcHcm27OfferMeritTests.cs | lab:isolated req | AC-HCM-27 Pass |
| 28 | - | AcHcm28CommitteeAppealTests | 4 | AcHcm28CommitteeAppealTests.cs | lab:main req | AC-HCM-28 Pass |
| 29 | - | AcHcm29HireContractTests | 3 | AcHcm29HireContractTests.cs | lab:main req | AC-HCM-29 Pass |
| 30 | - | AcHcm30CandidateExperienceTests | 8 | AcHcm30CandidateExperienceTests.cs | lab:main req | AC-HCM-30 Pass |
| 31 | - | AcHcm31CompetitionTests | 2 | AcHcm31CompetitionTests.cs | lab:main req | AC-HCM-31 Pass |
| 32 | - | AcHcm32RecruitmentReportsTests | 4 | AcHcm32RecruitmentReportsTests.cs | lab:main req | AC-HCM-32 Pass |
| 33 | - | AcceptanceGateTests | 26 | AcceptanceGateTests.cs | lab:main req | AC-05 Pass, AC-HCM-21 Pass, AC-HCM-22 Pass, AC-HCM-33 Pass |
| 33 | - | RecruitmentStatesFileTests | 1 | RecruitmentStatesFileTests.cs | lab:main req | - |
| 33 | - | RecruitmentToHireJourneyE2ETests | 2 | RecruitmentToHireJourneyE2ETests.cs | lab:journey req | AC-HCM-33 Pass |
| 33 | - | RecruitmentToHireJourneyProdLikeE2ETests | 2 | RecruitmentToHireJourneyE2ETests.cs | prodLike:journey req | AC-HCM-33 Pass |
| 34 | 1 | AcQa34PushableBaselineTests | 9 | AcQa34PushableBaselineTests.cs | lab:meta req | AC-QA-34 Pass |
| 35 | 1 | AcQa35RemoteCiTests | 7 | AcQa35RemoteCiTests.cs | lab:meta req | AC-QA-35 Pass |
| 36 | 1 | AcOps36VpsBootTests | 11 | AcOps36VpsBootTests.cs | excluded (PLAN-36) | AC-OPS-36 Stale |
| 37 | 1 | AcInt37ProductionWiringTests | 8 | AcInt37ProductionWiringTests.cs | prodLike:isolated req | AC-INT-37 Pass |
| 37 | 1 | AcInt37VpsServerTests | 3 | AcInt37VpsServerTests.cs | excluded (PLAN-37) | AC-INT-37 Pass |
| 38 | 1 | Ac20DatabaseIsolationTests | 1 | Ac20DatabaseIsolationTests.cs | lab:main not req | AC-20 Pass |
| 38 | 1 | AcOps36VpsBootTests | 1 | AcOps38VpsDemoDefectChecks.cs | excluded (PLAN-36) | AC-OPS-38 Pass |
| 38 | 1 | AcOps38FirstBootTests | 8 | AcOps38FirstBootTests.cs | prodLike:leastpriv req | AC-OPS-38 Pass |
| 39 | 1 | AcOps36VpsBootTests | 2 | AcOps39VpsChecks.cs | excluded (PLAN-36) | AC-OPS-39 Pass |
| 39 | 1 | AcOps39KeycloakDataProtectionTests | 8 | AcOps39KeycloakDataProtectionTests.cs | prodLike:isolated req | AC-OPS-39 Pass |
| 40 | 1 | AcMsg40AtomicPublishingTests | 8 | AcMsg40AtomicPublishingTests.cs | prodLike:isolated req | AC-MSG-40 Pass |
| 40 | 1 | AcOps36VpsBootTests | 3 | AcMsg40VpsChecks.cs | excluded (PLAN-36) | AC-MSG-40 Pass |
| 41 | 1 | AcQa41AcceptanceBaselineTests | 4 | AcQa41AcceptanceBaselineTests.cs | prodLike:final req | AC-QA-41 Pass |
| 41 | 1 | AcceptanceCiScopeTests | 14 | AcceptanceCiScopeTests.cs | lab:main req | - |
| 41 | 1 | AcceptanceEvidenceSummaryTests | 14 | AcceptanceEvidenceSummaryTests.cs | lab:main req | - |
| 41 | 1 | AcceptanceIdentityPopulationTests | 1 | AcceptanceIdentityPopulationTests.cs | lab:main req | - |
| 41 | 1 | AcceptanceV2CatalogTests | 9 | AcceptanceV2CatalogTests.cs | lab:main req | - |
| 42 | 1 | AcS2s42TrustBoundaryTests | 9 | AcS2s42TrustBoundaryTests.cs | prodLike:s2s42 req | AC-S2S-42 Pass |
| 43 | 1 | AcOps36VpsBootTests | 2 | AcWf43VpsChecks.cs | excluded (PLAN-36) | - |
| 43 | 1 | AcWf43DefinitionGovernanceTests | 6 | AcWf43DefinitionGovernanceTests.cs | prodLike:main req | AC-WF-43 Pass |
| 44 | 1 | AcOps36VpsBootTests | 3 | AcWf44VpsChecks.cs | excluded (PLAN-36) | - |
| 44 | 1 | AcWf44InstanceIntegrityTests | 5 | AcWf44InstanceIntegrityTests.cs | prodLike:isolated req | AC-HCM-25 Pass, AC-WF-44 Pass |
| 45 | 1 | Ac11PolicyWorkflowTests | 1 | Ac11PolicyWorkflowTests.cs | lab:main req | AC-11 Pass |
| 45 | 1 | Ac33AssetLossLiveTests | 1 | Ac33AssetLossLiveTests.cs | lab:main req | AC-33 Pass |
| 45 | 1 | AcOps36VpsBootTests | 3 | AcWf45VpsChecks.cs | excluded (PLAN-36) | - |
| 45 | 1 | AcWf45AssetApprovalLoopTests | 8 | AcWf45AssetApprovalLoopTests.cs | prodLike:isolated req | AC-WF-45 Pass |
| 46 | 1 | AcOps36VpsBootTests | 4 | AcWf46VpsChecks.cs | excluded (PLAN-36) | - |
| 46 | 1 | AcWf46CrossServiceApprovalTests | 10 | AcWf46CrossServiceApprovalTests.cs | prodLike:isolated req | AC-WF-46 Fail |
| 46 | 1 | AcWf46PolicyOrphanTests | 10 | AcWf46CrossServiceApprovalTests.cs | prodLike:s2s42 req | AC-WF-46 Fail |
| 47 | 1 | AcOps36VpsBootTests | 2 | AcPol47VpsChecks.cs | excluded (PLAN-36) | - |
| 47 | 1 | AcPol47RuleLifecycleTests | 1 | AcPol47RuleLifecycleTests.cs | prodLike:isolated req | AC-POL-47 Pass |
| 48 | 1 | Ac13ParallelCodeGenerationTests | 1 | Ac13ParallelCodeGenerationTests.cs | lab:main req | AC-13 Pass |
| 48 | 1 | AcEst14JobCatalogCodPreviewTests | 1 | AcEst14JobCatalogCodPreviewTests.cs | lab:main req | AC-EST-14 Pass |
| 48 | 1 | AcOps36VpsBootTests | 1 | AcTen48VpsChecks.cs | excluded (PLAN-36) | - |
| 48 | 1 | AcTen48LeastPrivilegeTests | 1 | AcTen48LeastPrivilegeTests.cs | prodLike:leastpriv req | AC-TEN-48 Pass |
| 48 | 1 | AcTen48NationalScopeTests | 1 | AcTen48NationalScopeTests.cs | prodLike:main req | AC-TEN-48 Pass |
| 49 | 1 | AcOps36VpsBootTests | 3 | AcPol49VpsChecks.cs | excluded (PLAN-36) | - |
| 49 | 1 | AcPol49EnforceOverlayTests | 2 | AcPol49EnforceOverlayTests.cs | prodLike:pol49 req | - |
| 49 | 1 | AcPol49EngineScopeTests | 6 | AcPol49EngineScopeTests.cs | prodLike:main req | AC-POL-49 Pass |
| 50 | 1 | AcIam50ApproverReachDelegationTests | 5 | AcIam50ApproverReachDelegationTests.cs | prodLike:main req | AC-IAM-50 Pass |
| 50 | 1 | AcOps36VpsBootTests | 4 | AcIam50VpsChecks.cs | excluded (PLAN-36) | - |
| 51 | 1 | AcIam51ExplicitPolicyTests | 7 | AcIam51ExplicitPolicyTests.cs | prodLike:main req | AC-IAM-51 Pass |
| 51 | 1 | AcOps36VpsBootTests | 4 | AcIam51VpsChecks.cs | excluded (PLAN-36) | - |
| 52 | 1 | Ac32LogisticsScopeLiveTests | 1 | Ac32LogisticsScopeLiveTests.cs | lab:main not req | AC-32 Pass |
| 52 | 1 | AcIam52BranchScopeTests | 5 | AcIam52BranchScopeTests.cs | prodLike:main req | AC-IAM-52 Pass |
| 52 | 1 | AcOps36VpsBootTests | 4 | AcIam52VpsChecks.cs | excluded (PLAN-36) | - |
| 53 | 1 | AcIam53SalaryChangeTests | 5 | AcIam53SalaryChangeTests.cs | prodLike:main req | AC-IAM-53 Pass |
| 53 | 1 | AcOps36VpsBootTests | 4 | AcIam53VpsChecks.cs | excluded (PLAN-36) | - |
| 54 | 1 | AcOps36VpsBootTests | 4 | AcPay54VpsChecks.cs | excluded (PLAN-36) | - |
| 54 | 1 | AcPay54LegalFrameworkTests | 6 | AcPay54LegalFrameworkTests.cs | prodLike:main req | AC-PAY-54 Pass |
| 55 | 1 | AcOps36VpsBootTests | 5 | AcPay55VpsChecks.cs | excluded (PLAN-36) | - |
| 55 | 1 | AcPay55BankAccountTests | 5 | AcPay55BankAccountTests.cs | prodLike:main req | AC-PAY-55 Pass |
| 56 | 1 | AcOps36VpsBootTests | 5 | AcPay56VpsChecks.cs | excluded (PLAN-36) | - |
| 56 | 1 | AcPay56RunStateMachineTests | 6 | AcPay56RunStateMachineTests.cs | prodLike:main req | AC-PAY-56 Pass |
| 57 | 1 | AcLva57AttendancePeriodTests | 8 | AcLva57AttendancePeriodTests.cs | prodLike:main req | AC-LVA-57 Pass |
| 57 | 1 | AcOps36VpsBootTests | 5 | AcLva57VpsChecks.cs | excluded (PLAN-36) | - |
| 58 | 1 | Ac24PartialDisbursementTests | 1 | Ac24PartialDisbursementTests.cs | lab:main req | AC-24 Pass |
| 58 | 1 | Ac25FraudHoldTests | 1 | Ac25FraudHoldTests.cs | lab:main req | AC-25 Pass |
| 58 | 1 | AcOps36VpsBootTests | 5 | AcPay58VpsChecks.cs | excluded (PLAN-36) | - |
| 58 | 1 | AcPay58DisbursementGovernanceTests | 8 | AcPay58DisbursementGovernanceTests.cs | prodLike:main req | AC-PAY-58 Pass |
| 59 | 1 | Ac12PayrollSodTests | 1 | Ac12PayrollSodTests.cs | prodLike:main req | AC-12 Pass |
| 59 | 1 | Ac21PayrollDeterminismTests | 1 | Ac21PayrollDeterminismTests.cs | prodLike:main req | AC-21 Pass |
| 59 | 1 | Ac23PayrollFreezeTests | 1 | Ac23PayrollFreezeTests.cs | prodLike:main req | AC-23 Pass |
| 59 | 1 | AcOps36VpsBootTests | 4 | AcPay59VpsChecks.cs | excluded (PLAN-36) | - |
| 59 | 1 | AcPay59FullCycleTests | 1 | AcPay59FullCycleTests.cs | prodLike:cycle req | AC-PAY-59 Pass |
| 60 | 1 | AcOps36VpsBootTests | 5 | AcSep60VpsChecks.cs | excluded (PLAN-36) | - |
| 60 | 1 | AcSep60OutcomeSweepTests | 1 | AcSep60OutcomeSweepTests.cs | prodLike:isolated req | AC-SEP-60 Pass |
| 60 | 1 | AcSep60SeparationGovernanceTests | 8 | AcSep60SeparationGovernanceTests.cs | prodLike:main req | AC-SEP-60 Pass |
| 61 | 1 | AcOps36VpsBootTests | 5 | AcSep61VpsChecks.cs | excluded (PLAN-36) | - |
| 61 | 1 | AcSep61LegalTypesSingleEntryTests | 8 | AcSep61LegalTypesSingleEntryTests.cs | prodLike:main req | AC-SEP-61 Pass |
| 62 | 1 | AcOps36VpsBootTests | 5 | AcSep62VpsChecks.cs | excluded (PLAN-36) | - |
| 62 | 1 | AcSep62AccessClearanceTests | 8 | AcSep62AccessClearanceTests.cs | prodLike:identity req | AC-SEP-62 Pass |
| 63 | 1 | AcOps36VpsBootTests | 5 | AcSep63VpsChecks.cs | excluded (PLAN-36) | - |
| 63 | 1 | AcSep63SagaCompensationTests | 8 | AcSep63SagaCompensationTests.cs | prodLike:compensation req | AC-SEP-63 Pass |
| 64 | 1 | AcOps36VpsBootTests | 5 | AcSep64VpsChecks.cs | excluded (PLAN-36) | - |
| 64 | 1 | AcSep64FinalSettlementTests | 9 | AcSep64FinalSettlementTests.cs | prodLike:settlement req | - |
| 65 | 1 | Ac01CentralTenantIsolationTests | 1 | Ac01CentralTenantIsolationTests.cs | lab:main not req | AC-01 Pass |
| 65 | 1 | Ac02BranchManagerScopeTests | 1 | Ac02BranchManagerScopeTests.cs | lab:main not req | AC-02 Pass |
| 65 | 1 | Ac03SiblingAccessDeniedTests | 1 | Ac03SiblingAccessDeniedTests.cs | lab:main not req | AC-03 Pass |
| 65 | 1 | Ac04CrossTenantGuessTests | 1 | Ac04CrossTenantGuessTests.cs | lab:main not req | AC-04 Pass |
| 65 | 1 | Ac05PlatformEnterTenantTests | 2 | Ac05PlatformEnterTenantTests.cs | lab:main not req | AC-05 Pass |
| 65 | 1 | Ac06TransferAccessTests | 1 | Ac06TransferAccessTests.cs | lab:main not req | AC-06 Pass |
| 65 | 1 | Ac07AgencyOnboardingTests | 1 | Ac07AgencyOnboardingTests.cs | lab:main not req | AC-07 Pass |
| 65 | 1 | Ac08QuarantineReconciliationTests | 1 | Ac08QuarantineReconciliationTests.cs | lab:main not req | AC-08 Pass |
| 65 | 1 | Ac09ShadowPolicyTests | 1 | Ac09ShadowPolicyTests.cs | lab:main not req | AC-09 Blocked |
| 65 | 1 | Ac10EnforcePolicyTests | 1 | Ac10EnforcePolicyTests.cs | lab:main not req | AC-10 Pass |
| 65 | 1 | Ac15CorrelationIdHireJourneyTests | 1 | Ac15CorrelationIdHireJourneyTests.cs | lab:main not req | AC-15 Pass |
| 65 | 1 | Ac16DuplicateMessageTests | 1 | Ac16DuplicateMessageTests.cs | lab:main not req | AC-16 Pass |
| 65 | 1 | Ac19AnalyticsReconciliationTests | 1 | Ac19AnalyticsReconciliationTests.cs | lab:main not req | AC-19 Pass |
| 65 | 1 | Ac26NationalIdPrivacyTests | 1 | Ac26NationalIdPrivacyTests.cs | lab:main not req | AC-26 Pass |
| 65 | 1 | Ac27DsarExportTests | 1 | Ac27DsarExportTests.cs | lab:main not req | AC-27 Pass |
| 65 | 1 | Ac28FileScanTests | 1 | Ac28FileScanTests.cs | lab:main not req | AC-28 Pass |
| 65 | 1 | Ac29FileAccessExpiryTests | 1 | Ac29FileAccessExpiryTests.cs | lab:main not req | AC-29 Pass |
| 65 | 1 | Ac30S2sFileReferenceRejectionTests | 1 | Ac30S2sFileReferenceRejectionTests.cs | lab:main not req | AC-30 Pass |
| 65 | 1 | Ac31MassAssignmentTests | 1 | Ac31MassAssignmentTests.cs | lab:main not req | AC-31 Pass |
| 65 | 1 | Ac37JourneyRebuildLiveTests | 1 | Ac37JourneyRebuildLiveTests.cs | lab:main not req | AC-37 Pass |
| 65 | 1 | AcHcm06CandidateDsarTests | 1 | AcHcm06CandidateDsarTests.cs | lab:main req | - |
| 67 | - | AcOps36VpsBootTests | 6 | AcUx67VpsChecks.cs | excluded (PLAN-36) | - |
| 67 | - | AcUx67ReadableInterfaceTests | 7 | AcUx67ReadableInterfaceTests.cs | prodLike:main req | AC-UX-67 Pass |
| FIX-CAREERS-REF | - | AcOps36VpsBootTests | 1 | AcCareersRefVpsChecks.cs | excluded (PLAN-36) | - |

## 0.3 — The current summary («before»)

- **Committed** `acceptance-evidence/summary.md`: generated 2026-11-06 from run 42287724602, code tree `54932f664e5e`.
  `acceptance-baseline-validate.ps1 -Committed` = **FAIL (152)**: every folder is stale against HEAD's code tree and older than 30 days.
- **Latest artifact of `main`** (run 47636563212): **100 ACs: 59 proven, 25 passed but not proving, 8 stale, 6 not run, 1 fail
  (AC-WF-46, the 46j flake), 1 blocked (AC-09)**. The 8 stale are AC-17/18 (a drill folder of 2026-11-04 with no code tree) and the
  demo server's folders (AC-OPS-36, the `/vps` folders) copied from the committed evidence. Validated with today's ownership it lacks
  AC-SEP-64 (FAIL 4: the AC was added after that commit).
- The «before» of AC-01..37 in that run:

| AC | Before (main run 47636563212) | Profile | Proves claim | Owner | Not proved because |
|---|---|---|---|---|---|
| AC-01 | Pass 1/0/0 | lab | no | PLAN-65 | Partial: the db-checks are fixed values; PLAN-65 strengthens the tests and PLAN-52 owns the scope rules. |
| AC-02 | Pass 1/0/0 | lab | no | PLAN-65 | Partial: the db-checks are fixed values; PLAN-65 strengthens the tests and PLAN-52 owns the scope rules. |
| AC-03 | Pass 1/0/0 | lab | no | PLAN-65 | Partial: the db-checks are fixed values; PLAN-65 strengthens the tests and PLAN-52 owns the scope rules. |
| AC-04 | Pass 1/0/0 | lab | no | PLAN-65 | Partial: the db-checks are fixed values; PLAN-65 strengthens the tests and PLAN-52 owns the scope rules. |
| AC-05 | Pass 2/0/0 | lab | no | PLAN-65 | Partial: the db-checks are fixed values; PLAN-65 strengthens the tests and PLAN-52 owns the scope rules. |
| AC-06 | Pass 1/0/0 | lab | no | PLAN-65 | Not run before PLAN-41 or weak: PLAN-65 strengthens the test. |
| AC-07 | Pass 1/0/0 | lab | no | PLAN-65 | Not run before PLAN-41 or weak: PLAN-65 strengthens the test. |
| AC-08 | Pass 1/0/0 | lab | no | PLAN-65 | Not run before PLAN-41 or weak: PLAN-65 strengthens the test. |
| AC-09 | Blocked 0/0/1 | lab | no | PLAN-65 | Blocked since PLAN-42: its body cannot ask for Shadow any more, the server derives the mode. AC-S2S-42b proves Shadow; PLAN-65 rewrites it on domain s |
| AC-10 | Pass 1/0/0 | lab | no | PLAN-65 | Weak: PLAN-47 removed the same-actor flag, so a second persona (the approver) publishes the seeded v3 and the republish of v2 is refused; PLAN-65 rewr |
| AC-11 | Pass 1/0/0 | lab | yes | PLAN-45 |  |
| AC-12 | Pass 1/0/0 | prodlike | yes | PLAN-59 |  |
| AC-13 | Pass 1/0/0 | lab | yes | PLAN-48 |  |
| AC-14 | NotRun 0/0/0 | - | no | COD-G | Not reproducible: it changes a fixed org unit on a fixed date (wave 2, as PLAN-48 says). |
| AC-15 | Pass 1/0/0 | lab | no | PLAN-65 | Not run before PLAN-41 or weak: PLAN-65 strengthens the test. |
| AC-16 | Pass 1/0/0 | lab | no | PLAN-65 | Not run before PLAN-41 or weak: PLAN-65 strengthens the test. |
| AC-17 | Stale 1/0/0 | - | no | QA-G | A drill of wave 2 (ops-drill): not part of the Acceptance job. |
| AC-18 | Stale 1/0/0 | - | no | QA-G | A drill of wave 2 (ops-drill): not part of the Acceptance job. |
| AC-19 | Pass 1/0/0 | lab | no | PLAN-65 | Not run before PLAN-41 or weak: PLAN-65 strengthens the test. |
| AC-20 | Pass 1/0/0 | lab | no | PLAN-38 | The live evidence belongs to the least-privilege stack of PLAN-38; on the lab stack it shows the roles only. |
| AC-21 | Pass 1/0/0 | prodlike | yes | PLAN-59 |  |
| AC-22 | NotRun 0/0/0 | - | no | QA-G | A drill of wave 2 (ops-drill): not part of the Acceptance job, because it kills Payroll on a shared stack. Proved on the prod-like stack by PLAN-59, o |
| AC-23 | Pass 1/0/0 | prodlike | yes | PLAN-59 |  |
| AC-24 | Pass 1/0/0 | lab | no | PLAN-58 | Rewritten by PLAN-58 on the one payment path: a partial disbursement is a funding decision on the posted batch (60%), sent by the poster with one bank |
| AC-25 | Pass 1/0/0 | lab | no | PLAN-58 | Rewritten by PLAN-58: a fraud hold holds its employee's order and the others are sent. Two employees paid into one account raise FR-04 and are held, a |
| AC-26 | Pass 1/0/0 | lab | no | PLAN-65 | Not run before PLAN-41 or weak: PLAN-65 strengthens the test. |
| AC-27 | Pass 1/0/0 | lab | no | PLAN-65 | Not run before PLAN-41 or weak: PLAN-65 strengthens the test. |
| AC-28 | Pass 1/0/0 | lab | no | PLAN-65 | Not run before PLAN-41 or weak: PLAN-65 strengthens the test. |
| AC-29 | Pass 1/0/0 | lab | no | PLAN-65 | Not run before PLAN-41 or weak: PLAN-65 strengthens the test. |
| AC-30 | Pass 1/0/0 | lab | no | PLAN-65 | Not run before PLAN-41 or weak: PLAN-65 strengthens the test. |
| AC-31 | Pass 1/0/0 | lab | no | PLAN-65 | Not run before PLAN-41 or weak: PLAN-65 strengthens the test. |
| AC-32 | Pass 1/0/0 | lab | yes | PLAN-52 |  |
| AC-33 | Pass 1/0/0 | lab | yes | PLAN-45 |  |
| AC-34 | NotRun 0/0/0 | - | no | QA-G | Contract text only, no drill result and no samples; the drill is wave 2. |
| AC-35 | NotRun 0/0/0 | - | no | QA-G | A drill of wave 2 (ops-drill): not part of the Acceptance job. |
| AC-36 | NotRun 0/0/0 | - | no | QA-G | Contract text only, no drill result and no samples; the drill is wave 2. |
| AC-37 | Pass 1/0/0 | lab | no | PLAN-65 | Not run before PLAN-41 or weak: PLAN-65 strengthens the test. |

  **Not proved:** 20 AC-01..37 owned by PLAN-65 (01–10, 15, 16, 19, 26–31, 37) pass without proving their claim (constant db-checks,
  "either" refusals, one lookup for a claim about lists, details and exports, AC-06 transferring no one, AC-09 Blocked); AC-20
  (PLAN-38), AC-24 and AC-25 (PLAN-58) pass with `provesClaim: false` by their owners; HCM-06-DSAR and HCM-01 are PLAN-65's too.

## 0.4 — The cards and the documents (by grep; the validator's `-ReportOnly -All` follows in P4)

- `docs/completion-backlog/`: **190 cards**. «Done» **170** (159 `Done…` plus 11 bold `**Done…**`), «Blocked» **6** (NAT-002..007),
  1 other (HCM-001 «منفذ وظيفياً … ليس Done للإنتاج»), 13 without a status line. **No card carries `الدليل الحي`, `تشغيل CI` or
  `التوقيع`.** `docs/qa/reopened-cards-registry.json` lists 44 cards reopened (Blocked) in 2026-08 that the backlog still calls Done.
- «ReadyForSign-off»: **86 files** under `docs/` (84 without PLAN-65's own plan and prompt), among them **37 UAT packs**, every
  signature table empty (27 with a blank `توقيع` column, FUN_001 with `____`, 9 with no signature column).
- The plan's §4 table, gap by gap, and every document it names: `artifacts/plan65/baseline/docs-inventory.md` (section C).

## 0.5 — What the earlier plans owed this one

| Item | Owner | State on `87c19e26` |
|------|-------|----------------------|
| AC-11, a real journey | PLAN-42, PLAN-45 | Tagged, required on lab, Pass, `provesClaim: true` |
| AC-13 | PLAN-42, PLAN-48 | Tagged, required on lab, Pass, `provesClaim: true` |
| AC-10's minimum | PLAN-47 | Same-actor flag gone; the approver publishes the seeded v3 (cannot repeat); raw enforce API — rewritten here (D-V1-4) |
| AC-20's live evidence | PLAN-38 | On the leastpriv stack (AC-OPS-38); AC-20 on lab shows the roles only, `provesClaim: false` (owner PLAN-38) |
| AC-33 | PLAN-45 | Tagged, required on lab, Pass, `provesClaim: true` |
| AC-24, AC-25 | PLAN-58 | Rewritten on the one payment path; required on lab, Pass; AC-24 lacked `[RequiredAcceptance]` (added in P1); `provesClaim: false` by PLAN-58 |
| AC-12, AC-21, AC-23; payroll scripts without SQL | PLAN-59 | Tagged, required on prod-like main, Pass, `provesClaim: true`; `acceptance-payroll-*.ps1` write no SQL (guarded from P1) |
| AC-22 | QA-G (proved by PLAN-59 outside CI) | Tagged, excluded (ops drill) |
| Tautology `Int003ProcessSagaTests` | PLAN-41..64 | **Still there**: `Consumed.Any<IResumeSeparationSaga>() \|\| Published.Any<ISeparationCompleted>()` split over two lines (:148-149) — fixed in P1 |
| Tautology `HireSeparationJourneyE2ETests` | QA-H | `\|\| response.Status == 200` gone; `response!.Ok \|\| response.Status is >= 200 and < 500` (:95, :169) = "not 5xx" — fixed in P1 |
| Fun002 impossible start | PLAN-63 | Gone: a real execution through `SeparationJourneyDriver` |
| `acceptance-payroll-audit-fixture.ps1` | PLAN-58 | Deleted |

## The environment each moved class needs

The prod-like stack is the lab stack plus `docker-compose.acceptance-prodlike.yml` (same compose project, every service: HR.Movements,
analytics, ClamAV, file storage (Local provider), Admin.Logistics, Auth.Directory, Compliance). It differs in: the five governed
policy domains in Shadow (lab: Assets.Custody in Enforce); `IsLabScale=false`; recruitment approvals always through the workflow;
`Retention__Apply=false`; payroll's dual approval, audit, hold and SoD; the directory sync with Keycloak required (each
`IEmployeeCreated` makes a Keycloak user). Per class (details in `artifacts/plan65/baseline/ac-brief.md`):

- AC-01..05, 07, 13, 15, 16, 19, 20, 26–28, 30–32, 37: services present on prod-like; data unique to each run where they write.
- AC-06: HR.Movements and the four saga parties (Payroll, HR.Core, Auth.Directory, Admin.Logistics) — present.
- AC-08: `assign-tenants.ps1` quarantines every PLATFORM-tenant row it finds across the services: runs alone (isolated group).
- AC-09: Core.Recruitment in Shadow — the prod-like value.
- AC-10: Enforce exists only in the `pol49` overlay (Core.Recruitment, PLAN-49's binding) → its group is `pol49`.
- AC-21, AC-23: payroll months of `prodlike-main` in the registry (already there).
- AC-29: the expiry needs a provider whose link expires (MinIO / S3); both stacks run the Local provider (no expiry; the access grant
  lives ≥ 1 h) — see P2.

## The two red validators

- `acceptance-baseline-validate.ps1`: the stale committed summary (above) — this plan's to turn green (P-9).
- `pol049-validate.ps1`: FAIL (28). Not a document or matrix of G-POL-16: its regexes read `PolicyDomainCatalog.cs` in the shape
  before PLAN-67 (`0a1abee5` added `NameAr` to every descriptor), so it finds 0 governed and 0 out-of-scope domains and every
  check that follows fails. Owner: POL (PLAN-49's validator against PLAN-67's catalog). Recorded, not changed here.

## The reuse on `main`

A push to `main` after a merge runs `Dedupe post-merge run` (`scripts/ci/dedupe-push-run.sh`): when the merged PR's last green run
tested the same tree, every heavy job is skipped and no acceptance artifact is made (run 47696528720 on `87c19e26`). A manual
`workflow_dispatch` never reuses (`acceptance-reuse.ps1`) and runs the `meta` stage (D-QA-66-1). So `main`'s evidence run of P-9 is
started by hand: `gh workflow run ci.yml --ref main`.

## The demo server (P-13), read-only, 2026-12-06 ~23:55Z

16 containers on `0f59b5c63236`, 43 GB free. Checksums (rows as JSON, md5) in `artifacts/plan65/vps/p0-picture.txt`: payroll_db
profiles 425, deductions 500, runs 34 (`146fe966…`), adjustments 136, salary lines 6,375 (`00adf093…`), batches 7, orders 425,
bank files 2, accounts 469, configurations 18, dual-control requests 9, end-of-service settlements 10, arrears entries 15;
hr_core_db employees 500, employment records 647, org units 30, policy versions 93, ledger rows 309; hr_contracts_db separations
35 (9 Cancelled, 10 Draft, 16 Executing); hr_movements_db transfers 76. Last migrations: SEP064 (payroll, contracts), SEP063 (core).
