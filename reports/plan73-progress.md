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

## P6 — CI locally in a fresh clone, the release branch, the PR (done)

Started (UTC): 2026-12-15T22:16:00Z

- **The local CI steps on 6ec83836** (fresh `git clone --local` at /home/omar/plan73-ci-clone, 22:16:35–23:19:49Z, 63 min; compiler servers and node reuse off, `dotnet build-server shutdown` first): **93 passed, 1 not run** (`Verify Docker builds`, by `--skip`: CI builds every image), `ok: true`, no dirty tracked file before the steps — Release build -warnaserror; unit **8,385/8,385** (9 min 8 s, no abort); architecture 447/447; integration in-memory 726 + 4 skipped; **Testcontainers 432 + 1 skipped** (18 min 56 s; the skip needs `HRM_MIGRATE_IMAGE`, as PLAN-71/72) — with the new PostgreSQL snapshot test, the saga test and the scope pin of 11. The steps rewrite `docs/qa/*registry*.json` and `testdata/*/out` in the clone (generated from runs; not committed). Summary kept in `artifacts/plan73/p6-ci-local-summary.json`; the clone removed (disk 5.3 → 10 GB).
- The pre-push gate wanted the local CI summary of HEAD itself (6ec83836 ≠ the release HEAD; only `reports/` differ): **the local CI steps again on release/plan-73 1b56b51a** (23:22:49Z–00:27:40Z, 65 min): 93 passed, 1 not run, `ok: true` — unit 8,385/8,385, architecture 447, integration 726 + 4, Testcontainers 432 + 1. **Pre-push PASS** (gitleaks, actionlint, cilocal, forbidden, nonprod, signatures).
- release/plan-73 = origin/main 9b551e2a + the feature branch `--no-ff` (21cd8976) + `reports/plan73-pr.md` (1b56b51a). **Pushed 00:28Z** (the owner's token for that command through a credential helper reading it from the environment; the active gh account unchanged). **PR #79** https://github.com/omardefdev/HRManagement/pull/79, MERGEABLE, checks running.

Finished P6 (UTC): 2026-12-16T00:29Z

## P7 — the demo: backup, picture, GHCR build, deploy, server checks (done)

Started (UTC): 2026-12-16T00:30Z

### Server changes and undo commands

- 00:30:06–00:43:37Z **GHCR build of release/plan-73 (1b56b51a4c4b): deploy.yml run 49683944396 (action=build) — success** (20 jobs, 13 min 31 s). Undo: none (images in GHCR).
- 00:30:38–00:31:22Z the backup by the service (`docker exec hrm-backup backup-now`): run 20261216T003038Z ok, **snapshot e1cc52b3 (verified)**, 18 databases, 16 volumes; off-site not configured (D-OPS-5); retention kept 41, removed 0. `verify-backup-catalog.sh`: backup-nightly OK (e1cc52b3), backup-offsite NOT-CONFIGURED, OK. Undo: none (a backup).
- 00:32Z the demo before (read-only, `artifacts/plan73/vps/demo-before.txt`): payroll_db adjustments 171 / 18,000.00, movement adjustments 0, `Transfer-` snapshots 0, 425 active profiles, change requests 23 (all Api/Applied), runs as P0, 39 migrations (last OPS069_KnownTenants); hr_movements_db transfers 10 pending / 70 approved (50 cancelled) / 10 rejected, none executed; secondments 4/4/8/4; financial impacts 20 (the seed's); 21 migrations (last MOV072) — **as P0**.
- 00:33–00:38Z the picture's baseline (`refresh-picture.ps1 -Baseline -DeployTag 1b56b51a4c4b -Label before-deploy -NoBuild`, RUN_ACCEPTANCE=true): running 9aa0aade1d53, 40 values, 512 tables (`artifacts/vps/picture.env`). Undo: none (read-only).
- **00:44:04–00:53:58Z `scripts/vps/deploy.ps1 -Tag 1b56b51a4c4b`: exit 0 (594 s)** — pull 275 s, bootstrap 85 s, keycloak-reconcile 42 s with **3 changes** (scope `payroll.movement-preview` created, its audience mapper `audience-api-payroll`, the optional scope linked to `svc-hr-movements`; every other scope and client unchanged; realm security fields unchanged); deployed 1b56b51a4c4b (previous 9aa0aade1d53); 17 release images on the tag, every container healthy (Seq has no health check). Smoke: **51 pass, 0 fail, 2 warn** (backup-offsite, D-OPS-5); `svc-hr-movements` token issued with `hr-core.lookup hr-contracts.lookup payroll.movement-preview`. Undo: `scripts/vps/deploy.ps1 -Rollback` (back to 9aa0aade1d53); the data's way back is snapshot e1cc52b3.
- 00:55Z the demo after (read-only, `artifacts/plan73/vps/demo-after.txt`): payroll_db 40 migrations (last `20261215121438_MOV073_MovementPayEffects`), `MovementPayEffects` 0 rows, its unique index in place, ENABLE+FORCE row security; hr_movements_db 22 migrations (last `20261215130135_MOV073_TransferPayEffect`); **every other number identical to before** (adjustments 171 / 18,000.00, movement adjustments 0, 425 profiles, the movements by status, the 20 seeded impacts).
- 00:56Z the server checks started (`artifacts/plan73/vps/list.txt`, 133: PLAN-72's 129 in its order and this plan's four after PLAN-72's three; one at a time, `--blame-hang-timeout 20m`, 30 min limit, stdin closed; results in `artifacts/plan73/vps/chain.log`). This plan's four are read-only.
- 01:01Z server check 11 (`AC_MOV_73_vps_since_the_deploy…`) failed in the check itself: «Sequence contains no elements» — the demo has run no movement since MOV073, `min(CreatedAt)` is null, `coalesce(…, '')` printed an empty line and the helper drops empty lines. Fixed (`'none'`); format check, a compile to a separate folder (the chain loads the Debug build), the whole unit suite at low priority 8,385/8,385; **commit 257026b2 pushed to release/plan-73 at ~01:25Z** (test-only: no image changes, the demo stays on 1b56b51a4c4b); the check reruns alone after the chain. Checks 10, 12, 13 (this plan's other three) passed.
- 01:50Z check 55 (AC-OPS-39e) failed: «kcadm get failed» with an empty answer (the transient admin container). 02:09Z check 66 (AC-PAY-56 runs screens) failed: «runs: HTTP 500», «run-draft-with-its-acts: HTTP 500» — the gateway's OIDC challenge could not reach Keycloak (`Connection refused (keycloak:8080)` at 02:08:21–29Z): **the demo's Keycloak restarted at 02:07:47Z** (exit 0, not OOM-killed, restart policy `unless-stopped`, RestartCount 1, healthy again by 02:11Z; payroll-web logged no error). Cause not visible (no docker journal entries; its 1 GiB limit is tight, as recorded before). Both rerun alone after the chain.
- **PR #79's run on 257026b2: ci 49690821611 (01:13:50–02:23:35Z, 70 min) — GREEN, 21/21 checks** (CI 49m29s, CodeQL 19m51s, Acceptance images 18m13s, E2E 14m44s, lab-main 21m38s, lab-rest 18m46s, leastpriv 8m32s, meta 48m40s, **prodlike 43m06s — main group 130/130** (PR #78's 124 + AC-MOV-73's six), prodlike-cycle 19m19s, prodlike-final 44m41s, prodlike-identity 25m55s, prodlike-policy 13m09s, prodlike-restore 17m58s, prodlike-settlement 13m41s, prodlike-v1 22m46s, Gitleaks, HARD-001, the reuse check, the dedupe job); hardening-check 49690821533 success. The first run on 1b56b51a (ci 49683911131) was cancelled by the fix's push.
- 02:49Z check 105 (AC-WF-46 sweeps) failed «No cycle of the CardRequest sweep in the log of idcard-web» — as in PLAN-72's chain (the log window), rerun alone after the chain. 02:50Z check 107 (AC-SEP-62 directory sync ready) failed `notReady` 1: the one «Keycloak directory sync not ready» line of auth-directory-web is at 02:07:53Z, six seconds after the demo's Keycloak restarted (the check counts since the container started, so a rerun sees it again; no service is restarted to clear it).
- **The chain's end (00:54:54 → 03:13:38Z, 2 h 19 min), 133 checks: 120 passed, 6 skipped, 7 failed.** Skipped, as PLAN-72 recorded them (data or off-site): AC-MOV-72's executed-transfer check (the demo has none), AC-IAM-50 step two, AC-UX-67 destructive form, AC-WF-43, AC-WF-44, AC-OPS-70 off-site (D-OPS-5). Failed: this plan's writers check (fixed in 257026b2), AC-OPS-39e and AC-PAY-56 screens (the demo's Keycloak restart at 02:07:47Z), AC-WF-46 (no sweep cycle yet in the log), AC-SEP-62 (the «not ready» line of the restart), and AC-OPS-69 ×2 (known, the owner's posture, D-69-4). AC-OPS-39f (03:05:42–03:12:38Z) recreated every service; all running and healthy after (17 on the tag).
- **03:14–03:22Z the reruns alone** (acceptance rebuilt with 257026b2): AC-MOV-73 writers **Passed** (28 s); AC-OPS-39e Passed (63 s); AC-PAY-56 runs screens Passed (268 s); AC-SEP-62 Passed (17 s; AC-OPS-39f's recreation had restarted auth-directory's log); AC-WF-46 Passed (23 s) once both sweeps had logged a cycle after the recreation (03:21:36Z, 03:21:5xZ). **So: 125 passed, 6 skipped (data or off-site), 2 failed known (AC-OPS-69, the owner's posture).** Table: `artifacts/plan73/vps/table.md`.
- 03:23–03:27Z the picture after the checks (`-Label plan73-pass1 -NoBuild`): running 1b56b51a4c4b, 40 values, 513 tables. `-Compare before-deploy plan73-pass1`: 108 tables moved, **9 outside every declared scope — all the release's own or PLAN-71's job at a start:** `payroll_db.__EFMigrationsHistory` 39 → 40 and `MovementPayEffects` (new, 0 rows); `hr_movements_db.__EFMigrationsHistory` 21 → 22 and `TransferFinancialImpacts` 20 → 20 (the migration's new columns: all 20 `Origin` 0, no Payroll outcome, sums 495,000 / 105,500 unchanged); Keycloak `client_scope` 25 → 26, `client_scope_client` 86 → 87, `protocol_mapper` 103 → 104, `protocol_mapper_config` 586 → 590 (the reconcile's three changes); `hr_contracts_db.LeaveYearRuns` 12 → 16 (PLAN-71's year opening at HR.Contracts' starts: the deploy's at 00:53:16Z and AC-OPS-39f's at 03:12:49Z).
- 03:28Z `smoke.ps1 -RequireIntegrationWiring`: **51 pass, 0 fail, 2 warn** (backup-offsite, D-OPS-5).
- The committed `acceptance-evidence/` files the checks rewrote (40 entries) restored from git; their four new files moved to `artifacts/plan73/vps/evidence-extra/`; the MSG-040 replay file moved to `artifacts/plan73/vps/`. Nothing of evidence committed.

Finished P7 (UTC): 2026-12-16T03:30Z

## P8 — the merge and the final report (done)

Started (UTC): 2026-12-16T03:30Z

- Actions minutes before the report's push: PR ci 49690821611 403.1, the cancelled ci 49683911131 304.4, the GHCR build 49683944396 53.2, hardening-check 2.7 + 2.1 — about 766 job-minutes.
- 03:30Z the final report and the documents (`fd948297`) pushed to release/plan-73: **ci 49710559118 (03:30:29–03:53:33Z, 23 min, the PR's reuse of the green run) — GREEN, 21/21**; hardening-check 49710561077 success; merge state CLEAN.
- **03:54:14Z PR #79 merged by the agent (`gh pr merge 79 --merge`): merge commit `e383b5c65d4bb39a98f567981d4f6a6d7fedb9e4`.** `git switch main; git pull --ff-only`: main = origin/main = e383b5c6.
- main's push run ci 49713829707 (03:54:17–03:55:06Z): success — deduplicated (the dedupe job and the reuse check run, the rest skipped, as after PR #78); hardening-check 49713829793.
- **main's full run by hand: ci 49714072602** (`gh workflow run ci.yml --ref main`, 03:56:06Z). **Attempt 1: cancelled** — the «Acceptance images» job hit its 25-minute limit at 04:22Z: building `hr-backup`, the runner's fetch of the Alpine index failed («fetching https://cdn.alpinelinux.org/v3.25/main/x86_64/APKINDEX.tar.gz: TLS: unspecified error», 04:21:19Z), and the build's retry was cut by the limit; every stage then «left no result» and «Acceptance» failed. CI, CodeQL, E2E, Gitleaks passed. Plainly the environment: **`gh run rerun 49714072602 --failed` at 04:30:35Z (attempt 2)**, the same day.
- **Attempt 2 (04:30:35Z): cancelled again** — «Acceptance images»: the build took 23 min 40 s (04:30:47–04:54:27Z, no network error this time, a slow runner), the images saved, and the upload cut at 04:55:40Z by the 25-minute limit (the job took 17, 16 and 21.7 min on main's last runs, 18 min on PR #79). The session then stopped (~05:05 → 07:54Z). **Attempt 3: `gh run rerun 49714072602 --failed` at 07:55:49Z** (the same day). If the images job is cut again, its limit goes up by QA-066's rule through a small `fix/` PR from main.
- **Attempt 3 (07:55:49–09:00:51Z): GREEN — main's full run ci 49714072602 success**, every job: Acceptance images 18m47s, CI 32m49s, CodeQL 16m11s, E2E 14m36s, Gitleaks 1m12s, lab-main 24m34s, lab-rest 14m42s, leastpriv 7m55s, meta 8m59s, **prodlike 43m54s — main group 130/130 with AC-MOV-73a..f**, prodlike-cycle 15m15s, prodlike-final 45m22s, prodlike-identity 22m59s, prodlike-policy 16m13s, prodlike-restore 24m25s, prodlike-settlement 17m22s, prodlike-v1 18m25s, Acceptance 0m42s (attempt 3: 344.9 job-minutes). AC-MOV-73's evidence of record: the folder `AC-MOV-73` in this run's prodlike artifact (and PR #79's ci 49690821611).
- **Actions minutes** in all: before the report's push ~766; the report's PR run ci 49710559118 (reuse) and its hardening-check; main's push run 49713829707 (deduplicated, under a minute) and hardening-check 49713829793; main's full run 49714072602 — attempt 1 (cancelled at the images' limit; CI, CodeQL, E2E, Gitleaks ran), attempt 2 (cancelled at the images' limit), attempt 3 344.9 — roughly 1,500 job-minutes in all.
- **Total wall-clock:** 2026-12-15T10:28:30Z → the merge 2026-12-16T03:54:14Z = **17 h 26 min**; → main's green full run 09:00:51Z = 22 h 32 min. Stops: the battery power-off (~37 min), the owner's answer on the cache prune (~1 h 38 min), two session stops (19:37 → 21:44Z, 2 h 07 min; ~05:05 → 07:54Z, ~2 h 49 min, during main's run).
- `pwsh -NoProfile -File scripts/plan-timing.ps1 -From 25 -To 73` after the merge (the script still counts the release branch's merge commit `21cd8976` as PLAN-73's merge; the PR's merge is e383b5c6 at 03:54:14Z):

```

Plan    Commits Started          FirstCommit      End              Merged Span
----    ------- -------          -----------      ---              ------ ---- 
PLAN-25      11                  2026-10-29 20:31 2026-10-29 23:21   True 2:50 
PLAN-26      12                  2026-10-21 13:38 2026-10-21 22:49  False 9:10 
PLAN-27      11                  2026-10-21 22:57 2026-10-22 09:43  False 10:45
PLAN-28      13                  2026-10-22 10:03 2026-10-22 15:03  False 5:00 
PLAN-29      13                  2026-10-22 15:21 2026-10-22 20:36  False 5:15 
PLAN-30      21                  2026-10-23 00:45 2026-10-29 07:45  False 150:…
PLAN-31      14                  2026-10-29 10:24 2026-10-29 15:03  False 4:38 
PLAN-32       9                  2026-10-29 14:12 2026-10-29 16:31   True 2:19 
PLAN-33      11                  2026-10-29 17:49 2026-10-29 20:18   True 2:28 
PLAN-34      17 2026-10-30 02:13 2026-10-30 02:24 2026-10-30 16:11   True 13:47
PLAN-35      49 2026-10-30 16:38 2026-10-30 17:07 2026-10-31 04:21   True 11:13
PLAN-36      26 2026-10-31 16:32 2026-10-31 16:41 2026-11-01 00:13   True 7:31 
PLAN-37      23 2026-11-01 01:24 2026-11-01 01:30 2026-11-01 12:27   True 10:57
PLAN-38      18 2026-11-01 13:24 2026-11-01 13:25 2026-11-02 02:13  False 12:47
PLAN-39      13 2026-11-02 02:11 2026-11-02 02:13 2026-11-02 11:05  False 8:52 
PLAN-40      20 2026-11-02 11:01 2026-11-02 11:05 2026-11-04 11:56  False 48:51
PLAN-41      17 2026-11-04 11:48 2026-11-04 11:56 2026-11-05 15:04  False 27:08
PLAN-43      14 2026-11-06 10:12 2026-11-06 10:21 2026-11-06 19:03  False 8:42 
PLAN-44      14 2026-11-06 21:11 2026-11-06 21:20 2026-11-07 16:25  False 19:05
PLAN-45      13 2026-11-07 16:55 2026-11-07 16:56 2026-11-07 23:11  False 6:15 
PLAN-46      16 2026-11-07 23:33 2026-11-07 23:34 2026-12-07 00:37  False 697:…
PLAN-47      15 2026-11-08 15:06 2026-11-08 15:06 2026-11-09 15:30  False 24:23
PLAN-48      12 2026-11-09 18:27 2026-11-09 18:28 2026-11-10 02:18   True 7:50 
PLAN-49      11 2026-11-10 11:35 2026-11-10 11:37 2026-11-11 04:35   True 16:58
PLAN-50      14 2026-11-11 13:00 2026-11-11 13:02 2026-11-11 23:10   True 10:08
PLAN-51      15 2026-11-12 02:26 2026-11-12 02:30 2026-11-12 20:04   True 17:34
PLAN-52      12 2026-11-12 23:25 2026-11-12 23:26 2026-11-13 12:40   True 13:13
PLAN-53      17 2026-11-21 03:15 2026-11-22 15:34 2026-11-23 07:39  False 16:05
PLAN-54      17 2026-11-23 10:26 2026-11-23 10:27 2026-11-24 06:20  False 19:53
PLAN-55      15 2026-11-24 08:14 2026-11-24 08:14 2026-11-25 05:51  False 21:36
PLAN-56      19 2026-11-25 07:53 2026-11-25 07:58 2026-11-25 22:50  False 14:52
PLAN-57      29 2026-11-25 23:19 2026-11-25 23:21 2026-11-26 12:36  False 13:14
PLAN-58      18 2026-11-26 14:50 2026-11-26 14:55 2026-11-26 23:12   True 8:17 
PLAN-59      14 2026-11-27 08:19 2026-11-27 08:25 2026-11-27 14:52   True 6:27 
PLAN-60      15 2026-11-28 02:18 2026-11-28 02:25 2026-11-28 18:18  False 15:53
PLAN-61      12 2026-12-03 14:55 2026-12-03 15:02 2026-12-04 02:12  False 11:10
PLAN-62      16 2026-12-04 11:12 2026-12-04 11:13 2026-12-05 01:45  False 14:32
PLAN-63      15 2026-12-05 02:23 2026-12-05 02:29 2026-12-05 15:04  False 12:35
PLAN-64      18 2026-12-05 15:45 2026-12-05 15:51 2026-12-06 00:31   True 8:39 
PLAN-66      12 2026-11-06 20:46 2026-11-06 21:03 2026-11-07 00:36  False 3:33 
PLAN-67      15 2026-11-13 11:06 2026-11-13 18:39 2026-11-22 15:34  False 212:…
PLAN-69      20 2026-12-09 16:18 2026-12-09 16:23 2026-12-10 10:29   True 18:06
PLAN-70      16 2026-12-11 11:47 2026-12-11 11:53 2026-12-12 00:12   True 12:18
PLAN-71      22 2026-12-12 09:24 2026-12-12 09:25 2026-12-13 20:01   True 34:35
PLAN-72      13 2026-12-14 15:11 2026-12-14 15:12 2026-12-14 20:29   True 5:17 
PLAN-73      14 2026-12-15 13:28 2026-12-15 13:33 2026-12-16 02:20   True 12:46

Span = first commit -> merge (or last commit if not merged). WallClock = "Started (UTC)" in the progress file -> merge.
Note: without a merge commit, a later commit with the same plan scope (for example a live-run fix) extends that plan's End.
```

Merged by agent on owner instruction (UTC): 2026-12-16T03:54:14Z — PR #79 https://github.com/omardefdev/HRManagement/pull/79, every check green (PR ci 49690821611 on 257026b2 and ci 49710559118 on fd948297, 21/21 each), merge commit e383b5c65d4bb39a98f567981d4f6a6d7fedb9e4; main's push run ci 49713829707 success (deduplicated); main's full run ci 49714072602 success on attempt 3 (attempts 1 and 2 cut by the images job's 25-minute limit: the Alpine CDN's TLS error, then a slow runner).

Finished P8 (UTC): 2026-12-16T09:05Z

## Next step

None: PLAN-73 is merged and main's full run is green. Keep-awake (PID 21773) stopped and the plan73-hold containers removed at the end of P8.

## Next step (old, P3)

P4: `AcMov73FinancialEffectTests` (prodLike main: a, b, c same-grade/bounds/stale-by-own-grade, d via the seed's posted 2026-07, e, f by the saga's own compensation command on the bus, the secondment) + registry entry (new rule `seed-settled`), ci-scope + ownership; `AcMov73VpsChecks.cs`; the older tests/seeds/checks of P-12; documents; the reference check (subagent); unit suite whole.

## Next step (old, P1)

P2: the saga's members (HR.Movements state + `IStartSecondmentSaga.StartDate` at activation — edited, uncommitted), the one `hr_movements_db` migration (saga columns, the request's target grade and stored estimate, the read model's columns), the pending report (`GET api/payroll/movement-retro-pending`) and its page, tests; then P3.

## Next step (old, P0)

P1: `MovementPayEffect` + migration `MOV073_MovementPayEffects` (and the request's unit/regime columns), `MovementPayRules`, the applier's staging path with the unit and the regime (kind `Placement`), `MovementPayPlanner`, `MovementPayEffectService`, the consumers, the old handlers removed, the run's version selection, the tests.
