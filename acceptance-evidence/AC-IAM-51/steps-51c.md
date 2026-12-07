1. Setup: one request as a persona of agency A (central-a) and one as a persona of agency B (b-auditor), each with its own
   correlation id; psql shows both rows in gateway_audit_entries with their agency.
2. b-auditor: /Home/Audit (200); /ops/audit-search finds agency B's correlation and not agency A's.
3. platform-admin: /ops/audit-search finds both.
4. Negative: employee-a and central-a → /Home/Audit and /ops/audit-search → 403.