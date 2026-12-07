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