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