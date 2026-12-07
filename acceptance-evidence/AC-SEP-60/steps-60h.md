1. Fixture: a copy. a-contracts-maker creates and submits a Disciplinary record → PendingApproval on
   SEPARATION-APPROVAL-SENSITIVE (hr-core, compliance, hr-management-approver).
2. central-a approves step 1 from his inbox → step 2.
3. Negative: central-a posts the approval of step 2 (compliance) → refused by its role; the instance still at step 2.
4. a-compliance approves step 2 and a-management-approver step 3, each from the inbox → Approved.
5. Cleanup: the record is cancelled with a reason by a-contracts-checker.