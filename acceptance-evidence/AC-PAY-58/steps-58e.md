1. a-payroll-multirole (the one persona the realm import lets hold a conflicting pair: sodConflictFixture) asks for
   Payroll's antiforgery token (the module's read) → 200.
2. He calculates a run, approves one, posts one and sends a batch (ids that need not exist: the refusal comes first) → 403
   each, with a message that names the conflicting roles.
3. Payroll's security audit has a RoleConflict line for each, with the policy and the pair (never a token).