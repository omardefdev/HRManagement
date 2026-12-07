1. a-management-approver delegates hr-management-approver for RecruitmentRequisition to central-a2.
2. central-a creates and submits a requisition, br1-mgr approves step 1 → the item is in central-a2's inbox with «بالنيابة عن».
3. central-a2 approves step 2 → Approved; the last history entry names the principal (OnBehalfOfId) and the delegation; the
   signature of the step is central-a2's with the role hr-management-approver.
4. Negative: a requisition central-a2 created himself, at step 2 → refused even with the delegation (maker rule).
5. The delegation is revoked; a second requisition at step 2 → central-a2 refused with «هذه الخطوة تتطلب دور «hr-management-approver».», state unchanged.