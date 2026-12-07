Persona platform-admin (the platform tenant).
1. Enter agency A with a blank reason -> 400.
2. Enter agency A with a reason unique to this run -> 200; inside the session the lookup of a BR1 employee of agency A -> 200.
3. Exit -> 200; the same lookup -> 404 (the session is gone); the same lookup with an X-Tenant-ID header of agency A and no
   session -> 404 (no silent entry without a reason).
4. gateway_audit_db.security_audit_events: PlatformEnterTenant with this correlation id, the user, agency A and the reason;
   PlatformExitTenant with agency A.