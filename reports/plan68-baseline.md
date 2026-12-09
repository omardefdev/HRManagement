# PLAN-68 baseline (P0, 2026-12-08, on `04e6a4c3`)

Read on branch `feature/plan-68-wave1-tail` before any change. Long outputs are under `artifacts/plan68/baseline/` (not committed).
The plan file of the wave-2A package is absent from the repository and the machine; the owner answered the block with
«افعل المناسب», and this baseline follows the prompt (`docs/acceptance-plans/execution/PLAN-68-AGENT-PROMPT.md`).

## 0.2 Build and filters

Taken with P1's first build (the solution builds on `04e6a4c3` in CI: run 47919454105, unit 7917, architecture 444).

## 0.3 Who sends `X-Tenant-ID` (by reading)

| Sender | Caller kind | Goes to |
|---|---|---|
| `GatewayAccessTokenTransform.ForwardResolvedTenant` (every proxied route, `/careers` too) | writes what the gateway resolved: a human's claim, a platform admin's session, or the header it read itself | the module, through the gateway |
| `ForwardTenantHandler` (`ServiceIdentityClient.cs`), on every `AddServiceAuthenticatedClient` client: code generation, HR.Core lookups and regimes, policy enforce, DSAR orchestrator, asset approval starter, directory sync, lifecycle gate, pay-grade lookup | service account (client credentials) | the service's internal URL, directly |
| `HttpFileReferenceClient` (`FileReferenceClient.cs`, outbox dispatcher) | service account | **the gateway** (`HrGateway:InternalBaseUrl`), `/api/files/{id}/references` |
| `HttpApprovalDelegationLookup`, `HttpWorkflowApprovalClient`, `CandidateDocumentUploadClient`, `HttpDsarSubjectSources` | service account | the service directly |
| `scripts/acceptance-s2s-negative.ps1`, `deploy/vps/smoke.sh` upload probe | service account | File.Storage directly |
| Acceptance: `AcceptanceHarness.CreateServiceClientAsync` (AC-11, AC-13, AC-30, AC-IAM-51b/e, AC-WF-43, AC-S2S-42c/f/g, AC-TEN-48, AC-INT-37g) | service account | HR.Core or File.Storage directly |
| Acceptance: `Ac05PlatformEnterTenantTests` (a forged header with no session, expects 404) | platform admin | **the gateway** |
| Integration: `Fs030ServiceUploadHttpTests`, `Hcm027PayGradeLookupIntegrationTests` (in-process hosts; a human and an anonymous caller send it and expect 403/401) | service account, human, anonymous | the service host in process |
| `perf/k6/lib/cap001.js` (only when `TENANT_ID` is set; nothing sets it) | human | the gateway |

No acceptance test, script or E2E case sends the header as a human with a claim, a human without one, or anonymous through the
gateway. The persona `acc-negative-no-tenant` exists and no test uses it. The bus carries a header of the same name (MassTransit),
which this plan does not touch.

**How a service learns a platform admin's session tenant:** `UsePlatformTenantSession` runs only at the gateway; in a service,
`TenantIdMiddleware` returns none for a platform admin, and only `TenantContext.ResolveImpersonatedTenantId` finds the tenant, by
reading the header the gateway wrote. So in a service the platform admin's tenant reaches neither `ForwardTenantHandler` nor
MassTransit (both read `Items`/`TenantIdFlow`). Other readers of the resolved tenant: `GatewayAccessTokenTransform`,
`ServiceIdentityClient`, `HttpWorkflowApprovalClient`, `PoliciesController`.

**Gateway order:** caller proof (off at the gateway), routing, localisation, correlation, the metrics/log lambda, cookies,
authentication, rate limiter, `UsePlatformTenantSession`, `UseHrTenantId`, token refresh, authorization, user-name registry,
`UseGatewayAudit`, `UseGatewayPathAuthorization`, controllers, reverse proxy.

**A finding for the live inventory:** service tokens carry `api-*` audiences, and the gateway's JWT bearer accepts
`hr-gateway-client` only, so `HttpFileReferenceClient`'s calls through the gateway may reach `UseHrTenantId` as anonymous (and
then meet the path authorization's 401). The counter of P-5 on the first stack tells which.

