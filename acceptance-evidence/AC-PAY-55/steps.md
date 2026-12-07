## 55a

1. Two agency-A employees with an active pay profile and no bank account are picked (payroll_db). before.json: neither has
   an account.
2. payroll-processor registers a test IBAN (check digits computed by the test) for the first employee, typed with spaces
   and in lower case → 201, PendingVerification. The stored number is normalised; the list shows it masked to its last
   four characters, to the processor and on the employee's page, and no answer carries the whole number.
3. Negative: payroll-processor asks to verify his own registration → refused: he does not hold the approval policy (403).
4. Negative: an IBAN whose check digit is wrong, for the second employee → 400 with an Arabic message, and no row.
5. Negative: a second registration for the first employee while one waits → 409; he still has one account.
6. payroll-approver verifies the first employee's account with the reference of the bank's confirmation → Active, verified
   by another person than its registrar.
7. Negative, the plan's own: a person who holds both payroll policies (hr-admin) cannot register and then verify his own
   account. Since PLAN-58 (D-PAY-20) a token that carries both conflicting roles passes neither act: his registration for
   the second employee → 403, the conflict named, and no row. (That the registrar never verifies his own registration with
   another token is proved by Pay055BankAccountHttpTests, one person with two tokens.) payroll-processor registers it;
   without a reference the approver's verification is 400. Then payroll-approver verifies it with a reference → Active.
8. after.json: each employee has one account in force; payroll_db's audit rows of both accounts name no account number.

## 55b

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

## 55c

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

## 55d

1. The second employee of 55a has an account in force that May 2029's run (55c) pinned on his line; no payment order of the
   line has left for the channel. before.json: the account, the line, no hold of his in the run.
2. Negative: payroll-processor asks to retire it → 403 (retiring takes the approval policy); payroll-approver asks without a
   reason → 400. The account is still in force and no hold exists.
3. payroll-approver retires it with a reason → Retired. The employee has an active payment hold in May's run, of type
   Manual, whose reason starts with ACCOUNT-RETIRED and names no number; the line still carries the retired account; the
   employee has no account in force.

## 55e

1. May 2029's run (55c) holds lines of employees with no bank account: they blocked neither its calculation nor its report.
   before.json: the run's counts in payroll_db.
2. payroll-processor reads the readiness report on the API: the lines without an account are counted as in payroll_db and
   an employee without one is listed by his id.
3. payroll-processor opens the run's page: the «جاهزية الحسابات المصرفية» card shows the same counts, and lists that
   employee with a link to his bank accounts and no id as text.
4. Negative: b-payroll-processor (agency B) asks for the accounts of the agency-A employee of 55a, and tries to register one
   for him → 404 both times; nothing of the account is in the answer, and the employee's accounts are as they were.