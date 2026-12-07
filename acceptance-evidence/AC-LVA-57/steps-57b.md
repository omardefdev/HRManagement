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