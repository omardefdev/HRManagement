1. The Regular run of April 2030 is calculated, submitted and approved (by both approvers).
2. Negative: a-payroll-poster posts it before any review → 400, the run stays Approved.
3. acc-auditor opens the review record (POST api/payroll/runs/{id}/audit-records through the gateway).
4. Negative: payroll-approver closes it → 403; acc-auditor, its opener, closes it → 400; acc-auditor posts the screen's
   approval form (ui/payroll/PayrollRuns/Approve/{id}) → 403.
5. acc-a-auditor-2 closes it; a-payroll-poster posts the run. Its batch stays Pending: nothing of it is sent.