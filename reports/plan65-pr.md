## PLAN-65: wave 1's live verification and the documents' truth (V1)

**What changes**
- **AC-01..37 prove their names:** `db-checks` from real psql queries (no constant), one decided refusal per case (403 or 404, never
  "either"), a real transfer (AC-06) and a real hire journey traced through the services (AC-15), the policy modes through the domain
  (AC-09 Shadow with its ledger row; AC-10 Enforce on the pol49 stack: draft, four eyes, publish, refusal, restore), data unique to each
  run, `[RequiredAcceptance]` and `Plan`/`Wave` traits on every required class; `ac-ownership.json`'s «proves» column and reasons.
- **Guards against false evidence** (each red on its planted file under `testdata/qa/false-evidence/`): no constant db-check, no
  tautology (`|| true`, `Consumed || Published`, a status range), no SQL write in an acceptance script beyond
  `tests/acceptance/sql-write-allowlist.json` (four named entries, dated), every required class tagged. The unused
  `SharedKernel/Payroll/ArrearsLedgerEntry` is deleted.
- **CI:** the hardened classes in a stage job of their own (`prodlike-v1`), run twice on one stack with the same results;
  `AcV1Wave1ClosureTests` (group `final`) reads the run itself; the step «Doc truth (V1)».
- **Product defects the hardened tests found, fixed with regression tests:**
  - AC-05 (security): a platform admin outside a tenant session read an agency's employee by sending `X-Tenant-ID`; the gateway now
    drops the client's header and forwards only the tenant it resolved. (For a caller with no tenant claim who is not a platform
    admin, the gateway still resolves the tenant from that header, as before: recorded for TEN/IAM.)
  - AC-03: a module's org-scope denial reached the gateway audit without its reason, resource type and id; carried now in response
    headers the gateway takes and strips.
  - AC-15: HR.Core, HR.Contracts and Payroll never printed the correlation id; the console and file templates render it.
  - AC-29: the Local file provider's links (`/local-files/<key>`) were neither served nor expired; now a signed link served by
    File.Storage until its moment, 403 after.
- **The documents' truth** (`scripts/v1-doc-truth-validate.ps1`, `docs/qa/v1-card-scope.json`): the 37 cards in scope are `Blocked`
  with their reason (no signature written; the cards whose ACs pass on `main` get their evidence and CI run in the evidence PR and wait
  for the product owner's signature, D-V1-3); the 46 UAT packs in scope are «Template» until signed; every other unsigned
  «ReadyForSign-off» corrected; the corrections of the plan's §4 table and the «الحالة» lines of the eight gaps; the thesis register's
  sync reads PLAN-41's summary (fresh Pass that proves its claim only).

**Proof:** the unit, architecture and integration suites; the plan's filters; the acceptance classes on local prod-like, policy,
cycle, settlement, lab and least-privilege stacks (`prodlike-v1` twice on one stack); details and timings in
`reports/plan65-final-report.md` (with the evidence PR).

**Notes for reviewers:** the four product fixes touch shared code (`GatewayAccessTokenTransform`, `OrgScopeDenialContext`,
`SerilogExtensions`, the Local file provider): every image is rebuilt. AC-30's decided refusal is 401 (svc-payroll gets no token
File.Storage accepts). No card is «Done» and no pack is signed: those are the owner's.

🤖 Generated with [Claude Code](https://claude.com/claude-code)
