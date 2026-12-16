# PLAN-73 — final report: a movement's pay effect, applied once, through the salary-change applier (MOV-B)

The plan file `docs/acceptance-plans/PLAN-73-*.md` is on no branch and in no open PR: **the agent prompt
(`docs/acceptance-plans/execution/PLAN-73-AGENT-PROMPT.md`, committed in `4d2c04e6`) is the specification**, as for PLAN-68..72.

PR: https://github.com/omardefdev/HRManagement/pull/79 (`release/plan-73` → `main`). Progress and timings: `reports/plan73-progress.md`;
the baseline: `reports/plan73-baseline.md`.

## 1. For the owner, first

**What was applied twice or wrongly before this plan (0.4): nothing, anywhere it ran.**

| Where | Movement adjustments (count, sum) | Paid in a posted run | `Transfer-` snapshots | Executed transfers | Secondments through Payroll |
|---|---|---|---|---|---|
| Demo, agency `…0001` (the only one) | 0, 0.00 | 0 | 0 | 0 (10 pending, 70 approved of which 50 cancelled, 10 rejected) | 0 (12 activated by the seed, never through the saga) |
| The lab (a fresh acceptance stack, before any class) | 0, 0.00 | 0 | 0 | 0 | 0 |

The doubling was real in the code (reproduced on PostgreSQL, §5) but never reached data: the demo has no executed transfer, and the old
secondment handler would have paid 0 % (`SecondmentAllowancePercent` is 0.00 in every configuration on the demo). The 20
`TransferFinancialImpacts` rows on the demo (salary 495,000, allowance 105,500) are the demo seed's random rows, never sent to Payroll;
they stay, marked «entered by hand before PLAN-73». **Nothing was corrected**; a correction, if one were ever needed, is your decision,
by a manual salary-change request approved by a second person.

**What changes for the people who use it:**
- **The one who records a transfer** chooses the target grade («the same grade» or none for a move inside the grade).
- **The approver** sees Payroll's estimate in the decision panel before deciding: the current base, the new base, the difference, the
  month it starts, and any pending difference. The estimate is stored with the approval.
