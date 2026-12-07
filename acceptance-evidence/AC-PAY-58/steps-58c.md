1. payroll-processor creates and calculates the Regular run of March 2030 and submits it. Its total is above the agency's
   threshold (Payroll:Approval:DualApprovalThreshold, 50,000,000 on the prod-like stack).
2. payroll-approver approves it: 200, «اعتماد 1 من 2», the run stays UnderReview.
3. Negative: payroll-approver approves it again → 400, and it is still UnderReview.
4. a-payroll-approver-2 approves it from his own session: Approved, with two approvals of the run's version by two people.
5. The run is not posted (no batch): payroll-approver cancels it where the state machine allows it.