1. a-management-approver delegates hr-management-approver for RecruitmentRequisition only to central-a2 → central-a2's transfers
   list and approve → 403 (the type does not match).
2. He delegates it for TransferRequest too → within the movement service's cache time (60 s) central-a2 opens the list (200).
3. a-movements creates a transfer; central-a2 approves it → Approved, and TransferApproval.OnBehalfOfUserId is the principal.
4. The TransferRequest delegation is revoked → within the cache time the list answers 403 again (the wait is measured).