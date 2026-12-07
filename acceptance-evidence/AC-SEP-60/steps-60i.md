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