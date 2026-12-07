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