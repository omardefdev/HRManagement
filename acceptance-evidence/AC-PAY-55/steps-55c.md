1. Precondition, in before.json: agency A has no run that covers May or June 2029 (two months the seed's v1 framework
   governs, that no other class takes), and no pending adjustment with an amount (isolation: a regular run takes every
   free approved adjustment of its agency, so one left by another class would enter this scenario's runs and move the
   lines it reads). A second run of the class on the same stack stops here: a rerun needs a fresh stack.
   The two employees 55a left with an account in force are found by the references of their verification.
2. payroll-processor creates and calculates the Regular run of May 2029. The first employee's input snapshot and salary
   line carry his account in force; the readiness report counts the lines with an account as payroll_db does, and does
   not list him among the employees without one.
3. Negative: payroll-processor registers a replacement account for him and payroll-approver verifies it. The first account
   is retired and the replacement is in force; May's line and snapshot still carry the first account; the employee has an
   active ACCOUNT-RETIRED hold in May's run; the readiness report names him among the lines whose account was retired.
4. payroll-processor creates and calculates the Regular run of June 2029: his line carries the replacement.