- **The executor types no amount.** The execution form has no salary or allowance field (a forged field changes nothing), and the free
  «تسجيل أثر مالي» page is gone (404). Payroll computes the effect again at the execution; if it no longer matches what was approved
  (a grade's value changed meanwhile, a month got settled), Payroll's step is refused by name «التقدير المعتمد لم يعد صحيحاً؛ يلزم اعتماد
  جديد», nothing is applied, and the request is re-recorded and approved again.
- **A difference the grade does not justify** goes through a manual salary-change request in Payroll, approved by a second person
  (PLAN-53), citing the transfer's reference.
- **A secondment pays nothing from a movement** (D-MOV-6): before, the configuration's `SecondmentAllowancePercent` was paid as a one-off,
  twice; it is 0.00 everywhere on the demo, so nothing stops being paid there. The setting stays (its page says no movement reads it)
  until PAY-G defines allowances.

**The base's rule, as built — for you to confirm:** with a target grade different from the employee's, the new base is **the larger of the
current base and the target grade's scale value**; a transfer **never lowers** the base. A result outside the target grade's bounds is
refused in the estimate and at the approval. Without a target grade (or the same grade) the base does not change; the unit (and the regime,
if the transfer carries one) moves. No allowance moves with a transfer (D-73-1, until PAY-G).

**Pending retroactive differences:** none on the demo (no transfer has run there since the deploy). On the test stacks they exist only
for the test employees (§11, AC-MOV-73d), and they wait for PAY-H: recorded, shown in «الفروق الرجعية المعلّقة», never paid here.

## 2. Summary per phase

| Phase | What | Finished (UTC) |
|---|---|---|
| P0 | Keep-awake, preconditions, PLAN-72's merge note, the prompt committed; baseline: the build, the plan's filters, **the doubling reproduced on PostgreSQL**, the demo's and the lab's data, the writers, the applier's rules, how a month reads versions | 2026-12-15 12:12 |
| P1 | One point of application through the applier: `MovementPayEffect` + unique index, the rules, the planner, the service, the consumers, the old handlers removed, the run's version selection, metrics, contracts by addition | 13:00 |
| P2 | The saga's members (date, grade, approved estimate; secondment start), the HR.Movements migration, the pending report and page | 13:20 |
| P3 | The estimate before the approval (Payroll's internal route, its own S2S policy, the wiring), the stored estimate, the execution without amounts, the free page removed, the read model | 13:41 |
| P4 | AC-MOV-73a..f, the server's read-only checks, the registry, the documents; the reference check's findings fixed | 15:5x (after a battery power-off) |
| P5 | 16 images + the migrator, the independent review and its fixes, four production-like stacks (main 41/41, cycle, settlement), validators | 22:16 |
| P6 | The local CI steps (twice: the pre-push gate wants HEAD's own summary), pre-push, push, PR #79 | 2026-12-16 00:29 |
| P7 | The demo: backup `e1cc52b3`, the picture, the GHCR build, the deploy of `1b56b51a4c4b`, 133 server checks (125 passed, 6 skipped, 2 known failures), the comparison, smoke | 2026-12-16 03:30 |
| P8 | This report and the documents; the merge; `main`'s runs (in the merge note) | see the merge note |

## 3. Commits

On `release/plan-73` (PR #79), after `origin/main` `9b551e2a`:

| Commit | What |
|---|---|
| `66503adc` | PLAN-72's merge note (cherry-picked; `docs/plan-72-merge-note` deleted) |
| `4d2c04e6` | The PLAN-73 agent prompt |
| `121ba035` | Baseline — the doubling reproduced on PostgreSQL, the data, the writers, the applier's rules, the month's reading |
| `ba8fadb3` | One point of application through the applier (P1) |
| `1c3e0295` | Movement messages carry the decision's date and the target grade (P2.1) |
| `57db0713` | A transfer dated in a settled month applies from the first open month; the pending report (P2.2) |
| `3c985b23` | The estimate before the approval; the execution without amounts (P3) |
| `74edb8c3` | AC-MOV-73a..f and the server checks; a second transfer in one month applies too (P4) |
| `75d70934` | The independent review's fixes |
| `ad1ecaf9` | A run's snapshot of a closed version fits its column (found on the stack) |
| `6ec83836` | P5's record; QA-066's note |
| `18c87d92` | P6's record |
| `21cd8976` | Merge of the feature branch into `release/plan-73` |
| `1b56b51a` | The PR's description |
| `257026b2` | The server check of the writers reads «none» when the demo has no effect row (found on the demo) |
| (this commit) | This report and the documents with the measured values |

## 4. Decisions applied and deviations

Each item of the prompt's «Where this prompt departs», with its outcome:

| Departure | Outcome |
|---|---|
| The plan file may be absent | Absent everywhere; the prompt is the specification (first lines of this report). |
| A transfer request has no target grade | Added: `TransferRequest.TargetPayGradeCode` (create/edit, from Payroll's list of grades in force), shown to the approver, sent by the saga. |
| The applier knows no unit or regime | The applier gained `StageSystemChangeAsync` with `ProposedOrgUnitId`, `ProposedRegimeCode`, `ClearsRegimeCode` and the kind `Placement` (3), allowed for movements only. The movement path writes nothing to a profile by itself. |
| How the base is computed from the target grade | max(current base, target grade's scale value); never lower; bounds refused by name (§7). |
| A date inside a month | P0 read the engine: one version per month, the active one → P-6's «one version» branch: the version starts on the next month's first day (the date itself if it is a first day), after any settled month; the rest is pending. The run now reads the version in force in its month (a narrow fix in the run's snapshot). |
| A stale estimate refuses | Payroll computes again at the execution; grade, new base or start differing from the stored estimate → the party faults by name, nothing applied. |
| A compensation restores only its own change | Refused by name when the profile changed since (a newer version **or** a request asked for or scheduled on the transfer's version — the review's finding) and when a month from the start is settled. |
| An old message's amounts are ignored and counted | `movement_legacy_message_total{kind,reason}`; an earlier version's `SalaryChange` applies nothing. |
| The secondment pays nothing | A «no change» row with «لا أثر مالي حتى يُعتمد قانونياً»; the demo's percent is 0.00 (nothing stops being paid there). |
| The estimate's route has its own policy | `PayrollMovementPreviewS2S`: scope `payroll.movement-preview`, audience `api-payroll`, client `svc-hr-movements` only; wiring matrix, compose, k8s, realm through the reconcile (3 changes on the demo). |
| The settled-month scenario may be its own class | Not needed: AC-MOV-73d uses the seed's last posted month (registry rule `seed-settled`, read, never run), so the class stays on prodLike main and creates no run. |
| The backup is the service's own run | `backup-now`, snapshot `e1cc52b3`, verified. |
| No evidence committed | None; the sixteen cards' lines untouched (they cite run 48211888199). |
| Local runs cover what this plan touches | The plan's filters, the whole unit suite (in the local CI steps), Testcontainers, four stacks. |
| Pushed and merged by the agent | PR #79, merged after green checks (§13). |

Other decisions: a transfer with no active pay profile and no target grade is «no change» (nothing is paid, the HR side is not blocked);
the claim inserts the row first (EF's savepoint in the consumer's transaction); the compensation's claim is by row count; a second
transfer of one employee in one month applies (the planner's own date refusal removed, the applier's check of the computed start kept);
the pending stretch starts on the first day the employee was paid; the target grade is the one in force when the version starts; the
realm import is generated (git-ignored), the wiring matrix is the source. **No deviation defers part of the plan.**

## 5. The baseline

**The reproduction (PostgreSQL, Payroll's real consumers as `payroll_app`, written first and red on `9b551e2a`)** — an employee at 400,000
in G-LOW, the target G-UP at 450,000, a difference of 50,000 (what the executor typed):

| Scenario | This plan | Before (main) |
|---|---|---|
| Party step, then the final event (base · active · versions · requests · adjustments · their sum) | 450,000 · 1 · 2 · 1 · 0 · 0 | **500,000** · 1 · 1 · 0 · **4** · **100,000** |
| Secondment at 10 %, party step then final event | 400,000 · 1 · 0 · 0 · 0 | 400,000 · 1 · 0 · **4** · **80,000** |
| Party step, then the compensation | 400,000 · 1 · 3 · 2 · 0 · 0 | **450,000** · 1 · 1 · 0 · **2** · **50,000** |

**The data:** §1's table. **Writers and readers:** six profile writers before; `HandleTransferExecutedHandler` was the only one changing pay
in place (`BaseSalary += salaryChange`, unit, regime); movement adjustments came from it and `HandleSecondmentExecutedHandler`. Only
Payroll read the contracts' amounts. **The applier's rules for a system change** (as read): automatic sources; kinds base, grade or both;
no unit/regime; no month-start rule, no bounds, no settled-month check (only «no active profile» and «before the current version»); open
requests superseded; it saved once itself. **How a month reads versions:** one version per employee per run, the active one, paid for its
own window clipped to the period; a version starting after the period was paid the whole month. Details: `reports/plan73-baseline.md`.

## 6. One point of application

- **The row:** `MovementPayEffect` (payroll_db, migration `20261215121438_MOV073_MovementPayEffects`, ENABLE + FORCE row security, the
  tenant policy) with a unique index `IX_MovementPayEffects_OnePerRequest` on `(TenantId, MovementType, MovementRequestId)`. It records the
  outcome (Applied / NoChange / Pending), the change request, the profile before and after, grade/base/unit/regime before and after, the
  date applied from, the pending difference and its stretch, and the compensation's state.
- **The service:** `MovementPayEffectService` — claim (insert under EF's savepoint; a loser reads the winner's committed row), plan
  (`MovementPayPlanner`), compare with the approved estimate, stage one system change through the applier (`StageSystemChangeAsync`),
  publish `IMovementPayEffectApplied`, save once — all in the consumer's transaction with the party's acknowledgement.
- **The two callers:** `TransferPartyConsumer` and `SecondmentPartyConsumer` (the saga's party step) only.
- **The final events:** `TransferExecutedConsumer` / `SecondmentExecutedConsumer` only check `HasEffectAsync` and count
  `movement_pay_effect_missing_total{kind}` when the row is missing.
- **Removed:** `HandleTransferExecutedHandler` and `HandleSecondmentExecutedHandler` (in-place base change, the one-off payments, the zero
  lines); the free impact's Create; the execution's amount fields. `PayProfileWritersTests` caps the writers at 5.
- **The architecture test** `Mov073SingleApplyArchitectureTests` (M1–M4, with a planted snippet each): no consumer but the party
  consumers reaches the service; no «نقل» source outside it; no `PayrollAdjustment` from a movement path; the final events apply nothing.

## 7. The effect

**The base** (`MovementPayRules.NewBase`), worked cases (G5: value 4,500, bounds 4,000–6,000; G6: 6,500, 6,000–8,000):

| Current | Target | New base | Why |
|---|---|---|---|
| 4,500 in G5 | G6 | 6,500 | the grade's value is higher |
| 7,000 in G5 (above its scale value) | G6 | 7,000 | never lower; within G6's bounds |
| 9,000 in G5 | G6 | refused | above G6's maximum (8,000), in the estimate and at the approval |
| 6,500 in G6 | G5 | refused | a transfer never lowers the base: 6,500 stays, and it is above G5's maximum (6,000) |
| 5,800 in G6 (below its range, kept) | G5 | 5,800 | never lower; within G5's bounds |
| 4,500 in G5 | none / G5 | 4,500 | the unit (and the regime) only — kind `Placement` |
| stored 0 (paid G5's 4,500) | G6 | 6,500 | recorded «before 4,500» (the paid base, the review's finding) |

**What the applier gained:** the unit and the regime in a system change (`Placement`, movements only), and a staging entry point
(`StageSystemChangeAsync`, marked `[StagesOutboxMessages]`) so the caller saves the row, the version, the request, the event and the
acknowledgement once.

**The date** (P-6, decided by P0's reading of the engine): the version starts on the decision's date when it is a month's first day,
else on the next month's first day, skipping every month settled for the employee (the applier's definition). The run's snapshot now
takes, for an active version starting after the period, the version it replaced when that one was in force on the period's last day,
following a chain of replacements (two transfers in one month).

**The pending difference**, worked case: base 4,500 → 6,500 (2,000 a month), decided 10 November, applied from 1 December → 2,000 × 21/30
= **1,400.00** for 10–30 November. Dated 10 October with October settled: from 1 November, pending 2,000 × 22/31 = 1,419.35 for
10–31 October. Whole months count whole; each month is rounded with Payroll's `RoundMoney`. The stretch starts on the first day the
employee was paid. **The report:** `GET api/payroll/movement-retro-pending` (Payroll module read policy, org-scoped by the employee's
unit, paged) and the page «الفروق الرجعية المعلّقة»; compensated and zero rows excluded; never paid.

## 8. The compensation — its cases

1. **No row, or «no change»:** nothing to undo; a «nothing applied» row is claimed, so a late forward command applies nothing.
2. **Applied, and the profile still the transfer's version:** one reverse change (source «تصحيح», reference
   `TransferRequest:{id}:compensate`) restoring grade, base (the paid one), unit and regime from the same date; once (claim by row count).
3. **Applied, and the profile changed since** (a newer version, or a request asked for / scheduled on the transfer's version), **or a month
   from the start already settled:** refused by name («تغيّر ملف الأجر بعد النقل؛ التعويض يحتاج مراجعة يدوية» / «التعويض يمس شهراً محسوماً
   في الرواتب؛ يحتاج مراجعة يدوية»); nothing overwritten.
4. **A second compensation:** nothing (replays the first result).

The saga now sends Payroll its compensation whenever Payroll's step was sent, even unacknowledged (a timeout, a resume's queued command) —
the review's high finding.

## 9. The contracts (REL-004: by addition)

| Contract | Version | Added |
|---|---|---|
| `IExecuteTransferParty` | v3 | `EffectiveDate`, `TargetPayGradeCode`, `ApprovedPayGradeCode`, `ApprovedBaseSalary`, `ApprovedPayStartsFrom` |
| `IStartTransferSaga` | v3 | the same five |
| `ITransferExecuted` | v4 | `EffectiveDate`, `TargetPayGradeCode` |
| `IExecuteSecondmentParty` / `IStartSecondmentSaga` | v2 | `StartDate` |
| `IMovementPayEffectApplied` | v1 (new) | Payroll → HR.Movements: outcome, grades, bases, dates, pending, change request |

An earlier version (no decision date) is still accepted: its amounts are ignored and counted in `movement_legacy_message_total`.
`SalaryChange`/`AllowanceChange` stay on the contracts (never removed or re-meant) and are sent null.

## 10. The estimate and the execution

- **The target grade** on the request (create/edit), from `api/internal/movement-pay-preview/grades` (the grades in force today).
- **The routes:** `api/internal/movement-pay-preview` (estimate) and `/grades`, `[OrgScopeNotApplicable]`, under
  `PayrollMovementPreviewS2S` — scope `payroll.movement-preview` and client `svc-hr-movements` both required. HR.Movements' client: 5 s,
  no cache; unavailable → «تعذّر حساب الأثر المالي» refuses the approval of a transfer with a target grade.
- **Stored with the approval:** `PayEstimateNewGradeCode`, `PayEstimateNewBase`, `PayEstimateStartsFrom` (+ current base, difference).
- **At the execution:** the saga carries the stored estimate; Payroll recomputes and compares grade, new base and start.
- **What left the form:** the execution's salary, allowance and notes fields; `TransferFinancialImpactForm`; the Create page.
- **The read model:** `TransferFinancialImpacts` rows with `Origin = AppliedByPayroll` (one per request, filtered unique index) written by
  `MovementPayEffectAppliedConsumer` from Payroll's event; the older rows keep `Origin = EnteredByHandBeforePlan73`. The page is read-only,
  scoped by both units.

## 11. AC-MOV-73a..f

On a fresh production-like stack (stack 2, 2026-12-15 19:14:40–19:16:42Z, 6/6, 122 s), with its own six hires through the hire saga;
evidence under the run's `AC-MOV-73` folder (locally `artifacts/plan73/runs/s2-mov73`, never committed):

| Scenario | Result | Time | What it proved |
|---|---|---|---|
| a | Pass | 11 s | The approver's panel shows Payroll's estimate; after the execution one version (source «نقل», the request as reference, the date's rule), the base up by the difference once, no adjustment; the read model shows what Payroll applied |
| b | Pass | 20 s | The final event again, the party step resent as a resume sends it, a late acknowledgement: nothing more; the missing-effect counter did not grow |
| c | Pass | 39 s | Inside the grade: the unit alone (`Placement`); a result outside the bounds refused on the panel and at the approval; a stale estimate (the class's own grade raised by two people) faults Payroll by name, nothing applied, and the cancel leaves Payroll's «nothing applied» row |
| d | Pass | 11 s | Dated in the seed's settled month: the version from the first open month; the pending difference in the report (reference, amount, stretch), no adjustment, no run line in the stretch |
| e | Pass | 12 s | The free impact's GET/POST 404, no hand row added; forged amounts at the execution change nothing |
| f | Pass | 20 s | A compensation (the saga's own command) restores the pay once; a secondment pays nothing |

**In CI:** PR #79's run [ci 49690821611](https://github.com/omardefdev/HRManagement/actions/runs/49690821611) on `257026b2` — green, prodlike main group 130/130 (PR #78's 124 + these six); AC-MOV-73's evidence of record is the folder `AC-MOV-73` in that run's prodlike artifact. `main`'s full run after the merge is named in the merge note (`docs/plan-73-merge-note`).

## 12. Older tests, seeds and checks adapted

| Test / seed / check | Before | Now |
|---|---|---|
| `Syr008MovementRegimeTests` | the old handler set the regime | the regime set through the applier (`Placement`) |
| `MassTransitConsumerTests` | a «Secondment-{id}» adjustment | the secondment records «no change», no adjustment |
| `Phase3Tests` | `ITransferExecuted` v3, the impact's defaults | v4 |
| `PayProfileWritersTests` | six writers, the handler listed | five, the handler gone |
| `Pay055` fake applier, `OutboxAtomicity` counting repository | — | the new members delegated |
| `Mov072ConflictPostgresTests` | `Execute(id, null, null, null)` | `Execute(id)` |
| `Iam053PayrollScopeHttpTests` | — | an effect seeded per branch; the new controllers in the scope walk |
| `Fun003` saga tests | — | the new members asserted; a cancel compensates a pending Payroll step |
| `Ops039KeycloakRealmImportTests`, `AcOps39KeycloakDataProtectionTests` | 10 scopes | 11 (`payroll.movement-preview`) |
| `DemoMovementsSeeder` | wrote 20 random impacts | writes none (its random draws kept, so the rest of the seed is unchanged) |
| `AC-06`, `AC-IAM-50`, `AC-MOV-72`, `AC-IAM-53`, `AC-MSG-40`, `AC-INT-37`, journey, `AC-PAY-59`, `AC-SEP-64` | — | unchanged; green beside AC-MOV-73 (AC-IAM-53 found the snapshot defect, §15) |

## 13. Results

- **Unit:** the whole suite 8,385/8,385 (local CI steps, twice); the plan's filters and guards 901/901.
- **Architecture:** 447/447.
- **Integration:** in-memory 726 + 4 skipped; **Testcontainers 432 + 1 skipped** (needs `HRM_MIGRATE_IMAGE`).
- **Acceptance, production-like:** stack 2 — journey 1/1, AC-INT-37 8/8, **AC-MOV-73 6/6**, AC-06 1/1 twice, AC-MOV-72 6/6, AC-IAM-50 5/5,
  AC-IAM-53 5/5, AC-MSG-40 8/8 (41/41); AC-PAY-59 1/1 (cycle stack); AC-SEP-64 9/9 (settlement stack).
- **The local CI steps** on the release HEAD `1b56b51a`: 93 passed, 1 not run (`Verify Docker builds`, CI's), `ok: true`.
- **PR #79:** [ci 49690821611](https://github.com/omardefdev/HRManagement/actions/runs/49690821611) on `257026b2` (01:13:50–02:23:35Z, 70 min): **green, 21/21** — CI 49m29s, CodeQL 19m51s, Acceptance images 18m13s, E2E 14m44s, lab-main 21m38s, lab-rest 18m46s, leastpriv 8m32s, meta 48m40s, prodlike 43m06s (main 130/130), prodlike-cycle 19m19s, prodlike-final 44m41s, prodlike-identity 25m55s, prodlike-policy 13m09s, prodlike-restore 17m58s, prodlike-settlement 13m41s, prodlike-v1 22m46s; hardening-check 49690821533 success. The first run on `1b56b51a` (49683911131) was cancelled by the fix's push. The report's own push and `main`'s push and full runs: in the merge note.

## 14. The server

**Before (2026-12-16 00:32Z, read-only) and after (00:55Z):** payroll_db adjustments 171 / 18,000.00, movement adjustments 0,
`Transfer-` snapshots 0, 425 active profiles, change requests 23, runs as at P0 — identical after; payroll_db migrations 39 → 40
(`20261215121438_MOV073_MovementPayEffects`), `MovementPayEffects` 0 rows with its unique index and ENABLE + FORCE row security;
hr_movements_db migrations 21 → 22 (`20261215130135_MOV073_TransferPayEffect`); transfers 10 pending / 70 approved (50 cancelled) /
10 rejected, none executed; secondments 4/4/8/4; the 20 seeded impacts unchanged (all `Origin` 0).

**The backup:** the service's own run 20261216T003038Z, **snapshot `e1cc52b3` (verified)**, 18 databases, 16 volumes; off-site not
configured (D-OPS-5). **The GHCR build:** deploy.yml run [49683944396](https://github.com/omardefdev/HRManagement/actions/runs/49683944396)
(action=build, 13 min 31 s). **The deploy:** `scripts/vps/deploy.ps1 -Tag 1b56b51a4c4b`, 00:44:04–00:53:58Z (594 s): pull 275 s,
bootstrap 85 s, keycloak-reconcile 42 s with **3 changes** (scope `payroll.movement-preview`, its audience mapper `audience-api-payroll`,
linked as optional to `svc-hr-movements`; every other scope and client unchanged); every container healthy after; smoke 51 pass,
0 fail, 2 warn; the `svc-hr-movements` token carries `hr-core.lookup hr-contracts.lookup payroll.movement-preview`.

**Payroll's picture:** the baseline before the deploy (running `9aa0aade1d53`, 40 values, 512 tables); after the checks (running
`1b56b51a4c4b`, 40 values, 513 tables). `-Compare before-deploy plan73-pass1`: 108 tables moved, **9 outside every declared scope, all
the release's own or PLAN-71's job:** the two migration histories (+1 each), `MovementPayEffects` (new, 0 rows),
`TransferFinancialImpacts` 20 → 20 (the migration's new columns; sums unchanged), Keycloak's `client_scope`, `client_scope_client`,
`protocol_mapper`, `protocol_mapper_config` (the reconcile's three changes), `hr_contracts_db.LeaveYearRuns` 12 → 16 (PLAN-71's year
opening at HR.Contracts' starts, the deploy's and AC-OPS-39f's).

**Every server check** (133: PLAN-72's 129 and this plan's four, one at a time, 00:54:54–03:13:38Z, 2 h 19 min; the failures rerun
alone at 03:14–03:22Z):

| Class (checks) | Result | Time |
|---|---|---|
| AC-LVA-57 (5) | 5 passed | 828 s |
| AC-PAY-54 (4) | 4 passed | 364 s |
| AC-PAY-58 (5) | 5 passed | 273 s |
| AC-PAY-59 (4) | 4 passed | 97 s |
| AC-SEP-60 (5) | 5 passed | 223 s |
| AC-MOV-72 (3) | 2 passed, 1 skipped | 73 s |
| AC-MOV-73 (4) | 4 passed; Passed (rerun, 28 s, after the fix 257026b2) | 69 s |
| AC-LVA-71 (3) | 3 passed | 53 s |
| Server-realm (1) | 1 passed | 125 s |
| Server-services (1) | 1 passed | 18 s |
| Server-smoke (1) | 1 passed | 58 s |
| AC-CAREERS-REF (1) | 1 passed | 51 s |
| AC-IAM-50 (4) | 3 passed, 1 skipped | 270 s |
| AC-IAM-51 (4) | 4 passed | 134 s |
| AC-IAM-52 (4) | 4 passed | 234 s |
| AC-IAM-53 (4) | 4 passed | 364 s |
| AC-MSG-40 (3) | 3 passed | 168 s |
| AC-OPS-36a (1) | 1 passed | 37 s |
| AC-OPS-36b (1) | 1 passed | 39 s |
| AC-OPS-36c (1) | 1 passed | 18 s |
| AC-OPS-36d (1) | 1 passed | 36 s |
| AC-OPS-36e (1) | 1 passed | 94 s |
| AC-OPS-36f (1) | 1 passed | 53 s |
| AC-OPS-36g (1) | 1 passed | 20 s |
| AC-OPS-36h (1) | 1 passed | 34 s |
| AC-OPS-36i (1) | 1 passed | 159 s |
| AC-OPS-36k (1) | 1 passed | 52 s |
| AC-OPS-38 (1) | 1 passed | 107 s |
| AC-OPS-39 (2) | 2 passed; Passed (rerun alone, 63 s) | 509 s |
| AC-PAY-55 (5) | 5 passed | 472 s |
| AC-PAY-56 (5) | 5 passed; Passed (rerun alone, 268 s) | 468 s |
| AC-POL-47 (2) | 2 passed | 247 s |
| AC-POL-49 (3) | 3 passed | 402 s |
| AC-SEP-61 (5) | 5 passed | 271 s |
| AC-TEN-48 (1) | 1 passed | 43 s |
| AC-UX-67 (6) | 1 skipped, 5 passed | 443 s |
| AC-WF-43 (2) | 1 skipped, 1 passed | 50 s |
| AC-WF-44 (3) | 2 passed, 1 skipped | 65 s |
| AC-WF-45 (3) | 3 passed | 144 s |
| AC-WF-46 (4) | 4 passed; Passed (rerun alone, 23 s, after a sweep cycle) | 274 s |
| AC-SEP-62 (5) | 5 passed; Passed (rerun alone, 17 s) | 128 s |
| AC-SEP-63 (5) | 5 passed | 213 s |
| AC-SEP-64 (5) | 5 passed | 221 s |
| AC-V1T-68 (3) | 3 passed | 102 s |
| AC-OPS-69 (4) | 2 failed, 2 passed | 158 s |
| AC-OPS-70 (3) | 2 passed, 1 skipped | 60 s |

**125 passed, 6 skipped, 2 failed.** Skipped as PLAN-72 recorded them (data or off-site): AC-MOV-72's executed-transfer check (no
executed transfer on the demo), AC-IAM-50 step two, AC-UX-67's destructive form, AC-WF-43, AC-WF-44, AC-OPS-70 off-site (D-OPS-5).
Failed, known: AC-OPS-69 app roles and readiness — the demo's posture is «demo», the switch is yours (D-69-4). Rerun alone and
passed: this plan's writers check (a fault of the check itself — an empty text read as no row — fixed in `257026b2`); AC-OPS-39e and
AC-PAY-56's runs screens (**the demo's Keycloak restarted at 02:07:47Z** — exit 0, not OOM-killed, by its restart policy; the gateway's
sign-in got «connection refused» for a minute; the cause is not visible in the host's logs; its 1 GiB limit is tight, as recorded
before); AC-SEP-62 (the «not ready» line of that restart; AC-OPS-39f's recreation restarted the log); AC-WF-46 (no sweep cycle logged
yet after AC-OPS-39f's recreation — as in PLAN-72). **This plan's four:** the migrations and the one-row index under forced row
security; no movement adjustment since the deploy and every new version with its change request; no missing-effect sample; the free
page 404 and the pending report and page 200 — all Passed.

`smoke.ps1 -RequireIntegrationWiring` after the checks: 51 pass, 0 fail, 2 warn.

**Rollback:** `scripts/vps/deploy.ps1 -Rollback` returns `9aa0aade1d53`. The older images run with the new tables and columns, and
they bring back the two old paths of a transfer's pay effect (the doubling): no transfer should be executed under them. The new scope
stays in Keycloak, unused. The data's way back is snapshot `e1cc52b3` (`scripts/ops070-restore.sh`) — your decision.
`docs/OPS_VPS_SINGLE_HOST.md` has the section.

## 15. Product defects found

- **This plan's own, found and fixed before the push:** a second transfer of one employee in one month was refused (the reference
  check); a cancel after an unacknowledged Payroll step left the pay change (the review, high); a compensation could supersede a later
  request or rewrite a settled month (the review); a profile storing 0 recorded «before 0» and its compensation faulted (the review);
  **a run's snapshot of a closed version overflowed its 128-character column → the run's start answered 500** (found by AC-IAM-53a on the
  stack after AC-MOV-73; fixed, with a PostgreSQL test).
- **Older, seen, not this plan's:** Admin.Logistics' `TransferExecutedConsumer` checks `Supports(SchemaVersion, supportedMax: 2)` while
  `ITransferExecuted` was already v3 (now v4) — its owner's; HR.Core's recruitment writes `AuditLogs` with an empty agency
  (CreateCriteriaVersion, DeclareCoi — as PLAN-68/72 recorded).
- **For PLAN-74 (promotion):** see §17.
- **PAY-G:** allowances with a transfer, and the secondment's setting (`SecondmentAllowancePercent`, unused by any movement now).
- **PAY-H:** paying the pending differences; it must recompute them (the amount here uses the active version's base for the whole
  stretch — exact for consecutive transfers, under-counting a future-dated raise of another source).
- **MOV-D:** HR.Core still dates its records by `ExecutedAt`, not the decision's date.
- **MOV-E:** the other parties' compensation (HR.Core, Auth.Directory, Admin.Logistics acknowledge lightly); a resume while compensating
  sends forward commands.

## 16. Timing

All times UTC.

- **Total wall-clock:** started 2026-12-15T10:28:30Z (the progress file); the report pushed at 2026-12-16 ~03:35Z (about 17 h); the
  merge time and the total are in the merge note.
- **Every stop, with its cause:**
  - **~15:08 → 15:45Z (about 37 min): the notebook powered off** at the end of its battery (on battery since P0; 8 % at 15:05Z, the build
    stopped by its PID first); the owner plugged it in («Plugged in, resume»). Keep-awake and the image helper re-created after the boot.
  - **16:20 → 17:58Z (about 1 h 38 min): waiting for the owner's answer** to prune Docker's old build cache (the disk could not hold
    the remaining images and the migrator: 14 GB free for ~15 GB); answered «Prune old cache».
  - **19:37 → 21:44Z (about 2 h 07 min): the session stopped** («Something went wrong») with the cycle stack up; resumed where it stood.
- **Waiting for CI:** PR #79's run 70 min (01:13–02:23Z), entirely beside the server checks; the first run (00:29–01:14Z) cancelled by
  the fix's push. The local CI steps ran twice (63 min on `6ec83836`, 65 min on the release HEAD — the pre-push gate wants HEAD's own
  summary).
- **Active time:** about 17 h of wall-clock less the three stops (about 4 h 22 min) — about 12 h 50 min to the report's push.
- **The image build:** the 16 service images 26 min (56–183 s each), one at a time; the migrator 21 min (17:58–18:19Z, through
  `docker compose build`, no buildx here); payroll-web and hr-movements-web again after the review (73 s, 101 s) and payroll-web after
  the snapshot fix (99 s).
- **Each stack:** stack 1 14 min 16 s, stack 2 14 min 04 s, stack 3 (cycle) about 14 min, stack 4 (settlement) 14 min 21 s.
- **Each acceptance run:** chain 2 on stack 2 11 min 10 s (journey 45 s, AC-INT-37 166 s, AC-MOV-73 122 s, AC-06 9 s + 12 s, AC-MOV-72 28 s,
  AC-IAM-50 151 s, AC-IAM-53 28 s, AC-MSG-40 108 s); chain 1 on stack 1 11 min (AC-MOV-73 5/6 and AC-IAM-53 3/5 — §15); AC-PAY-59
  6 min 33 s; AC-SEP-64 3 min 42 s.
- **The GHCR build** 13 min 31 s; **the deploy** 594 s; **the server checks** 2 h 19 min (133, one at a time) + the reruns 8 min; the
  picture 5 + 4 min.
- **Actions minutes** before the report's push: about 766 job-minutes (PR ci 403.1, the cancelled ci 304.4, the GHCR build 53.2,
  hardening-check 4.8); the report's run and `main`'s runs in the merge note.
- **`pwsh -NoProfile -File scripts/plan-timing.ps1 -From 25 -To 73`** (before the merge; the script counts the release branch's own
  merge commit `21cd8976` as PLAN-73's merge, so its End and WallClock for PLAN-73 stop there — the merge note has the run after the
  PR's merge):

```

[32;1mPlan   [0m[32;1m Commits[0m[32;1m Started         [0m[32;1m FirstCommit     [0m[32;1m End             [0m[32;1m Merged[0m[32;1m Span[0m
[32;1m----   [0m [32;1m-------[0m [32;1m-------         [0m [32;1m-----------     [0m [32;1m---             [0m [32;1m------[0m [32;1m---- [0m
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
PLAN-73      13 2026-12-15 13:28 2026-12-15 13:33 2026-12-16 02:20   True 12:46

Span = first commit -> merge (or last commit if not merged). WallClock = "Started (UTC)" in the progress file -> merge.
Note: without a merge commit, a later commit with the same plan scope (for example a live-run fix) extends that plan's End.
```

## 17. Readiness for PLAN-74 (the promotion)

**It can rely on:** `MovementPayEffectService` and its row (add a kind; the unique index already includes the movement type); the rules
(`MovementPayRules`: new base, the date, the pending difference); the planner (target grade in force at the start, bounds, settled months,
the applier's check); the applier's `StageSystemChangeAsync` (base and grade; the unit and regime if a promotion carries them); the
estimate's route and its client (`api/internal/movement-pay-preview` takes a target grade); the compensation's four cases; the run's
version selection; the report.
**It must add:** the promotion's kind and its party step in a saga (Payroll as a party), its contract members (decision date, target grade,
approved estimate), the request's target grade and stored estimate in HR.Movements, its acceptance scenarios, and — if a promotion may
lower nothing but must raise by a step rather than to the grade's value — its own base rule.
