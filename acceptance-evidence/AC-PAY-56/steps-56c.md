1. Precondition, in before.json: agency A has no run of March 2028; January's posted run (56a) and February's approved
   run (56b) are found; an agency-A employee of this class is picked.
   Test-only precondition (psql, payroll_db): an advance instalment due on 2028-03-15 and an absence of March 2028 for
   that employee. Neither is created by a screen of this release for a given month: an instalment comes from an
   upstream approval (due from today), an absence from attendance.
2. payroll-processor enters an adjustment for the employee (approved by payroll-approver), then creates and calculates
   the Regular run of March 2028. The three inputs are applied in it.
3. Negative: payroll-approver cancels January's posted run. 400; it is still posted.
4. Negative: payroll-processor cancels February's approved run. 403 (D-PAY-18: after a run was sent for review, cancelling
   it is the approver's decision); it is still approved.
5. Negative: payroll-processor cancels March's run without a reason. 400; it is still calculated.
6. payroll-processor cancels March's run with a reason. It is cancelled, with who cancelled it and why; the three inputs
   are free; the decisions of the run hold the cancellation.
7. payroll-processor creates and calculates a new Regular run of March 2028 (the period is free): the three inputs are
   applied in it, and the employee's line carries them.