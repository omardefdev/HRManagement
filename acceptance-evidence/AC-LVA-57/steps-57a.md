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