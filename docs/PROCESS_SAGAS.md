# Process Sagas (INT-003)

Orchestrated process managers for **hire**, **separation**, **transfer**, and **secondment**.

## Technology

- MassTransit Automatonymous state machines
- EF Core saga repository (PostgreSQL) on Contracts / Movements DbContexts
- Delayed message scheduler for party timeouts
- Inbox (INT-002) on party commands/ACKs

## Ownership

| Saga | Service | Correlation |
|------|---------|-------------|
| `SeparationStateMachine` | HR.Contracts | `SeparationRecordId` |
| `HireCaseStateMachine` | HR.Contracts | `ServiceTransactionId` |
| `TransferStateMachine` | HR.Movements | `TransferRequestId` |
| `SecondmentStateMachine` | HR.Movements | `SecondmentRequestId` |

## Flow

1. Operator completes local prerequisites (DOM-001 checklist with actor/evidence).
2. Publish/Execute starts saga (`IStart*Saga`) — does **not** mean platform-complete.
3. Saga publishes `IExecute*Party` per mandatory party.
4. Party executes (Inbox-safe) and publishes `I*PartyCompleted` / `I*PartyFaulted`.
5. When all parties ACK → saga publishes final domain event (`ISeparationCompleted` / `IHireCaseCompleted` / `ITransferExecuted` / `ISecondmentExecuted`).
6. Timeout or fault → `AwaitingIntervention` + `ProcessInterventions` row (never silent success).

## Mandatory parties

