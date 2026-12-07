# SOV-002 UAT pack

**Status:** Template — not signed yet (D-V1-2, PLAN-65): the product owner signs it by filling the signature column (name, role, date) and linking each row to a live evidence folder under `acceptance-evidence/` from `main`'s run.

| Id | Check | Expect |
|---|---|---|
| U1 | ADR + blockers | GOV/OPS/STR/SOV-001 Satisfied; live-* Blocked; SYR-008 NotStarted |
| U2 | Inventory | classified-inventory-pass |
| U3 | Egress | egress-deny-default-pass |
| U4 | JIT support | jit-support-pass |
| U5 | Deletion cert | deletion-cert-pass |
| U6 | LiveSovereigntyClaim=false | live-sovereignty-claim-fail |
| U7 | SOV-001 sync | SOV-002 Satisfied in control-baseline matrix |
