1. br1-mgr's lookup of employees with a correlation id new for this run -> 200.
2. gateway_audit_db.gateway_audit_entries: the row of that request (correlation id, path) once the audit queue wrote it.
3. platform-admin: GET /api/platform/audit/journey/{correlationId} -> 200; its httpEvents hold that row by its id, with the
   lookup's path and status 200, and the journey names br1-mgr's tenant and scope.