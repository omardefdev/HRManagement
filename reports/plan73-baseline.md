# PLAN-73 baseline (P0, P-3) — a movement's pay effect

Read on 2026-12-15 (UTC) from `origin/main` `9b551e2a` (PLAN-72 merged), the demo server (read-only, as the database superuser,
psql over ssh, one session each), the first local stack (P5, the lab's part of 0.4) and two read-only inventories of the source. The
plan file `docs/acceptance-plans/PLAN-73-*.md` is on no branch and in no open PR: the prompt
(`docs/acceptance-plans/execution/PLAN-73-AGENT-PROMPT.md`) is the specification.

## 0.2 The build and the plan's filters

- `dotnet build HRManagement.slnx -warnaserror`: 0 errors, 508 s (compiler servers off).
- Unit filters `PayProfileChange|Iam053|Pay055|Int003|Fun003|Syr008|TransferExecuted|PayProfileWriters`: **380 passed, 0 failed** (11 s).

## 0.3 The doubling, reproduced on PostgreSQL

`Mov073TransferPayEffectPostgresTests` (written first): Payroll's real consumers (`TransferPartyConsumer`, `TransferExecutedConsumer`,
`SecondmentPartyConsumer`, `SecondmentExecutedConsumer`) on RabbitMQ, the consumer outbox and the inbox receipt as Payroll.Web runs
them, the database as `payroll_app` on a migrated database (`Mov073PayrollHost`). An employee at base 400,000 in grade G-LOW; the
target grade G-UP has a scale value of 450,000, so the difference is **50,000**, which is what the executor typed before this plan.
Red on `9b551e2a`, for exactly the reason (the tuples are base, active versions, versions, change requests, adjustments, their sum):

| Scenario | Expected (this plan) | Today's code |
|---|---|---|
| party step, then the final event | 450,000 · 1 · 2 · 1 · 0 · 0 | **500,000** · 1 · 1 · 0 · **4** · **100,000** |
| secondment (percent 10 %), party step then final event | 400,000 · 1 · 0 · 0 · 0 | 400,000 · 1 · 0 · **4** · **80,000** |
| party step, then the compensation | 400,000 · 1 · 3 · 2 · 0 · 0 | **450,000** · 1 · 1 · 0 · **2** · **50,000** |

- The transfer: the base raised by 50,000 **twice, in place** (no new version, no change request), two one-off payments of 50,000 and
  two zero lines «تسجيل نقل» — the base +100,000 and adjustments of 100,000.
- The secondment: 10 % of the base (40,000) paid as a one-off **twice**, and two zero lines «انتداب لدى».
- The compensation: acknowledged («payroll:transfer-compensate») and nothing undone.

## 0.4 The data (read-only)

### The demo server (2026-12-15T10:36Z, agency `…0001`, the only one)

`payroll_db`:
- `PayrollAdjustments`: 171 rows, sum 18,000.00; **none** whose reason starts with «نقل من», «تسجيل نقل», «بدل انتداب» or «انتداب لدى».
- `EmployeePayProfileHistories` whose `ChangeReason` starts with `Transfer-`: **none**.
- `PayProfileChangeRequests`: 23 (all `Api`, `Cancelled`).
- Grades: one scale, 10 grades, all with a scale value (180,000 – 1,200,000) and bounds; 425 active profiles, **every one with a grade**.
- Runs (Regular): 1 Calculated, 5 Posted (frozen), 1 Approved (frozen), 41 Cancelled.
- `SecondmentAllowancePercent`: **0.00 in every configuration** (the active `LAW_50_2004`; `CIVIL_SERVICE_2026`, `LAW_53_2021`, 22
  `LAW_50_2004_CHK54` drafts, all inactive). Rounding `AwayFromZero`, 2 decimals.

`hr_movements_db`:
- Transfers: 10 Pending, 70 Approved (50 of them `IsCancelled`), 10 Rejected — **no executed transfer**.
- Secondments: 4 Pending, 4 Approved, 8 Active, 4 Closed — 12 activated **by the demo seed**, never through the saga.
- `TransferFinancialImpacts`: 20 rows (salary 495,000, allowance 105,500; notes «أثر مالي ضمن سلم الدرجات» ×16, «انخفاض بدلات مرتبط
  بالوحدة المصدر» ×4) on 20 Approved transfers, each with a seeded execution record «تم تنفيذ النقل وتحديث الملاك» —
  `DemoMovementsSeeder`'s rows (random amounts), neither the execution's nor the free page's; none reached Payroll.

**The list for the owner (demo):** nothing was applied twice, or at all: no movement adjustment, no transfer snapshot, no executed
transfer; the 12 activated secondments never went through Payroll, and the old handler would have paid them 0 % anyway.

### The lab (the first local stack, P5)

Recorded in `reports/plan73-progress.md` (P5) when the first stack is up: the same readings on the acceptance seed, before any class.