**Tests today:** `TenantIdMiddlewareTests` has two cases (claim, none); no header, platform-admin or service-account case exists;
`GatewayTenantHeaderForwardingTests` has three. No `TenantResolution` setting exists.

**Users without a `tenant_id` attribute (P-13), demo realm `hrmanagement`, read from `keycloak_db`:** 24 human users, all
with `tenant_id`; the 15 service accounts have none (by design); no platform-admin user. (The admin API hides the attribute: the
realm's user profile does not declare it.) Auth.Directory's reconciliation (`IdentityLeaverReconciler`, `IdentityDriftQuery`)
counts logins without a Keycloak user; nothing reads a user's `tenant_id`. `IdentityProvisioningService` creates a Keycloak user
without `tenant_id` when the login's tenant is empty (no guard).

## 0.4 Where a link token is stored or logged

| Sink | Today |
|---|---|
| `gateway_audit_entries.Path` (`GatewayAuditMiddleware`) | the raw path (only the query is redacted); `Path` is part of the row's `EventHash` (`AuditHashChain`), so a scrub must re-seal the chain |
| `security_audit_events.Resource` and `security-*.jsonl` | the raw path on a 403 of a privileged path (`/files` is one) |
| the audit queue's overflow and dead-letter JSONL, the WORM export | whole entries (they follow the row) |
| "Gateway routed {Method} {Path}" log line, the audit's "GatewayAudit ..." line, the rate limiter's 429 line, the token-refresh line, the caller-proof and concurrency lines | the raw path |
| `GatewayRequestMetricsStore` | counts per module (no path); its recent errors (status 500+) keep the full path, shown on the operations page and `/ops/metrics-summary` |
| Framework lines (Serilog's minimum is Information everywhere: `Logging:LogLevel` is ignored under `UseHrManagementSerilog`) | "Request starting/finished ... /api/files/links/<token>" in the gateway and File.Storage; YARP's "Proxying to ..."; the `RequestPath` scope property on every event of the request, stored by Seq |
| OpenTelemetry spans (off on the demo, on in Production compose and k8s) | `url.path` and `url.full`; `PiiScrubActivityProcessor` scrubs by tag key only |
| The edge (`deploy/vps/Caddyfile`, `(edge_common)`, `format json`) | `request.uri`; the local chain mounts the same file |
| File.Storage's own `FileAccessAuditLogs` | no token (file id, action, user) |

**Counts:** the demo's `gateway_audit_entries` holds 80,157 rows, **0** with `/api/files/links/` (the demo serves files from
object storage). The table is under forced row security (`relrowsecurity` and `relforcerowsecurity` true; also
`security_audit_events`): the scrub lifts `FORCE` per statement, as the migrator. The local stack's count comes with the first stack.

**Routes with a secret-like segment:** only `GET api/files/links/{token}` (File.Storage) grants access. Others hold a code or a
hash that grants nothing by itself: `api/lookup/reference-data/{kind}/{code}` (HR.Core), `api/internal/dsar-subjects/candidates/by-hash/{hash}`
(HR.Core, service policy), `api/internal/pay-grades/{gradeCode}` (Payroll), `Home/ErrorStatus/{code:int}` (gateway).

## 0.5 The dated horizon (`scripts/qa/dated-obligations-check.ps1 -AsOfDate`)

| As of | Result |
|---|---|
| 2026-12-21 | pass (WARN: the coverage floor) |
| **2026-12-22** | **FAIL**: `QA-COVERAGE-TEMPORARY-FLOORS/Payroll.Application` (review 2026-12-29) |
| 2027-01-20 | FAIL (the floor); WARN on 123 items of 2027-01-28 and 10 of 2027-01-31 |
| **2027-01-21** | **FAIL** + 122 items of 2027-01-28: 10 acceptance classes left out of CI, 4 SQL-write allowances, 103 CodeQL baseline entries, 5 governance exceptions |
| 2027-01-23 | the same |
| **2027-01-24** | **FAIL** + 10 items of 2027-01-31: 7 STR-002 exceptions, the legislative watch, the `ObjectStorage` test category, `DemoPayrollPreparation` |
| 2027-07-01 | also `EX-MIG001-UNSUPPORTED-ACCESS` (2027-06-30) and one `SUP004-VENDOR-EOL` item (2027-06-30) |

The prompt named MIG-001 only for 2027-06-30; the registry also holds a vendor end-of-life item that day. Both go to the owner's
horizon file. What else stops on each date (start-up checks, Payroll's gate, the CodeQL gate, the demo) is in
`docs/qa/DATED-OBLIGATIONS-HORIZON-2027.md` and `docs/str-legal/STR002-EXPIRY-2027-01-31.md` (P1).

**The coverage floor:** `Payroll.Application` = **90.6%** (2131/2353) in the coverage gate of `main`'s last full run
(47877645784, CI job 146883061661) and in PR #70's run (47919454105). The floor goes back to 75 from measurement.

## 0.6 The two red validators

**`scripts/pol049-validate.ps1`: FAIL (28), one cause.** PLAN-67 added `NameAr` to the catalog: between `Domain` and `Status`
in each governed descriptor (the governed pattern finds 0 of 5) and as the second argument of `OutOfScope(...)` (the out-of-scope
pattern finds 0 of 15). From that: "governs 0 / out of scope 0" (2), "no descriptor" for each of the 20 domains (20), "status
differs from D-POL-1" for the 5 governed (5), and "the enforce client is registered by [AdminLogistics, HRContracts, IDCard], and
the governed owners are []" (1). No real disagreement among them.

**Gitleaks on the committed evidence without PLAN-65's three entries** (the pinned image, the evidence in a scratch git repository):
17 findings of `generic-api-key`, all lab identifiers under five field names: `KeyPosition` (GUID; AC-IAM-52 db-checks),
`KeyPositionId=` (GUID inside a string element; AC-IAM-52 http records), `keycloakUserId` (GUID; AC-SEP-62/63), `key` and
`leaveKey` (`ACC-T48-...` codes; AC-TEN-48). With today's configuration: 0.

## Manual and nightly runs on `main`

- A `workflow_dispatch` run without inputs runs everything: the dedupe skips pushes only, the reuse never serves a manual or
  nightly run, every stage job runs, and the `meta` stage runs on every manual run. Run 47877645784 is one: event
  `workflow_dispatch` on `add3eba1`, green on attempt 2 (attempt 1 lost `prodlike-settlement` at its 25-minute limit after a
  15.7-minute image download).
- The last five nightly runs: 47807852623 (12-07) **red**, 47636563212 (12-06) **red**, 47509234978 (12-05) green,
  47255624971 (12-04) **red**, 47000666602 (12-03) green. Causes:
  - 12-04 and 12-06: AC-WF-46j's flake (idcard-web's breaker), fixed by FIX-WF46J's PR #68, which this plan does not touch;
  - 12-07: `Int037PublishOutputTests` hung (`dotnet publish` inside the test; the 5-minute blame timeout killed the host), which
    also failed `meta`'s AC-QA-34/35 (they read the CI job's results); and AC-SEP-61c's clean-up found its boundary record still
    `Draft` two seconds after its submission. Both are fixed in P4.

