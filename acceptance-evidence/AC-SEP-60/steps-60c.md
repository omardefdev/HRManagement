1. Fixture: a copy. a-contracts-maker creates and submits a Resignation → PendingApproval, step 1.
2. Negative: a-contracts-maker opens step 1's approval page and posts its approval in HR.Core → refused; the instance is still
   at step 1, in progress, the record PendingApproval. He holds neither the step's role (hr-core) nor HR.Core's module, so the
   refusal is a role's before any separation-of-duties rule (P-12): the layer that answered is recorded. The exclusion of a
   creator who holds the role is Sep060ExclusionTests' (P-7).
3. central-a and a-management-approver approve from their inboxes → Approved.
4. Negative: a-contracts-maker posts the record's decision → refused by the issuer rule («يصدره صاحب صلاحية آخر»); no decision.
5. Cleanup: the record is cancelled with a reason by a-contracts-checker.