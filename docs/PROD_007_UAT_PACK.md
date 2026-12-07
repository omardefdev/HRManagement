# PROD-007 UAT pack

**Status:** Template — not signed yet (D-V1-2, PLAN-65): the product owner signs it by filling the signature column (name, role, date) and linking each row to a live evidence folder under `acceptance-evidence/` from `main`'s run.

| Id | Check | Expect |
|---|---|---|
| U1 | ADR + blockers | INT/SUP/STR Satisfied; live-* Blocked; EXT-006 NotStarted |
| U2 | N-2 compat | n2-compat-pass |
| U3 | Isolation | isolation-pass |
| U4 | Deprecation | deprecation-notice-pass |
| U5 | No direct DB | direct-db-access-fail |