## The stage jobs (`artifacts/plan68/baseline/stage-durations.txt`, runs since 2026-11-29)

| Job | runs | "Run the stage" max (min) | job max | download max | limit today |
|---|---|---|---|---|---|
| lab-main | 30 | 25.2 | 32.3 | 12.6 | 35 |
| lab-rest | 30 | 16.5 | 25.3 | 7.8 | 30 |
| prodlike | 29 | 48.7 | 51.9 | 12.8 | 65 |
| prodlike-identity | 24 | 25.6 | 33.0 | 10.5 | 40 |
| prodlike-cycle | 29 | 17.8 | 26.4 | 7.0 | 27 |
| **prodlike-settlement** | 14 | **13.0** | 25.3 | **15.7** | **25** |
| prodlike-v1 | 5 | 19.9 | 29.1 | 8.5 | 30 |
| prodlike-final | 30 | 50.9 | 53.0 | 11.5 | 60 |
| prodlike-policy | 29 | 11.5 | 21.0 | 9.2 | 25 |
| leastpriv | 30 | 7.9 | 16.8 | 10.1 | 20 |
| meta | 28 | 46.1 | 50.9 | 8.7 | 60 |

The image download (one shared artifact) took 1.4 to 15.7 minutes across 278 job runs; its longest shows up in any job.

## The server checks

On the demo before this plan: 99 of 105 passed (PLAN-65). Read in their code:
- `Server_realm_has_every_matrix_client_and_the_sync_is_idempotent`: runs `kcadm` with `docker exec -i` inside the Keycloak
  container (1 GiB, about 950 MiB used); its first step reads only the reconcile's last line (`tail -1`), which flickers.
