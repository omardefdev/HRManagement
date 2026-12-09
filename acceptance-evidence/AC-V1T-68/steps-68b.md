1. The gateway's container runs with TenantResolution__AcceptHeaderFrom=ServiceAccountsOnly; its /metrics answers; the counter
   tenant_header_resolution_total{caller} is read before.
2. central-a (tenant AGENCY-A) GET /api/hr-core/api/lookup/employees with X-Tenant-ID of AGENCY-B -> 200; every employee the
   answer names is of AGENCY-A (read back from hr_core_db by id); the audit row: tenant AGENCY-A, reason
   client-tenant-header-ignored.
3. central-a GET /api/hr-core/api/lookup/employees/{an AGENCY-B employee} with X-Tenant-ID of AGENCY-B -> 403 or 404.
4. Negative: negative-no-tenant (no tenant claim) with X-Tenant-ID of AGENCY-A -> 403 (the gateway's tenant barrier), or 200
   with no item, or 404; the audit row's reason is client-tenant-header-ignored.
5. Negative: no token, X-Tenant-ID of AGENCY-A -> 401, or a redirect to the identity provider's sign-in; no item.
6. svc-payroll (scope hr-core.lookup) straight to HR.Core with X-Tenant-ID of AGENCY-A -> 200, the service record of br1's
   employee; with AGENCY-B -> 404 (the service still takes a service account's header).
7. The counter after: no change for caller user, anonymous or platform-admin.