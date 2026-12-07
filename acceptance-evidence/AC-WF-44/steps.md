## 44a

1. central-a imports a job catalog change and sends two submissions at once.
2. Expected: one running instance for the change, and the change links it. Each response is a success or, when it read after the
   first had committed, the refusal of a request that is no longer a draft. Neither leaves a second instance.

## 44b

1. central-a submits a change. central-a2 sends two approvals of step 1 at once, each naming the step its page showed.
2. Expected: one 200 and one 409 with the Arabic conflict message; one history entry and one signature.

## 44c

Seeded with SQL: a completed instance linked to a requisition still PendingApproval, as a build before this plan could leave it.
1. The operator's dry run lists it and changes nothing; the metric counts it.
2. Applying makes the requisition Approved, audits the operator, leaves the instance as it was, and the metric returns to 0.
Negative: a completed instance the requisition does not link is listed «غير مرتبطة» and never applied.

## 44d

A legacy ApprovedCV request by central-a: step 1 needs hr-core, step 2 hr-management-approver.
1. Negative: a-management-approver approves step 1 through Approvals/Approve: refused by the step's role, nothing changes.
2. Negative: central-a2 (hr-core, not the requester) cancels: refused, nothing changes.
3. Positive: central-a2 approves step 1. Negative: central-a2 cannot approve step 2.
4. Positive: a-management-approver approves step 2 and the request is Approved, so the gateway does not leave it stranded.
5. Positive: the requester cancels another request.

## 44e

central-a submits a requisition; its CreatedBy is then emptied with SQL, as an old row can be.
1. The inbox does not list it for central-a. Control: br1-mgr, with the same step role, does see it.
2. Negative: central-a POSTs the approval of step 1: refused with the creator message, nothing changes.