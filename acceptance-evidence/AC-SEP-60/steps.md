## 60a

1. Fixture: a new copy of the leaver template (HR.Core's Employees/Create, HR.Contracts' Contracts/Create).
2. a-contracts-maker creates a Resignation on SeparationRecords/Create → Draft, no instance.
3. He submits it from the record's page → PendingApproval, with an engine instance of SEPARATION-APPROVAL at step 1.
4. central-a approves step 1 from his WorkInbox, a-management-approver step 2 from his → the record Approved within 30 seconds
   (HR.Core's outcome through the outbox, HR.Contracts' consumer), decided by the management approver.
5. Cleanup: the record, not executed, is cancelled with a reason by a-contracts-checker.

## 60b

1. Fixture: two copies. Copy 1 effective today in Damascus, copy 2 effective tomorrow; each created and submitted by
   a-contracts-maker and approved from the inboxes (central-a, a-management-approver) → Approved.
2. a-contracts-checker issues copy 1's decision on its page → DEC-SEP-<year>-#####, the item DecisionIssued completed by the
   service. He completes EmployeeNotified on the page with an evidence reference. The page renders the execution; he executes →
   Executing at once (or later in the saga), executed by him, the contract Terminated with its end date the effective date,
   one saga. The saga's end on this stack is recorded (Completed, or AwaitingIntervention with its party): PLAN-62's truth.
3. Negative, copy 2: the execution before the decision → refused («دون قرار إداري»), still Approved, no saga; after the decision
   and the notification → refused naming the effective date («لم يحن بعد بتوقيت دمشق»), still Approved, the contract
   untouched, no saga.
4. Cleanup: copy 2's record (Approved, its decision kept) is cancelled with a reason; copy 1's executed record keeps its saga.

## 60c

1. Fixture: a copy. a-contracts-maker creates and submits a Resignation → PendingApproval, step 1.
2. Negative: a-contracts-maker opens step 1's approval page and posts its approval in HR.Core → refused; the instance is still
   at step 1, in progress, the record PendingApproval. He holds neither the step's role (hr-core) nor HR.Core's module, so the
   refusal is a role's before any separation-of-duties rule (P-12): the layer that answered is recorded. The exclusion of a
   creator who holds the role is Sep060ExclusionTests' (P-7).
3. central-a and a-management-approver approve from their inboxes → Approved.
4. Negative: a-contracts-maker posts the record's decision → refused by the issuer rule («يصدره صاحب صلاحية آخر»); no decision.
5. Cleanup: the record is cancelled with a reason by a-contracts-checker.

## 60d

1. Fixture: a copy, effective today. a-contracts-maker creates and submits; central-a and a-management-approver approve →
   Approved; a-contracts-checker issues the decision and completes EmployeeNotified: only the policy stands before the execution.
2. Negative: a-management-approver posts SeparationWizard/Step3Execute, then SeparationRecords/Execute, through the gateway →
   403 each; the record still Approved, the contract untouched, no saga. Without the gateway, Sep060ServicePolicyHttpTests
   gives the same role 403 from the action's policy (HrContracts.Approve).
3. Cleanup: the record is cancelled with a reason by a-contracts-checker.

## 60e

1. Fixture: two copies. a-contracts-maker creates a Resignation for copy 1.
2. Negative: a second record for copy 1 → refused («يوجد سجل فصل مفتوح لهذا الموظف»), still one open record.
3. Negative: a record for copy 2 naming copy 1's contract → refused («العقد المختار ليس…»), copy 2 has no record.
4. He submits copy 1's record. Negative: its Edit with copy 2's employee and contract → refused («وهو مسودة فقط»): the
   employee, the contract and the status unchanged.
5. Cleanup: the record, pending, is cancelled with a reason by a-contracts-checker (the cancellation withdraws its instance).

## 60f

1. Fixture: a copy, effective today. a-contracts-maker creates and submits; central-a and a-management-approver approve →
   Approved; a-contracts-checker issues the decision.
2. a-contracts-maker requests an exception on EmployeeNotified from the record's page, with a reason.
3. Negative: his own approval of it → refused («لا الطالب ولا منشئ سجل الفصل»), the item not excepted.
4. a-contracts-checker approves it on the page → the item excepted, approved by him. He executes → Executing, the contract
   Terminated at the effective date, one saga; the saga's end recorded.

## 60g

1. Fixture: a copy. a-contracts-maker creates and submits a Resignation; central-a approves step 1 from his inbox.
2. Negative: a-management-approver rejects step 2 from his inbox with a reason → the record Rejected with that reason, within
   30 seconds; no saga row; Payroll's rows for the copy as they were — its profile untouched (a checksum of the row; the copy's
   contract is pending, so it is Payroll's inactive placeholder: P-12's deviation), no settlement, adjustment or hold —, nothing
   written by Payroll for agency A since the submission
   (settlements, adjustments, holds), and the contract untouched.
3. Cleanup: the rejected record is cancelled with a reason by a-contracts-checker.

## 60h

1. Fixture: a copy. a-contracts-maker creates and submits a Disciplinary record → PendingApproval on
   SEPARATION-APPROVAL-SENSITIVE (hr-core, compliance, hr-management-approver).
2. central-a approves step 1 from his inbox → step 2.
3. Negative: central-a posts the approval of step 2 (compliance) → refused by its role; the instance still at step 2.
4. a-compliance approves step 2 and a-management-approver step 3, each from the inbox → Approved.
5. Cleanup: the record is cancelled with a reason by a-contracts-checker.

## 60i

1. Fixture: three copies. a-contracts-maker creates and submits, in this order, A (the sweep's), C (the negative's), then B
   (the withdrawal's), just before the stop: the sweep takes only records older than StaleAfterMinutes (5),
   so B is still pending when it is withdrawn.
2. hr-contracts-web is stopped. central-a and a-management-approver approve A and B fully from their inboxes; the outcome queue
   (RabbitMQ's management API) holds both outcomes; it is purged: the outcomes are lost.
3. hr-contracts-web is started and ready. At once, a-contracts-maker withdraws B from its page: HR.Core answers that the instance
   had ended (AlreadyTerminal), and the page says so («انتهى مسار الاعتماد قبل السحب … معتمد»): B is Approved, not a draft.
4. Negative: an Approved outcome naming an instance C is not linked to is published on the bus → ignored and logged by
   hr-contracts-web with that id; C still PendingApproval. C is then withdrawn by the maker → Draft.
5. A becomes Approved through the sweep (WorkflowApprovalSweepJob), within StaleAfterMinutes + IntervalMinutes
   (1) of its submission plus the start-up; the measured delay is recorded.
6. Cleanup: A, B (Approved) and C (Draft) are cancelled with a reason by a-contracts-checker.