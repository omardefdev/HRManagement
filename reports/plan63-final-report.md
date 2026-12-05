# PLAN-63 — final report: the separation saga's true cancel and compensation, HR.Core's effects, and rehire (SEP-D)

Branch `feature/plan-63-sep-saga-compensation-core-effects` → release branch `release/plan-63`. Plan:
[PLAN-63](../docs/acceptance-plans/PLAN-63-sep-saga-compensation-core-effects.md); prompt:
[PLAN-63-AGENT-PROMPT](../docs/acceptance-plans/execution/PLAN-63-AGENT-PROMPT.md); checkpoint: [plan63-progress.md](plan63-progress.md).

## 1. Summary per phase

| Phase | What | Outcome |
|---|---|---|
| P0 | Baseline: the build and the plan's filters; the data on a fresh prod-like stack and on the demo (read-only); the paths that cancel, compensate or count parties | `reports/plan63-baseline.md`; repair prediction 0 on both; demo: 16 records `Executing` with no saga row, no PLAN-62 leftover |
| P1 + P2 | HR.Core's party and the saga (mode, flag, late and stale acknowledgements, compensation timeout, end, old sagas); the record's cancel and every party's compensation by marker | one commit (D11): the two share the saga's mode and the record's end |
| P3 | Rehire by rule | eligibility, `Rehire`, the hire's link with its review, the login with the default role only |
| P4 | AC-SEP-63a..h, the fixture's options, the older classes, CI, the scripts, the reference check | three product gaps the rehire scenario found (D12–D14) fixed with tests; eight reference-check findings fixed |
| P5 | Images, the migrator, the prod-like stack (AC-SEP-63 twice), the other groups, leastpriv, lab, Testcontainers; the independent review | AC-SEP-63 8/8 twice; review: 6 of 7 findings fixed; the leave balance page's pre-existing 500 fixed; IAM-052's migration test seeding fixed |
| P6 | Documents; `main` (unchanged since the base: no merge) | the saga, the compensation table, the cancel by status, the rehire, the event matrix, the ops section, the gap study's status |
| P7 | Release build, the CI steps in a fresh clone (three runs), the pre-push check, `release/plan-63`, PR #66 | run 3: 87 passed, 5 named not run; SYR-006's reflective test fixed; stale MSBuild nodes found as run 2's cause |
| P8 | Backup, picture, GHCR build, deploy `61d2711d4d20`, checks | deploy first attempt 428 s; 8/8 pictures, 5/5 PLAN-63 checks, 95 older 91 + 2 reruns + the 2 known |
| P9 | This report, the merge, the merge note | see the merge note |

## 2. Commits

On `release/plan-63` (oldest first; the merge commit `61d2711d` brings the feature branch in `--no-ff`):

