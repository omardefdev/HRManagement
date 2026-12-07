1. Precondition, in before.json: no payroll run of the current month (Damascus date) covers the employee — agency A has no
   Regular run of the month, and no run of another kind holds a line of his (the seed's FinalSettlement and Correction runs
   of some months have no lines). A second run of the class on the same stack stops here: 53a freezes the month, so a
   rerun needs a fresh stack.
   Test-only precondition (psql, payroll_db): the employee's seeded pay profile gets a regime code; the seed leaves it
   empty, and the copy must be proved on a real value. (Since PLAN-55 the bank account is no field of a pay profile.)
2. payroll-processor opens the salary change form of an agency-A employee and requests a salary inside the grade's bounds
   from the first day of the current month, with a reason and a legal reference → the request's page, state PendingApproval;
   the active pay profile is the same row with the same salary.
3. Negative: payroll-processor posts the approval of his own request, on the screen and on the API → 403; the request is as
   it was. (No account holds both payroll-processor and payroll-approver; the rule «not the requester» for a user who
   holds both is proved by Iam053SalaryChangeStateMachineTests and Iam053PayrollScopeHttpTests.)
4. payroll-approver approves on the screen → Applied. The previous version is closed the day before; the new version is the
   only active one, starts on the first day of the month, holds the new salary, and carries the unit, the regime and
   the grade of the previous one. A history row of the previous version
   exists. payroll_db's outbox sequence advanced by the two events (decided, applied) and no outbox row is left.
5. payroll-processor creates the Regular run of the current month, calculates and validates it → frozen. The run's input
   snapshot of the employee names the new version and its salary, and his line's base component is the new salary for the
   whole month.