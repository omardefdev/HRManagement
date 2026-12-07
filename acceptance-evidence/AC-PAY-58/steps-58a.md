1. Precondition: agency A has no run of 2030 (the months of this class); a rerun on the same stack stops here.
2. Two agency-A employees get a verified account (payroll-processor registers, payroll-approver verifies).
3. payroll-processor creates and calculates the Regular run of January 2030 and submits it; payroll-approver approves it
   (a-payroll-approver-2 too: the agency's run is above the threshold).
4. Negative: a funding decision on the approved run → 400; POST runs/{id}/partial-disburse → 404.
5. acc-auditor opens the review, acc-a-auditor-2 closes it; a-payroll-poster posts: one Pending batch of the run's total.
6. payroll-approver funds 60% of the batch. Negative: payroll-processor sends it → 403.
7. a-payroll-poster sends it: one Initial file whose ControlTotal is the sent orders' sum; the orders' sum and the arrears are
   the batch's total; the funded orders are 60% of it.