1. Precondition, in before.json: agency A has no run of April or May 2028; an agency-A employee of this class is picked.
2. payroll-processor enters an adjustment for the employee (approved by payroll-approver), creates and calculates the
   Regular run of April 2028 and submits it; payroll-approver approves it; acc-auditor and acc-a-auditor-2 review it
   (PLAN-58); a-payroll-poster posts it. It is posted, with a pending batch.
3. Negative: a-payroll-reverser asks for its reversal without a reason. 400; no request is made.
4. a-payroll-reverser asks for its reversal with a reason. The request waits; the run and its batch are as they were.
   A second request while that one waits answers 409. Agency B's processor does not find the run (404).
5. Negative: a-payroll-reverser decides his own request. 403: he does not hold the approval policy. (That the decider is
   neither the requester nor the poster even with it is proved by Pay056ReversalSodTests.)
6. payroll-approver approves it. The run is reversed; its batch is voided and no reversal batch is written; no order of
   the run is left open (none was made: orders are made when a batch is sent); the adjustment is free; the request is
   approved.
7. payroll-processor creates and calculates a new Regular run of April 2028: the period is free, and the run takes the
   adjustment.
8. Negative (D-PAY-16): the Regular run of May 2028 is calculated, approved and posted, and a-payroll-poster sends its
   batch (process). a-payroll-reverser asks for its reversal; payroll-approver approves. 400 with the message that
   points to a correction run; the run is posted and its batch sent, as they were. The approver then rejects the request
   with a note, so nothing is left open.