- `AC_OPS_38_vps_leave_approval_and_id_card_creation_work_on_the_demo_server`: looks for an Annual balance of the leave's year;
  the leave starts on the first Sunday at least 21 days ahead (2027-01-03 from today), and the demo holds 2026 balances only.
- `AC_POL_47_vps_the_migration...`: reads `artifacts/plan47/vps/fingerprint-before.json`, lost with the Windows machine.
- `AC_POL_49_vps_the_migration...`: asserts no policy draft exists anywhere; drafts left by PLAN-59's checks fail it.
- `AC_IAM_53_vps_the_salary_and_reference_change_screens...` and `AC_UX_67_vps_every_key_page...`: Chromium from this machine.

### Which checks write, and what (114 `[SkippableFact]` in 29 files, read in their code)

Kinds: **R** reads only; **A** audit only (sign-ins, GETs, refused or dry-run POSTs leave gateway audit rows and sessions);
**W** writes demo data; **S** changes the stack.

| Check (file:line) | Kind | Writes (database: tables), scope, clean-up |
|---|---|---|
| AcIam50 :96 approver reaches movements | W | hr_movements: TransferRequests/Approvals +1, reason "PLAN-50 server check"; cancelled in `finally` |
| AcIam50 :144 delegate approves a transfer | W | hr_core: ApprovalDelegations +1 (marker), TransferRequests/Approvals; revoked and cancelled |
| AcIam50 :251 step two of a requisition | W | hr_core: RecruitmentRequisitions +1 (marker), instance, signatures, number, ledger; delegation revoked, requisition stays Approved by design |
| AcIam53 :169 salary change | W | payroll: PayProfileChangeRequests +1 (SourceReference "PLAN-53 server check"), outbox; cancelled |
| AcIam53 :300 grade change | W | payroll: PayrollReferenceChangeRequests +1; rejected |
| AcInt37 :110 realm and sync | S | `docker start -a keycloak-reconcile` (writes keycloak_db only on drift); `kcadm` inside the Keycloak container |
| AcLva57 :253 small unit closes a past month | W | hr_core: DailyAttendanceRecords, AttendancePeriods/Closures/Summaries for `HR-ATT` x `2026-08`; payroll receipts; no undo by design (re-run is a no-op) |
| AcLva57 :372 two corrections | W | AttendanceCorrections +2, payroll AbsenceDeductions +2 (net 0); rest rejected |
| AcLva57 :569 attendance screens | W | AttendanceCorrections +1; rejected |
| AcOps36 :754 36g | W | File.Storage: one uploaded file `ops36g.pdf` and its row; no clean-up |
| AcOps36 :337, :716, :901, :948 (36a, 36f, 36j, 36k) | S | a refused deploy, one-off containers that refuse to start, the gateway recreated, a one-off gateway removed |
| AcOps38 :70 leave approval and ID card | W | hr_contracts: LeaveRequests +1 (marker), approved then cancelled, ServiceTransactions +1; idcard: CardRequests +1 **by a raw SQL INSERT**, IssuedCards +1 through the page; card request and card never cleaned up |
| AcOps39 :75 protected national id | S | `docker compose up -d --force-recreate` of the whole stack |
| AcPay54 :185 three people take a version to attested | W | payroll: PayrollConfigurations +1 code `LAW_50_2004_CHK54` and its child rows; kept by design |
| AcPay54 :317 manual allowance | W | AllowanceRecords +1 (amount 54054.54); rejected |
| AcPay55 :295, :419, :583 bank accounts | W | EmployeeBankAccounts with the `CHK55` BBAN marker; :295 retires and restores a DPAY account; closed |
| AcPay56 :267, :552 runs | W | payroll: PayrollRuns +1 in the first free month from 2028-09 (and jobs, approvals, revisions, lines, holds); cancelled |
| AcPay58 :165 arrears adjustment | W | PayrollDualControlRequests +1 for the oldest arrears entry; rejected |
| AcPol47 :103 four-eyes publication and rollback | W | hr_core: PolicyTemplateVersions +2 Published (Contracts.Leave), rules, publications, edits; rules end as they began |
| AcPol49 :334 a leave and an establishment change | W | hr_contracts LeaveRequests +1 (marker), hr_core EstablishmentChangeRequests +1, instance, ledger rows; cancelled |
| AcSep60 :205 resignation reaches Approved | W | hr_contracts SeparationRecords +1, checklist; hr_core instance; cancelled |
| AcSep61 :246 draft | W | SeparationRecords +1 Draft; cancelled |
| AcSep62 :159 reconcile | A or W | a real `leaver-reconcile`; writes only for a leaver found enabled (asserts none) |
| AcUx67 :82 every key page | W | ApprovalRequests/Steps +1 **by committed SQL** (`Ux67Sql`), a policy Draft (IDCard.Lifecycle, else Core.Recruitment); deleted by SQL and discarded (Archived) in `finally` |
| AcUx67 :257 destructive form | W | RecruitmentRequisitions +1 draft (deleted through the page), ApprovalRequests/Steps by SQL (deleted by SQL) |
| AcUx67 :364 close the public postings | W (conditional) | closes published postings marked "server check" |
| AcWf43 :56, AcWf44 :103 | W | RecruitmentRequisitions +1 each (marker), approved; no clean-up |
| AcWf45 :141 journey | W | admin_db Assets +3, AssetAssignments +2, AssetLossReports +1 ("PLAN-45 server check"); hr_core instances; no clean-up by design |
| AcWf46 :72 card | W | idcard CardRequests +2 for a new random employee id, IssuedCards +1; no clean-up |
| AcWf46 :135 discipline | W | compliance DisciplinaryActions +1, payroll PayrollAdjustments +1 through the consumer; no clean-up |

