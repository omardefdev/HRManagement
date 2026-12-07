## 03

Persona br1-mgr (agency A, scope BR1); the sibling is the BR2 employee.
1. Lookup API and details page of the sibling -> 403 (PLAN-52: an out-of-scope id of the same tenant is Forbid), no field of his in the answer.
2. The list filtered by BR2 and searched by his name shows nobody of BR2; the CSV export holds none of BR2's employees.
3. The Excel export asked for BR2 (orgUnitId) -> 403.
4. gateway_audit_db: the row of the lookup -> 403, decision forbidden, tenant A, scope BR1, reason org-scope-denied, resource
   Employee and the sibling's id.