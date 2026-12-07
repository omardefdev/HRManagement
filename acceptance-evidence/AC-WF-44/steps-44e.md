central-a submits a requisition; its CreatedBy is then emptied with SQL, as an old row can be.
1. The inbox does not list it for central-a. Control: br1-mgr, with the same step role, does see it.
2. Negative: central-a POSTs the approval of step 1: refused with the creator message, nothing changes.