## Writers of a pay profile, and makers of an adjustment from a movement

`PayProfileWritersTests` (`src/Tests/HRManagement.UnitTests/Architecture/PayProfileWritersTests.cs`) allows six writers (capped at 6):
`PayProfileChangeApplier`, `HandleEmployeeCreatedHandler`, **`HandleTransferExecutedHandler`**, `HandleSeparationCompletedHandler`,
`RestoreDisciplinaryDeactivationHandler`, `DemoPayrollSeeder`. Read against the code, every listed writer writes and nothing else does.
`HandleTransferExecutedHandler` is the only one that **changes pay** in place: `OrgUnitId`, `RegimeCode` and `BaseSalary += salaryChange`.

Adjustments from a movement: `HandleTransferExecutedHandler` («نقل من … إلى … — Transfer-{employee}-{yyyyMMdd}» of the salary and the
allowance difference together, and a zero «تسجيل نقل»), `HandleSecondmentExecutedHandler` («بدل انتداب — Secondment-{id}» =
`SecondmentAllowancePercent` of the base, rounded with `decimal.Round(x, 2)` (to even), and a zero «انتداب لدى»). Promotion and loan:
nothing in Payroll. No seed makes a movement adjustment (`DemoPayrollSeeder`'s 20 adjustments have other reasons;
`DemoMovementsSeeder` writes `TransferFinancialImpact` rows in HR.Movements).

Readers of `SalaryChange` / `AllowanceChange` / `PayrollRegimeCode` on the movement contracts: **Payroll only**
(`PayrollEventConsumers.cs`, both consumers). HR.Core, HR.Contracts, Auth.Directory, Admin.Logistics, HR.Health, HR.Training and
HR.Movements read ids, units, dates and regimes — no amount. `Admin.Logistics`' `TransferExecutedConsumer` checks
`Supports(m.SchemaVersion, supportedMax: 2)` while the contract is at 3 (seen; not this plan's).

## The applier's rules for a system change

- `ApplySystemChangeAsync` (PLAN-53/55): automatic sources only; kinds `BaseSalary`, `PayGrade`, `BaseSalaryAndGrade` (the proposal must
  carry what its kind names); **no unit and no regime** (`PayProfileVersionChange` already has both, the applier passes neither).
- The month-start rule (`CheckRequestedDate`) applies to a manual or API request only, never to a system change.
- The grade's bounds and the settled month are checked for a person's request only; for a system change `CheckAsync` checks only
  «no active profile» and «a date before the current version» (`BeforeCurrentVersion`), both refusals by name.
- A date in a settled month does **not** refuse a system change (a frozen run reads its snapshot); a settled month is
  `FindBlockingRunAsync`: a run whose period contains the date, not reversed or cancelled, frozen or approved or posted (or a Regular run
  calculating or validating), that covers the employee (a Regular run covers everyone; another type by its lines).
- An open request (pending or scheduled) of the employee is **superseded** by the system change.
- It publishes `IPayProfileChangeApplied` through the bus outbox and **saves once itself**: whatever the caller staged before the call is
  written by that save. A refusal returns a result (no exception) and saves nothing; a unique or concurrency failure returns a
  `Conflict` and leaves the unit of work to the caller.
- Versioning inserts a new row (never in place): the previous version closes the day before the new one starts, with its history
  snapshot; the new version copies every field. **A version starting in the future is active at once.**

## How a month's calculation reads the profile (for P-6)

**One version per employee for the whole run: the one that is `IsActive` when the run's snapshot is taken**
(`PayrollRunJobHandlers.cs`, `EmployeePayProfiles.Where(p => p.IsActive)`), pinned per employee in `PayrollRunInputSnapshot`. The days
paid are that version's own window clipped to the period (`EmployeePayProfileRules.CountEmployeeWorkingDays`); `BaseSalaryRule` prorates
only when `0 < days < period days`. So:
- a version that starts inside the month pays only its own days — the closed version's days in that month are paid by nobody;
- **a version that starts after the month (0 days) is paid the whole month** at its new salary.

P-6's branch is therefore «one version for the whole month»: a decision dated inside a month applies from the next month's first day, and
the days from the date to the month's end are a pending difference. For that to hold, the month's one version must be the one in force in
that month: P1 makes the run's snapshot take, for an employee whose active version starts after the period, the version that version
replaced when it was in force on the period's last day (otherwise December's run, calculated after a transfer dated 15 December, would pay
the new base for the whole of December). A frozen run keeps `PayrollRunInputSnapshot` (profile id and version token), its
`SalaryLine`s and components; it is never recalculated.

## How money is rounded

