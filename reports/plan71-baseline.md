# PLAN-71 baseline (P0, P-3) — leave balances

Read on 2026-12-12 (UTC) from `origin/main` `aea4a4cb`, the demo server (read-only, as the database superuser, two psql sessions over one ssh
each, 15 s) and two read-only inventories of the source. The plan file `docs/acceptance-plans/PLAN-71-*.md` is on no branch: the prompt
(`docs/acceptance-plans/execution/PLAN-71-AGENT-PROMPT.md`) is the specification.

## 0.2 The build and the plan's filters

Recorded in `reports/plan71-progress.md` (P0): the solution builds with `-warnaserror`; the filters
`Leave|Ops038|Lva057|SeparationLeaveBalance|Sep064` on the unit project, with their counts.

## 0.3 The data on the demo server (read-only)

| Reading | Demo (`hr_contracts_db`, `hr_core_db`) |
|---|---|
| Agencies with leave data | one: `00000000-0000-4000-8000-000000000001` (the default agency) |
| Policies | Annual 30 (notice 7), Sick 15 (0), Unpaid 90 (14), Maternity 120 (30), Other 10 (3) |
| Balances | 425, all `Annual` 2026, entitlement 30 each (12,750 days), used 3,270 days; 401 with used days, 24 with none |
| Balances of other types | 0 |
| Used > entitlement, or negative | 0 |
| Duplicates on `(TenantId, EmployeeId, LeaveType, Year)` | 0 |
| Requests | 401: Approved 68 (13 per type, 14 Maternity/Sick/Unpaid), Executed 33, Pending 33, Rejected 32, Cancelled 89 |
| Approved without `ServiceTransactionId` | **68 of 68** (the seed writes requests with no transaction) |
| Approved whose transaction is not completed | 68 (none has a transaction) |
| Balances whose `Used` differs from their approved requests' days | 401 (389 with used days and no approved request at all: the seed's used days are random 0–15, not from requests) |
| `EmployeeOrgUnitSnapshots` in HR.Contracts | **0** (no seeder writes them, and the seeded employees never published `IEmployeeCreated`) |
| HR.Core employees | 500: Active 425, OnLeave 25, Seconded 25, Terminated 15, Retired 10; every one has a hire date (2005–2024); none hired in 2026 |
| Active employees without an annual 2026 balance | Active: 0. In service (Active, OnLeave, Seconded, Suspended): **50** (the 25 OnLeave and 25 Seconded, which the seed skips) |
| Row security | `LeaveBalances`, `LeaveRequests`, `LeavePolicies`, `EmployeeOrgUnitSnapshots`: ENABLE and FORCE |
| Separation records | carry the frozen `LeaveDaysBalance` and `LeaveBalanceBasis` (two columns) |

The lab (the prod-like stack) is read when the first stack is up (P6); the acceptance seed's shape is known from the source (below).

### The demo's expected numbers after this release (P-14), written before the deploy

