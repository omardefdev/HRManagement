## 51a

1. a-ess-supervisory (hr-employee + hr-core-supervisory), a-ess-approver (hr-employee + hr-management-approver) and employee-a open
   /ui/ess/EssPortal and /ui/hr-core/EssPortal (200) and a stylesheet each page links (200).
2. Negative: a-ess-supervisory POST /ui/ess/Shifts/Create → 404 (Denied:EssNotExposed in the gateway's audit), POST
   /ui/hr-core/Shifts/Create/Ess → 403; no Shift row is added (psql).
3. Negative: a-ess-approver POST /ui/ess/Delegations/Create and /ui/ess/EmployeeCorrections/Approve/{id} → 404; the correction
   central-a requested stays Pending.
4. The approver's own path (PLAN-50) still works: a-ess-approver approves the same correction on /ui/hr-core/EmployeeCorrections/Approve.

## 51b

1. svc-hr-contracts (hr-core.lookup) reads a colleague's lifecycle flags straight from HR.Core → 200.
2. Negative: employee-a → /ui/ess/api/internal/employees/{colleague}/lifecycle-flags → 404, /api/hr-core/api/internal/... → 403.
3. Negative: employee-a and a-exam-marker → /api/hr-core/api/lookup/employees?q= → 403. a-payroll-poster → the same picker → 200.

## 51c

1. Setup: one request as a persona of agency A (central-a) and one as a persona of agency B (b-auditor), each with its own
   correlation id; psql shows both rows in gateway_audit_entries with their agency.
2. b-auditor: /Home/Audit (200); /ops/audit-search finds agency B's correlation and not agency A's.
3. platform-admin: /ops/audit-search finds both.
4. Negative: employee-a and central-a → /Home/Audit and /ops/audit-search → 403.

## 51d

1. central-a creates a Shift through the gateway (the row exists, psql).
2. Negative: a-supervisory-reader POST /ui/hr-core/Shifts/Create → 403; a-management-approver POST /ui/hr-contracts/Contracts/Create
   → 403. No row is added.

## 51e

1. svc-admin-logistics (hr-core.workflow) starts an asset assignment approval on POST api/workflow-instances straight to HR.Core
   (201); the instance exists (psql) and is cancelled again by its owner (cleanup).
2. Negative: the same service account POST /Employees/Create → 403; the employee count does not move.

## 51f

1. platform-admin POST /api/hr-core/api/onboarding/agencies/apply?dryRun=true with the acceptance manifest → 200, and the gateway's
   audit holds the request.
2. Negative: central-a (hr-core) → the same request → 403.
3. Negative: apply-file → 404 for central-a, whom the gateway lets through to HR.Core, which has no such route any more.