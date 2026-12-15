Started (UTC): 2026-12-15T10:28:30Z

# PLAN-73 progress — a movement's pay effect, applied once, through the salary-change applier (MOV-B)

## P0 — timing, keep-awake, preconditions, baseline (in progress)

- **Main folder:** `/home/omar/HRManagement` (the owner's Linux notebook).
- **Keep-awake:** `systemd-inhibit --what=sleep:idle --who=plan73 … sleep infinity`, PID 382429 (`artifacts/plan73/keepawake.pid`).
- **Power at P0:** `ACAD/online = 0` — **on battery** (said to the owner in one line); going on.
- **Network:** `getent hosts mcr.microsoft.com` answers. **Disk:** 233 G, 15 G free (94 %). **Load:** 2.13 at start; 8 CPUs; 15.7 GB RAM, 4.5 GB free, swap 3.0/4.0 GB used.
- **Preconditions:**
  1. No other session running: `list_sessions` shows every other session `isRunning: false` (PLAN-72's, PLAN-71's and older; AiBro's). The process list holds idle Claude Code processes of earlier sessions (cwd HRManagement and AiBro) — idle, not running. Started on `docs/plan-72-merge-note`, in the main folder.
  2. `git fetch origin`: `origin/main` = `9b551e2a`, the merge of PR #78 is first in `git log origin/main --merges --oneline -6`.
  3. Working tree clean (only the new progress file).
  4. `ssh -o BatchMode=yes hrm-vps whoami` → `hrm`; ED25519 host key `SHA256:qWIfQls882KM/nQ99yV/WFU2Wk08t6DIb8o+pUMGsto` (unchanged). The demo runs `9aa0aade1d53` (17 release images counted by tag in `docker ps`, + Seq/edge/keycloak/postgres/rabbit/clamav = 22 containers).
  5. `gh`: active account `omar2def`; `omardefdev` (owner, push rights) and `omardefdev-gif` signed in with `repo`, `workflow`. Pushes use the owner account's token per command; the active account is left as it is.
- **P-1:**
  - branch `feature/plan-73-mov-financial-effect` from `origin/main` (upstream unset so nothing pushes to `main` by mistake);
  - PLAN-72's merge note cherry-picked (`66503adc`), then `docs/plan-72-merge-note` deleted (its content identical on this branch);
  - **the plan file `docs/acceptance-plans/PLAN-73-*.md` is nowhere** (not on `origin/main`, on no local or remote branch, on no open PR's head): **this prompt is the specification**;
  - the prompt was pasted into the session: written to `docs/acceptance-plans/execution/PLAN-73-AGENT-PROMPT.md` and committed (`4d2c04e6`).
- **Open PRs (not touched):** #68 (FIX-WF46J), #42, #40, Dependabot's #2–#23.

### Demo readings (read-only, 2026-12-15T10:36Z, psql over ssh as the database superuser; `artifacts/plan73/demo-p0-*.txt`)

- `payroll_db`, agency `…0001` (the only one):
  - `PayrollAdjustments`: 171 rows, sum 18,000.00 — **none** whose reason starts with «نقل من», «تسجيل نقل», «بدل انتداب» or «انتداب لدى»;
  - `EmployeePayProfileHistories` with `ChangeReason LIKE 'Transfer-%'`: **none**;
  - `PayProfileChangeRequests`: 23, all `Source=1` (Api) `State=4`;
  - grades: 1 scale, 10 grades, all with a base (180,000 – 1,200,000); 425 active profiles, **all with a grade**;
  - runs (Regular): 1 Calculated, 5 Posted (frozen), 1 Approved (frozen), 41 Cancelled;
  - `SecondmentAllowancePercent` = **0.00 in every configuration** (the active `LAW_50_2004`, the inactive `CIVIL_SERVICE_2026`, `LAW_53_2021`, 22 `LAW_50_2004_CHK54` drafts); rounding `AwayFromZero`, 2 decimals.
- `hr_movements_db`, agency `…0001`:
  - transfers: 10 Pending, 70 Approved (50 of them `IsCancelled`), 10 Rejected — **no executed transfer**;
  - secondments: 4 Pending, 4 Approved, 8 Active, 4 Closed (12 activated by the demo seed, never through the saga);
  - `TransferFinancialImpacts`: 20 rows (salary 495,000, allowance 105,500, all with notes «أثر مالي ضمن سلم الدرجات» ×16 and «انخفاض بدلات مرتبط بالوحدة المصدر» ×4), on 20 Approved (not cancelled) transfers, each with a seeded execution record «تم تنفيذ النقل وتحديث الملاك» — **the demo seed's rows**, neither the execution's nor the free page's; none reached Payroll;
  - `MovementExecutionRecords`: 20 for transfers, none for secondments, loans or promotions.
- **The list for the owner (demo):** nothing was applied twice or at all — no movement adjustment, no transfer snapshot; the old secondment handler would have paid 0 (the percent is 0.00).

### Baseline (`reports/plan73-baseline.md`)

- Build 0 errors (508 s); the plan's unit filters 380/380 (11 s).
- **0.3 reproduced on PostgreSQL** (`Mov073TransferPayEffectPostgresTests`, 3 tests, red on `9b551e2a` for the reason, 44 s incl. build 62 s): transfer → base 500,000 (+100,000 in place), 4 adjustments = 100,000; secondment → 4 adjustments = 80,000; compensation → nothing undone (450,000 and 50,000 paid).
- Two read-only inventories (subagents, ~10 and ~12 min) — summarized in the baseline.
- **P-6's reading:** one version per employee per run, the *active* one, paid for its own window; a version starting after the period is paid the whole month → decision: P-6's «one version» branch (inside a month → from the next month's first day, the rest pending), and the run's snapshot takes, for an active version starting after the period, the version it replaced when that one was in force on the period's last day (narrow fix in P1, so a mid-month transfer is not paid the new base for its whole month).
- Duration of the baseline's reproduction and readings: 10:36Z (demo) → 12:10Z.

Finished (UTC): 2026-12-15T12:12:00Z

## Decisions (P0)

- **Phase boundaries:** the contract members a party command needs to carry the decision's date and the target grade come in P1 with the service (P1's prescribed Postgres test needs the target grade); P2.1 keeps the earlier-version handling, its counter, the saga's members and the inventory.
- **No active profile, no target grade:** «no change» with a reason (nothing is paid, so the transfer's HR side is not blocked); with a target grade the estimate refuses (the approval cannot pass) and the party faults.

## P1 — one point of application, through the applier (done)

- Commit `ba8fadb3` (49 files). Payroll: `MovementPayEffect` + `MOV073_MovementPayEffects` (ENABLE+FORCE, unique `(TenantId, MovementType, MovementRequestId)`, request columns `ProposedOrgUnitId`, `ProposedRegimeCode`, `ClearsRegimeCode`); `MovementPayRules`; `MovementPayPlanner`; `MovementPayEffectService`; the applier's `StageSystemChangeAsync` with unit/regime (kind `Placement`); the consumers; old handlers removed; the run's version selection (`PayrollRunProfileSelection`); metrics meter `HRManagement.PayrollMovements`; contracts by addition (IExecuteTransferParty v3, IStartTransferSaga v3, ITransferExecuted v4, IExecuteSecondmentParty v2, IStartSecondmentSaga v2, IMovementPayEffectApplied v1); inventories (publisher, rel-compat, policy rules); `syr003-validate.ps1` accepts v3/v4.
- **Decisions:** the claim inserts the row first (EF's own savepoint inside the consumer transaction; a lost race reads the winner's committed row); the compensation's claim is by row count (`ExecuteUpdate`, an in-memory fallback for unit tests only); a grade change is never applied without the stored estimate, the same grade or none needs none; no active profile without a target grade → «no change»; the save helper is named `SaveChangesOnceAsync` (it is a `SaveChanges` and the outbox guard reads it so).
- **Tests:** unit filters 531/531; the whole unit suite: first run's test host crashed after 3,542 passed (load ~17, the summary printed above «Test Run Aborted» — not a result), rerun with `--blame`: 8,366 passed, 2 failed (`Pol049RulesInventoryTests` → inventory regenerated; `Syr003ServiceRegimeTests.Validate_script_passes` → the script pinned v3) — both fixed before the commit; `Mov073TransferPayEffectPostgresTests` 8/8 on PostgreSQL+RabbitMQ (58 s).

Finished (UTC): 2026-12-15T13:00:42Z

## P2 — contracts, the date applied from, the pending difference, the compensation (done)

- `1c3e0295` (P2.1): the saga keeps and passes the decision's date, the target grade and the approved estimate (party commands, final event); the secondment's start date (activation → saga → parties); one `hr_movements_db` migration `MOV073_TransferPayEffect` (saga columns, the request's target grade + stored estimate, the read model's columns with `Origin` 0 for existing rows and the filtered unique index). Fun003 asserts the new members.
- `57db0713` (P2.2): the pending report — `GET api/payroll/movement-retro-pending` (module read policy, paged, org-scoped by the employee's unit; `PayrollOrgScopeKeys` gains `MovementPayEffect`) and the page «الفروق الرجعية المعلّقة» with its nav link; the configuration page's note on the unused secondment percent. The generated scope walk seeds an effect per branch.
- P2.3 (the compensation) landed with the service in P1 (`Mov073CompensationTests`, the PostgreSQL class).
- Tests: unit filters 982/982; integration (Mov073, Fun003, Iam053PayrollScopeHttp, Mov072, MassTransitConsumerTests, Msg040MovementsPublishOrder) 43/43.

## P3 — the estimate before the approval, the execution without amounts (done)

- `3c985b23` (31 files). Payroll's `MovementPayPreviewInternalController` (`api/internal/movement-pay-preview` + `/grades`) under `ServicePolicies.PayrollMovementPreviewS2S` (scope `payroll.movement-preview`, HR.Movements alone); the wiring matrix, compose, k8s, `docs/SERVICE_WIRING_MATRIX.md` (rendered). HR.Movements: `MovementPayEstimateClient` (5 s, no cache), the target grade on create/edit, the estimate stored with the approval (refused when unavailable or out of bounds), the panel's estimate + the manual exception's text, `Execute(id, shownConflicts)` without amounts, `TransferFinancialImpactsController` read-only (Create → 404, scoped, off the org-scope allowlist), the read-model consumer (agency-bound list), the demo seed writes no impact (its draws kept).
- **Decisions:** the realm import is git-ignored (generated from the wiring matrix by `sync-keycloak-dev-realm.ps1`; the demo's realm by the deploy's reconcile) — the matrix is the source. The estimate client is an optional trailing constructor parameter (tests that build the controller keep working; a missing client = unavailable). HR.Core keeps dating its records by `ExecutedAt` (the decision's date for HR records is MOV-D's).
- Tests: unit filters 796/796 (wiring, scope, text, policy, gateway guards included); integration 65/65 (incl. `Mov073PreviewRouteHttpTests`, Mov072 PostgreSQL with the new `Execute`).

Finished (UTC): 2026-12-15T13:41:29Z

## P4 — AC-MOV-73, the older tests, the server checks, the documents (done)

- `AcMov73FinancialEffectTests` (3 files: helpers, scenarios a–f, grade/intervention/report helpers) — prodLike **main**, `required: true`; its own hires through the hire saga (`AcceptanceLeaverFixture.HiredAsync`), 6 hires (73c and 73f reuse one employee across their parts, as AC-MOV-72a does).
- **Decisions:**
  - one class on the main stack, no `AcMov73SettledMonthTests`: d's settled month is the seed's last posted regular month (2026-07 on every acceptance stack: a regular run covers everyone), by a new registry rule `seed-settled` (read, never run; the class creates no run);
  - the stale estimate (73c) is made by a **two-person change of the class's own grade** (PayrollReferenceChanges: create M73-…, raise its scale value, delete it at the end) rather than a manual salary change — on prodlike-main AC-IAM-53 may leave the current month frozen (its registry entry), which would refuse a manual change dated this month; the grade path holds in any class order. After the fault the intervention is cancelled (HR.Movements' API) and the grade deleted;
  - b and f publish the saga's own messages on the broker (`AcceptanceMessagingHelper.PublishMovementMessageAsync`): a resume's resend, the final event again, a late acknowledgement, the compensation command — a transfer cannot be compensated from a page after its execution (the baseline);
  - the expected start and pending amount are computed by the test from the database (the applier's settled-month definition re-read in SQL), not assumed.
- `AcMov73VpsChecks.cs` (read-only, 4 checks): migrations + index + forced row security; since the deploy (payroll-web's start) no movement adjustment and every active version has its change request; the missing-effect counter has no sample; the free impact's page 404, the pending report and page 200.
- Registry entry AC-MOV-73 (`seed-settled`), ci-scope row, ac-ownership row. `pay059-validate.ps1` PASS.
- Documents: `PAYROLL_SALARY_CHANGE.md` (§13's two bullets, §14, new §15), `FUN_003_EXCEPTION_PATHS.md`, `FUN_003_RECONCILIATION_CHECKLIST.md`, `FUN_003_VERIFICATION.md`, the gap study's «الحالة» lines (G-MOV-04, G-MOV-07 partial, G-MOV-12; journey row 6), `PAY_001_GAP_STUDY.md` (G-PAY-13), the FUN-003 card's PLAN-73 bullet; PAY-001 is one of the sixteen cards — its status/evidence/run lines untouched, one new bullet under «أدلة الإغلاق». Run ids added after CI.
- Older tests (P-12): no E2E tour posts the removed fields; no server check reads a movement's marker; `acceptance-verify.ps1` has no impact count; `DemoMovementsSeeder` writes no impact (draws kept) — done in P3.
- Tests so far: acceptance meta 18/18; unit meta 162/163 → the skip-pattern guard wanted the traits on the scenarios file (fixed); the whole unit suite 8,378/8,378.
- The reference check (subagent) found: M1 — the planner refused a second transfer of one employee in one month (its date before the first one's version, which starts on the next 1st) → the planner's own date refusal removed; the applier's check of the computed start stays; the pending stretch starts on the first day the employee was paid (a version in force or closed, never a placeholder). Two unit tests (`Mov073RunVersionSelectionTests`: two transfers in one month — both apply, the second replaces the first's version on its first day, November follows the chain, pending 1,400 for 10–30 Nov; the pending stretch from the first paid day). M2 — 73c's intervention was read before the fault path wrote it, and `SagaEndAsync` stops at AwaitingIntervention → poll the Open row, then Cancelled itself. R1 — 73b reads the counter's delta (other classes share the process). R2 — the server checks find payroll-web by its compose labels (`ContainerOf`), not by a fixed name. R3 (POST 404) holds.
- 2026-12-15T14:57Z: the notebook on battery (17 %, discharging) — commit early, no heavy job until on mains.

- 2026-12-15T15:05Z: battery 8 % (still discharging, never on mains since 14:57Z): the unit build (started 14:59Z) stopped by its PID before a power-off; P4 committed (`916a8a8d`) and the §15 line amended in.

- 2026-12-15T15:43Z: the notebook rebooted (power-off at the battery's end); the owner plugged it in («Plugged in, resume»). After the boot: mains 1, battery 36 % charging; keep-awake restarted (PID 21773, `artifacts/plan73/keepawake.pid`); the image helper re-created in the new scratchpad; the owner's dev containers came back on their own (not touched). The unit build restarted at 15:47Z.

- Known limit (for the final report): the pending difference is measured from the active version's base, which makes consecutive transfers add up exactly (each records its own step). A future-dated change of another source (a manual raise from the next 1st) that is active when a back-dated transfer executes would make the transfer's pending under-count that raise's step for the days before it; the report is recorded, never paid, and PAY-H recomputes before paying.

- 15:47–16:05Z after the reboot: unit build 0 errors (4 min 12 s); unit filters (Mov073, Pay059, PayProfileWriters, Iam053, Syr008, Pay055, Fun003) **427/427**; acceptance build 0 errors (27 s); acceptance guards 18/18; unit guards 163/163; `pay059-validate` PASS (the registry entry AC-MOV-73 / rule `seed-settled` had not reached the file before: added); `sep064-validate` PASS. **P4 done** (amended into its commit).

## P5 — the local stacks, the validators, the review (done)

Started (UTC): 2026-12-15T15:55:00Z

- Mains power, battery charging; load 5.5; no `rustc`; disk 14 GB free. PLAN-72's `hr-migrate:local` (afa32f49-dirty, 5 GB, no container) removed by its id; PLAN-72's 16 service images listed in `artifacts/plan73/p5-old-images.txt` (removed by id once replaced). The build cache (12.6 GB) is left alone.
- The helper now holds every built image and the two .NET bases with a sleeping container (`plan73-hold-*`, `--network none`), as PLAN-71 learned.
- 15:54–16:20Z the 16 service images (labelled 74edb8c3-dirty: the progress file was being edited), each held by a sleeping container `plan73-hold-<service>`: 56–183 s each (hr-core 183 s, payroll 122 s). PLAN-72's 16 images removed by id as each was replaced. Disk 14 → 7 GB: this repository's stale Release outputs (3.2 GB) and its Debug outputs except the acceptance project's removed; **the owner approved** «Prune old cache» (asked 16:0xZ, answered before 17:58Z): `docker builder prune --filter until=20h` reclaimed 2.55 GB.
- The migrator failed three times under `docker build` (the legacy builder: no buildx here; `COPY --exclude` unsupported) → built with `docker compose build` from a one-service file in the scratchpad (SDK `hrm-local-dotnet-sdk:10.0.400`, runtime `mcr.microsoft.com/dotnet/aspnet:10.0`, held by `plan73-hold-base-aspnet`), started 17:58:33Z.
- Two scope-count pins (`Ops039KeycloakRealmImportTests`, `AcOps39KeycloakDataProtectionTests`) 10 → 11: this plan adds `payroll.movement-preview` (PLAN-72 met the same pin).
- **The independent review** (one fresh read-only agent, 15:58–16:10Z, given the spec and the diff only). Findings and what was done:
  1. *High* — a cancel after Payroll's step was sent but not acknowledged (a timeout; a resume's command still queued) compensated only the acknowledged parties: Payroll's late change stayed. **Fixed:** the saga's compensation also sends Payroll its compensation whenever its step was sent (Payroll's row makes either order safe); integration test `TransferSaga_Cancel_AlsoCompensatesPayroll_WhoseStepWasSentButNotAcknowledged`; AC-MOV-73c now reads Payroll's «nothing applied» row after its cancel.
  2. *Medium* — the compensation would supersede a raise asked for or scheduled on the transfer's version (the applier supersedes open requests of the version it replaces). **Fixed:** such a request is a later change → «تغيّر ملف الأجر بعد النقل…» (unit test). The forward transfer superseding open requests of the version it replaces is the applier's own rule for a system change (PLAN-53) — kept and documented.
  3. *Medium* — a compensation dated into a month already settled at the transfer's pay would rewrite what was paid. **Fixed:** refused by name «التعويض يمس شهراً محسوماً في الرواتب؛ يحتاج مراجعة يدوية» (unit test).
  4. *Low–medium* — a profile storing 0 (paid its grade's value) recorded «before 0», and its compensation faulted. **Fixed:** before/after record the paid base; the compensation restores it explicitly (unit test).
  5. *Low* — the pending amount uses one base for the stretch: kept as a known limit (recorded, never paid; PAY-H recomputes).
  6. *Low* — after a stale-estimate fault and its cancel the request stays executed: documented (a new request, a new approval).
  7. *Low (hardening)* — a Pending row is claimable only because the consumer's transaction rolls a refusal back: kept (the consumers always run inside it; PostgreSQL tests cover concurrent delivery); noted for the report.
  8. *Low* — the target grade was looked up on the decision's date, the pages list today's: **fixed** — the grade in force when the new version starts (unit test).
  9. *Test* — 73e counted every impact row while other scenarios' rows may land: **fixed** — rows typed by hand only (Origin 0).
- Review fixes committed (`75d70934`); payroll-web and hr-movements-web rebuilt from it (73 s, 101 s, labelled 75d70934); the migrator (built from 74edb8c3: no migration changed since) kept. Disk: the failed legacy build's intermediate image (1.6 GB), PLAN-72's replaced RabbitMQ image and the migrator's build-stage cache record (3.9 GB, made by this session's build) removed by id → 7.8 GB, 5.3 GB after the two images.
- Hold containers carried the images' compose labels (project hrm-acceptance, service X): the classes find a service's container by those labels, so every hold was re-created with `com.docker.compose.project=plan73-hold` (helper updated).
- **Stack 1 (prod-like, -NoBuild): 18:24:24 → 18:38:40Z (14 min 16 s), verification Pass.** Acceptance and E2E projects built (Debug). The chain `artifacts/plan73/p5-chain1.log` started: journey, AC-INT-37, AC-MOV-73, AC-06, AC-MOV-72, AC-IAM-50, AC-IAM-53, AC-MSG-40, AC-06 again (one at a time, 30 min limit each).
- Chain try 1 (18:40Z) stopped: the runner had not exported the gateway client's secret and the database passwords from `.env` (as `acceptance-run-all.ps1` does) — every class failed at its first token, nothing written; runner fixed.
- **Chain try 2 (18:41–18:52Z) on stack 1:** journey 1/1 (40 s); AC-INT-37 8/8 (152 s); **AC-MOV-73 5/6** — 73c failed in the class's own helper (`reason[..48]` on a 47-character text for step «73c3»); AC-06 1/1 twice; AC-MOV-72 6/6 (45 s); AC-IAM-50 5/5 (158 s); **AC-IAM-53 3/5** — 53a «calculating the month's run answered 500», 53d blocked by it; AC-MSG-40 8/8 (109 s).
- **AC-IAM-53a's 500 is this plan's defect:** `PayrollRunInputSnapshots.ProfileVersion` is varchar(128); the text (`ComputeProfileVersion`) wrote the end date in round-trip form, empty for the active versions a run read before; P1's selection makes a month before a transfer's version read the closed version it replaced → 134 characters → `22001 value too long` → the run's start answered 500 (AC-MOV-73's hires had versions from 1 January). **Fixed:** the end written as a date (a version in force keeps exactly its old text; the longest closed text is 125). Unit test (length, and the old text unchanged) and a PostgreSQL test (`The_month_before_a_transfers_version_snapshots_the_closed_version_it_replaced`). The class's helper fixed too (`ChangeReason`).
- 18:53Z stack 1 reset (`acceptance-reset.ps1`: its containers and volumes only; the holds are labelled plan73-hold). payroll-web rebuilt from ad1ecaf9 (99 s). This session's first image build's 82 cache records (15:54–16:20Z, nothing else built here since) pruned by id: 3.7 → 11 GB. **Stack 2** (fresh, prod-like, -NoBuild) started 18:55:46Z.
- **Stack 2 ready 18:55:46 → 19:09:50Z (14 min 4 s), verification 69/69 Pass. Chain 2 (19:11:09–19:22:19Z), every class green: journey 1/1 (45 s); AC-INT-37 8/8 (166 s); AC-MOV-73 6/6 (122 s: a 11 s, b 20 s, c 39 s, d 11 s, e 12 s, f 20 s); AC-06 1/1 (9 s); AC-MOV-72 6/6 (28 s); AC-IAM-50 5/5 (151 s); AC-IAM-53 5/5 (28 s — after AC-MOV-73 on the same stack: the snapshot fix holds); AC-MSG-40 8/8 (108 s); AC-06 again 1/1 (12 s). 41/41.** Evidence under `artifacts/plan73/runs/s2-*` (never committed).
- Stack 2 end checks (read-only, 19:23Z): 15 services `/health/ready` 200 and `/metrics` 200, no `db_command_without_tenant_total` sample, no «ran with no agency» line; payroll-web: no `movement_pay_effect_missing_total` and no `movement_legacy_message_total` sample. payroll_db: movement adjustments 0; effects Transfer Applied 7 (+1 compensated), NoChange 2 (+1 «nothing to undo» — 73c's cancel), Secondment NoChange 2; applied transfer/correction requests without their version 0; `Transfer-` snapshots 0; pending rows 3 (270,967.73, recorded, unpaid); no effect without an agency (`artifacts/plan73/p5-stack2-*.txt`).
- `acceptance-verify.ps1` after the runs: 41/69 — as in PLAN-72: the seeded counts differ by the rows the classes add, DATA-EMP-STATUS/SITES/TENANT-VOLUMES from the same rows, BASELINE-02 (the gateway's audit is not empty after runs), and the integrity checks PLAN-68 recorded as pre-existing: TENANT-01/02 = 8 hr_core_db.AuditLogs rows with an empty agency (recruitment's CreateCriteriaVersion ×7 and DeclareCoi ×1: the journey and AC-MOV-73's six hires through recruitment; code this plan does not touch), REF-01 = AC-INT-37c's card requests for its random employee.
- 19:23Z stack 2 reset. **Stack 3 (the cycle stack: fresh prod-like) 19:23 → 19:37:01Z, verification Pass.** The session then stopped for about two hours (resumed 21:44Z; mains power, the stack still up, disk 9.7 GB); AC-PAY-59 started 21:45Z.
- **AC-PAY-59 1/1 on the cycle stack (21:44:34–21:51:07Z, 6 min 33 s)**; stack 3 reset. **Stack 4 (settlement) 21:51 → 22:05:21Z, verification Pass; AC-SEP-64 9/9 (22:05:21–22:09:03Z, 3 min 42 s)**; stack 4 reset (no hrm-acceptance container or volume left).
- QA-066: the prodlike job took 40 min on PR #78; AC-MOV-73 adds about 3 min on a runner: 1.5 × 43 ≈ 65 < 85 — the limits unchanged, a note in `ci.yml` beside PLAN-71's.
- Validators (files only, 22:10–22:14Z): iam050..053, lva057, pay054, pay055, pay056, pay058, pay059, sep060..064, ux067, syr001, syr003, int037-wiring-check, v1-doc-truth-validate, pol049 (-SkipTests), vps/lint-compose — **all exit 0**; the rewritten testdata/syr00{1,3,8}/out restored.
- Unit build 0 errors (4 min 20 s); the plan's filters and the guards (Mov073, Pay059, PayProfileWriters, Iam053, Syr008, Pay055, Fun003, Pay003, Pay056, Qa066, CiStepsParity, AcceptanceSkipPattern, ScriptInvocation, VpsCheck, InterfaceTextGuard, GuardSelf, OutboxPublishOrdering, ProductionWiring, Sep063Saga, SagaPartyCompensation) **901/901**.
- The Release build (-warnaserror) and the full Testcontainers step are steps of the local CI run in P6 (`scripts/ci/steps.json`): run there once, not twice.
- origin/main 9b551e2a unchanged (contained).

Finished P5 (UTC): 2026-12-15T22:16:00Z

## P6 — CI locally in a fresh clone, the release branch, the PR (in progress)

Started (UTC): 2026-12-15T22:16:00Z

- **The local CI steps on 6ec83836** (fresh `git clone --local` at /home/omar/plan73-ci-clone, 22:16:35–23:19:49Z, 63 min; compiler servers and node reuse off, `dotnet build-server shutdown` first): **93 passed, 1 not run** (`Verify Docker builds`, by `--skip`: CI builds every image), `ok: true`, no dirty tracked file before the steps — Release build -warnaserror; unit **8,385/8,385** (9 min 8 s, no abort); architecture 447/447; integration in-memory 726 + 4 skipped; **Testcontainers 432 + 1 skipped** (18 min 56 s; the skip needs `HRM_MIGRATE_IMAGE`, as PLAN-71/72) — with the new PostgreSQL snapshot test, the saga test and the scope pin of 11. The steps rewrite `docs/qa/*registry*.json` and `testdata/*/out` in the clone (generated from runs; not committed). Summary kept in `artifacts/plan73/p6-ci-local-summary.json`; the clone removed (disk 5.3 → 10 GB).

## Next step

P6: the local CI steps in a fresh `git clone --local` (compiler servers and node reuse off, `dotnet build-server shutdown` first; skip `Verify Docker builds`), then prepush, release/plan-73 = origin/main + this branch `--no-ff` + `reports/plan73-pr.md`, push with the owner's token, `gh pr create`, wait for the checks.

## Next step (old, P3)

P4: `AcMov73FinancialEffectTests` (prodLike main: a, b, c same-grade/bounds/stale-by-own-grade, d via the seed's posted 2026-07, e, f by the saga's own compensation command on the bus, the secondment) + registry entry (new rule `seed-settled`), ci-scope + ownership; `AcMov73VpsChecks.cs`; the older tests/seeds/checks of P-12; documents; the reference check (subagent); unit suite whole.

## Next step (old, P1)

P2: the saga's members (HR.Movements state + `IStartSecondmentSaga.StartDate` at activation — edited, uncommitted), the one `hr_movements_db` migration (saga columns, the request's target grade and stored estimate, the read model's columns), the pending report (`GET api/payroll/movement-retro-pending`) and its page, tests; then P3.

## Next step (old, P0)

P1: `MovementPayEffect` + migration `MOV073_MovementPayEffects` (and the request's unit/regime columns), `MovementPayRules`, the applier's staging path with the unit and the regime (kind `Placement`), `MovementPayPlanner`, `MovementPayEffectService`, the consumers, the old handlers removed, the run's version selection, the tests.
