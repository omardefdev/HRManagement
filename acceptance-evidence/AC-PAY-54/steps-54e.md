1. Precondition, in before.json: an agency-A employee with an active pay profile and no manual input yet; an allowance
   type of agency A; a posted run of agency A (for the negative); no payroll run of 2031-06 or 2031-07 for agency A
   (the months this scenario takes for itself).
2. payroll-processor opens the allowance form and enters an allowance for June and July 2031 with a reason → the list says
   «بانتظار الاعتماد»; the row is PendingApproval, of origin Manual, entered by him.
3. payroll-processor creates and calculates the run of 2031-06 → the employee's line holds no component of the
   allowance.
4. Negative: payroll-processor posts the approval of his own allowance → 403 (he holds no approval policy); the row is
   as it was.
5. Negative: payroll-processor enters a deduction with a posted run's id in the field AppliedInRunId (and
   ApprovalStatus=Approved) → the row is PendingApproval with no run: the fields are not the form's and are ignored.
   payroll-approver rejects it with a reason → Rejected.
6. payroll-approver approves the allowance from the list → Approved, by another person than its author.
7. payroll-processor creates and calculates the next run, 2031-07 (June's run is calculated and frozen: it is not
   calculated again) → the employee's line holds the allowance, and his gross pay is June's plus its amount.