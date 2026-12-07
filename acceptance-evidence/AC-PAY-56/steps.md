## 56a

1. Precondition, in before.json: agency A has no run that touches January to June 2028 (the months of this class). A second
   run of the class on the same stack stops here: a rerun needs a fresh stack. Two agency-A employees are picked.
2. payroll-processor enters an adjustment of +50,000 for the first and of −20,000 for the second on the screen;
   payroll-approver approves both (a manual input counts only after a second person approved it).
3. payroll-processor creates and calculates the Regular run of January 2028. It validates (before PLAN-56 an adjustment
   with an amount failed the whole cycle): calculated, validated, frozen. Each of the two lines carries its adjustment,
   and its net is gross − deductions + adjustments.
4. payroll-processor submits it; payroll-approver approves it. The total at the approval is noted.
5. The independent review a posting needs: acc-auditor opens it and acc-a-auditor-2 closes it, through the gateway.
6. a-payroll-poster posts it. The run's total is the approved total, to the unit; it is the sum of the lines' nets the
   API returns; the batch carries the same amount; and the two payslips (GET api/payroll/payslips/{line}) show the
   adjustments beside the gross and the deductions.

## 56b

1. Precondition, in before.json: agency A has no run of February 2028; the employee 56a raised is found by its adjustment.
2. payroll-processor creates, calculates and submits the Regular run of February 2028.
3. Negative: payroll-approver rejects it without a note. 400; the run is still under review at revision 1, with its lines.
4. payroll-approver rejects it with a note. The run is a draft at revision 2, neither frozen nor validated; the rejected
   version is kept as a revision (its number, its line count, its total, a fingerprint, the note); its lines are gone.
5. payroll-processor enters an adjustment for the employee (approved by payroll-approver) and calculates the same run
   again. It validates at revision 2, and the employee's line carries the adjustment.
6. payroll-processor submits it again; payroll-approver approves it.
7. Negative: payroll-processor asks to calculate the approved run. 400; the run is as it was.

## 56c

1. Precondition, in before.json: agency A has no run of March 2028; January's posted run (56a) and February's approved
   run (56b) are found; an agency-A employee of this class is picked.
   Test-only precondition (psql, payroll_db): an advance instalment due on 2028-03-15 and an absence of March 2028 for
   that employee. Neither is created by a screen of this release for a given month: an instalment comes from an
   upstream approval (due from today), an absence from attendance.
2. payroll-processor enters an adjustment for the employee (approved by payroll-approver), then creates and calculates
   the Regular run of March 2028. The three inputs are applied in it.
3. Negative: payroll-approver cancels January's posted run. 400; it is still posted.
4. Negative: payroll-processor cancels February's approved run. 403 (D-PAY-18: after a run was sent for review, cancelling
   it is the approver's decision); it is still approved.
5. Negative: payroll-processor cancels March's run without a reason. 400; it is still calculated.
6. payroll-processor cancels March's run with a reason. It is cancelled, with who cancelled it and why; the three inputs
   are free; the decisions of the run hold the cancellation.
7. payroll-processor creates and calculates a new Regular run of March 2028 (the period is free): the three inputs are
   applied in it, and the employee's line carries them.

## 56d

1. Precondition, in before.json: February's approved run (56b) is found, with its state.
2. payroll-processor sends validate for it. 400, with a message that says a validation does not bring back a run that was
   sent for review, approved, posted, reversed or cancelled. The run's state, revision, flags, total and lines are as
   they were.

## 56e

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

## 56f

1. Precondition, in before.json: January's posted run (56a) and the employee 56a raised are found; agency A has no run of
   June 2028; the run has no correction.
2. On the adjustment's form payroll-processor enters −30,000 for the employee aimed at January's run, and an ordinary
   adjustment of +4,321 aimed at nothing; payroll-approver approves both.
3. payroll-processor creates the correction of January's run (POST api/payroll/runs/{id}/corrections). It is calculated,
   validated and frozen like a regular run; it has one line, the employee's: no base, no deduction, no tax, adjustments
   −30,000, net 0. Negative: the ordinary adjustment did not enter it and is still free.
4. A recovery deduction of 30,000 exists for the employee, made by the system, approved, due on 2028-02-01 (the first day
   of the period after the corrected one), naming the correction's line, applied in no run yet.
5. A second correction of January's run while this one is not posted answers 409. The general creation of a run
   (POST api/payroll/runs with the type «correction») answers 400: a correction is made from its source only.
6. The correction goes the way of every run: payroll-processor submits it, payroll-approver approves it, the closed audit
   record is made (test-only precondition), a-payroll-poster posts it. Until then no regular run takes its recovery: a
   correction that is only calculated can still be rejected or cancelled (proved by Pay056ReviewFixTests).
7. payroll-processor creates and calculates the Regular run of June 2028 (the next run of the agency): it applies the
   recovery (a deduction component of the employee's line names it) and takes the ordinary adjustment.