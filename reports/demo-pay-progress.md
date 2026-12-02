Started (UTC): 2026-12-02T21:51:01Z

# DEMO-PAY — progress

Prompt: `docs/acceptance-plans/execution/DEMO-PAY-AGENT-PROMPT.md`. Branch `ops/demo-payroll-cycle` from `origin/main`
(`fcfebe20`, FIX-CAREERS-REF's merge), in the main folder `/home/omar/HRManagement`.

## D0 — Preconditions, the picture, the inventory

- No other session running (`list_sessions`: every session `isRunning: false`; PLAN-60's PR #61 and FIX-CAREERS-REF's PR #62 merged).
- `git fetch origin`: `origin/main` = `fcfebe20`. Tree clean (`global.json` tracked and unchanged, no `tmp-vendors.html`). The
  merge-note branches `docs/plan-60-merge-note` (`4c96ae42`) and `docs/fix-careers-ref-merge-note` left untouched (D-1).
- `ssh -o BatchMode=yes hrm-vps whoami` → `hrm`; host key ED25519 `SHA256:qWIfQls882KM/nQ99yV/WFU2Wk08t6DIb8o+pUMGsto` (matches).
- `gh auth status`: `omardefdev` active, scopes `repo`, `workflow`.
- Keep-awake: `systemd-inhibit --what=idle:sleep --who=demo-pay … sleep 172800`, PID 384100 (stop: `kill 384100`).
- Local disk 25 GB free; 15 GB RAM; 8 CPUs; machine up 2 days.

- **The demo's picture** (read-only, 21:54–22:00Z; psql reads only, no name/number/amount; raw output under `artifacts/demo-pay/picture-*.txt`):
  - tag `b48068776b84` (FIX-CAREERS-REF's deploy), 21 containers up and healthy, server disk 28 G free (145 G);
  - realm `hrmanagement`: 20 users, as the manifest's `demoUsers`; the roles `payroll`, `payroll-processor`, `payroll-approver`,
    `payroll-poster`, `auditor`, `hr-core` all exist; nobody holds `payroll-poster` or `auditor`;
  - HR.Core: one agency (`PLATFORM`, `00000000-…0001`), 500 employees (425 status 0, 75 in statuses 2–5); 500 current employment
    records, **all without a regime**; 500 open `UnclassifiedRegime` exceptions, one per employee, each with its record — so every
    unclassified record has a product path (`ServiceRegimeExceptions/Resolve`); no regime transition yet; one root unit;
  - attendance: one period, 2026-08, `PartiallyClosed` (17 employees, a unit close of AC-LVA-57); daily records: 2026-08 (17 employees),
    **2026-09 and 2026-10 seeded for all 425** (21 dates each; Sept 1 has no record for anybody), none after;
  - Payroll: 425 active pay profiles (all with a unit); runs 2026-01..04 `Posted`, 2026-05 `Approved`, 2026-06 `Calculated` (425 lines
    each, revision 1), and 17 cancelled runs of 2028-09 (AC-PAY-56's; three with 425 lines); **no run of 2026-07, 2026-09, 2026-10, 2026-11**;
  - bank accounts: 16 `Rejected` and 7 `Retired` (the PAY-55 checks'), none active or waiting; holds: 1,275 `REGIME-BLOCKER` `Active`, all on
    the cancelled 2028-09 runs; fraud alerts: none; PAY029 holds: none; 6 batches (`Disbursement`, 1 `Pending`, 5 `Processed`) with no
    order, no bank file; 4 open audit records; dual-control: 5 `ArrearsAdjust` (2 rejected, 3 expired); 95 free `Approved` `System`
    adjustments and 12 free absence deductions of 2026-08 (a regular run takes both); 17 receipts of 2026-08; proof of life: 6 `Expired`,
    5 `Valid` past their date, 1 `Exception` past it (processing may hold these employees `ProofOfLife`);
  - frameworks: `LAW_50_2004` v1 `Published`, active, from 2000-01-01 (in force for any 2026 month).
- **Backup** 22:00:44–22:01:06Z: `/opt/hrm/backups/pre-demo-pay-20261202T220053Z` (700/600): `pg_dumpall.sql` 71,457,226 bytes,
  17 `CREATE DATABASE`, the dump's completion line, `env.backup`, `SHA256SUMS` verified (`sha256sum -c` OK). Undo of everything this task
  does on the demo: restore this dump (`docs/OPS_VPS_SINGLE_HOST.md`, restore section) — the four realm users live in `keycloak_db`, so the
  same restore removes them.

- **The inventory** (a read-only subagent read every `Ac*VpsChecks.cs`, `AcOps36VpsBootTests.cs`, `AcOps38VpsDemoDefectChecks.cs` and
  `AcInt37VpsServerTests.cs` in full, 21:57–22:11Z, 14 min; `artifacts/demo-pay/inventory-checks.md`, not committed). Checks whose premise was
  «no money moves on the demo», and what breaks them:
  - AC-PAY-55 migration: no account in force or waiting, none outside the checks' (`CHK55`), no line or snapshot pinning an account;
  - AC-PAY-55 account, second account and screens: each picks «an active profile with no account in force or waiting» (none left:
    Blocked) and ends asserting no account in force or waiting on the whole demo;
  - AC-PAY-55 readiness: «the newest run with lines lists every line without an account» (holds until a later AC-PAY-56 calculation pins
    accounts on its 2028-09 run, then fails at random);
  - AC-PAY-56 migration: every run before 2028-09 is the seed's (revision 1, no poster, not cancelled) — M1 is revision 2, posted;
  - AC-LVA-57 migration: outside August every record is manual or leave-made — the bulk entry writes source 1;
  - AC-LVA-57 gate: the newest live demo run has everyone missing — M1's run has nobody missing;
  - the whole-table pictures (`PAY058_VPS_*`, `PAY059`'s, `SEP060`'s, `LVA057_VPS_*`, `PAY056_VPS_*`) move, as they move on every
    AC-PAY-56 run: they are «as before this deploy» pictures, re-taken just before each deploy (PLAN-60's rule), and need no change;
  - no check counts or lists the realm's users; the reconcile never touches users.
  Checks that now read M1 and still pass by the code: AC-PAY-54's last posted month, AC-PAY-58's newest batch, AC-PAY-59's run and batch
  reads, AC-IAM-52's newest record. AC-MSG-40's metrics fail only if a preparation message faults.
- **The months the checks reserve:** 2026-08 and the unit HR-ATT (AC-LVA-57, no live run there); 2028-09..2032-08 (AC-PAY-56, any run
  there is the checks' and is cancelled); the next month, 2027-01 today (AC-IAM-53's dated change); the last posted month (AC-PAY-54 reads
  it); AC-LVA-57's screens need one open non-leave record outside August.
- **M1 = 2026-10, M2 = 2026-11.** Two consecutive ended months with no live regular run, none reserved. 2026-09/2026-10 was the other
  pair (both seeded), but closing both would leave no open record outside August and block AC-LVA-57's screens check; 2026-09 stays open
  for it. October is seeded for all 425 (21 working days, about 5 % absences), November has no record (the bulk entry fills it).
- **The product path of each act** (D-3), all through the gateway as the person who owns it:
  - users: `scripts/vps/add-demo-user.sh` in the Keycloak container (as PLAN-45);
  - regimes: `POST /ui/hr-core/ServiceRegimeExceptions/Resolve` (the screen's form: `id`, `resolvedRegimeId=law50`,
    `transitionDecisionRef`, `effectiveFrom`, `resolution`) by `e2e-delegate-hr`; it applies the transition, which sets the record's regime;
  - accounts: `POST /api/payroll/employees/{id}/bank-accounts` (processor), `…/{acc}/verify` (approver), `…/{acc}/retire` (approver);
  - attendance: the screens `DailyAttendanceRecords/Create` (one day) and `/BulkEntry` (the root unit), then
    `POST /api/hr-core/api/attendance/periods/{yyyy-MM}/close` with no unit, by `e2e-delegate-hr`;
  - the cycle: PLAN-59's calls (`PayrollCycleDriver`), the auditors through `/api/payroll/runs/{id}/audit-records` and
    `/api/payroll/audit-records/{id}/close` (the only payroll API paths an `auditor` reaches, `GatewayPayrollReviewPaths`); a hold other
    than `NO-ACCOUNT` is released by `POST /api/payroll/payment-holds/{id}/release` (approver) and `dual-control/{id}/decide` (another
    approver).
- **Found on the way** (to the script): M1's calculation takes the 95 free approved `System` adjustments the AC-OPS-38 checks left; proof of
  life has 12 records past their date, so processing can hold those employees `ProofOfLife`; the demo's gateway allows 600 requests a minute
  to a signed-in user.
- Finished D0 (UTC): 2026-12-02T22:14:23Z

## D1 — The users, the tool, the adapted checks, the script

- **The users** (D-2): four entries in `demoUsers` of `docker/keycloak/realm-manifest.json` (20 → 24): `e2e-payroll-approver-2`
  (`payroll-approver`, `payroll`), `e2e-payroll-poster` (`payroll-poster`, `payroll`), `e2e-auditor` and `e2e-auditor-2` (`auditor`), each
  with `offline_access` and the agency's `tenant_id`. No test counts or lists them (the inventory; `Ops039RenderRealmTests` renders them).
- **The tool** (D-6), `src/Tests/HRManagement.AcceptanceTests/DemoTools/`: `DemoPayrollPreparation` (the steps `A_users`, `B_regimes`,
  `C_accounts`, `D_attendance_m1`, `E_attendance_m2`, `F_rehearsal_m1`, `G_hold_x_for_the_live_demo`, `PrepareNextMonth`, `Z_status`),
  `DemoSession` (a cookie session per person: pages with the token each renders, form posts that do not follow the answer, API clients with
  their antiforgery header) and `DemoPayData` (the `DPAY` account marker, the test IBAN of `AcceptancePayrollAccounts.UniqueIban`, the demo's
  references). Each step skips unless `DEMO_PAY_PREP=run` and `VPS_SSH_HOST=hrm-vps`; listed in `ci-scope.json` `excluded[]` (owner
  `DEMO-PAY`). `AppDomain`, `Sh`, `DemoPassword`, `NewClient`, `SignInAsync` (`AcOps36VpsBootTests.cs`) and `Sql`
  (`AcOps38VpsDemoDefectChecks.cs`) went from `private` to `internal`, nothing else changed in them.
- **Two choices the prompt left open:**
  - X keeps an account waiting, but M1's rehearsal verifies it (step 12). So after the rehearsal `G_hold_x_for_the_live_demo` has the
    approver retire X's account in force and the processor register a new number (a `DPAYX<yyMMdd>` test IBAN), left waiting: M2's live
    demo shows the hold and its release again. `PrepareNextMonth` does the same.
  - Y: October is seeded with every working day for everybody, so no absence can be entered there; Y is the lowest id after X with exactly
    two seeded absent days in M1. In M2 (no record) and later months the tool enters Y's two absent days one day at a time (the Create
    screen) before the bulk entry.
  - Holds other than X's at processing (proof of life past its date) are released in the rehearsal by two people (approver asks, second
    approver decides), so that M1's two files carry every order.
- **The adapted checks** (D-7), each keeping its meaning: AC-PAY-55 migration, account, second account, screens and readiness; AC-PAY-56
  migration; AC-LVA-57 migration and gate (details in the PR's description, `reports/demo-pay-pr.md`). The account check, whose verification
  retires the account in force, acts on an employee whose account in force is the preparation's and gives it back (same number, verified with
  the demo's reference). Their new SQL dry-run read-only on today's demo: the PAY-55 pick finds employees, the readiness pick reads a 2028-09
  run with no pinned line, the PAY-56 seeded runs are the six of 2026-01..06, the LVA-57 gate picks 2026-06.
- **The script's draft** `docs/runbooks/demo-payroll-cycle.md` (Arabic; the figures come in D4) and the OPS section (`docs/OPS_VPS_SINGLE_HOST.md`).
  Deviation: the OPS section was first appended through a bash heredoc, reverted at once and written again with the Edit tool; one line of the
  script was corrected through a Python string (its bytes checked). Arabic is written with Write/Edit from here on.
- **Tests** (22:32–22:49Z): `dotnet build HRManagement.slnx -c Release -warnaserror` 0 warnings 0 errors (7 min 59 s); unit suite 7,493 passed
  (8 min 25 s); architecture tests 444 passed; the acceptance project builds with `-warnaserror` (Debug); `AcceptanceCiScopeTests` 18 passed
  and every `DemoPayrollPreparation` step skips without the opt-in; `dotnet format --verify-no-changes` on the changed C# files clean;
  non-prod data policy OK; dated obligations PASS (one existing warning). `testdata/*/out` restored after the unit suite.
- Finished D1 (UTC): 2026-12-02T22:50:46Z

## D2 — The PR

- **Gitleaks** (`plan035-prepush.ps1 -Only gitleaks`, 22:52Z): one `generic-api-key` finding on the tool's constant
  for the attendance close's antiforgery path (an identifier ending in «Token» with a long string value). Nothing pushed yet: the three
  constants were renamed `*Antiforgery`, the acceptance project rebuilt, the D1 commit amended; gitleaks then PRE-PUSH OK.
- **The independent review** (a fresh subagent, read-only, against the prompt; 22:51–23:05Z, 13.5 min): no SQL write, no number or
  password that can leak, no person in two roles, paths and JSON names traced to the controllers, thread-safe loops. Three should-fix and
  six nits; acted on:
  - *the opt-in was shell-wide* (an exported `DEMO_PAY_PREP` would let an unfiltered run take every step in xUnit's order): each step now
    also needs `DEMO_PAY_STEP` naming it, and the domains and address set; the script gives the variables to the one command; and the
    rehearsal checks the earlier steps' work (regimes, accounts, X waiting, M1 closed with its receipts) before it creates a run;
  - *step 12 released every hold but X's in M1's held list*, which can hold a run-less agency-wide hold (D-4: those stay): it now releases
    only the holds of this run of kind `ProofOfLife` or `Fraud`, and records the others as left as they are;
  - *AC-PAY-56 only counted the runs a person made* in the demo's months: it now asserts they are regular runs of `e2e-payroll-processor`
    (its Keycloak id), none cancelled with the checks' own reason;
  - nits: `Sh` back to `private` (the tool does not call it; five helpers are internal); AC-PAY-55's migration check keeps «no account of
    the checks left in force or waiting»; AC-LVA-57's exemption narrowed to bulk entries (source 1) written after PLAN-57's deploy ended
    (2026-11-26 04:53:01Z); AC-PAY-55's restore waits on 429; the regime step reads the screen's message (a refusal redirects too).
  Not changed: the attendance calendar's holidays (none configured on the demo; the tool says so).
  Rebuilt with `-warnaserror`, format clean; gitleaks again before the push.

Next step: D2 — push `ops/demo-payroll-cycle`, open the PR.
