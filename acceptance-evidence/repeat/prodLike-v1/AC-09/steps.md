## 09

Stack: prod-like (PolicyEngine:Core.Recruitment = Shadow, as in Production).
1. central-a creates a requisition on a free pool position and submits it (RecruitmentRequisitions/Submit): the service asks the
   policy engine through its call point.
2. hr_core_db.PolicyEnforcementLedgers: one row for the requisition, written after the submission: domain Core.Recruitment,
   action SubmitForApproval, mode Shadow, agency A, no caller client (in process), no workflow instance (Shadow starts nothing).
3. The request is allowed: the requisition is PendingApproval with the service's own RECRUITMENT-REQUISITION-APPROVAL instance.
4. Clean-up through the screens: br1-mgr rejects the workflow, central-a cancels the requisition (the pool position is free again).