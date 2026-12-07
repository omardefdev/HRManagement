# PROD-001 — UAT pack

| Id | Case | Expected |
|---|---|---|
| U1 | ADR + blockers | As `policy-platform-matrix.json`: PAY/GOV/STR-002 Satisfied; live-policy-engine and live-workflow-runtime Satisfied (production: five domains in Shadow, D-POL-13); live-form-designer Blocked; PROD-002 and ONB-001 Satisfied |
| U2 | Invalid publish / real-data sim / override bypass | FAIL |
| U3 | Law change / historical pin / synthetic sim / rollback | PASS |

**Status:** Template — not signed yet (D-V1-2, PLAN-65): the product owner signs it by filling the signature column (name, role, date) and linking each row to a live evidence folder under `acceptance-evidence/` from `main`'s run.
