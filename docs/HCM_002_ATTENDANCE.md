# HCM-002 — Attendance: the daily record, the period, the correction and the handover to payroll

**As built by PLAN-57 (LVA-C), 2026-11.** This document describes what runs. What the first version of this card described
(clock-in and clock-out, shifts, devices, overtime) is not built: see «Not built» at the end.

## Purpose

One status per employee and day; a month that really closes; a change after the close that is a recorded correction; and a
handover to payroll that payroll applies once, whatever the order and the number of deliveries.

## The model (HR.Core)

| Entity | What it is | Rules |
|---|---|---|
| `DailyAttendanceRecord` | One employee, one day, one status: «حاضر», «غائب», «في إجازة», «عن بُعد» | Unique per employee and day. `Source` says who wrote it: `Manual`, `Bulk`, `Leave`, `Correction`. `SourceReference` names the leave or the correction; `ReplacedStatus` is what a leave replaced, so that its cancellation can put it back |
| `AttendancePeriod` | A calendar month of one agency (`Attendance:Periods:Mode = CalendarMonth`; `Custom` periods through the API only, never overlapping) | Unique per agency and start. `Open` → `PartiallyClosed` → `Closed`. Never reopened |
| `AttendancePeriodClosure` | One close: who, when, which unit (none = the whole agency), how many employees | Written with the summaries of that close |
| `AttendanceEmployeeSummary` | One employee's figures for one period: working days, present, absent, on leave, remote, unrecorded | Unique per period and employee; `Version` 1 at the close, +1 per approved correction; `xmin` |
| `AttendanceCorrection` | A change of one locked day: the new status (or the record's removal), the reason, who asked and who decided | One waiting request per employee and day; one system correction per leave event and day; `xmin` |

All five are tenant tables under forced row security (migration `LVA057_AttendancePeriods`).

## Working days

A working day is a day that is not a weekly rest day (`Attendance:Calendar:WeeklyRestDays`, default `Friday,Saturday`) and not a
holiday (`Attendance:Calendar:Holidays`, a list of `yyyy-MM-dd`). Holidays are configuration, by environment: no list is in
code, and Production and Staging ship an empty one. «Today» and an employee's end of service are dates in the configured zone
(Damascus by default). A value that is not a date stops the service at start.

`AttendanceSummaryCalculator` counts an employee's days between `max(period start, hire date)` and
`min(period end, end of service)`. A record on a non-working day is not counted. `Attendance:Close:UnrecordedWorkingDays`
decides what a working day with no record means at the close: `RequireComplete` (default: the close is refused), `CountAsAbsent`
or `Ignore`.

## One writer

Every write of a day goes through `AttendanceDayWriter`; an architecture test
(`AttendanceSingleWriterArchitectureTests`) and `scripts/lva057-validate.ps1` refuse any other.

| Act | Who | Rules |
|---|---|---|
| Create, edit, delete by hand | `HrCore.AttendanceWrite` (hr-admin, hr-core; a branch manager for his unit's tree) | The employee is in the caller's scope. Never «في إجازة». Never a locked day. An edit changes the status and the note only: the employee and the date are not bound |
| Bulk entry | the same | Working days only, up to today, for the unit's tree and who left inside the month. A day that has a record or is locked is skipped |
| A leave approved or cancelled | the leave consumers | Unlocked days: the leave writes «في إجازة» (`Source = Leave`) and removes only what it wrote. Locked days: a system correction (below) |
| An approved correction | `AttendanceCorrectionService` | The one write of a locked day |

`LeaveScheduleReconciler` reads leave-made days only, and returns to work only an employee whom a leave (or itself) moved to
«في إجازة» — a history row that notes a status over the same status is not a move.

## The close

`AttendancePeriodService.CloseAsync` (screen «فترات الحضور» → «إغلاق فترة», and `POST api/attendance/periods/{yyyy-MM}/close`):

1. The period has ended; a branch closes its own tree (403 outside it, 404 for another agency's unit); the whole agency (no unit)
   is a central user's.
2. In scope: every employee of the unit's tree hired by the period's end and not waiting for activation; one whose service ended
   is in scope when it ended on or after the period's first day (the last history row that **moved** him into an ended status).
3. An employee an earlier close gave a summary is skipped; a close with nobody left writes nothing.
4. With `RequireComplete`, one employee with a working day unrecorded refuses the whole close (409 with the list); nothing is
   written, not even the period.
5. **One save:** the period, the summaries at version 1, the closure row and one `IAttendanceSummaryPublished` per summary in the
   outbox. A failure leaves none of them.
6. The period is `Closed` once no eligible employee of the agency lacks a summary; until then `PartiallyClosed`.

Measured on PostgreSQL: 2,000 employees × 31 days closed in 2.69 s.

## The lock

A day is locked when a summary of its employee covers it. `AttendanceLockService` answers that for the writer and the screens.

A writer reads the lock and saves later; a close reads the month's days and saves later. So that neither passes the other,
both meet on a PostgreSQL advisory lock per agency and month (`AttendanceMonthLock`): the close takes it exclusively before it
reads; every save that writes an attendance day (`HRCoreDbContext.SaveChangesAsync`) takes it shared and reads the lock again
before it writes. A save that began before the close finishes first and is counted; one that began after waits, and is refused
with «اليوم ضمن فترة حضور مغلقة». The days an approved correction writes are exempt.

## The correction

A change of a locked day (`AttendanceCorrectionService`; screen «تصحيحات الحضور», and `api/attendance/corrections`):

- **The request** (`HrCore.AttendanceWrite`, the employee in the caller's scope): a locked day, another status than the day's,
  never «في إجازة», a reason of at least 15 characters. One request waits per employee and day. A day a leave made is not
  corrected by a person: it changes with the leave.
- **The decision** (`HrCore.AttendanceCorrectionApprove`: hr-admin or hr-core, **not branch-scoped**), by someone who is **not
  the requester** — checked in the service, whatever the caller's roles. A rejection needs a note.
- **An approval, in one save:** the day, the summary recalculated at its next version, the correction, and the event. Two
  approvals on one summary at once give two versions (`xmin`, with a retry in a new unit of work); an approval and a rejection of
  one request at once do not both win (`xmin` on the request: the second answers 409).
- **A leave decision on a locked day** makes a system correction, with no requester and no decider:
  `Attendance:Corrections:LeaveEventsAfterClose = AutoApply` (default) applies it at once; `Pending` leaves it for a central
  decision, in place of a person's waiting request for that day. The same event delivered twice makes one correction.

## The contract with payroll

`IAttendanceSummaryPublished` (schema 1): `SummaryId`, `Version`, `AttendancePeriodId`, `PeriodStart`, `PeriodEnd`,
`EmployeeId`, the six counts, `Reason` (`Close`, `Correction`, `LeaveEvent`), `CorrectionId`, `TenantId`, `OccurredAt`.
The counts are **absolute**: a version says what the summary is, not what changed.

| Call | Policy | Answer |
|---|---|---|
| `POST api/attendance/periods/{yyyy-MM}/close` `{ "orgUnitId": null \| id }` | `HrCore.AttendanceClose` | 200 `{ periodId, status, closedEmployees, skippedAlreadyClosed }`; 400 a month it cannot close; 403 outside the scope; 404 another agency's unit; 409 `{ error, incomplete: [{ employeeId, unrecordedWorkingDays }], total }` |
| `GET api/attendance/periods/{yyyy-MM}` | `HrCore.ReadOnly`, in scope | the period's state, closed and remaining, and each summary's latest version |
| `POST api/attendance/corrections` `{ employeeId, attendanceDate, newStatus, reason }` | `HrCore.AttendanceWrite` | 200 the request; 400 a broken rule; 409 a request already waits |
| `POST api/attendance/corrections/{id}/approve` \| `/reject` `{ note }` | `HrCore.AttendanceCorrectionApprove` | 200; 400 the requester's own decision or a rejection without a note; 403 a branch; 409 already decided |
| `GET api/payroll/runs/{id}/attendance-status` | payroll module | `{ gateMode, employeesInScope, missingAttendance, carryForwardApplied, carryForwardPending }` |
| `GET api/payroll/attendance/receipts?periodStart=yyyy-MM-dd` | payroll module | `{ count, receipts: [{ employeeId, summaryId, latestVersion, latestAbsentDays, recordedAbsentDays }] }` |

Every write validates an antiforgery token (`GET …/antiforgery` issues it). Payroll's side — the receipt, the difference, the
carry, the refund and the gate — is in `docs/PAYROLL_RULES.md`. The operator's steps are in
`docs/runbooks/attendance-period-close.md`.

The old close (`IAttendancePeriodClosed`) is gone: its contract is marked obsolete and has no publisher and no consumer.

## Leave balances (HR.Contracts) — PLAN-71 (LVA-B), 2026-12

**Provisional values.** Every number below that a policy gives (the yearly days, the limits, the carry-over) is the agency's own
`LeavePolicy` value, «مؤقتة» until the legal catalog of leave types (LVA-D, D-LVA-1); no value is written in code.

### The ledger

A balance (`LeaveBalance`: employee, type, year, `TotalEntitlement`, `Used`) is the sum of its lines (`LeaveBalanceEntry`): each line
has a kind — `Opening`, `Accrual`, `Debit`, `Credit`, `Adjustment`, `CarryOver`, `Expiry` —, the days with their sign, the side it
moves (the entitlement or the used days), its source (a leave request, an adjustment, a year's run, an opening file, the migration, the
seed, a repair, a single creation, a hire) and its actor. `LeaveBalanceLedger` is the only code that creates a balance or changes its
numbers, each change a guarded row count (`Used + days <= TotalEntitlement`; an entitlement never below the used days or zero) and its
line in the same transaction; it refuses to run outside one. `(balance, kind, side, source item)` is unique: the same movement is never
written twice. `Lva071LedgerArchitectureTests` keeps every other writer out (product code, tests that save, and SQL anywhere but the
migration). The migration `LVA071_BalanceLedger` gave every balance that existed an `Opening` line for its entitlement and, when it had
used days, one `Debit` line for them (source `LVA071-migration`). A daily job (`LeaveBalanceReconciliationJob`) counts, per agency, the
balances that differ from their lines — a log line, the gauge `leave_balance_ledger_differences`, the page «فروقات سجل الأرصدة» — and
corrects nothing. A balance's page («سجل رصيد الإجازة») shows every line and adjustment.

### The entitlement

For a type that uses a balance (`LeavePolicy.UsesBalance`; the migration set it for `Annual` alone, D-71-1) and a service start date:
the whole yearly value when the start is before the year; when it is inside the year, the yearly value × the days from the start to
31 December, both included, ÷ the year's days, rounded by `Leave:Accrual:Rounding` (`Floor` by default, D-71-2; or `HalfUp`); nothing
for a start after the year. With 30 days a year: 1 January 2027 → 30; 1 July 2027 → 30 × 184 ÷ 365 = 15.12 → **15**; 1 October 2027 →
30 × 92 ÷ 365 = 7.56 → 7 (`HalfUp`: 8); 31 December 2027 → 0; 1 July 2028 (leap) → 30 × 184 ÷ 366 = 15.08 → 15. The balance keeps the
date it counts from (`EntitlementFrom`).

The service start is the hire's: `IEmployeeCreated` (v7) carries `ServiceStartDate` — the hire date HR.Core holds, or the appointment's
start of a recruitment hire and of a rehire — and HR.Contracts keeps it on its copy of the employee. Without it, HR.Contracts asks HR.Core
(`GET api/internal/employees/{id}/service-record`); with no hire date anywhere, no balance is made and the refusal names the employee.

### At hire, and the year's opening and closing

- **At hire**, `EmployeeCreatedConsumer` makes the year's balance (the leave year is the calendar year in Damascus) and, inside the
  opening window, the next year's. A redelivery makes nothing; HR.Core unreachable throws, so the message is retried.
- **The year's opening** (`LeaveYearOpeningJob`, daily, one agency at a time): every employee in service — Active, on leave, seconded or
  suspended, as HR.Core lists them (`GET api/internal/employees/in-service`) — without a balance of the current year gets one, and of the
  next year from `Leave:YearOpening:DaysAhead` days before it (31: from 1 December). In batches of 200, one transaction each; a second
  run makes nothing. Each run is recorded (`LeaveYearRun`: made, skipped, refused with the employees named, its actor); a run that cannot
  read HR.Core is recorded Failed and marks nothing done. The page «فتح سنة الإجازات» shows the dry run (how many per type, and whom none
  can be made for), the apply, and the runs.
- **The closing** of the previous year, on or after 1 January: for a policy with `CarryOverMaxDays` — 0 expires what remains; n carries
  up to n days into the new year (a `CarryOver` line out and one in) and the rest expires (`Expiry`). **Empty (the default, D-71-3):
  nothing is written** and the old year stays as it is — so the settlement, which counts the previous year's remaining days (D-SEP-3),
  is unchanged. What the settlement should count once a value is set is LVA-D's and SEP's to agree.
- **The settlement's rule agrees with the accrual's.** A balance cut to a start inside its year is earned from that start:
  entitlement × the days from the start to the effective date ÷ the days from the start to 31 December − used. A whole-year balance is
  PLAN-64's formula, the same number and the same words: no existing settlement result moves.

### Corrections by two people

- **An adjustment** («تعديل رصيد»): recorded with a reason by one person (`HrContractsWrite`), approved or rejected by another
  (`HrContractsApprove`, not the maker); not zero and at most `Leave:Adjustments:MaxDays` (30) either way; an approval that would take the
  entitlement below the used days or zero is refused with the numbers; a decided adjustment is never decided again. Its approval writes
  one `Adjustment` line in the same transaction. «تعديلات الأرصدة بانتظار الاعتماد» lists those waiting, without the caller's own.
- **The opening file** («الأرصدة الافتتاحية»; `docs/HCM_002_LEAVE_OPENING_BALANCES.md`): a CSV checked in a dry run (each faulty row
  named; nothing written but the import's record and its SHA-256), applied by a second person with the same file, once per agency and year,
  the whole file in one transaction. Its `used` is the days used outside the system: on a balance the system has already debited for its
  own requests, those days stay on top (a row whose sum passes the entitlement is refused by its line). It is the only way to a past
  year's balance: the page «إضافة رصيد» makes the current year's, or the next one's inside the window.
  The API: `POST api/hr-contracts/leave-balances/opening/dry-run` and `…/apply`.

### Types without a balance

A type whose policy does not use a balance (sick, unpaid, maternity, other) is measured by its policy: the request within
`MaxDaysPerRequest`, and the employee's approved (or executed) days of the type in the leave's year with this request within `MaxDaysPerYear`,
counted under a lock two approvals of the same employee, type and year cannot both hold. The migration gave every policy the per-request
limit the approval used to take from code (annual 30, sick 15, maternity 90, unpaid 60, other 30). A type without any policy of the agency
is refused (the annual type keeps its balance rule). An older balance of such a type stays, shown as «غير مستخدم».

### Lists, and the integrity report

- The leave list filters, scopes and pages in one query, with the total; «بانتظار اعتمادي» lists the pending requests the caller may
  decide (not his own leave, not what he recorded), oldest first. The balances' list pages too, its scope always applied.
- **An approval completes its own request's transaction only**: a request without one is refused before anything is claimed («الطلب بلا
  معاملة خدمة؛ راجع تقرير سلامة الطلبات»), and so is one whose transaction an advance or another request also points to. «تقرير سلامة طلبات الإجازة» (and `GET api/hr-contracts/leave-requests/integrity-report`)
  lists the approved requests without a transaction, with one neither completed nor archived (the archive moves a completed one on), or of
  a balance type without a `Debit` line (those inside the
  migration's line excepted); each is repaired by two people, one at a time — never in bulk, never by a job. The repair publishes no
  `ILeaveApproved` again: Payroll's leave consumers are idempotent by the message only (LVA-E).

## Proof

| What | Where |
|---|---|
| The calculator, the writer, the leave paths, the close, the corrections' rules, the review's fixes | `Lva057AttendanceSummaryCalculatorTests`, `Lva057AttendanceDayWriterTests`, `Lva057LeaveAttendanceTests`, `Lva057AttendanceCloseTests`, `Lva057AttendanceCorrectionRulesTests`, `Lva057ReviewFixTests` |
| One save, the outbox, concurrent closes, the month's lock, two approvals at once, a decision race, `Pending` mode, 2,000 employees | `Lva057AttendanceCloseIntegrationTests` (PostgreSQL) |
| The migration's fill under forced row security | `Lva057MigrationPostgreSqlTests` |
| The API's answers, antiforgery, roles and scope | `Lva057AttendanceApiHttpTests` |
| End to end on the prod-like stack | `AcLva57AttendancePeriodTests` (AC-LVA-57a..h) |
| PLAN-71: the ledger, the entitlement, the opening and closing, the controls, the limits, the lists, the integrity report | `Lva071*Tests` (unit, architecture), `Lva071*PostgresTests` (PostgreSQL as the application role: the migration, 2,000 employees, 5,000 requests, the races), `AcLva71LeaveBalancesTests` (AC-LVA-71a..h), `AcLva71VpsChecks` (the demo) |
| The files a person edits by hand | `scripts/lva057-validate.ps1` (`-SelfTest`) |

## Not built (other plans)

The shared-kernel entities `AttendanceRecord` (clock-in, clock-out, worked and overtime minutes, device source) and
`ShiftDefinition` (shift times, breaks, overtime thresholds) of this card's first version are models only: no table, no screen
and no import uses them (`Hcm002AttendanceTests` and `scripts/hcm002-validate.ps1` check that they exist). Shifts, timing,
lateness, devices and overtime are LVA-H / PAY-H (wave 2); a «mission» status and a central dated calendar are LVA-G. The atomic
approval of a leave (LVA-A) was closed by PLAN-38, PLAN-40 and PLAN-71 (its own transaction). The legal catalog of leave types and
counting by working days is LVA-D; the approval chain through the engine LVA-E; leave in self-service LVA-F.
