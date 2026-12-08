## PLAN-68: wave 1's tail — evidence from main, the tenant header and link-token gaps, the dated obligations (V1-T)

**What changes**
- **Evidence of record from `main`** (D-68-1): the summary and every evidence folder state the run's event, ref and inputs;
  `acceptance-baseline-validate.ps1 -Committed` accepts a full green manual or nightly run on `main` and refuses, by name, a narrowed
  run, a run on another branch, a red run, a run whose stage job did not succeed, unreadable annotations, and a summary with no event.
  The 16 wave-1 cards stay `Blocked` until the owner signs; the evidence PR follows `main`'s full run.
- **The tenant header** (D-68-2): the gateway takes `X-Tenant-ID` from a service account only (`TenantResolution:AcceptHeaderFrom`,
  `ServiceAccountsOnly`; a service account is a token whose `azp`/`client_id` is a known service client, never a name); it refuses to
  start in Production otherwise; an ignored header is audited with the reason `client-tenant-header-ignored`; the counter
  `tenant_header_resolution_total{caller}`. No Keycloak identity is provisioned without a tenant; the drift report lists the realm's
  users without one (service accounts by Keycloak's own link; nothing when the realm's profile hides `tenant_id` from the admin API).
- **The link token** (D-68-3): stored and logged nowhere — the gateway's audit rows, its request log and metrics, every host's Serilog
  events (strings and URIs) and trace tags, File.Storage, and the edge (Caddy's access log and its own error log); the prefix matched in
  any letter case and with any character percent-encoded. Old audit rows scrubbed and their chain re-sealed by a one-way migration.
  A route-table test classifies every route with a token. `AuditHashChain` hashed at 100 ns while PostgreSQL keeps microseconds: fixed.
- **The dated obligations** closed by work: Payroll.Application's coverage floor restored (75; 90.6 measured); the four SQL allowances
  closed (AC-08 and AC-19 through indexed, hashed fixtures and one runner; the scripts hold no SQL write, temporary tables understood).
  Everything else due before 2027-07-01 goes to the owner in two Arabic files; nothing renewed, no date moved.
- **CI upkeep:** stage limits from measurement, one gitleaks rule for the evidence's field names, `pol049-validate` green and a CI step.
- **Server checks:** every writing check declares what it writes (`[VpsWrites]`, an architecture test); the stored values come from
  one tool, taken before the deploy; nothing runs inside the demo's Keycloak (kcadm in a sibling container); the six failing checks
  fixed; AC-V1T-68a..h.

**Proof (local):** Release build `-warnaserror`; the plan's unit filters; the Testcontainers step (370 passed); the prod-like stack
with the gateway on `Services` (the inventory) and then on `ServiceAccountsOnly` (journey, AC-01..05, AC-13, AC-29, AC-30, s2s42,
AcTen48 on both its stacks, AC-V1T-68 8/8, AC-08 and AC-19 twice); the local CI steps in a fresh clone; an independent review whose
12 findings were checked and fixed. Details and timings: `reports/plan68-progress.md`.

**For the owner (product findings, not hidden, not fixed here):** the file-reference outbox calls File.Storage through the gateway
with a service token the gateway refuses (a 500, a Pending row); two HR.Core audit writers store no tenant; a possible race between a
separation's cancel and its engine's withdrawal (nightly 47807852623); an anonymous API call is sent to sign in (302) rather than
refused (401).

🤖 Generated with [Claude Code](https://claude.com/claude-code)
