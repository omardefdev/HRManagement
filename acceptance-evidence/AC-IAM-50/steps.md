## 50a

1. a-movements creates a transfer and a promotion (the creator role). Setup by psql, as AC-S2S-42 does: the promoted
   employee's active employment record names law50, the regime whose promotion rules the create checks.
2. a-management-approver (hr-management-approver only) opens the transfers list (pending by default) and the details through the
   gateway (200), approves the transfer → Approved with a TransferApproval row in his name, and approves the promotion → Approved.
3. Negative: the approver's POST TransferRequests/Create and POST Execute → 403, nothing changes.
4. Negative: a-movements approves a transfer that another user (a-directory-checker, hr-admin) created → 403, still Pending.

## 50b

1. central-a adds an employment record and requests a legal correction (MiddleName to its current value) for an employee.
2. Negative: a-supervisory-reader POSTs both approvals → 403, nothing changes.
3. a-management-approver approves both through the gateway → the record carries ApprovedBy, the correction is Approved.
4. Negative (the rule of before): central-a requests a second legal correction and approves it himself → 409, still Pending.

## 50c

1. a-management-approver delegates hr-management-approver for RecruitmentRequisition to central-a2 (an employee picked from the
   directory) for 7 days → it shows in «تفويضاتي» of both, with the audit row.
2. Negative: the role hr-core, which the approver does not hold → 400; 120 days → 400; central-a2 delegates the role delegated to
   him → 400 (no chain). No row is added by any of them.
3. The delegation is revoked at the end (Revoke with a reason).

## 50d

1. a-management-approver delegates hr-management-approver for RecruitmentRequisition to central-a2.
2. central-a creates and submits a requisition, br1-mgr approves step 1 → the item is in central-a2's inbox with «بالنيابة عن».
3. central-a2 approves step 2 → Approved; the last history entry names the principal (OnBehalfOfId) and the delegation; the
   signature of the step is central-a2's with the role hr-management-approver.
4. Negative: a requisition central-a2 created himself, at step 2 → refused even with the delegation (maker rule).
5. The delegation is revoked; a second requisition at step 2 → central-a2 refused with «هذه الخطوة تتطلب دور «hr-management-approver».», state unchanged.

## 50e

1. a-management-approver delegates hr-management-approver for RecruitmentRequisition only to central-a2 → central-a2's transfers
   list and approve → 403 (the type does not match).
2. He delegates it for TransferRequest too → within the movement service's cache time (60 s) central-a2 opens the list (200).
3. a-movements creates a transfer; central-a2 approves it → Approved, and TransferApproval.OnBehalfOfUserId is the principal.
4. The TransferRequest delegation is revoked → within the cache time the list answers 403 again (the wait is measured).