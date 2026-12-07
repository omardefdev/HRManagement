# PROD-006 UAT pack

**Status:** Template — not signed yet (D-V1-2, PLAN-65): the product owner signs it by filling the signature column (name, role, date) and linking each row to a live evidence folder under `acceptance-evidence/` from `main`'s run.

| Id | Check | Expect |
|---|---|---|
| U1 | ADR + blockers | GOV/FUN/PERF/TEN Satisfied; live-* Blocked; ANA NotStarted |
| U2 | KPI definition | kpi-definition-pass |
| U3 | Golden reconcile | golden-report-pass |
| U4 | Tenant RLS | tenant-scoped-pass |
| U5 | Privacy threshold | privacy-threshold-pass |
| U6 | Production binding | LiveSemanticLayerClaim=false; EnforceOnStartup Staging/Production |
| U7 | STR-007 retarget | LiveDashboardClaim forbidden until PROD-006c / live-bi-dashboard |
