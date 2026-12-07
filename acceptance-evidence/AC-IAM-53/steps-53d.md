Precondition: the frozen Regular run of the current month that AC-IAM-53a made (the scenarios run in the order of their names).
1. Positive: payroll-processor requests a raise from the first day of next month; payroll-approver approves → Scheduled;
   the employee's pay profiles are the same rows (nothing is applied before its date).
2. Negative: payroll-processor requests a raise from the first day of the current month for an employee of the frozen run
   (the request is accepted: it is only a request). payroll-approver approves → 409, the message names the month and the
   frozen run; the state is PendingApproval; the employee's profiles, his line and his input snapshot in the run are as
   they were.
3. Both requests are cancelled, so neither employee is left with an open request.