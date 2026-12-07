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