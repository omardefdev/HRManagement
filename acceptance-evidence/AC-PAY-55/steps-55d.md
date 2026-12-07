1. The second employee of 55a has an account in force that May 2029's run (55c) pinned on his line; no payment order of the
   line has left for the channel. before.json: the account, the line, no hold of his in the run.
2. Negative: payroll-processor asks to retire it → 403 (retiring takes the approval policy); payroll-approver asks without a
   reason → 400. The account is still in force and no hold exists.
3. payroll-approver retires it with a reason → Retired. The employee has an active payment hold in May's run, of type
   Manual, whose reason starts with ACCOUNT-RETIRED and names no number; the line still carries the retired account; the
   employee has no account in force.