| Journey | Parties |
|---------|---------|
| Separation | **HR.Contracts** (PLAN-63, first: the leaver's pending requests; item `PendingRequestsClosed`), Payroll, HR.Core, IDCard, Auth.Directory, Admin.Logistics, IT.Infra, Records.Archive, **HR.Health** (PLAN-62; item `InsuranceClosed`) — nine parties |
| Hire | HR.Core, Payroll, **Auth.Directory**, IDCard, Archive, IT.Infra |
| Transfer | Payroll, HR.Core, Auth.Directory, Admin.Logistics |
| Secondment | Payroll, Auth.Directory |

Configurable via `Sagas:Separation|Hire|Transfer|Secondment:MandatoryParties`. The separation's list is written out in HR.Contracts'
`appsettings.json`; the configuration binder appends a configured array to the property's defaults, so the saga dedupes it (PLAN-62).
The saga publishes `ISeparationCompleted` as SchemaVersion 3, which its four version-checking consumers (Auth.Directory, Admin.Logistics,
IT.Infra, IDCard) accept.

## Compensation

| Journey | On cancel / compensate |
|---------|------------------------|
| Separation | **PLAN-63: a true cancel.** `IExecuteSeparationParty` with `Compensate=true` to the completed parties (reverse order), to Auth.Directory when it was the party that faulted (PLAN-62), and always to HR.Contracts, last (the execution command ended the contract before any party ran). Each party gives back only what its separation took, by its marker (the compensation table: FUN_002_RECONCILIATION_CHECKLIST); a party that cannot faults into the intervention (`Compensated=true`). Payroll moves no money: it reactivates the profile its separation closed and cancels only a Draft settlement |
| Hire | Intervention + resume؛ **FUN-001:** `ICancelHireSaga` يعيد إرسال parties بـ`Compensate=true` (تعويض خفيف — انظر FUN_001_RECONCILIATION_CHECKLIST) |
| Transfer / Secondment | **FUN-003:** `ICancelTransferSaga` / `ICancelSecondmentSaga` → Compensating؛ soft-cancel على السجلات؛ Loan عبر `ILoanAssignmentEnded` — انظر FUN_003_RECONCILIATION_CHECKLIST |

## Human intervention

- Table: `ProcessInterventions`
- API: `GET/POST /api/process-interventions` (list, resume, cancel) on Contracts and Movements
- Resume republishes `IResume*Saga` without manual SQL

## DOM-001 gate

PLAN-60 replaced the publication with the execution (`ExecuteSeparationCommand`), and it is the only path that starts the separation saga
(`HrContractsSeparationPostPoliciesTests` finds any other call of `StartSeparationSagaAsync`). It runs only on an `Approved` record with its
numbered decision (`DEC-SEP-YYYY-#####`), its pre-execution items done or excepted (the decision, the employee's notification), the
effective date reached in Damascus's time, no legal hold and a valid service regime. In one save with the outbox it ends the contract at the
effective date (`ContractWorkflowRules.Terminate(contract, endDate)`), completes `ContractTerminated` as a System item, moves the record to
`Executing` with its actor and its transaction along, and stages `IStartSeparationSaga`. No person completes `ContractTerminated` by hand.

The record's status follows the saga: a party's fault or timeout (`IProcessInterventionRequested`) → `AwaitingIntervention`; Resume →
`Executing`; `ISeparationSagaFinalized(Success)` → `Completed` (the transaction by `SeparationRecordId`, every party's item acknowledged).
Each acknowledgement completes its PartyAck item (`SeparationPartyAckChecklistConsumer`); a compensation's completes nothing; one consumed
after the finalize replaces only the finalize's `saga:{Party}` placeholder with the party's own evidence (PLAN-62). `AssetsReturned` and
`ItAccessRevoked` keep their party's acknowledgement and complete with their clearance (PLAN-62): the parties report the leaver's custody and
devices (`ISeparationClearanceItemsReported`), their owners close each item with evidence (`ISeparationClearanceItemClosed`), and the record
shows its clearance (`ClearanceStatus`, `ISeparationClearanceStatusChanged`); a record completes on its date with its clearance open.

### The cancel after the execution, and the compensation (PLAN-63)

One cancel path: `CancelSeparationCommand`, from the record's page or through its intervention (`POST api/process-interventions/{id}/cancel`
goes through the same command). From `Executing` or `AwaitingIntervention`, under `HrContractsApprove` and with a reason of 20 characters or
more, it stages `ICancelSeparationSaga` through the outbox and moves the record to `Compensating` («قيد التعويض») with its actor, in one
save; an open intervention of the record is closed with the reason. A `Completed` record needs a corrective decision (wave 2). A record
executed before PLAN-63 (no saga row, or a saga that does not compensate by marker: `CompensatesByMarker` false) is refused with «فصل سابق
لـ PLAN-63 — تعويض يدوي», nothing changed.

The saga keeps its mode (`IsCompensating`):

- **Compensating:** it waits for the compensations' acknowledgements (`ISeparationPartyCompleted` with `Compensated=true`); an execution's
  acknowledgement that arrives now (a party that was held back) is answered with that party's compensation (P-5) and the saga waits for it
  too. All compensated → `ISeparationSagaFinalized(Success=false, Cancelled=true)` → the record `Cancelled` with its reason and its
  transaction `Cancelled` in one save, its open clearance items `Withdrawn`, an intervention left open closed. **`ISeparationCompleted` is never
  published from a compensation**, nor after it.
- **A compensation's fault or timeout** (the same `PartyTimeoutMinutes`, reason «انتهت مهلة انتظار إقرار التعويض») → `AwaitingIntervention`,
  `IsCompensating` kept; the record `AwaitingIntervention`. Its **resume** sends `Compensate=true` to the parties still pending and moves the
  record back to `Compensating`: a resume never executes a separation that is being compensated. A second cancel there resumes the
  compensation.
- **A late acknowledgement:** one that arrives in `AwaitingIntervention` is recorded (the party moves to the completed list); the resume then
  sends only the parties still missing. One that arrives after the end (`Completed` or `Cancelled`) changes nothing; after `Cancelled`, an
  execution's acknowledgement is answered with its compensation.
- The start-up reconciler knows `Compensating` (executed-or-later, open, mapped from the saga's state), and a saga ended `Cancelled` cancels
  the record and the transaction too.
- **Auth.Directory** is compensated by every cancel in which it is a party (its compensation gives back only its own snapshot, nothing when
  it took nothing), and its execution's fault after the cancel is answered with its compensation: Keycloak is not transactional, so a last
  attempt may have taken the roles before it faulted.
- **A cancel is told to a saga that exists and has not completed:** before the saga consumed its start the command refuses («بدأ تنفيذ الفصل
  للتو…» — the person retries), and once every party acknowledged it refuses as for a completed record. A cancel staged in the very moment
  the saga completed leaves the separation complete: the record completes with its transaction, and an intervention says the cancel came
  too late (a corrective decision).
- **After the end:** a compensation that faults after `Cancelled` opens an intervention whose resume sends that compensation again.
  HR.Core's refusal after the completion keeps its own intervention beside any other, and the saga's end never closes it.

### HR.Core's party (PLAN-63)

HR.Core is a real party: before it acknowledges it checks that the employee's status can move to the separation's (else it faults with the
transition's message — an intervention, never a silent warning); it vacates the leaver's funded position with a `Vacated` version carrying
the decision's number (evidence `hrcore:vacated:{positionId}`, or `hrcore:no-position`), recorded in `SeparationEffects`. Its compensation
occupies that position again only if it is still vacant with no open requisition (else «المنصب أُسند لغيره أو له طلب شاغر مفتوح — يلزم
تدخل»). A refusal after the completion (`SeparationCompletedConsumer` cannot set the status) publishes `ISeparationPostCompletionFaulted`:
the record keeps `Completed` with its `PostCompletionIssue`, and an intervention opens that neither resumes nor cancels — `resolve` closes it
with a note once a person fixed HR.Core. The positions left `Occupied` by leavers before this release are listed (and, by the owner, vacated)
by `scripts/sep063-vacate-orphan-positions.ps1`.

## Metrics (`HRManagement.Saga`)

`saga_started`, `saga_completed`, `saga_timed_out`, `saga_intervention_open`, `saga_compensated`
