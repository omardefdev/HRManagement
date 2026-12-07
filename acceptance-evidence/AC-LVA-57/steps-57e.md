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