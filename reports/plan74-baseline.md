# PLAN-74 — the baseline (P-3, plan 0.2–0.4)

Read on `e383b5c6` (PLAN-73 merged), 2026-12-16. Sources: the code (two read-only inventories of the establishment and of the sagas,
and the files they pointed to), the demo's databases (read-only psql over ssh, superuser so every agency counts, ~09:45Z), and the
reproduction below. Raw readings are under `artifacts/plan74/` (never committed).

## 1. The empty promotion, reproduced (0.2)

`Mov074PromotionFlowPostgresTests` (integration, `RUN_TESTCONTAINERS=true`): HR.Movements on its database as `hr_movements_app` with
its guard and bus outbox, HR.Core and Payroll each on its own migrated database as its `*_app` role with its real consumers, the
consumer outbox and the inbox, all on one RabbitMQ (`Mov074PromotionFlowHost`). An approved promotion of an employee in G-LOW
(400,000), whose HR.Core record holds a position of G-LOW and whose unit has a vacant G-UP position, is executed by
`PromotionRequestsController.Execute` itself. Written first; **red on today's code**, one comparison of every outcome:

| Outcome | Expected (this plan) | Today (`e383b5c6`) |
|---|---|---|
| HR.Core employment record's notes | none | `PromotionExecuted 5/1->6/1 Decision=قرار ترفيع 74 …` |
| Payroll (base · active · versions · requests · adjustments) | 450,000 · 1 · 2 · 1 · 0 | **400,000 · 1 · 1 · 0 · 0** |
| Payroll grade in force | G-UP | **G-LOW** |
| Target position | Occupied by him | **Vacant** |
| The position he held | Vacant | **Occupied by him** |
| HR.Core's grade on the record | G-UP | **none (no column)** |

It stays as the regression with the right outcome; its execution path follows the plan's (grade codes, the hold, the saga).

The build: `dotnet build -warnaserror` green. The plan's filters (`Promotion|ServiceRegime|Mov072|Mov073|Msg040|Iam050Movement`) are
green on `e383b5c6` (PR #79's run and `main`'s run 49714072602).

## 2. The data (0.3)

**The demo** (`1b56b51a4c4b`):

| Reading | Value |
|---|---|
| Promotions (any status) | **0** — the list for the owner of promotions executed before this plan is **empty** |
| Open promotions (pending/approved) without a grade code | **0** |
| Delegations (any status) / active ones past their end | **0 / 0** |
| Execution records of a promotion or a delegation | 0 |
| Lines of notes from a promotion or a delegation in HR.Core | 0 |
| Employees (agency A) | 500: 425 Active, 75 in other states |
| Active pay profiles / without a grade / employees with no active profile | 425 / 0 / the 75 not Active |
| Positions (all budget year 2026) | G1 10 occupied, 0 vacant · G2 63 / 5 · G4 67 / 10 · G5 95 / 20 · G6 190 / 40 · no G3 position |
| Employees occupying none / one / more than one position | 75 (not Active) / 425 / 0 |
| Vacant positions under a blocking requisition | **all 75**: G2 5 (Approved) · G4 10 (Approved) · G5 20 (18 Approved, 1 Draft, 1 PendingApproval) · G6 40 (38 Approved, 1 Draft, 1 Published) |
| **Free positions** (vacant, no occupant, no blocking requisition) | **0 in every grade** — no promotion on the demo can hold a position today (every regime of the pack asks for one) |
| Scale | one, GOV-2026 from 2026-01-01, G1 1,200,000 … G10 180,000; no two grades share a value |
| Pay-profile versions | one per employee, **seeded** (no change request applied it), dated 2015-11 … 2025-11 |
| Meet 24 months in the grade (law50) by the version's date | **391** of 425 |
| … by the hire date | **425** of 425 (all hired 2005–2024) |

Every demo version is a seed version, so D-74-1's fallback (the hire date, with the notice «محسوب من تاريخ التعيين») is what applies
there to all 425. Every open employment record's regime is law50 (24 months, a vacancy).

**The lab** (the acceptance seed): no seeder makes a promotion or a delegation (`DemoMovementsSeeder`, `AcceptanceMovementsSeeder`,
the seed packs); the classes that make them are listed in §9. The first stack's readings are taken in P6.

## 3. The grades (0.4)

The existing requests' numbers **cannot be tied to a `GradeCode`**: the demo has none, and the codes run `G1` (the highest,
1,200,000) down to `G10`, while `ValidatePromotion` asks for a larger number — the two orders run against each other. No mapping is
invented; an open request recorded before this plan (none on the demo) cannot be approved or executed and is cancelled and recorded
again (P-4).

## 4. How a grade is known in each service

