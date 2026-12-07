1. Fixture: a new copy of the leaver template (HR.Core's Employees/Create, HR.Contracts' Contracts/Create).
2. a-contracts-maker creates a Resignation on SeparationRecords/Create → Draft, no instance.
3. He submits it from the record's page → PendingApproval, with an engine instance of SEPARATION-APPROVAL at step 1.
4. central-a approves step 1 from his WorkInbox, a-management-approver step 2 from his → the record Approved within 30 seconds
   (HR.Core's outcome through the outbox, HR.Contracts' consumer), decided by the management approver.
5. Cleanup: the record, not executed, is cancelled with a reason by a-contracts-checker.