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