- **Payroll** is the source: `PayGrade` (`GradeCode` ≤ 20 in positions, ≤ 50 in requests, `BaseSalary`, `MinSalary`, `MaxSalary`) in
  a dated `SalaryScale`; the grade in force on a date is the latest active scale in force with that code
  (`MovementPayPlanner.GradeInForceAsync`). `PayGrade` has no rank: «higher» is the scale value.
- **HR.Core**: `FundedPosition.GradeCode` holds the same code (the demo: `G1`…`G10`); the hire's offer carries the position's grade
  and the contract's activation prices the profile by it (PLAN-55, through the applier, source «تفعيل عقد»).
  `EmploymentRecord` has **no grade**.
- **HR.Movements**: two typed `int`s (`FromGrade`, `ToGrade`) tied to nothing.
- **A decision-entered version:** every version the applier makes has a `PayProfileChangeRequest` whose `AppliedProfileId` is that
  version (sources: manual, API, contract activation, promotion, transfer, correction). A seeded or imported version has none →
  «no reliable date» (D-74-1). A version is closed in place the day before the next starts (`EmployeePayProfileVersioning`);
  placeholders (not in force, not closed) are not service.
- **A run in one grade:** consecutive versions with the same grade code (a transfer inside the grade, a compensation that restores
  it) — the day the employee entered his grade is the earliest version's start in that unbroken run.

## 5. The establishment

- `FundedPosition` (`Vacant`, `Occupied`, `Frozen` stored as text; `OccupantEmployeeId`; `BudgetYear`; unique `(TenantId,
  PositionCode, BudgetYear)`; no concurrency token). `EstablishmentService.AssignEmployee` / `VacatePosition` (pure) plus the
  establishment's log line `IFundedPositionVersionService.AppendFromPositionAsync(position, Occupied|Vacated, …)` (it saves itself).
- **Writers:** the hire (`RecruitmentHireClosureService`: vacates the internal mover's previous position, then requires `Vacant` and
  assigns), the hire's compensation, the separation (vacates; its compensation re-takes the same position only when it is `Vacant`,
  without occupant and without a blocking requisition), freeze/unfreeze (`EstablishmentChangeApplier`, which cancels blocking
  requisitions), the creation through an establishment change, the seeds.
- **«Free» today** is written out three times: the separation's compensation (above); the requisition (`CanCreate` = `Vacant`, plus
  no requisition in `RequisitionWorkflowRules.BlockingStatuses` = Draft, PendingApproval, Approved, Published, also a filtered
  unique index); the lifecycle's Submit/Publish (`Vacant`).
- **A requisition holds a position** only by being in a blocking status (the filtered unique index); the position's status stays.
- **The budget year:** only the requisition's position picker bounds it (`Vacant && BudgetYear == year`, the year defaulting to the
  current one); the requisition's POST, submit and publish do not check it. The acceptance seeds' positions are of 2026.
- **Making a funded position through the product:** HR.Core's form `ui/hr-core/FundedPositions/Create` (HrCoreWrite, a central
  user: `central-a`, `central-a2`, …) makes a draft establishment change; it is submitted (`api/establishment/changes/{id}/submit`)
  and approved in two steps (`central-a2`, then `a-management-approver`), and applied (AC's `EstablishmentChangeFlow`).
- **Units:** `OrgUnit.ParentId` and `MaterializedPath` (`/{id}/…/{id}/`); no «ancestors nearest first» helper exists.
- **HR.Core's answer for HR.Movements:** `GET api/internal/employees/{id}/movement-eligibility` under `HrCoreMovementEligibilityS2S`
  (service account, `hr-core.lookup`, client `svc-hr-movements`): the status and whether it stops a movement.

## 6. What PLAN-73's service gives a promotion

- `MovementPayEffectService`: the row is claimed under `IX_MovementPayEffects_OnePerRequest (TenantId, MovementType,
  MovementRequestId)`; `MovementPayEffectKind` has Transfer (0) and Secondment (1) — a third kind fits the key unchanged.
- `MovementPayPlanner.PlanTransferAsync`: the date (`MovementPayRules.FirstCandidateStart`, settled months skipped through
  `FindBlockingRunAsync`), the target grade in force at the start, `MovementPayRules.NewBase` (max of the paid base and the scale
  value), the bounds (`CheckBoundsAsync`), the applier's own check, the pending difference. A promotion's entry reuses all of it and
  adds: the current grade must be the request's, the target must be higher, the unit and regime never move.
- The estimate's route (`api/internal/movement-pay-preview`, `/grades`) under `PayrollMovementPreviewS2S`; the client
  `MovementPayEstimateClient` (5 s, no cache).
- The compensation's four cases are by the row (`CompensateAppliedAsync` reads the row's kind-free before/after values).
- `StageSystemChangeAsync` with source `Promotion` (3, «ترفيع»): allowed (an automatic source), used today by tests only.
- `Mov073SingleApplyArchitectureTests` M1 names the two party consumers; M2 the source «نقل»; M4 the final events.

