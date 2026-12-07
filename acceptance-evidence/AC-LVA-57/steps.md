## 57a

Test-only reset of the scenario's month(s), so a second run on the same stack gives the same numbers:
  - its own payroll runs still alive are cancelled through POST api/payroll/runs/{id}/cancel (never deleted);
  - payroll_db: DELETE FROM "AbsenceDeductions" WHERE "TenantId"=A AND "OriginalPeriodStart"=<month> AND "AppliedInRunId" IS NULL;
                DELETE FROM "AttendanceSummaryReceipts" WHERE "TenantId"=A AND "PeriodStart"=<month>;
  - hr_core_db: DELETE FROM "AttendanceCorrections" (the month's days), "AttendanceEmployeeSummaries", "AttendancePeriodClosures",
                "AttendancePeriods" (the month) and "DailyAttendanceRecords" (the month's days) WHERE "TenantId"=A.
1. Test-only precondition (psql, hr_core_db): an employee of the branch whose service ended on 15 January 2025 — a copy of the
   seeded RIF employee's row under a new id (a0000057-0000-4000-8000-0000000000e1), status «منتهي», with the EmploymentStatusHistories row that carries the
   date. No screen ends a service on a past date.
2. br1-mgr fills January 2025 for his unit by the bulk entry («حاضر»): working days only, for the unit and its sub-unit.
3. br1-mgr edits two days of the RIF employee to «غائب» (6 and 7 January), then closes January for his unit.
4. Positive: every employee the close covers (the unit's tree, as the service's own rule reads it) has a summary at
   version 1 with no working day unrecorded, and there is no other summary; the two seeded employees, who sit in two
   directorates below the branch, have the month's 22 working days; the employee who left has the working days up to
   15 January; the RIF employee's summary has 2 absent days.
   Payroll holds a receipt for each summary, and an absence row of 2 days for the RIF employee keyed ATT:<summary>:v1.
5. Negative: br1-mgr edits a day of the closed month → refused with «اليوم ضمن فترة حضور مغلقة», the record unchanged;
   he creates a record on a locked day → refused, no record. br2-mgr closes br1's unit → 403, nothing written.

## 57b

Test-only reset of the scenario's month(s), so a second run on the same stack gives the same numbers:
  - its own payroll runs still alive are cancelled through POST api/payroll/runs/{id}/cancel (never deleted);
  - payroll_db: DELETE FROM "AbsenceDeductions" WHERE "TenantId"=A AND "OriginalPeriodStart"=<month> AND "AppliedInRunId" IS NULL;
                DELETE FROM "AttendanceSummaryReceipts" WHERE "TenantId"=A AND "PeriodStart"=<month>;
  - hr_core_db: DELETE FROM "AttendanceCorrections" (the month's days), "AttendanceEmployeeSummaries", "AttendancePeriodClosures",
                "AttendancePeriods" (the month) and "DailyAttendanceRecords" (the month's days) WHERE "TenantId"=A.
The acceptance layer configures 17 and 18 February 2025 as holidays (docker-compose.acceptance.yml).
1. Negative first: br1-mgr asks the API to close February 2025 for his sub-unit while nobody has a record → 409 with the
   employees and their missing working days; no summary, no period, no receipt in payroll.
2. br1-mgr fills February for the sub-unit by the bulk entry with «غائب». No record falls on a Friday, a Saturday, 17 or 18
   February; each employee has the 18 working days.
3. Test-only (psql): one of those days is deleted for one employee. The close is refused again (409) and lists that employee
   with one day. br1-mgr creates the day on the screen, and the close succeeds: 18 working days and 18 absent days each.
4. «No future day»: br1-mgr fills the current month for the sub-unit; no record is dated after today (Damascus), and each
   employee of the sub-unit has the working days up to today. Test-only (psql): the records that bulk entry wrote are
   deleted again.

## 57c

Test-only reset of the scenario's month(s), so a second run on the same stack gives the same numbers:
  - its own payroll runs still alive are cancelled through POST api/payroll/runs/{id}/cancel (never deleted);
  - payroll_db: DELETE FROM "AbsenceDeductions" WHERE "TenantId"=A AND "OriginalPeriodStart"=<month> AND "AppliedInRunId" IS NULL;
                DELETE FROM "AttendanceSummaryReceipts" WHERE "TenantId"=A AND "PeriodStart"=<month>;
  - hr_core_db: DELETE FROM "AttendanceCorrections" (the month's days), "AttendanceEmployeeSummaries", "AttendancePeriodClosures",
                "AttendancePeriods" (the month) and "DailyAttendanceRecords" (the month's days) WHERE "TenantId"=A.
At the end, whatever the result: the scenario's own runs are cancelled through POST api/payroll/runs/{id}/cancel, and a carried difference a cancellation freed is deleted (psql, payroll_db), so that no other class's run finds or takes them.
1. br1-mgr fills March 2025 for his unit («حاضر»), marks 4 and 5 March «غائب» for the RIF employee, and closes the unit:
   version 1 with 2 absent days; payroll holds a row of +2.
2. Negative: br1-mgr asks for a correction with a reason of 8 characters → refused on the form, no request.
3. br1-mgr asks to correct 4 March to «حاضر» with a reason. Negative: br1-mgr posts the approval himself → 403 (the policy
   leaves a branch out), the request still waits.
4. central-a approves it on the decision page: version 2 with 1 absent day, the day «حاضر» with the source «تصحيح», and a
   difference row of −1 in payroll, not carried (March has no calculated run).
5. Negative: central-a asks for a correction of 6 March himself and posts its approval → refused («لا يبتّ مقدّم الطلب في
   طلبه»), the day and the version unchanged; central-a2 rejects it with a note.
6. payroll-processor creates and calculates the run of March 2025: the RIF employee's line carries a deduction of two days
   and a refund of one («استرداد خصم غياب — فترة 2025-03»), one day net, and both rows are applied in that run.

## 57d

Test-only reset of the scenario's month(s), so a second run on the same stack gives the same numbers:
  - its own payroll runs still alive are cancelled through POST api/payroll/runs/{id}/cancel (never deleted);
  - payroll_db: DELETE FROM "AbsenceDeductions" WHERE "TenantId"=A AND "OriginalPeriodStart"=<month> AND "AppliedInRunId" IS NULL;
                DELETE FROM "AttendanceSummaryReceipts" WHERE "TenantId"=A AND "PeriodStart"=<month>;
  - hr_core_db: DELETE FROM "AttendanceCorrections" (the month's days), "AttendanceEmployeeSummaries", "AttendancePeriodClosures",
                "AttendancePeriods" (the month) and "DailyAttendanceRecords" (the month's days) WHERE "TenantId"=A.
At the end, whatever the result: the scenario's own runs are cancelled through POST api/payroll/runs/{id}/cancel, and a carried difference a cancellation freed is deleted (psql, payroll_db), so that no other class's run finds or takes them.
1. br1-mgr fills April 2025 for his unit («حاضر») and closes it: version 1 with no absence, a receipt in payroll and no row.
2. payroll-processor creates and calculates the run of April 2025 and submits it for review: it is frozen (PLAN-56).
3. br1-mgr asks to correct 8 April to «غائب»; central-a approves: version 2 with 1 absent day. Payroll records a row of +1
   marked «carried», dated in April, applied in no run; April's run is as it was (status, total, the employee's line).
4. payroll-processor creates and calculates the run of May 2025: the employee's line carries «فرق غياب عن فترة 2025-04»,
   one day, and the row is applied in May's run. The class leaves no free carried row.
5. Negative: version 2 is published again to the broker under a new message id (AcceptanceMessagingHelper) → no second
   row. Version 1 is published after it (an older version arriving late) → ignored: the receipt stays at version 2.

## 57e

Test-only reset of the scenario's month(s), so a second run on the same stack gives the same numbers:
  - its own payroll runs still alive are cancelled through POST api/payroll/runs/{id}/cancel (never deleted);
  - payroll_db: DELETE FROM "AbsenceDeductions" WHERE "TenantId"=A AND "OriginalPeriodStart"=<month> AND "AppliedInRunId" IS NULL;
                DELETE FROM "AttendanceSummaryReceipts" WHERE "TenantId"=A AND "PeriodStart"=<month>;
  - hr_core_db: DELETE FROM "AttendanceCorrections" (the month's days), "AttendanceEmployeeSummaries", "AttendancePeriodClosures",
                "AttendancePeriods" (the month) and "DailyAttendanceRecords" (the month's days) WHERE "TenantId"=A.
At the end, whatever the result: the scenario's own runs are cancelled through POST api/payroll/runs/{id}/cancel, and a carried difference a cancellation freed is deleted (psql, payroll_db), so that no other class's run finds or takes them.
1. Negative first (nothing of June 2025 is closed): payroll-processor creates and calculates the run of June 2025. It is
   calculated (the gate is «Warn»), and one audit record of the run, open, lists the employees whose attendance is not
   closed; GET api/payroll/runs/<run>/attendance-status gives the same employees. The run is cancelled (PLAN-56's API).
   («Block» is proved by Lva057PayrollAttendanceGateTests and Lva057PayrollAttendanceHandoffIntegrationTests.)
2. central-a fills June 2025 for the agency's root unit by the bulk entry («حاضر») and closes June for the whole agency (no
   unit): the period is «مغلقة», and payroll holds a receipt for every summary.
3. Positive: payroll-processor creates and calculates a new run of June 2025. Nobody HR.Core closed is missing any more:
   attendance-status.missingAttendance holds only employees payroll expects and HR.Core did not employ in June (the
   seed dates some pay profiles before their employee's hire date; HR.Core closes no attendance before a hire). With
   nobody left the run has no warning audit record; otherwise its one open record lists exactly those employees.

## 57f

Test-only reset of the scenario's month(s), so a second run on the same stack gives the same numbers:
  - its own payroll runs still alive are cancelled through POST api/payroll/runs/{id}/cancel (never deleted);
  - payroll_db: DELETE FROM "AbsenceDeductions" WHERE "TenantId"=A AND "OriginalPeriodStart"=<month> AND "AppliedInRunId" IS NULL;
                DELETE FROM "AttendanceSummaryReceipts" WHERE "TenantId"=A AND "PeriodStart"=<month>;
  - hr_core_db: DELETE FROM "AttendanceCorrections" (the month's days), "AttendanceEmployeeSummaries", "AttendancePeriodClosures",
                "AttendancePeriods" (the month) and "DailyAttendanceRecords" (the month's days) WHERE "TenantId"=A.
1. An employee of the branch outside the first 50 of the agency by name is picked if the branch has one (the old form listed
   the first 50 only), otherwise any; a second employee of the branch is the one a forged post names.
2. br1-mgr creates a record for the first on 7 July 2025 («حاضر»), then edits it to «عن بُعد»: the same record, employee and
   day; the audit log holds the change.
3. Negative: the edit form is posted with another employee's id and another date beside the status → the status changes,
   the employee and the day do not, and the other employee gets no record.
4. Negative: a create with «في إجازة» and an edit to «في إجازة» → refused on the form, nothing written.
5. Negative: an approved leave of 8–9 July is injected for the RIF employee (AcceptanceMessagingHelper, until LVA-A): its two
   days are leave-made. br1-mgr posts an edit and a delete of one → refused, the record unchanged. The leave's
   cancellation is injected: the two days are gone, and nothing else of the month. Test-only clean-up (psql,
   payroll_db): the two zero adjustments payroll notes for the leave's approval and cancellation are deleted, so
   that no other class's run takes them.

## 57g

The scenario reads January 2025 as 57a closed it: the RIF employee's summary, with its two absences (6 and 7 January).
1. An approved leave of 7 January for the RIF employee is published to the broker (AcceptanceMessagingHelper, until LVA-A),
   twice under one message id, then once more under a new one.
2. Positive: one system correction for the day («غائب» → «في إجازة»), approved, with no requester and no decider; the day
   is leave-made and keeps «غائب» as what it replaced; the summary's next version has one absence less and one leave day;
   payroll holds a difference of −1.
3. The leave's cancellation is published: a reverse correction («في إجازة» → «غائب»), the next version, a difference of +1;
   the day is «غائب» again.
4. Negative: no second correction came from the duplicates (one row per leave event and day).
Test-only clean-up (psql, payroll_db): the zero adjustments payroll notes for the leave's approval and cancellation are
deleted, so that no other class's run takes them.
The reconciler's rule is proved by Lva057LeaveAttendanceTests (its job runs hourly; this class restarts no container).

## 57h

Test-only reset of the scenario's month(s), so a second run on the same stack gives the same numbers:
  - its own payroll runs still alive are cancelled through POST api/payroll/runs/{id}/cancel (never deleted);
  - payroll_db: DELETE FROM "AbsenceDeductions" WHERE "TenantId"=A AND "OriginalPeriodStart"=<month> AND "AppliedInRunId" IS NULL;
                DELETE FROM "AttendanceSummaryReceipts" WHERE "TenantId"=A AND "PeriodStart"=<month>;
  - hr_core_db: DELETE FROM "AttendanceCorrections" (the month's days), "AttendanceEmployeeSummaries", "AttendancePeriodClosures",
                "AttendancePeriods" (the month) and "DailyAttendanceRecords" (the month's days) WHERE "TenantId"=A.
1. br1-mgr fills July 2025 for his sub-unit by the bulk entry («حاضر»).
2. Negative: outsider-b (agency B) posts the close of July 2025 naming agency A's sub-unit → 404; agency A has no period,
   no summary; agency B has none either.
3. br1-mgr closes July for the sub-unit through the API: 200 with periodId, status, closedEmployees, skippedAlreadyClosed.
   The same close again: 200 with closedEmployees = 0.
4. GET …/attendance/periods/2025-07 as br1-mgr: the summaries of his tree at version 1, as the periods page shows the month.
5. GET api/payroll/attendance/receipts?periodStart=2025-07-01 as payroll-processor: one receipt per summary, at version 1.
6. The lock is the closed employees' only: br1-mgr still writes by hand a July day of the seeded RIF employee, who sits in
   another directorate of the branch, while the same day of a closed employee is refused.