`PayrollConfiguration.RoundMoney(v) = decimal.Round(v, DecimalPlaces, RoundingMode)` — 2 decimals, `AwayFromZero` by default and on the
demo; the engine, the tax and the end of service use it. Elsewhere 2 decimals `AwayFromZero` is hard-coded (proration, advances,
arrears); the old secondment handler alone used `decimal.Round(x, 2)` (to even). The pending difference uses the active configuration's
`RoundMoney`.

## The saga (HR.Movements, `TransferSecondmentStateMachines.cs`)

- Transfer parties, all at once (each service filters by `Party`): Payroll, HR.Core, Auth.Directory, Admin.Logistics; timeout 30 min.
  Secondment: Payroll, Auth.Directory.
- `AwaitingParties`: an acknowledgement marks its party; the last one publishes `ITransferExecuted` and completes. A fault or the timeout
  opens an intervention (`IProcessInterventionRequested`) and waits.
- **A resume re-sends `IExecute*Party` to every pending party, built from the saga's state, under a new message id** — the inbox
  (message id, consumer, agency) does not stop it. A late acknowledgement in `AwaitingIntervention` is ignored, so the party is executed
  again on the resume.
- A compensation (a cancellation while some parties completed) sends `Compensate = true` to the completed parties in reverse order, all at
  once; it carries no regime. Acknowledgements carry no «compensated» flag. A fault while compensating opens an intervention, and a
  resume then sends **forward** commands (`Compensate = false`) — MOV-E's.
- `PartyAckFlow` guarantees one outcome per delivery attempt (the work and its acknowledgement, or a fault after rolling back to a
  savepoint); it does no deduplication. The consumer outbox stores what a consumer publishes in the transaction of its work.
- A transfer cannot be cancelled after its execution from the page (the cancel needs a future effective date, the execution a reached
  one): the compensation is reachable through the intervention API (`api/process-interventions/{id}/cancel`).
- The effective date travels in no message: `ExecutedAt` is `UtcNow` at the click.

## The grades

- Payroll: `EmployeePayProfile.PayGradeId` → `PayGrade` (`GradeCode`, `BaseSalary` = the scale value, `MinSalary`, `MaxSalary`) in a
  `SalaryScale` (`EffectiveFrom`, `EffectiveTo`, `IsActive`); unique `(SalaryScaleId, GradeCode)`.
- HR.Core knows a position's grade by code (`FundedPosition.GradeCode`, `OfferLetter.GradeCode`); the contract carries it
  (`IContractActivated.PayGradeCode`) and Payroll resolves it in the active scale in force at the start date. HR.Core asks Payroll through
  `api/internal/pay-grades/{code}` (`PayrollGradeLookup`, HR.Core's client only).
- The lab and the demo: one scale per agency (`GOV-2026`, `{agency}-GOV-2026` in acceptance), grades G1 (1,200,000; 1,000,000 –
  1,500,000) to G10 (180,000; 160,000 – 200,000); every active profile has a grade. **The rule of P-5 can be computed** in both.

## Who moves employees, and who settles months, in the tests (P-12's list)

- Assert the old handler: `Syr008MovementRegimeTests` (the regime set by `HandleTransferExecutedHandler`), `MassTransitConsumerTests`
  (a «Secondment-{id}» adjustment), `Phase3Tests` (`ITransferExecuted.SchemaVersion == 3`, the impact's defaults),
  `PayProfileWritersTests` (the handler listed); `Pay056NetFormulaTests` and `PayrollFinancialInvariantsTests` use a zero «تسجيل نقل»
  line as data only.
- Execute a transfer or activate a secondment: `Ac06TransferAccessTests` (a seeded employee, no amounts), `AcMov72ConflictGateTests`
  (its own hires — **no active pay profile**, an HR.Core hire), `AcIam50ApproverReachDelegationTests` (the approver's 403),
  `Mov072ConflictPostgresTests` (calls `Execute(id, null, null, null)` positionally); no E2E tour posts an amount.
- Read a salary change: `AcIam53SalaryChangeTests`.
- Settle months (freeze, approve or post): `Ac12PayrollSodTests`, `AcPay56…`, `AcPay58…`, `AcPay59FullCycleTests` (cycle stack),
  `AcSep64FinalSettlementTests` (settlement stack), `AcIam53…` (freeze-status), with their entries in `payroll-months.json`.
- Counts a movement could move: `scripts/acceptance-verify.ps1` (`DATA-PAYPROFILE` 1489 profiles, exact), the picture tool's
  `PAY054_VPS_INPUTS`, `PAY055_VPS_PROFILES_MD5`, `SEP060_VPS_PROFILES` and its per-table counts.

## `main`'s runs

- The last nightly run: `ci` schedule **49342759760** (2026-12-14T17:03Z, `4bae4d9f`) — success.
- After PR #78 (`9b551e2a`): `ci` push 49419142300 success; the full run by hand `ci` 49419422675 success; `hardening-check`
  49419142084 success; `dated-obligations` 49428762053 success.
