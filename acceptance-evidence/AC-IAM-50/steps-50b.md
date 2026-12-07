1. central-a adds an employment record and requests a legal correction (MiddleName to its current value) for an employee.
2. Negative: a-supervisory-reader POSTs both approvals → 403, nothing changes.
3. a-management-approver approves both through the gateway → the record carries ApprovedBy, the correction is Approved.
4. Negative (the rule of before): central-a requests a second legal correction and approves it himself → 409, still Pending.