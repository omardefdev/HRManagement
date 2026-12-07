1. Precondition, in before.json: January's posted run (56a) and the employee 56a raised are found; agency A has no run of
   June 2028; the run has no correction.
2. On the adjustment's form payroll-processor enters −30,000 for the employee aimed at January's run, and an ordinary
   adjustment of +4,321 aimed at nothing; payroll-approver approves both.
3. payroll-processor creates the correction of January's run (POST api/payroll/runs/{id}/corrections). It is calculated,
   validated and frozen like a regular run; it has one line, the employee's: no base, no deduction, no tax, adjustments
   −30,000, net 0. Negative: the ordinary adjustment did not enter it and is still free.
4. A recovery deduction of 30,000 exists for the employee, made by the system, approved, due on 2028-02-01 (the first day
   of the period after the corrected one), naming the correction's line, applied in no run yet.
5. A second correction of January's run while this one is not posted answers 409. The general creation of a run
   (POST api/payroll/runs with the type «correction») answers 400: a correction is made from its source only.
6. The correction goes the way of every run: payroll-processor submits it, payroll-approver approves it, the closed audit
   record is made (test-only precondition), a-payroll-poster posts it. Until then no regular run takes its recovery: a
   correction that is only calculated can still be rejected or cancelled (proved by Pay056ReviewFixTests).
7. payroll-processor creates and calculates the Regular run of June 2028 (the next run of the agency): it applies the
   recovery (a deduction component of the employee's line names it) and takes the ordinary adjustment.