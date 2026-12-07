# SOV-006 UAT Pack

**Status:** Template — not signed yet (D-V1-2, PLAN-65): the product owner signs it by filling the signature column (name, role, date) and linking each row to a live evidence folder under `acceptance-evidence/` from `main`'s run.

| Id | Case | Expect |
|---|---|---|
| U1 | ADR + blockers | SOV/OBS/REL Satisfied; live-* Blocked; NAT NotStarted |
| U2 | Scope / independence | fail non-independent; pass scope/independent |
| U3 | Finding closure | fail open-critical/high/no-retest; pass closed/retest |
| U4 | Purple / evidence | fail undetected/unsigned/unprotected; pass detection/evidence |
| U5 | LivePenClaim | fail when true |