- `1a444d0e` docs(sep062): merge note — PR #65 merged after green checks, its runs, the merge commit, the post-merge run
- `d8527b8c` docs(sep063): the agent prompt for PLAN-63, written from the session's text
- `37d6783e` chore(sep063): baseline — the positions left occupied by leavers, the sagas by state, the records left waiting after a cancel, the paths that cancel or compensate, the demo's picture
- `d2326535` feat(sep063): HR.Core's party vacates the position with the decision's number and checks the status first; the saga keeps its mode, answers late and stale acknowledgements, times out a co
- `03ad3773` feat(sep063): rehire by rule — the eligibility a completed separation records, the move from a terminal status to PendingActivation, the hire's link with its review, the login enabled w
- `e3fd1dd4` test(sep063): AC-SEP-63a..h with the leaver's history and the rehire subjects; the older classes on the cancel, the ninth party and the end; CI placement; sep063-validate and the orphan p
- `65a7535f` test(sep063): the reference check's findings on AC-SEP-63 — the hired copy starts today, the transaction history's column, HR.Health's marker and fan-out, the agency's role, the saga's 
- `1f072132` fix(sep063): the independent review's findings — Auth.Directory compensated whenever it is a party, a cancel told only to a started and unfinished saga, a cancel that came too late comp
- `3e72ba2d` fix(sep063): the leave balance's create page renders its view model; AC-SEP-63 reads a saga row not written yet
- `b2efe255` test(sep063): AC-SEP-63a..h pass on the prod-like stack, twice, with the other groups after them; the repair run on the stack; review fixes
- `e16f27ec` docs(sep063): the saga's compensation, resume and late acknowledgements; the compensation table by marker; the cancel by status; the rehire move; G-SEP-05, G-SEP-07, G-SEP-13 and G-SEP-14
- `387858c3` test(sep063): SYR-006's hire test passes the rehire's start to the closure's seeding (reflection fills no optional parameter); the PR's description
- `61d2711d` Merge PLAN-63: a true cancel and compensation, HR.Core's effects, and rehire (SEP-D)
- `fe2d28da` test(sep063): the demo server on this release — the migrations, the nine parties, the repair's dry run, a cancel without a saga refused
- `81be1631` ci(sep063): the prodlike-identity job's limit from PR #66's first run — 25m26s with AC-SEP-62 and AC-SEP-63, so 40 (QA-066's rule)

This report and the documents' last changes follow in one documents-only commit.

## 3. Decisions applied and deviations

**The prompt's departures from the plan, each with its outcome:**

- **The rehire subjects are copies, not personas** — done: AC-SEP-63f separates three copies of `a-leaver` by the journey (a Retirement → Eligible, a
  Disciplinary on its sensitive chain → RequiresReview, a Death with its certificate → Deceased/Ineligible). `personas.json` stays at 73.
- **Named SQL allowances where no screen exists** — done: `OccupyPositionAllowanceAsync` (a copy's funded position), `RetiredAllowanceAsync`
  (AC-SEP-63d's documented set-up), `SomeoneElseAllowanceAsync` and its undo (AC-SEP-63g). They live in `AcSep63SagaCompensationTests`, not in
  the shared fixture (D15: PLAN-60's and PLAN-61's validators forbid any SQL write there). `sep063-validate.ps1` lists each with its reason and
  refuses any other.
- **What earlier plans did is not done twice** — kept: PLAN-60's removed cancel path, PLAN-62's custody marker, PLAN-62's `Withdrawn`.
- **A late execution acknowledgement after a cancel is answered with its compensation** — done in `Compensating` and in `Cancelled`.
- **The compensation has its own timeout** — done (the same `PartyTimeoutMinutes`, reason «انتهت مهلة انتظار إقرار التعويض»).
- **An old saga is never compensated by the new rules** — done: `CompensatesByMarker` on the record and on the saga (D2); a record executing
  with no saga row is refused too («فصل سابق لـ PLAN-63 — تعويض يدوي»).
- **The contract keeps its status and end date from before** — done (`StatusBeforeSeparation`, `EndDateBeforeSeparation`).
- **Payroll's deduction marked by `SourceReference`, `Rejected` by a compensation** — done, through `ManualInputCommands.cs` (D10).
- **A newer active profile faults Payroll's compensation** — done («يوجد ملف أجر أحدث — يلزم تدخل»).
- **The record's other paths learn `Compensating`** — done: the resume by mode, the intervention status consumer, the reconciler.
- **`PendingRequestsClosed`** — done, appended last (HR.Contracts' item).
- **No recorded eligibility → `RequiresReview`** — done.
- **The review recorded by the approver himself** — done: `Employees/RecordRehireReview` (`HrManagementApprove`, antiforgery, org-scoped).
- **PLAN-62's leftovers closed by the migration** — done (expected none on the demo; P8 reads it).
- **AcSep63 runs alone** — done: a stage job of its own (D17).
- **The evidence of record is the PR run's artifact** — nothing committed under `acceptance-evidence/AC-SEP-63/`.
- **The demo gets read-only checks, the repair's dry run and one refused cancel** — see §14.
- **Pushed and merged by the agent** (P-18) — see §13 and the merge note.

**Further decisions (the progress file has each reason):** D1 `Compensated` on `ISeparationPartyFaulted` too; D3 HR.Contracts always
compensated, last; D4 a post-completion intervention neither resumes nor cancels — `resolve` closes it; D5 a second cancel while compensating
resumes the compensation, D8 and a record already `Compensating` refuses one; D6 IDCard keeps `RevokedAt` and `UrgentRevoke` from before too;
D7 only `Rehire` leaves a service-ending status (but `Anonymized`), even with the admin override; D9 the profile's reactivation in the named
writer `HandleSeparationCompletedHandler` (the writers' ceiling kept at six); D11 P1 and P2 in one commit; D12 a rehire's own pending
employment record in HR.Core; D13 a rehire's new appointment and pending contract in HR.Contracts; D14 a rehired login's old local role rows
dropped; D16 PLAN-62's timeout overlay reused; D17 AC-SEP-63 in a stage job of its own. No deviation defers part of the plan.

**The independent review (P5)** found seven defects, none high; six fixed with tests (commit `1f072132`): Auth.Directory compensated by every
cancel in which it is a party and its late execution fault answered with its compensation; a cancel refused before the saga consumed its
start and once it completed, and a cancel staged while it completed leaves the record `Completed` with an intervention; HR.Core's
post-completion intervention never closed by the saga's end; a compensation faulted after `Cancelled` resumable; AC-SEP-63g releases its
position. The seventh (a pre-release saga resumed by the new rules) is not changed: no saga row predates this release on the seed or on the
demo, so it cannot occur, and a guard would risk PLAN-62 executions' own resumes.

## 4. HR.Core's party

- **The check:** before it acknowledges, `SeparationHrCoreEffectsService.ExecuteAsync` locks the employee's row and checks that his status can
  move to the separation's (`EmploymentStatusRules.MapSeparationType`, `CanTransition`); otherwise it faults with «لا يمكن تطبيق إنهاء الخدمة في
  HR.Core: حالة الموظف «X» لا تنتقل إلى «Y».» — an intervention naming HR.Core, never a warning (AC-SEP-63d).
- **The vacate:** the position he occupies is vacated with a `Vacated` version whose `DecisionReference` is the decision's number
  (`IExecuteSeparationParty.DecisionNumber`), dated no earlier than the open version; evidence `hrcore:vacated:{positionId}` (or
  `hrcore:no-position`); the effect recorded once in `SeparationEffects` (a redelivery answers the same evidence).
- **The compensation:** by the effect only — the position occupied again by him when it is still vacant with no open requisition, else
  «المنصب أُسند لغيره أو له طلب شاغر مفتوح — يلزم تدخل» (AC-SEP-63g).
- **The completion consumer:** the last employment type (not `Permanent` always), the eligibility (`Separation:Rehire:EligibilityByType`),
  and a refusal published as `ISeparationPostCompletionFaulted`.
- **The post-completion intervention:** HR.Contracts sets `PostCompletionIssue`, keeps the record `Completed`, and opens one intervention;
  resume and cancel refuse it; `resolve` (`HrContractsApprove`, a note of 20 characters or more) closes it once HR.Core is fixed.
- **The repair:** `POST api/establishment/admin/vacate-separated?dryRun=true|false` (`HrCoreDelete`, central only, antiforgery) and
  `scripts/sep063-vacate-orphan-positions.ps1` (lists by default, `-Apply` vacates; cookie or bearer sign-in).

## 5. The saga

- **The mode** (`IsCompensating`) decides how an acknowledgement is taken, together with its **flag** (`Compensated` on completed and faulted).
- **Late:** an acknowledgement in `AwaitingIntervention` is recorded (the party moves to the completed list), and ends the saga by its mode
  when nothing is left; the resume sends only the parties still pending (AC-SEP-63h).
- **Stale:** an execution's acknowledgement while compensating or after `Cancelled` is answered with that party's compensation
  (AC-SEP-63b, c, g: HR.Health's held execution).
- **The compensation's timeout** → `AwaitingIntervention` with `IsCompensating` kept; its resume compensates, never executes (AC-SEP-63c).
- **The end:** `Cancelled` publishes `ISeparationSagaFinalized(Success=false, Cancelled=true)`; `PublishFinalCompleted` throws on a
  compensating saga; nothing in `Compensating` or `Cancelled` publishes `ISeparationCompleted`.
- **Old sagas:** a saga that does not compensate by marker (`CompensatesByMarker` false) is not compensated by the new rules: its cancel opens
  the legacy intervention.

## 6. The record's cancel

`CancelSeparationCommand` is the one cancel path after the execution (the record's page and `ProcessInterventionsController.Cancel` both use
it). From `Executing` or `AwaitingIntervention`: `HrContractsApprove`, a reason of 20 characters or more; `ICancelSeparationSaga` through the
outbox and the record `Compensating` («قيد التعويض») with its actor in one save; an open intervention closed with the reason. Refusals:
«لا يُلغى فصل قيد التنفيذ مباشرة…» (the direct move), «يلزم قرار تصحيحي لإلغاء فصل مكتمل», «فصل سابق لـ PLAN-63 — تعويض يدوي», and a record
already compensating. `Compensating` is open (the partial unique index), executed-or-later, and known to the reconciler. The finalized
consumer's `Cancelled` sets the record and its transaction `Cancelled`, withdraws its open clearance items and closes an intervention left
open. The migration closed PLAN-62's leftovers (records left waiting after their saga's cancel, transactions still executing).

## 7. The compensations, party by party

| Party | Marker | Given back | Faults when |
|---|---|---|---|
| HR.Contracts | `Contract.TerminatedBySeparationId` (+ status, end date); `CancelledBySeparationId` on leaves and advances | the contract as it was; pending requests `Pending`; approved leaves listed for re-entry on the transaction | — |
| Payroll | `EmployeePayProfile.DeactivatedBySeparationId`; deduction `SourceReference=SeparationRecordId={id}` | the closed profile reactivated; unapplied deductions `Rejected`; a draft settlement `Cancelled` | a newer active profile; an approved or paid settlement, or an applied deduction (no money moved) |
| HR.Core | `SeparationEffects` | the position occupied again | the position taken or under an open requisition |
| IDCard | `RevokedBySeparationId` (+ status, revoked-at, urgent) | each card as it was (a lost one stays `Lost`) | — |
| IT.Infra | `RevokedBySeparationId`; device marker | the permissions it revoked; device items `Withdrawn` | — |
| Admin.Logistics | custody marker | items `Withdrawn` (no custody returned automatically) | — |
| Auth.Directory | `IdpDisabledBySeparationId` + snapshot | the login with the snapshot's roles; a login disabled for another reason stays | Keycloak or the sync unavailable |
| HR.Health | `separation-saga:{id:N}` | the insurance card it cancelled | — |

## 8. HR.Contracts as a party

The first of nine mandatory parties. Its execution cancels the leaver's pending leaves and advances («إنهاء خدمة», the separation's marker)
and his approved leaves that start after the effective date through the leave's own cancellation (the balance credited back, the leave's
transaction cancelled, `ILeaveCancelled` published by the party); evidence `contracts:leave={n}:advance={m}` completes `PendingRequestsClosed`.
Its compensation gives back the contract and the pending requests and lists the approved leaves for re-entry (no approval is published again).

## 9. Rehire

- **The eligibility** recorded by the completion consumer: `Eligible` (resignation, retirement, end of contract, medical), `RequiresReview`
  (termination, judicial, disciplinary, and any separation before this release), `Ineligible` (death).
- **The move:** `EmployeeLifecycleService.Rehire` (Terminated/Resigned/Retired → PendingActivation, source `Rehire`), the only way out of a
  service-ending status.
- **The link:** the hire's «ربط موجود» applies the rule (the review's approver is never the hirer); a new episode — its own pending employment
  record (activated by the hire's completion), a new appointment and pending contract in HR.Contracts — and the previous episode unchanged.
- **The login:** `ReactivateForRehireAsync` enables only a login a separation disabled, with the default role only, in Keycloak and in the
  directory's own role rows.

## 10. AC-SEP-63a..h

`AcSep63SagaCompensationTests` (required; prodLike group `compensation`, after `identity` in the `prodlike-identity` job). Each scenario takes
new copies of `a-leaver`; the people are the products' own (`a-contracts-maker`, `a-contracts-checker`, `central-a`, `a-management-approver`,
`a-compliance`, `a-idcard`/`a-idcard-2`, `a-logistics-maker`/`-checker`, `a-it`, `a-health`, `a-directory-checker`, `br1-mgr`).

| | Set-up | Calls | Stopped / recreated | Proved |
|---|---|---|---|---|
| a | a copy occupying a BR1 position (allowance) | the separation on PLAN-60's path, executed (Termination, today); central-a's `RecruitmentRequisitions/Create` on the position, then its cancel | — | the position `Vacant`, its open version `Vacated` with `DEC-SEP-…`; `hrcore:vacated:{id}`; the copy Terminated, `RequiresReview`; a requisition accepted on the position |
| b | a copy hired through the hire saga (position, active contract, priced profile) with its account, history (a lost card beside an active one, a returned custody, a revoked permission), requests (a pending leave, an approved later leave, a pending advance) and an insurance card | executed; cancelled on the record's page by a-contracts-checker with its reason | hr-health-web stopped during the execution, started after the end | during: everything taken; after: the profile active with its amount, the contract as before, the position the copy's, the lost card `Lost` and the other `Active`, the custody returned, the permission revoked without a marker, the pending leave and advance `Pending`, the approved leave listed for re-entry, the record and its transaction `Cancelled`; HR.Core never recorded the separation and the login stayed restored (no `ISeparationCompleted`); HR.Health's held execution cancelled the card and its compensation gave it back |
| c | a copy with an active card and an insurance card | executed; cancelled on the page after IDCard acknowledged; the intervention resumed | hr-contracts-web with the one-minute overlay; hr-health-web stopped; idcard-web stopped after its acknowledgement, started after the resume | the compensation timed out into its intervention with `IsCompensating` and its reason; the resume → `Compensating` (record and saga); IDCard back → `Cancelled`, the card `Active`; never `Executing` nor `AwaitingParties` after the cancel (every state polled kept) |
| d | a copy approved and decided while Active, then `Retired` (allowance) | executed; cancelled through its intervention | — | HR.Core's party faulted with «… «Retired» لا تنتقل إلى «Terminated».», the intervention naming HR.Core, `HrCoreUpdated` not completed; then `Cancelled` |
| e | a copy with a pending leave, an approved later leave (balance debited) and a pending advance | executed → `Completed` | — | all three `Cancelled` with the separation's marker and «إنهاء خدمة»; the balance back to 0; Payroll's inbox +1 `ILeaveCancelled`; `contracts:leave=2:advance=1` |
| f | three copies with accounts; the eligible one given `hr-training` on AuthUsers/Edit | Retirement, Disciplinary (sensitive chain), Death (certificate) to `Completed`; two accepted applications (AC-HCM-29's path) and the Hire page's link; a-management-approver's review; central-a's review | — | Eligible / RequiresReview / Ineligible; the eligible linked → `PendingActivation`, its Keycloak user enabled with `hr-employee` only (not `hr-training`), its login restored, then `Active` after the hire saga; the disciplinary refused without a review, central-a's review 403, the death refused «لا إعادة تعيين لموظف متوفى.», the reviewed disciplinary accepted → `Active` |
| g | a copy occupying a position (allowance) with an insurance card, and a second copy | executed; the position given to the second copy (allowance); cancelled on the page; the other assignment undone; the intervention resumed | hr-health-web stopped, started after the end | HR.Core's compensation faulted «المنصب أُسند لغيره…», the record `AwaitingIntervention`, the saga compensating, the other assignment intact; after the undo and the resume → `Cancelled`, the position the copy's; then released (allowance) |
| h | a copy with an insurance card | executed; the intervention resumed | the one-minute overlay; hr-health-web and records-archive-web stopped; hr-health-web started before the resume, records-archive-web after | the saga timed out waiting for both; HR.Health's late acknowledgement recorded (only Records.Archive pending, the record still waiting), its queue took the nine held commands; the resume sent exactly one command (Records.Archive's); `Completed`, the card cancelled once |

**Runs on one prod-like stack (2026-12-05):** run 1 5/8 (the leave-balance page's pre-existing 500, fixed; a saga read before its row,
fixed); run 2 **8/8** in 6 min 48 s; run 3 **8/8** in 6 min 48 s. Then AC-SEP-62 8/8 (9 min 54 s), and the other groups (§13).

## 11. Existing tests and checks that changed (each with the meaning it keeps)

| Test or check | What changed | The meaning it keeps |
|---|---|---|
| `Sep060ExecutionTests`, `ContractLifecycleIntegrationTests`, `Fun002SeparationRecordIntegrationTests`, `Phase7_BusinessLogicDepthTests` (`SeparationWorkflowRulesTests`), `Sep060SeparationStateMachineTests` | the five tests that pinned «إلغاء فصل قيد التنفيذ يتطلب مسار التعويض (PLAN-63)» flipped (their premise did): the cancel is accepted from `Executing` and `AwaitingIntervention` with its policy and reason (→ `Compensating`), refused without them, refused from `Completed` with the corrective decision's message; the direct move `Executing` → `Cancelled` still refused | a separation that executed is never cancelled without its compensation |
| `Sep060SeparationStateMachineTests`, `Sep060DecisionAndChecklistTests`, `SeparationTestJourney`, `Sep062ClearanceStatusTests` | nine parties, twelve items, `IsCompensating`, the reconciler's `Compensating` | every mandatory party has its item; the reconciler never moves a compensating record back |
| `Sep061StatusSourceTests`, `TerminalStatusSourceTests` | the `Rehire` source (restricted to `EmployeeLifecycleService`) | a terminal status comes from the separation journey only, and leaves it by rehire only |
| `PayProfileWritersTests` | the deactivating writer's reason text (the reactivation lives in the same named writer) | at most six writers of a pay profile |
| `Fun029CandidateAcceptedV4HandlerTests` | a test added for a rehire's new appointment and contract | a redelivery creates nothing twice |
| `HRCoreConsumerTests` | a test added: a status HR.Core cannot set after the completion publishes the post-completion fault | the completion still sets the terminal status |
| `IntegrationTestHelpers`, `SpyEventPublisher`, `OutboxAtomicityIntegrationTests` | the consumers' `IConfiguration`; `PublishSeparationStepCompletedAsync` removed | the harness, unchanged in meaning |
| `Lva057MigrationPostgreSqlTests` | its employee inserted by SQL with the previous schema's columns (the current model has the rehire columns that schema lacks) | LVA-057's migration under the migrator |
| `AcSep62AccessClearanceTests` (62g) | the records end `Cancelled` with their transaction; HR.Health's held command answered with its compensation | the logins given back exactly; a security-disabled one kept |
| `AcSep60VpsChecks` | `Compensating` open; the item count excludes `PendingRequestsClosed` as it excluded `InsuranceClosed` | PLAN-60's ten items on every open record |
| `AcHcm29HireContractTests` | its hire completion shared (`CompleteThroughTheSagaAsync`, the contract and appointment read as the open ones), an optional start date, the hire's link of a leaver | AC-HCM-29 and AC-SEP-62d hire as before |
| `AcceptanceLeaverFixture` | PLAN-63's screen-made options and reads | the fixture writes no SQL; the templates never change |
| `sep062-validate.ps1` | «InsuranceClosed is the last step» allows only the steps later plans appended | InsuranceClosed appended, never inserted |

## 12. The guards and their own negative tests

`sep063-validate.ps1` (ten checks, `-SelfTest` 25 planted defects refused); `sep062-validate.ps1`'s last-step check now allows only the values
later plans appended (self-test 26/26); `PayProfileWritersTests` (six writers kept), `Pay054`, `Iam053`, `OutboxPublishOrderingArchitectureTests`,
`TerminalStatusSourceTests` (Rehire restricted), `GatewayApproverReachTests` (the review's row), the policy inventory — all green in the
unit (7,804) and architecture (444) runs.

## 13. Results

- **Unit:** 7,804/7,804 (the CI steps' run 3); the plan's own filters green on the host throughout.
- **Architecture:** 444/444. **Integration (in-memory):** 709 (+4 skipped). **Testcontainers:** 362 (+1 skipped) in the clone's run 1, after
  IAM-052's migration test was fixed (it seeded through today's model on its older schema).
- **Acceptance, local prod-like stack:** journey 1/1; AC-SEP-63 8/8 twice (6 min 48 s each); AC-SEP-62 8/8; main 102/102; isolated 48/48
  each alone; s2s42 8/10 (Ac42i: no `kubectl` here; Ac46j: the known flake, 1/1 alone); leastpriv 9/9; lab journey 1/1, main 159 (+1 known
  non-required skip). Seeded counts DATA-AUTH 73, DATA-DIRECTORY 64, DATA-SEPARATION 86.
- **Validators:** `sep063-validate` (+ `-SelfTest` 25), `sep062` (26), `sep061` (25), `sep060` (23) PASS.
- **PR #66:** https://github.com/omardefdev/HRManagement/pull/66 — run 47504797470 on `fe2d28da`: 17/17 green (CI 40m, prodlike-identity
  25m26s with AC-SEP-62 and AC-SEP-63, prodlike 40m35s, prodlike-final 41m47s, meta 39m48s); run 47510595143 on `81be1631` (the identity
  job's limit). **The evidence of record is that run's artifact** (the folder `AC-SEP-63`).

## 14. The server

- **Before:** the demo ran `6c2989498f62` (PLAN-62, on `origin/main`), 16 containers healthy; the picture (P-16) taken in P0 and again
  before the deploy — identical, Payroll's checksums included. 15 GB free.
- **Backup:** `/opt/hrm/backups/pre-plan63-20261205T085545Z` (700/600): `pg_dumpall.sql` 106,329,960 bytes, 17 `CREATE DATABASE`,
  `env.backup`, `SHA256SUMS` verified.
- **Changes and their undo:** 119 images of seven release tags older than the running one removed (15 → 55 GB free; undo: pull from GHCR);
  the GHCR build of `release/plan-63` (run 47501607471, 13 min 12 s, 17 images, Trivy-clean, signed); the deploy of `61d2711d4d20`, first
  attempt, 428 s (pull 132, up 195 with the bootstrap 79 and the Keycloak reconcile 31 with no change, healthy 19); the smoke 50 pass,
  0 fail, 1 warn (the client-side port check). Downtime about 3 min 15 s. Undo: `scripts/vps/deploy.ps1 -Rollback` (possible, not advised).
- **The migrations' result:** the six SEP063 migrations applied once each by their migrator roles (`migrationsAppliedTotal` 6), each the
  last of its context; their data step changed nothing on the demo (no compensating saga, no PLAN-62 leftover); FORCE back on.
- **After:** the eight pictures of the older plans 8/8 (nothing moved); `AC_SEP_63_vps_*` 5/5 first run; the 95 older server checks (PLAN-62's 90 and its own five; each alone, 09:29:40Z →
  11:34:59Z) **91/95** at first; `AC_UX_67`'s tour (`net::ERR_NETWORK_CHANGED` from this machine) and `AC_WF_46_vps_the_sweeps_run` passed
  rerun alone (as PLAN-62's); the two left are PLAN-61's and PLAN-62's known ones — `AC_POL_47`'s migration (its local before-file left with
  the Windows machine) and `AC_POL_49`'s migration (PLAN-59's template drafts). The smoke `-RequireIntegrationWiring` 50 pass, 0 fail, 1 warn.
  The demo ends healthy on `61d2711d4d20`, 49 GB free.
- **Rollback note:** the previous tag ignores the new columns and table but does not know `Compensating` or `PendingRequestsClosed`; no record
  on the demo carries either today (nothing was executed or cancelled there).
- **What the checks leave:** one dry run of the repair (nothing vacated), one refused cancel of a seed record with no saga (nothing changed),
  a record's page read. No user added or written; nothing executed, cancelled, compensated, resumed or rehired.

## 15. Changes for operators and API clients

- **The cancel of an executing separation:** `POST ui/hr-contracts/SeparationRecords/Cancel/{id}` (or the intervention's cancel), policy
  `HrContracts.Approve`, field `reason` of 20 characters or more → `Compensating`, then `Cancelled` when every party gave back its part.
- **`Compensating`** («قيد التعويض»): a new open status; **the post-completion issue** (`PostCompletionIssue`) with its intervention and
  `POST api/process-interventions/{id}/resolve` (`HrContracts.Approve`, antiforgery; the note in `reason`, 20 characters or more).
- **Rehire:** `Employee.RehireEligibility`, `LastSeparationRecordId`, `LastSeparationType`, `RehireReviewReason`, `RehireApproverId`,
  `RehireReviewedAt`; `POST ui/hr-core/Employees/RecordRehireReview/{id}` (`reason`, `HrManagementApprove`).
- **The repair:** `api/establishment/admin/vacate-separated` and `scripts/sep063-vacate-orphan-positions.ps1`.
- **The parties' new evidence:** `hrcore:vacated:{id}` / `hrcore:no-position` / `hrcore:reoccupied:{id}`, `contracts:leave=n:advance=m`,
  `contracts:compensated:…`; the flag `Compensated`; `ISeparationStepCompleted` retired; `ISeparationPostCompletionFaulted` added.

## 16. For the owner

- **The repair's list on the demo is empty:** the dry run as `hradmin` found no funded position occupied by a separated employee (the seeds
  vacated every leaver's position), so nothing needs applying now. Should one appear later:
  `pwsh -NoProfile -File scripts/sep063-vacate-orphan-positions.ps1 -GatewayBaseUrl https://<APP_DOMAIN> -CookieHeader "<hradmin's session>" -Apply`
  (it lists first by default; the CSV it writes is the undo list).
- **The 16 seed records `Executing` with no saga** cannot be cancelled by the system («فصل سابق لـ PLAN-63 — تعويض يدوي»): they are the
  demo's seed, undone by hand if ever needed.

## 17. Items other plans own, and defects for later plans

- **PLAN-64:** closing the previous episode's deductions after a rehire; the settlement's payment held until the clearance closes
  (`ISeparationClearanceStatusChanged`); a rehired employee's pay profile (the activation's applier copies forward the profile in force).
- **Wave 2:** a corrective decision to cancel a completed separation; the rehire review as an engine approval (G-IDA-09).
- **G-SEP-17:** the alert on a leaver who heads a unit or holds delegations.

## 18. Timing

- **Wall clock:** started 2026-12-04T23:23:44Z; P0 → 00:02Z; P1–P3 → 01:34Z; P4 → ~05:25Z (with the reference check and three product gaps);
  P5 → 06:24Z (images, migrator, stacks, review); P6 → 06:24Z; P7 → 08:55Z (three clone runs); P8 → 11:37Z; P9 and the merge after.
- **Stops:** one context compaction (~01:35Z); none from the owner. **Waiting for CI:** PR #66's two runs ran beside the server phase
  (09:32Z → 10:39Z, then the identity limit's run from 10:40Z), so no time was spent waiting on CI alone until the merge.
- **Builds:** 16 service images 23 min 16 s (+ HR.Contracts twice, 100 s and 67 s); the migrator 22 min 16 s; solution builds 8 min each
  (Debug, Release). **Stacks:** prod-like 13 min 38 s, lab 13 min 32 s. **AC-SEP-63:** run 1 5/8 (6 min), runs 2 and 3 8/8 (6 min 48 s
  each); in them hr-health-web stopped and started in b, c, g and h, idcard-web in c, records-archive-web in h, hr-contracts-web recreated
  with the one-minute overlay and back in c and h. **Deploy:** 428 s, downtime ~3 min 15 s; GHCR build 13 min 12 s.
- **Actions minutes (job-minutes):** run 47501540250 (cancelled by the next push) 232, run 47504797470 319, GHCR build 47; the run on
  `81be1631` and the post-merge run to add (the repository's minutes are not billed).
- **`scripts/plan-timing.ps1 -From 25 -To 67`** (local times; this plan's row before the merge):

```
PLAN-61      12 2026-12-03 14:55 2026-12-03 15:02 2026-12-04 02:12  False 11:10
PLAN-62      16 2026-12-04 11:12 2026-12-04 11:13 2026-12-05 01:45  False 14:32
PLAN-63      13 2026-12-05 02:23 2026-12-05 02:29 2026-12-05 13:39  False 11:10
```

## 19. Readiness note

- **PLAN-64:** the separation's deductions carry `SourceReference=SeparationRecordId={id}` and a compensation sets them `Rejected`; at a
  cancel a draft settlement is `Cancelled` and an approved or paid one faults (an intervention, never a reversal); after a rehire the previous
  episode is untouched; `ISeparationClearanceStatusChanged` is published by the finalized consumer at a cancel too.
- **PLAN-65:** the rerun of wave 1 sees nine parties (HR.Contracts first) and twelve items.
- **The fixture:** cards through IDCard's approval, the leaver's history and requests, the free BR1 position read; the class's allowances and
  the hire-made copy. **`AcSep63`'s place in CI:** group `compensation`, stage job `prodlike-compensation`, after `identity` in `order[]`.
