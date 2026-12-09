1. scripts/acceptance-quarantine-flow.ps1 seeds a new orphan employee on the platform tenant (the named fixture
   AC-08-pre-migration-orphan through scripts/acceptance-apply-fixture.ps1, its name and hash in the evidence), runs
   assign-tenants.ps1 and reconcile-tenants.ps1, and names the employee and his quarantine entry.
2. Before: hr_core_db -> the employee on the platform tenant, his entry open (no ResolvedAt); the quarantine API lists it.
3. central-a's PATCH of the employee -> 409 with the quarantine error code.
4. platform-admin resolves the entry (AssignTenant, agency A) -> 200.
5. After: hr_core_db -> the entry resolved (Resolution AssignTenant, AssignedTenantId = agency A, ResolvedAt set) and the employee
   in agency A; the API no longer lists it; central-a's PATCH -> 200.