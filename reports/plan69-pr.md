## PLAN-69: every service on its production database role, under enforced row-level security (OPS-D)

**What changes**
- **Every application connects as its `*_app` role** on every stack (lab, prod-like, least-privilege, the cycle, settlement and policy
  stacks) and in CI; the bootstrap is the only writer as a migrator or the administrator. Tests read through `hrm_backup` (read-only),
  their writes are indexed fixtures applied as the database's migrator. A start-up guard refuses a non-`*_app` user under
  `least-privilege`.
- **The agency on every command:** the per-command interceptor sets `app.current_tenant`; a tenant-table command without an agency
  outside the public scope is counted (`db_command_without_tenant_total`) and, on test stacks, throws. No `IgnoreTenantFilterForSystem`
  is left in a job, a seed, maintenance or provisioning (architecture guards with named sites).
- **System work inside each agency:** a global `KnownTenants` registry per service (HR.Core: `Tenants`), `TenantScope.RunForEachAsync`
  with one scope per agency and a record per job; data-lifecycle jobs also reach inactive agencies. Seeds write each agency inside it,
  twice with the same result, as the application role.
- **/careers under RLS:** one SELECT-only permissive policy, `careers_public_read`, on seven HR.Core tables, applying only in the public
  scope (no agency in the session) and only to what the careers pages show; nothing about a candidate is readable there; apply,
  portal, one-time code and Track work inside the posting's or the session's agency.
- **Messages:** an agency-bound consumer refuses a message without `X-Tenant-ID` by name (`_error`, never retried); receipts recorded
  under the message's agency; only a unique violation is a duplicate; every publish and send stamps the agency; the file-reference
  outbox calls File.Storage directly with the service's token.
- **The readiness script** (`scripts/ops069-rls-readiness.ps1`): rows of no known agency, empty agencies, unforced tables, weak or
  misplaced policies, a read error or an incomplete read are each a problem; READY / NOT READY with exit codes.
- **Found and fixed on the stacks:** an agency-bound message without `X-Tenant-ID` looped (its refusal became a receive fault the broker
  refuses to publish) — now a consumer fault, `_error` once; a platform admin outside an entered agency ran queries with no agency —
  now refused by name, 404, not counted (D-68-2, AC-05a); the gateway's `KnownTenants` registry is not an audit row (BASELINE-02).
- **The demo server:** backup taken and verified; release 86c218698944 deployed in the `demo` posture (16 migrations, TEN-002C
  verified in every database, the national and careers reads verified, healthy, smoke 51/0); the server checks 114 of 120 (4 blocked
  for data, 2 by D-69-4); the picture moved only by the deploy itself. The switch to `least-privilege` waits for the owner (D-69-4):
  10,095 + 428 gateway audit rows with an empty agency.
- **Fixed on the way:** a new High advisory (`Microsoft.Bcl.Cryptography` 10.0.16), an upstream libc CVE at the GHCR build's Trivy
  gate (the runtime images take the base OS's updates), the picture tool reporting an old reading, the E2E stack's start-up
  migrations under the interceptor, the acceptance images script's env file and migrator image.

**Proof (local):** an independent review (9 findings, all addressed: 7 fixed, 2 recorded with reasons); three image builds; every
P-12 stack fresh, the applications on their `*_app` roles: prod-like (journey, main, isolated, s2s42), identity + compensation, v1
twice + AC-08 twice, cycle, settlement, policy, lab main + rest, least-privilege — each ending with no sample of
`db_command_without_tenant_total` in any service (the v1 stack on build 2 aside: AC-05a's four lookups, the defect fixed in build 3),
application connections of `*_app` roles only, and the seeded counts of `acceptance-verify.ps1` as before (DATA-AUTH 73,
DATA-DIRECTORY 64, DATA-SEPARATION 86); on build 3, the classes the fixes touch on a fresh stack: AC-OPS-69 8/8, AC-OPS-39 8/8,
AC-MSG-40 8/8, AC-05 2/2, AC-08 1/1, counter empty; the full Testcontainers step 399/0/1, the non-container step 718/0/4, the unit
project 8074/0, Release build `-warnaserror` 0/0. Local-only, not chased: Ac42i (no `kubectl`); AC-WF-46j flickered once with the
FIX-WF46J signature. Details and timings: `reports/plan69-progress.md`.

**For the owner (not hidden, not fixed here):** the demo's readiness was NOT READY at P0 for empty-agency audit rows of the gateway
(the switch waits for your decision, D-69-4; the final report has the tables and counts); an agency sees an inherited national
policy template without its publication line (`PolicyPublications` is outside D-TEN-2's national read — your choice: extend the
read, or show «منشور وطنياً»); any receive fault other than this plan's (an unreadable message) still loops under the services'
broker users, which may not publish `MassTransit:ReceiveFault` (OPS-H).

🤖 Generated with [Claude Code](https://claude.com/claude-code)