Every other check is R or A. Write-capable helpers: `Sh`, `Sql` (OPS-38's INSERT goes through it), `Ux67Sql`, `Run`/`Ssh`/`SshScript`
(AcInt37), `Kcadm`, `PostFormAsync`, `Wf45PostRenderedAsync`, and the per-plan `*PostAsync`/`*CloseAsync`/`*RestoreAsync`/`*CreateRunAsync`
helpers, plus raw `PostAsync`/`PostAsJsonAsync`/`SendAsync(POST)` and Playwright clicks. Sign-ins, refused POSTs, dry runs and the
rolled-back `UPDATE` of AC-POL-47 are not data writes.

**No months registry exists for the demo:** `testdata/acceptance/payroll-months.json` covers acceptance stacks only. The server checks'
scopes are hard-coded: PAY-56 from 2028-09, LVA-57 `2026-08` x `HR-ATT`, PAY-54 `CHK54`, PAY-55 `CHK55`.

**The stored picture values** the checks read from the environment: `PAY054_VPS_*` (3), `PAY055_VPS_*` (2), `PAY056_VPS_*` (2),
`PAY058_VPS_*` (5), `PAY059_VPS_*` (5 + tag), `LVA057_VPS_*` (4), `SEP060_VPS_*` (tag + 11), `SEP061_VPS_*` (tag + 2), `SEP062_VPS_*`
(tag + 1), `SEP063_VPS_*` (tag + 1), `SEP064_VPS_*` (tag + 3, with defaults); filled by hand from `artifacts/plan5x|6x/vps/picture.sh`.

**The six failures, by cause:**
- the realm check: `kcadm` inside the Keycloak container, and `tail -1` on the reconcile's output;
- AC-OPS-38: no Annual 2027 balance. No job opens a year's balances; the product's paths are `LeaveBalances/Create` and
  `LeaveBalances/InitializeYear` (`HrContracts.Write`: hr-admin or hr-contracts), with no edit or delete afterwards. The notice
  period (Annual: 7 days on the demo) is checked at approval, so the check's "+21 days" is a margin only;
- AC-POL-47: the lost file. The server holds what a file-free proof needs: `PolicySeedApplications.AppliedAt` of the baseline change
  set (when PLAN-47 first ran there), the versions published before it with their rules' `CreatedAt`/`UpdatedAt`, and the two
  immutability triggers;
- AC-POL-49: drafts left by AC-UX-67's runs killed by the hang timeout (its `finally` never ran);
- AC-IAM-53 screens and AC-UX-67: Chromium from this machine; several waits have no limit (`EvaluateAsync`, `DisposeAsync`,
  page and context creation), and the per-page retry budget can exceed the 20-minute hang timeout.
