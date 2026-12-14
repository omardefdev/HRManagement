# PLAN-72 — baseline (P0, P-3)

Read on `feature/plan-72-mov-conflict-gate` from `origin/main` `4bae4d9f` (PLAN-71 merged through PR #76, PR #77 after it),
2026-12-14. The plan file `docs/acceptance-plans/PLAN-72-mov-movement-conflict-gate.md` is in no branch, remote or open PR:
the prompt (`docs/acceptance-plans/execution/PLAN-72-AGENT-PROMPT.md`) is the specification.

## 0.2 — the build and the plan's filters

- `dotnet build HRManagement.slnx -warnaserror`: 0 warnings, 0 errors, 4 min 35 s (12:17:50Z → 12:22:25Z).
- Unit project, filter `Fun003|MovementWorkflowRules|TransferWorkflowRules|Iam050|Syr008|Msg040Movements|Mov072`:
  147 passed, **1 failed — the reproduction below, red on purpose** (8 s).

## 0.3 — the old gate reproduced by a test

`Mov072ConflictRulesTests.An_executed_transfer_does_not_block_a_second_transfer_of_the_same_employee`: a transfer `Executed`
30 days ago and a second one `Approved` today for the same employee. The test asserts «no conflict» and fails on the old rule:

```
Failed Mov072ConflictRulesTests.An_executed_transfer_does_not_block_a_second_transfer_of_the_same_employee
  Error Message: an executed transfer is a finished movement: it conflicts with nothing (D-72-1)
```

The reason is the old rule's own text (`MovementWorkflowRules.HasConcurrentMovementConflict`): any other transfer
`Approved` **or `Executed`**, not cancelled, with no date, is «a concurrent movement». The three callers load every
non-cancelled transfer, secondment and loan of the employee from the beginning of time. The case stays as the first case of
the new table (P-4).

## 0.4 — the data

### The demo server (read-only, `hr_movements_db`, 2026-12-14T12:2xZ, one agency `…0001`, 123 rows)

| Kind | Pending | Approved | Active | Rejected | Executed | Closed | Cancelled |
|---|---:|---:|---:|---:|---:|---:|---:|
| Transfer | 10 | 20 | — | 10 | **0** | — | 48 (all were Approved) |
| Secondment | 4 | 4 | 8 | — | — | 4 | 0 |
| Loan | 4 | 4 | 4 | — | — | 3 | 0 |
| Delegation | 0 | 0 | 0 | — | — | 0 | 0 |
| Promotion | 0 | 0 | — | — | 0 | — | 0 |

- Employees with more than one movement that is not cancelled: **4** (their movements: transfer Approved 1; secondment
  Approved 1, Active 3; loan Pending 1, Approved 1, Closed 2).
- **Requests the old gate holds today** (an Approved transfer, secondment or loan whose employee has another movement the old
  rule counts): **2** — 1 transfer, 1 loan. P-8's report lists them by id and says what the new rules say of each.
- **Rows the new constraints would refuse: none.** No employee has two transfers Approved and not cancelled; no secondment,
  loan or delegation (Approved or Active, not cancelled) overlaps another of the same kind for the same employee. Across
  kinds: 0 overlapping temporary pairs. No period ends before it starts. → no Stop.
- **Temporary movements past their end date that nobody closed:** secondments 1 Approved and 5 Active, loans 2 Approved and
  2 Active (10). Not this plan's to close (MOV-E); shown in the report.
- There is **no executed transfer on the demo** (the 48 cancelled transfers were Approved; the server checks of PLAN-50
  cancel what they approve). AC-MOV-72's server check that needs «an employee with an executed transfer» says so if it finds
  none (P-9).
- The 20 Approved transfers come from the demo seed (below): their employees have an **open** transfer by D-72-1.

### The acceptance and demo seed (`DemoMovementsSeeder`, read in code; counted on the first stack in P5)

- Runs in the Demo profile (base date = UtcNow) and, through `AcceptanceMovementsSeeder`, once per agency in the Acceptance
  profile (base date `AcceptanceSeedCatalog.ReferenceDate` = 2026-08-01). Fixed random generator per agency.
- Transfers (Demo 40; A 90, B 21, C 9): status by `i % 4` → Approved, Approved, Pending, Rejected; the first 20 Approved get a
  `MovementExecutionRecord` but stay Approved. Secondments (20; 34/8/3): Pending, Approved, Active, Active, Closed. Loans
  (15; 22/5/3): Pending, Approved, Active, Closed. No promotion, no delegation, nothing cancelled.
- Employees are distinct **within each kind**: no employee gets two open transfers, and no two same-kind temporary periods
  overlap → the seed obeys the new constraints (the seeder needs no correction for them). Across kinds the three shuffles
  are independent, so an employee may hold an Approved transfer and an Approved/Active secondment or loan at once: such
  pairs are what the new rules call a conflict only if the periods overlap; no constraint covers a pair across tables.
- `scripts/acceptance-verify.ps1` counts exactly 120 transfers, 45 secondments, 30 loans (and per-agency volumes).

## Every place a movement's state changes

| Site | Change | Checks today | Check and save in one transaction? |
|---|---|---|---|
| `TransferRequestsController.Create` | new, Pending | scope, regime fields | no (three saves) |
| `TransferRequestsController.Edit` | fields of a Pending request (employee too) | Pending, scope | n/a |
| `TransferRequestsController.Approve` | Pending → **Approved** | state, acting, creator, SoD, scope, regime | no (tracked save; optimistic concurrency token) |
| `TransferRequestsController.Reject` | Pending → Rejected | state, acting, scope | no |
| `TransferRequestsController.Execute` | Approved → **Executed** (`ExecuteUpdate` claim) + saga start | date, checklist, **old gate** (read before the transaction) | claim and messages yes (`OutboxUnitOfWork`), the gate's read no |
| `TransferRequestsController.Cancel` | soft cancel (Pending/Approved; Executed before its date → saga cancel) | state | no |
| `SecondmentRequestsController.Approve` | Pending → **Approved** | state, acting, creator, SoD | no |
| `SecondmentRequestsController.Activate` | Approved → **Active** + `IStartSecondmentSaga` | date, checklist, **old gate** | no (one save) |
| `SecondmentRequestsController.Close` / `Cancel` | → Closed / soft cancel (+ saga cancel) | state | no |
| `LoanAssignmentRequestsController.Approve` | Pending → **Approved** | state, scope, acting, SoD | no |
| `LoanAssignmentRequestsController.Execute` | Approved → **Active** + `ILoanAssignmentExecuted` | date, checklist, **old gate** | no (one save) |
| `LoanAssignmentRequestsController.Close` / `Cancel` | → Closed / soft cancel (+ `ILoanAssignmentEnded`) | state | no |
| `PromotionRequestsController.Approve` | Pending → **Approved** | state, acting, creator, regime | no |
| `PromotionRequestsController.Execute` | Approved → **Executed** + `IPromotionExecuted` (PLAN-40) | date, checklist | one save (state + outbox) |
| `DelegationRequestsController.Approve` | Pending → **Approved** | state, acting, creator | no |
| `DelegationRequestsController.Execute` | Approved → **Active** + `IDelegationExecuted` (PLAN-40) | date, checklist | one save |
| `DelegationRequestsController.Close` | → Closed | state | no |
| `TransferExecutedConsumer` (saga end, `ITransferExecuted`) | Approved → **Executed** (fallback; the controller's claim already set it) | not cancelled | one save |
| `TransferPartyAckConsumer.CompensateAsync` | Executed → **Approved** when the effective date is still ahead | date | one save |
| `InternalPlacementCompletedConsumer` | new Pending transfer | a same Pending transfer exists | one save |
| `ProcessInterventionsController.Resume` / `Cancel` | publishes the saga's resume/cancel; changes no request | intervention Open | n/a |
| Sagas (`TransferStateMachine`, `SecondmentStateMachine`) | saga states only; `ITransferExecuted` / `ISecondmentExecuted` | — | — |
| `DemoMovementsSeeder` (Demo, Acceptance) | inserts requests in every state | one-shot receipt | yes (acceptance) |
| Jobs | none changes a movement | — | — |

No action takes a lock; the old gate reads lists and checks in memory, at three places, never at an approval, and knows three
kinds of five. `TransferPartyAckConsumer`'s reopening branch and `CanCancelAfterExecutePreEffective` cannot be reached
today (an execution needs its effective date reached); both stay, and the reopening passes the guard (P-5).

## The five kinds' Arabic names and the status texts (the views' own)

- `TransferRequest` «طلب النقل» (نقل); `SecondmentRequest` «طلب الانتداب» (انتداب); `LoanAssignmentRequest` «طلب إعارة»
  (إعارة); `DelegationRequest` «طلب الندب» (ندب); `PromotionRequest` «طلب الترفيع» (ترفيع).
- `ApprovalStatus`: معلق، معتمد، مرفوض، ملغى، منفّذ. Secondment, loan, delegation: قيد الانتظار، معتمد، نشط، مغلق.
  Promotion: قيد الانتظار، معتمد، منفّذ، ملغى.

## Where each fact about an employee lives, and who may read it

| Fact | Owner | Route today | Readable by HR.Movements? |
|---|---|---|---|
| Current status (`EmploymentStatus`: Active, Suspended, Terminated, Retired, OnLeave, Seconded, Resigned, Deceased, Merged, Anonymized, PendingActivation) and its history | HR.Core (`Employee.CurrentStatus`, `EmploymentStatusHistory`) | `GET api/internal/employees/{id}/lifecycle-flags` (`ServicePolicies.HrCoreLifecycleS2S`: `svc-hr-contracts`, `svc-hr-movements`, scope `hr-core.lookup`) → `{employeeId, legalHold, legalHoldReason, status}` | policy admits it; no call yet (`allowListExceptions`) |
| An open separation record (Draft, PendingApproval, Approved, Executing, AwaitingIntervention, Compensating — `SeparationWorkflowRules.OpenStatuses`) | **HR.Contracts only** (`SeparationRecord`; one open per employee by a partial unique index) | none; HR.Contracts has **no** `api/internal` route | **no** — HR.Core learns of a separation only at its execution (`SeparationEffect`) and its completion (`LastSeparationRecordId`, a terminal status) |
| A running leave | HR.Contracts (`LeaveRequest`), mirrored in HR.Core as `CurrentStatus = OnLeave` (`LeaveApprovedConsumer` when the window covers today; `LeaveScheduleReconciler` hourly) | the status above | through the status (may lag up to an hour: a notice only) |
| Active service regime | HR.Core | `POST api/internal/service-regime/active-regimes` (`HrCoreInternalS2S`) | yes (`IHrCoreActiveRegimeClient`) |

- The agency travels in `X-Tenant-ID` (`ForwardTenantHandler`); HR.Core accepts it from services (`AcceptHeaderFrom =
  Services`), and row security keeps other agencies out (another agency's employee answers 404).
- HR.Movements' service account: `svc-hr-movements`, scope `hr-core.lookup` only (realm, wiring, k8s, compose). There is no
  HR.Contracts audience (`ServiceApiAudiences`), scope or endpoint anywhere; the Keycloak reconcile creates the matrix's
  scopes with their audience mappers and each client's optional scopes on every deploy (`deploy/keycloak/reconcile.sh`).
- **Consequence for P-6:** the status comes from HR.Core through a new route; the open separation comes from HR.Contracts
  through a new route for HR.Movements alone — with a new scope `hr-contracts.lookup` and audience `api-hr-contracts`, in
  the realm's code, the wiring matrix and every chain, arriving through the deploy's reconcile.

## Does an exclusion constraint fit the three temporary tables?

- Each table has `TenantId`, `EmployeeId` (uuid), `StartDate`/`EndDate` (date), `Status` (int) and `IsCancelled`: a period
  `daterange("StartDate","EndDate",'[]')` with a partial `WHERE "Status" IN (1,2) AND NOT "IsCancelled"` needs no redesign.
- `uuid WITH =` in a GiST exclusion constraint needs **`btree_gist`** (PostgreSQL 16.16 on the demo; available, 1.7, not
  installed; installed extensions: `plpgsql` only).
- `btree_gist` is a trusted extension: it needs `CREATE` on the database. The database owner is the administrator
  (`hrm_admin`); **`hr_movements_migrator` has no `CREATE` on `hr_movements_db`**, and the application role neither. So
  the migration cannot create it alone.
- **It fits** with one step in the administrator's bootstrap, which already runs before every migration on every deploy
  (`deploy/bootstrap/bootstrap.sh`, step 3: roles; the development path `docker/init-service-roles.sh` wraps the same SQL):
  `CREATE EXTENSION IF NOT EXISTS btree_gist` in `hr_movements_db` as the administrator; the migration then creates the
  constraints as the migrator (it owns the tables), with `CREATE EXTENSION IF NOT EXISTS` for stacks that migrate as the
  administrator (E2E). No table changes shape; no role gains a privilege. Applied in P2.

## Who moves employees in the tests (P-11's list)

| Class / site | Kinds and transitions | Employee |
|---|---|---|
| `Ac06TransferAccessTests` | transfer create, approve, execute (saga) | seeded, random in BR1, **excludes any transfer 0/1/4 and secondment/loan 1/2 and any separation record** (the old gate's shape) |
| `AcIam50ApproverReachDelegationTests` 50a | transfer create+approve (**left Approved**); second transfer Pending; promotion create+approve (left Approved) | seeded, `OFFSET 7` (transfer), `OFFSET 9` (promotion) — the same every run |
| `AcIam50ApproverReachDelegationTests` 50e | transfer create+approve on behalf (**left Approved**) | the same `OFFSET 7` employee → **two open transfers for one employee: refused by the new gate** |
| `AcIam50VpsChecks` (demo) | transfer create, approve (also on behalf), cancel in `finally` | `CurrentStatus = 0 offset 3`, all agencies — may hold an open movement on the demo |
| `AcInt37ProductionWiringTests` 37e | transfer create, promotion create (Pending, never cancelled) | `EmpBr1Id` first |
| `AcMsg40AtomicPublishingTests` 40a, 40g | promotion inserted Approved by SQL, executed through the page; 40g inserts an Executed one | lowest `EmployeeId` with an open record in agency A |
| `Iam050MovementApprovalOnBehalfTests` (unit, in-memory) | transfer approve/reject; secondment, loan, delegation, promotion approvals | new Guid each |
| `Iam052MovementsDelegateScopeHttpTests` (Testcontainers, real `Program`) | approvals refused (403) before any gate | new Guid |
| `Msg040MovementsPublishOrderTests` (integration) | promotion execute, delegation execute | new Guid |
| `SoDForgedApproverTests`, `SoDPolicyIntegrationTests` | transfer approve | new Guid |
| `Data001ConcurrencyMatrixTests` | `ExecuteUpdate` race on one transfer (no controller) | new Guid |
| `Fun003MovementsJourneyTests` | asserts the old gate (`Concurrent_movement_conflict_detected`) | new Guid |
| `Ops069SeedsPostgresTests` | runs `AcceptanceMovementsSeeder` twice | seed |
| E2E | pages only (GET) | — |
| Fixtures (`tests/acceptance/fixtures/`), scripts | none writes a movement | — |

Constructors that change with the guard: every direct construction of the five controllers (`Iam050…`, `Msg040Movements…`,
`SoD…`). The controllers' HR.Core stand-ins are passed to constructors (`FakeHrCoreActiveRegimeClient`, `Mock.Of`), never by
a product switch.

## `main`'s runs

- After PR #77: push run 49252408913 green; the full run by hand **49252549706 green** (2026-12-14T09:17Z, `4bae4d9f`).
- The last nightly on `main`: 49129630608 (2026-12-13T15:45Z, `aea4a4cb`), green. PLAN-71's full run 49200530363 was red on
  AC-MSG-40d's date only (fixed by PR #77).