| Step | Expected |
|---|---|
| Migration `LVA071_BalanceLedger` | 425 `Opening` lines (12,750 days, entitlement side) and 401 `Debit` lines (3,270 days, used side), source `LVA071-migration`: **826 lines**; every balance equals its lines |
| Year opening 2026 (the job, after start) | **50** balances (the OnLeave and Seconded employees; all hired before 2026: 30 days each), 50 `Accrual` lines |
| Year opening 2027 (inside the 31-day window from 2026-12-01) | **475** balances (every employee in service; all hired before 2027: 30 days each), 475 `Accrual` lines |
| Closing | none (the policy's `CarryOverMaxDays` is empty: nothing is written) |
| Reconciliation | 0 differences |
| Integrity report | 68 approved requests without a transaction; the approved Annual requests with no `Debit` line counted as the report reads them (P-10) |
| The leave check (`AC_OPS_38_vps_leave…`) | a leave approved and cancelled: one `Debit` and one `Credit` line, netting to zero |

If the deploy lands on or after 2027-01-01 in Damascus, the 2026/2027 numbers move by a year; the record says which applied.

## 0.4 The unique index

`IX_LeaveBalances_TenantId_EmployeeId_LeaveType_Year` (`UNIQUE (TenantId, EmployeeId, LeaveType, Year)`) is present on the demo and in
the model (`ContractsDbContext`); no duplicate exists. No migration for it.

## Every writer of a balance

Production:
- `ApproveLeaveRequestHandler` — the debit (`ExecuteUpdate Used + d <= Total`), and `CreditBalanceBackAsync` after a missing transaction;
- `LeaveCancellation.CancelApprovedAsync` (the person's cancel and the separation party) — `Used = Math.Max(0, Used - d)`;
- `LeaveBalancesController.Create` (a free entitlement, used 0) and `InitializeYear` POST (the policy's whole `MaxDaysPerYear`, no page);
- `DemoContractsSeeder.SeedLeaveBalancesAsync` (Annual, 30, used random 0–15) — run by the demo profile and, **per agency, by the
  acceptance seed** (`AcceptanceContractsSeeder` → `AcceptanceSeedRunner.ForEachAgencyAsync`).
- Migrations touch the table's schema only (`TEN002` back-filled `TenantId`). No script, seed pack or fixture writes `LeaveBalances`.

Tests that write a balance to a database: `AcPol49EngineScopeTests` 49b (SQL `INSERT`, 30/0), `AcceptanceLeaverFixture.RequestsAsync` and
`.Settlement.LeaveBalanceAsync` (the `Create` page, 30), `Data001ConcurrencyMatrixTests` (5/0, and its own `ExecuteUpdate`),
`Sep063ContractsCompensateTests` (30/8), `Ops038DemoDefectTests` (30/0), `OutboxAtomicityIntegrationTests` (`TestDataFactory`, 30),
`Iam052ServiceScopeHttpTests` (30), `Pol049LeaveChannelsTests` (30). In memory only: `Sep064LeaveBalanceTests`, `Phase2Tests`,
`Phase7_BusinessLogicDepthTests`, `Qa002InvariantCoverageTests`. Through the pages (approve then cancel): `AcOps38VpsDemoDefectChecks`,
`AcPol49VpsChecks`, `AcMsg40AtomicPublishingTests` 40d, `AcInt37ProductionWiringTests` 37d, `AcSep63SagaCompensationTests`.

## Every reader of a balance

The balances page (`LeaveBalancesController.Index`, its view); `ValidateLeaveBalance` in the approval; the cancellation; the settlement
(`SeparationLeaveBalanceCalculator`, called once by `ExecuteSeparationHandler`, frozen on the record, carried by the saga to Payroll's
end-of-service settlement); the server checks (`AcOps38VpsDemoDefectChecks` and `AcPol49VpsChecks` pick an employee by remaining days);
`AcMsg40`/`AcInt37` pick seeded current-year balances; `AcceptanceLeaverFixture.BalanceUsedAsync`. No export, report or API reads a
balance. The picture tool counts and hashes every `hr_contracts_db` table (so `LeaveBalances` and the new tables) and has no leave value
of its own; `scripts/acceptance-verify.ps1` counts `LeaveRequests` (420) only.

## Every channel that decides a leave

- Approve, Reject, Cancel, ApproveAjax, RejectAjax (`LeaveRequestsController`, `HrContractsApprove`); Approve and ApproveAjax send one
  command (`ApproveLeaveRequestCommand`).
- The self-service intake (`ProcessLeaveRequestedHandler`) creates or auto-rejects; it never approves.
- The separation party (`ContractsSeparationPartyConsumer`) cancels approved future leaves through `LeaveCancellation` and publishes
  `ILeaveCancelled` itself; its compensation never re-approves.
- PLAN-57's locked-period rule is downstream (HR.Core's consumers); HR.Contracts has no lock check. No API controller and no workflow-engine
  path decides a leave.
- PLAN-49's guard: `Pol049LeaveChannelsTests` (the four channels that create, edit or approve ask the engine once).
- **The fallback:** a request without `ServiceTransactionId` makes the approval complete the employee's newest `LeaveAdvance` transaction
  (no state filter); advances use that type too.

## What HR.Contracts can learn about an employee

- `EmployeeOrgUnitSnapshot` (a shared class mapped by HR.Contracts, HR.Health and Admin.Logistics): `EmployeeId`, `TenantId`,
  `PrimaryOrgUnitId` — no name, status or date. Filled by `EmployeeCreatedConsumer` and moved by `TransferExecutedConsumer`; no seeder
  and no resync writes it (0 rows on the demo).
- `IEmployeeCreated` v6 (REL-004 inventory says 2, stale): employee, name, national id hash, employment type, agency, unit, position,
  regimes — **no hire date, no status**. Published by HR.Core's `EmployeeIntegrationService` (the Create form — `HireDate` optional,
  status Active — and the CSV import — `HireDate = now`) and `RecruitmentHireClosureService` (status PendingActivation,
  `HireDate = expected start`; a **rehire republishes it for the same employee** and keeps the old `HireDate`). Nine services consume it.
- `IEmployeeStatusChanged` v1 (no agency on most publishes) is consumed by Auth.Directory only.
- HR.Core's routes for a service caller: `api/lookup/employees` (paged, every status, no date), `…/by-ids`;
  `api/internal/employees/{id}/service-record` (`HrCoreServiceRecordS2S`: hr-contracts, payroll) returns `HireDate`,
  `CurrentEpisodeStart` and the computed service start — **no status**; `…/lifecycle-flags` returns the status, no date;
  `api/internal/agencies`. **No route lists an agency's employees in service with their hire dates.** This plan adds one internal route
  to HR.Core (a read of `Employee.HireDate` and `CurrentStatus`, no model change), under the service-record policy's callers.
- The service account `svc-hr-contracts` holds `hr-core.lookup`; `ForwardTenantHandler` sends `X-Tenant-ID` from `TenantIdFlow` (a job
  must enter its agency).
- «In service» has no helper today: the ESS talent page uses Active, OnLeave, Seconded; the acceptance seed's «payable» Active, Probation,
  OnLeave. This plan's set: Active, OnLeave, Seconded, Suspended (PendingActivation is not yet in service; the terminal statuses are out).

## The settlement's rule (for P-6)

`SeparationLeaveBalanceCalculator.Calculate`: the effective year's annual `TotalEntitlement × DayOfYear(effective) ÷ days in the year −
Used` (two decimals, away from zero), plus the remaining days (never negative) of up to `Separation:Settlement:LeaveCarryOverYears`
(1) previous years. It assumes the entitlement is a whole year's from 1 January. Tests: `Sep064LeaveBalanceTests`; AC-SEP-64a asserts
`leaveDaysBalance > 30` on a leaver with 30 + 30 by hand.

## The leave's listeners (for P-10)

- HR.Core `LeaveApprovedConsumer`/`LeaveCancelledConsumer`: idempotent **by the request** (a marker `LeaveApproved:{id}` in the status
  history) and by message (the receipt).
- Records.Archive `LeaveApprovedConsumer`: by the request (the archive item's title).
- **Payroll `LeaveApprovedConsumer`/`LeaveCancelledConsumer`: by the message only** — a paid leave always adds a zero-amount adjustment;
  only the unpaid absence deduction is unique by the request.
- So a repair may not publish `ILeaveApproved` again (P-10): it publishes nothing.

## The outbox

MassTransit's EF outbox (8.5.10): a delivered `OutboxMessage` is deleted by the delivery service; `InboxState` is cleaned after the default
window; HR.Contracts does not write `PublishedEventLedger`. **The database cannot tell whether an `ILeaveApproved` was ever published for
a request**, so the integrity report has no «no event» kind (recorded for LVA-E).

## Who hires in the tests (P-13's list)

- Copies of `a-leaver` (`AcceptanceLeaverFixture.CreateAsync`, the Create form in agency A, hire date the 1st of the month two months back):
  `AcSep60SeparationGovernanceTests`, `AcSep60OutcomeSweepTests`, `AcSep61LegalTypesSingleEntryTests`, `AcSep62AccessClearanceTests`,
  `AcSep63SagaCompensationTests`, `AcSep64FinalSettlementTests`.
- Recruitment hires (central-a, agency A): `AcHcm29HireContractTests`, `AcHcm27OfferMeritTests`, `AcHcm28CommitteeAppealTests`,
  `AcSep62` 62d, `AcSep63` 63b/63f (rehire), `AcSep64` 64a/64d/64e/64h (rehire), `Ac15CorrelationIdHireJourneyTests`, the journey E2E
  classes (`RecruitmentToHireJourney*`).
- The Create form: `AcOps39KeycloakDataProtectionTests` 39f, `AcOps70BackupRestoreTests`.
- SQL employees: `AcLva57AttendancePeriodTests` 57a (Terminated, no event), `Ac08QuarantineReconciliationTests` (platform agency).
- Synthetic `IEmployeeCreated` (no HR.Core employee): `Ac16DuplicateMessageTests`, `AcOps69ProductionRolesRlsTests` 69f, `AcOps38FirstBootTests` 38d.
- Balances by hand that the accrual will collide with: `AcceptanceLeaverFixture.RequestsAsync` (63b, 63e) and `.LeaveBalanceAsync` (64a);
  `AcPol49EngineScopeTests` 49b (SQL insert). Readers of seeded current-year balances: `AcInt37` 37d, `AcMsg40` 40d (from 2027 they find
  none unless the job opens the year).
- The acceptance seed: agencies A (1,210 employees), B (271), C (136); it **already writes the five leave policies per agency and an
  annual 2026 balance for each «payable» employee** (`DemoContractsSeeder` run per agency, reference date 2026-08-01). The prompt's «the
  acceptance seed writes neither» does not hold; P-13's first item needs no new seed data, only `acceptance-verify.ps1`'s expectations.
- Personas with `hr-contracts`: `acc-a-contracts-maker` and `acc-a-contracts-checker` only (agency A). No branch-scoped persona can open
  HR.Contracts (`acc-br1-mgr` holds branch-manager, hr-core, admin-logistics: 403 on every HR.Contracts page).

## The server's leave check

`AC_OPS_38_vps_leave_approval_and_id_card_creation_work_on_the_demo_server` (`AcOps38VpsDemoDefectChecks.cs`): the first period past the
annual policy's notice; an employee with an annual balance of 10 days or more in the leave's year and no leave in the period; files
(e2e-maker-contracts), approves and cancels (hradmin) through the pages; asserts `Used` before/after; declares `LeaveRequests`,
`LeaveBalances`, `ServiceTransactions` and others in `[VpsWrites]`. Blocked from 2026-12-21 (the period falls into 2027).

## CI on `main`

The last nightly: run 48840999151 (2026-12-11, `eaed2cae`) success. After PLAN-70's merge: the push run 48923834188 and the manual full run
48924365014 (both `aea4a4cb`) success.
