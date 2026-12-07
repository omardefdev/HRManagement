1. An agency-B employee is picked: an active pay profile that began before this month, with a unit and a grade that leaves
   room, and no salary change request. Agency B, because AC-IAM-53a freezes agency A's current month and the classes of a
   group run in an order that changes; no class creates a run in agency B's current month. before.json: no Regular run of
   agency B covers the current month; the profile's unit and regime.
   Test-only precondition (psql, payroll_db): the seed's pay profiles have no regime code, so the copy would be proved on
   an empty value; the employee's profile gets one.
2. b-payroll-processor requests a salary inside the grade's bounds from the first day of the current month, with a reason
   and a legal reference → PendingApproval. b-payroll-approver approves → Applied.
3. The previous version is closed the day before; the new version is the only active one, and its unit and regime equal
   the previous version's. The pay profile list still shows the employee. (That a branch manager still lists him is proved
   by Pay055BankAccountHttpTests with a restricted principal: no persona holds payroll and a branch.)