1. a-movements creates a transfer and a promotion (the creator role). Setup by psql, as AC-S2S-42 does: the promoted
   employee's active employment record names law50, the regime whose promotion rules the create checks.
2. a-management-approver (hr-management-approver only) opens the transfers list (pending by default) and the details through the
   gateway (200), approves the transfer → Approved with a TransferApproval row in his name, and approves the promotion → Approved.
3. Negative: the approver's POST TransferRequests/Create and POST Execute → 403, nothing changes.
4. Negative: a-movements approves a transfer that another user (a-directory-checker, hr-admin) created → 403, still Pending.