1. Two agency-A employees get a verified account; a third has his account registered but not yet verified.
2. The Regular run of May 2030 is calculated, approved, reviewed and posted.
3. a-payroll-poster sends the batch: the two are in the Initial file; the third is Held NO-ACCOUNT.
4. payroll-approver verifies the third's account: his held order is pinned to it (an EntityAuditLog line with ids only, no
   number) and its hold lifted, with no four-eyes request.
5. a-payroll-poster sends the held orders: a HeldRelease file with the third alone.