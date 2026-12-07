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