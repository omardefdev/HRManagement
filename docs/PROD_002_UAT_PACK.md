# PROD-002 — UAT pack

| Id | Case | Expected |
|---|---|---|
| U1 | ADR + blockers | IAM/TEN/PROD-001 Satisfied; live-* / cross-tenant Blocked; ONB-001 Blocked; PROD-003 NotStarted |
| U2 | National mutate / cross-tenant / same-role | FAIL |
| U3 | Daily change / four-eyes / rollback | PASS |

**Status:** Template — not signed yet (D-V1-2, PLAN-65): the product owner signs it by filling the signature column (name, role, date) and linking each row to a live evidence folder under `acceptance-evidence/` from `main`'s run.
