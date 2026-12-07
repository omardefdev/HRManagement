1. svc-admin-logistics (hr-core.workflow) starts an asset assignment approval on POST api/workflow-instances straight to HR.Core
   (201); the instance exists (psql) and is cancelled again by its owner (cleanup).
2. Negative: the same service account POST /Employees/Create → 403; the employee count does not move.