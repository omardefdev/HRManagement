A legacy ApprovedCV request by central-a: step 1 needs hr-core, step 2 hr-management-approver.
1. Negative: a-management-approver approves step 1 through Approvals/Approve: refused by the step's role, nothing changes.
2. Negative: central-a2 (hr-core, not the requester) cancels: refused, nothing changes.
3. Positive: central-a2 approves step 1. Negative: central-a2 cannot approve step 2.
4. Positive: a-management-approver approves step 2 and the request is Approved, so the gateway does not leave it stranded.
5. Positive: the requester cancels another request.