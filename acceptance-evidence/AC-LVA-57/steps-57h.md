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