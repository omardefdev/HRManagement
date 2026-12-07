## 58a

1. Precondition: agency A has no run of 2030 (the months of this class); a rerun on the same stack stops here.
2. Two agency-A employees get a verified account (payroll-processor registers, payroll-approver verifies).
3. payroll-processor creates and calculates the Regular run of January 2030 and submits it; payroll-approver approves it
   (a-payroll-approver-2 too: the agency's run is above the threshold).
4. Negative: a funding decision on the approved run → 400; POST runs/{id}/partial-disburse → 404.
5. acc-auditor opens the review, acc-a-auditor-2 closes it; a-payroll-poster posts: one Pending batch of the run's total.
6. payroll-approver funds 60% of the batch. Negative: payroll-processor sends it → 403.
7. a-payroll-poster sends it: one Initial file whose ControlTotal is the sent orders' sum; the orders' sum and the arrears are
   the batch's total; the funded orders are 60% of it.

## 58b

1. Three agency-A employees get a verified account. The Regular run of February 2030 is calculated, approved, reviewed and
   posted; its batch has their three orders.
2. payroll-approver retires the first employee's pinned account (PLAN-55): he is held in that run.
3. a-payroll-poster sends the batch: the other two are in the Initial file; the first is Held, outside it.
4. payroll-approver asks for the hold's release (an approver named in the body is ignored); deciding his own request → 400.
5. a-payroll-approver-2 approves it from his own session. a-payroll-poster sends the held orders: a HeldRelease file with the
   first employee alone. Negative: a second submit-held → refused, and still two files.
6. The first employee gets a new verified account (nothing is left unverified or shared).

## 58c

1. payroll-processor creates and calculates the Regular run of March 2030 and submits it. Its total is above the agency's
   threshold (Payroll:Approval:DualApprovalThreshold, 50,000,000 on the prod-like stack).
2. payroll-approver approves it: 200, «اعتماد 1 من 2», the run stays UnderReview.
3. Negative: payroll-approver approves it again → 400, and it is still UnderReview.
4. a-payroll-approver-2 approves it from his own session: Approved, with two approvals of the run's version by two people.
5. The run is not posted (no batch): payroll-approver cancels it where the state machine allows it.

## 58d

1. The Regular run of April 2030 is calculated, submitted and approved (by both approvers).
2. Negative: a-payroll-poster posts it before any review → 400, the run stays Approved.
3. acc-auditor opens the review record (POST api/payroll/runs/{id}/audit-records through the gateway).
4. Negative: payroll-approver closes it → 403; acc-auditor, its opener, closes it → 400; acc-auditor posts the screen's
   approval form (ui/payroll/PayrollRuns/Approve/{id}) → 403.
5. acc-a-auditor-2 closes it; a-payroll-poster posts the run. Its batch stays Pending: nothing of it is sent.

## 58e

1. a-payroll-multirole (the one persona the realm import lets hold a conflicting pair: sodConflictFixture) asks for
   Payroll's antiforgery token (the module's read) → 200.
2. He calculates a run, approves one, posts one and sends a batch (ids that need not exist: the refusal comes first) → 403
   each, with a message that names the conflicting roles.
3. Payroll's security audit has a RoleConflict line for each, with the policy and the pair (never a token).

## 58f

1. Two agency-A employees get a verified account; a third has his account registered but not yet verified.
2. The Regular run of May 2030 is calculated, approved, reviewed and posted.
3. a-payroll-poster sends the batch: the two are in the Initial file; the third is Held NO-ACCOUNT.
4. payroll-approver verifies the third's account: his held order is pinned to it (an EntityAuditLog line with ids only, no
   number) and its hold lifted, with no four-eyes request.
5. a-payroll-poster sends the held orders: a HeldRelease file with the third alone.

## 58g

1. Two agency-A employees get the same verified account (PLAN-55's flow, twice), and a third his own.
2. The Regular run of June 2030 is calculated, approved, reviewed and posted; a-payroll-poster sends it: an FR-04 alert for
   each of the two, their orders Held; the third in the Initial file.
3. Negative: payroll-processor enters an adjustment for the third employee aimed at the run's correction, and payroll-approver
   approves it (on the screens); the correction is made and scanned: it raises neither FR-01 nor FR-08 for him (its line
   carries its source run). It stays calculated, unposted, holding its adjustment (no free input is left).
4. The two holds are released by four eyes and their orders sent by a supplementary file; the second employee gets his own
   account (no shared account is left).

## 58h

1. Two agency-A employees get a verified account. The Regular run of July 2030 is calculated, approved, reviewed, posted and
   sent by a-payroll-poster (the others' orders stay held NO-ACCOUNT).
2. a-payroll-poster records the channel's acknowledgement with its reference: Acked.
3. Negative: he asks for the settlement with an amount that is not the sent orders' sum → 400, the batch as it was.
4. He asks for it with the statement's reference and the sent orders' sum; deciding his own request → 400 (403: he does not
   hold the approval policy).
5. payroll-approver approves it: the batch is Settled, and its sent orders.