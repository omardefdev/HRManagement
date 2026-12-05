# PLAN-63 — baseline (P0, 2026-12-04/05)

Code: `origin/main` = `47991f7f` (PLAN-62 merged, PR #65). Everything below was read before any change of this plan.

## 0.2 — build and tests

| Step | Result |
|---|---|
| `dotnet build HRManagement.slnx -warnaserror` | 0 errors, 0 warnings, 4 min 33 s |
| Unit, filter `Int003\|Fun002\|G3Separation\|SagaPartyCompensation\|SeparationSagaCompensation\|Sep06` | 406 passed, 0 failed (29 s) |
| Integration, same filter, `RUN_TESTCONTAINERS=true` | 77 passed, 0 failed (68 s) |

## 0.3 — the data

Prod-like stack: a fresh stack from PLAN-62's local images (= main's code), `acceptance-reset.ps1` then `acceptance-up.ps1 -Profile
ProdLike -UseLocalBaseImages -NoBuild`, 23:37:28Z → 23:53:31Z (16 min 3 s, verification Pass), read by psql, then `down -v`. Demo: one
ssh, read-only psql in the postgres container, 23:54Z, running tag `6c2989498f62` (16 containers).

| | Prod-like stack | Demo |
|---|---|---|
| Funded positions `Occupied` by an employee in a terminal status (**the repair's prediction**) | **0** | **0** |
| Positions by status | Occupied 1532, Vacant 211, Frozen 9 | Occupied 425, Vacant 75 |
| Employees by status | Active 1432, Terminated 44, Retired 42, OnLeave 57, Seconded 42 | Active 425, Terminated 15, Retired 10, OnLeave 25, Seconded 25 |
| Employees in a terminal status with an `Active` contract | 0 | 0 |
| Pending or approved leaves and advances of employees in a terminal status | 0 | 0 |
| Saga rows by state | none | none |
| Sagas in `Compensating` | none | none |
| Separation records | Draft 30, Executing 56 | Draft 10, Executing 16, Cancelled 5 |
| Records `AwaitingIntervention` whose saga is `Cancelled` (PLAN-62's D16 leftovers) | 0 | 0 |
| Transactions `Executing` whose record and saga are `Cancelled` | 0 | 0 |
| Records `Executing` **with no saga row** (the seed) | 56 | 16 |
| Records executing with a saga row (would be «older sagas» after this release) | 0 | 0 |
| Separation interventions | none | none |
| Settlements by status | Draft 7, Approved 7, Paid 10 | Draft 3, Approved 3, Paid 4 |
| Pay profiles closed by a separation (history snapshot «إنهاء خدمة…», inactive now) | 0 | 0 |
| Pay profiles | 1489 active | 425 active |
| Cards by status (Active/Lost/Expired/Revoked) | 1157 / 15 / 65 / 13 | 466 / 5 / 19 / 5 |
| IT permissions live / revoked | 525 / 75 | 175 / 25 |

- The demo has 5 cancelled records (PLAN-62's prompt counted 3: PLAN-62's own server checks cancelled two more drafts on 2026-12-04).
- The repair will list nothing on either: every leaver's position was already vacated by the seeds. Its `-Apply` on the stack therefore
  vacates 0 positions unless a scenario leaves one (P-13 records the run either way).
- The six migrations meet on the demo: 16 seed records `Executing` with no saga row (they become «فصل سابق لـ PLAN-63 — تعويض يدوي» for a
  cancel), no saga row at all, no D16 leftover, no transaction to close, no profile closed by a separation, 10 settlements.
- Demo disk: 15 GB free of 145 GB (P-17's line is 15 GB before the pull: the older release images are removed first in P8).

### The demo's picture (P-16), 2026-12-04T23:54:44Z

`count:md5` of every row (ordered by id), read-only. P8 takes it again just before the deploy (the demo moves money) and after.

```
EmployeePayProfiles=425:eeab14fbe1c84cb8735ffb12515ae4a5
EmployeePayProfileHistories=0:d41d8cd98f00b204e9800998ecf8427e
EndOfServiceSettlements=10:9be447710ba7b2ecd0a32ff5455ae891
DeductionRecords=500:67124a4822cd7c7a39cb706f150456c6
PayrollRuns=30:3b4e5812935701f90b65a7920226bf07
PayrollAdjustments=126:09973538ebf19463fd4a211f177796fe
FundedPositions=500:29b90822252b401527bf018cb7ecb574
FundedPositionVersions=500:3a871fa04872b2658d0be49e99da4f7e
Employees=500:c6c294ca66688f0c85b617963392f865
Contracts=500:9e56ba954ed512bdcb1fb1ef3f5d0e24 (Active 470, Expired 15, Terminated 15)
SeparationRecords=31:fa0fa9e02f33d78e4366e4e1a484346a (Cancelled 5, Draft 10, Executing 16)
SeparationChecklists=322:a9329acd0e5d9f12a03a7ec08945b56c
LeaveRequests=243:b78160769da4376d74dca92873347c47
AdvanceRequests=30:23bc572ca0e31f0a6b3d2fbc2a93b8e8
sagas=0
IssuedCards=495:9b4be2b0bdceb35c596acfcf176b701d
SystemPermissionRecords=200:5f15efc0a9a8f77e22bdc4b164dddc4b
UserDevices=300:b01944a6497b296147efb56b44396aed
AssetAssignments=341:8a2719f3605212058982cbcc18c4687f
AuthUsers=500:e7b64185b4287293d10ac5e5e9f3e2be
```

## The paths (P-3)

A read-only inventory (one subagent, 8 min) of every test, helper and server check that cancels, compensates or resumes a separation,
counts its parties or items, hires an existing employee, or reads `ISeparationStepCompleted`. Its findings that this plan changes:

**Cancel.** `CancelSeparationHandler` refuses every executed record with `ExecutingCancelMessage`; `ProcessInterventionsController.Cancel`
publishes `ICancelSeparationSaga` itself (PLAN-62's D16) and leaves the record; `IEventPublisher.CancelSeparationSagaAsync` has no
production caller. Tests: `Sep060ExecutionTests` (`An_executed_record_is_refused_with_PLAN63s_message`, `The_interventions_cancel_of_a_
separation_needs_the_approver_and_a_reason_then_starts_the_compensation` — the record stays Executing), `Fun002SeparationRecordIntegration
Tests.Cancel_after_the_execution_is_refused_until_PLAN63`, `ContractLifecycleIntegrationTests.UpdateAndDeleteSeparation_AfterPublish_
AreBlocked`, `Phase7_BusinessLogicDepthTests.SeparationWorkflowRulesTests.Cancel_Executed_IsRefusedWithPlan63sMessage`,
`Sep060SeparationStateMachineTests.An_executed_separation_is_never_cancelled_here` (the five that pin the refusal);
`G3SeparationMidSagaFailureIntegrationTests.MidSagaCancel_KeepsExecutingState_NoArchiveItem`, `Fun002SeparationSagaIntegrationTests.
SeparationSaga_Cancel_DispatchesCompensateTrue`, `Sep062SagaCompensationTests`. Acceptance: `AcSep62AccessClearanceTests.Ac62g` and its
`EndCopiesAsync` (cancel through the intervention, then waits for the saga `Cancelled`); `AcSep60Journey.CancelLeftoversAsync` (open
records only). Server: `AcSep60VpsChecks`, `AcSep61VpsChecks` cancel drafts and approved records only.

**Compensate, party by party (today):**

| Party | What its compensation restores | Filter |
|---|---|---|
| IDCard | every `Revoked` + `UrgentRevoke` card → `Active` (a lost one included) | **employee alone** |
| IT.Infra | every revoked permission → live; devices: its marks withdrawn | **employee alone** (permissions); marker (devices) |
| Admin.Logistics | its marks cleared, items withdrawn | marker (PLAN-62) |
| Payroll | `Draft` settlement → `Cancelled`; the profile stays closed | record id |
| HR.Core | nothing (`hrcore:ack` either way) | — |
| HR.Contracts | nothing (`contracts:compensate-unpublished`); not a party | — |
| HR.Health | cards cancelled with `separation-saga:{id}` → Active | marker (PLAN-62) |
| Records.Archive | the staged checklist of this separation reset | marker |
| Auth.Directory | `RestoreAsync`: the logins with `IdpDisabledBySeparationId` | marker (PLAN-62) |

No compensation test exists for IDCard, Payroll, HR.Core or HR.Contracts.

**Resume.** `ProcessInterventionsController.Resume` moves the record `AwaitingIntervention → Executing` whatever the saga does; the saga's
`Resume` re-dispatches with `Compensate = false` and is not handled in `Compensating`. Tests: `Sep060ExecutionTests.A_partys_trouble_
puts_the_record_awaiting_an_intervention_and_the_resume_takes_it_back`, `Int003ProcessSagaTests.SeparationSaga_ResumeFromIntervention_
WithoutManualDb`; acceptance `Ac62b`, `Ac62c` (resume → Completed).

**Counts.** `SeparationSagaOptions.MandatoryParties` (8) and `appsettings.json`; `SeparationStep` (11 values). Tests:
`Sep062ClearanceStatusTests.HR_Health_is_the_eighth_mandatory_party_with_its_item_at_the_end`, `Sep060ChecklistModeTests.Every_step_has_
its_mode_and_every_party_ack_its_saga_party` (11 steps, «eight»), `Fun002JourneyMatrixTests.Matrix_and_checklist_defaults_agree_both_ways`,
`Sep060RecordIntegrityTests` (items = enum length), `Sep060ExecutionTests.A_successful_saga_completes_the_record…`,
`Sep060MigrationPostgreSqlTests`/`Sep060RollbackReadingTests` (10 items of older records), server `AC_SEP_60_vps_the_backfill…` (10
items excluding InsuranceClosed). Tests that set their own parties: `Sep062SagaCompensationTests`, `Int003ProcessSagaTests`,
`G3SeparationMidSagaFailureIntegrationTests`, `Fun002SeparationSagaIntegrationTests`, `EndToEndReleaseWorkflowSmokeIntegrationTests`,
`Sep062SeparationCompletedVersionTests`.

**Hire of an existing employee.** `RecruitmentHireClosureService.HireExistingEmployeeAsync` (`:225`) loads the employee and never reads
or changes his status. Tests: `RecruitmentHireClosureIntegrationTests` (`HireClosure_Idempotent_ReturnsExistingEmployeeWhenAlreadyHired`),
`InternalChannelIntegrationTests`, `Hcm029*`. No acceptance class hires a separated employee.

**`ISeparationStepCompleted`.** One publisher (`CompleteManualStepHandler`, through `PublishSeparationStepCompletedAsync`), no consumer,
no test asserting it.

**Saga state names.** `SeparationPartyAckChecklistConsumer` reads `"Compensating"`/`"Cancelled"`; `SeparationWorkflowRules.LegacyStatus`
maps `"Compensating"` to `Executing` (pinned by `Sep060SeparationStateMachineTests.The_legacy_rules_give_each_combination_its_status` and
`Sep060SeparationPostgresIntegrationTests`); the reconciler sets a record whose saga ended `Cancelled` to `Cancelled` without its
transaction.

The inventory listed each entry with its file and line; the entries above are the ones this plan changes (P-12 adapts each).