## 7. The sagas

- The secondment's (`TransferSecondmentStateMachines.cs`): correlated by the request id; states AwaitingParties, AwaitingIntervention,
  Compensating, Completed, Cancelled; a timeout schedule (`ConfigureConsumeTopology = false`); the intervention
  (`IProcessInterventionRequested` → `ProcessInterventionRequestedConsumer`, Transfer/Secondment only; `ProcessInterventionsController`
  resumes or cancels by saga type); the state in `SecondmentSagaStates` (EF, `ExistingDbContext<MovementsDbContext>`, pessimistic; its
  `TenantId` set from the message; row security by the startup sweep). A second `Started` for one request is unhandled (retried, then
  `_error`) — the controllers' state checks prevent it.
- The transfer's saga compensates Payroll whenever its step was sent (PLAN-73); `TransferExecutedConsumer` (HR.Movements) marks the
  request executed through the guard on the final event.
- `MovementExecutedEvents.PublishPromotionExecutedAsync`: `IPromotionExecuted` v1 with `DeterministicMessageId.For<IPromotionExecuted>(id)`
  and a ledger row (`PublishedEventLedger`, `AuditLogs`). `MovementsMessagingRepair` republishes an executed promotion with an
  execution record and no ledger row (and a delegation with a record and no ledger row).

## 8. The statuses

Stored as `int` (no conversion). Promotion: Pending 0, Approved 1, Executed 2, Cancelled 3 (unused: `IsCancelled` is used).
Delegation: Pending 0, Approved 1, Active 2, Closed 3. Places that name them by number: PLAN-72's exclusion constraint on
`DelegationRequests` (`"Status" IN (1, 2) AND NOT "IsCancelled"`), `MovementConflictRules.Temporary` (0/1/2, the rest «closed»),
`scripts/mov072-blocked-report.ps1` (promotion `IN (0, 1)`, temporary `IN (1, 2)`), `AcIam50VpsChecks`, `AcMov72VpsChecks`,
`Ac06TransferAccessTests`, `AcIam50ApproverReachDelegationTests`, `AcMov72ConflictGateTests`, `AcMsg40AtomicPublishingTests`,
`Mov072ConflictPostgresTests`. New values added at the end (promotion Rejected 4; delegation Rejected 4, Cancelled 5) are outside
every one of these open sets.

## 9. Who records, approves or executes a promotion or a delegation in the tests (P-13's list)

- Unit: `Msg040ReplayTests`, `Msg040ClassAPublishOrderTests`, `DeterministicMessageIdTests`, `Mov072ConflictRulesTests`,
  `Mov072PanelScopeTests`, `Mov072ReviewFixesTests` (Create with typed numbers), `Iam050MovementApprovalOnBehalfTests`,
  `Iam050MovementApprovalPolicyTests`, `GatewayApproverReachTests`, `Mov072TransitionArchitectureTests`.
- Integration: `Msg040MovementsPublishOrderTests` (promotion Execute → Executed; delegation Execute → Active),
  `Msg040ReplayIntegrationTests`, `Iam052MovementsDelegateScopeHttpTests` (creates 5→6), `Mov072ConflictPostgresTests`.
- Acceptance: `AcMov72ConflictGateTests` (Create 4/5/1/1 and approve), `AcIam50ApproverReachDelegationTests` (Create, approve),
  `AcInt37ProductionWiringTests` (Create), `AcMsg40AtomicPublishingTests` 40a (an approved promotion inserted, executed, one note in
  HR.Core) and 40g (replay).
- E2E: none.
- Positions on the acceptance stacks: `AcSep63SagaCompensationTests`, the leaver fixture (`FreePositionAsync`: a test-side «free»),
  the recruitment classes (`AcHcm26`, `AcHcm29`, `RecruitmentAcceptance.FreePoolPositionAsync`), `AcEst10`.

## 10. The acceptance class's own data

- A hire gets law50 from the hire path (the demo's and the lab's records are law50); its contract starts on the expected start the
  scenario gives (`AcceptanceLeaverFixture.HiredAsync(tag, start, …)`, PLAN-64), and the pay profile starts on that date through the
  contract's activation — a decision-entered (reliable) version. A start 25 months back lies before the seed's settled months
  (2025-08..2026-07, rule `seed-settled`); the promotion's own months come from the registry (P-11).
- Positions: through HR.Core's establishment change (form, submit, two approvals) — through the product.

## 11. CI

`main`'s full run after PR #79: 49714072602 (attempt 3), green, AC-MOV-73 in it. No nightly ran between that run and this plan's
start.
