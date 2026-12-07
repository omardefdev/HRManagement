Seeded with SQL: a completed instance linked to a requisition still PendingApproval, as a build before this plan could leave it.
1. The operator's dry run lists it and changes nothing; the metric counts it.
2. Applying makes the requisition Approved, audits the operator, leaves the instance as it was, and the metric returns to 0.
Negative: a completed instance the requisition does not link is listed «غير مرتبطة» and never applied.