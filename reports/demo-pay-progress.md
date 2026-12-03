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

- Gitleaks again (23:12Z): one finding on the progress file, which quoted the old constant; reworded, commit amended (nothing pushed);
  PRE-PUSH OK. Pushed `ops/demo-payroll-cycle` (4 commits), PR https://github.com/omardefdev/HRManagement/pull/63 opened 23:14:50Z.

## D3 — The demo server, beside the PR's checks

- **D3.1 the users** (`A_users`): first run 23:15:06–23:17:35Z added `e2e-payroll-approver-2`, `e2e-payroll-poster` and `e2e-auditor`,
  then the script for `e2e-auditor-2` ended 137: **the Keycloak container restarted** (started again 23:17:34Z, `started in 18.255s` at
  23:17:56Z, healthy; its log before the restart is gone). Cause: `add-demo-user.sh` runs `kcadm` (a JVM, several per user) inside the
  Keycloak container, whose limit is 1 GiB with about 850 MiB in use (its cgroup had already hit the limit 31 times after the restart).
  Effect: sign-ins (Keycloak) unavailable about 25 s; the applications stayed up. Fix: the same repository script runs in a one-off
  container of Keycloak's image that shares its network (`--network container:hrm-keycloak`, so `localhost:8080` is Keycloak) with its own
  memory, the three secrets passed by name from Keycloak's environment (never printed, never on a command line). `e2e-auditor-2` added that
  way (23:20:46–23:21:25Z), and the tool's `A_users` changed to it. Second run 23:22:49–23:25:51Z (176 s): **pass**; the four «exists», each
  role given again (idempotent); Keycloak's restart count unchanged (2).
  - Screens: `e2e-payroll-approver-2` reaches «تشغيلات الرواتب» and «طلبات بانتظار قرارك» (`DualControl/Inbox`); `e2e-payroll-poster`
    reaches the runs and «دفعات الصرف»; `e2e-auditor` and `e2e-auditor-2` reach «مراجعة الرواتب» and are refused the runs page (403).
  - The realm now holds 24 users.
  - Undo: delete each of the four in Keycloak's console (§7) or `kcadm.sh delete users/<id> -r hrmanagement`; or the backup's restore.

- **D3.2 the regimes** (`B_regimes`, 23:26:19–23:30:42Z; the posts took 259 s): 500 open «unclassified» exceptions before, none of
  another type; the screen's answer to the first: «تم حل استثناء نظام الخدمة وتطبيق الانتقال.»; 0 refused, 0 left open; 500 resolved
  `law50` with the `DEMO-PAY:` text, regime transitions 0 → 500, current records without a regime 500 → 0 (the picture's 500 employees).
  Undo: the backup's restore (a transition is history; HR.Core has no «unclassify»).

- **D3.2 the accounts** (`C_accounts`, 23:30:52–23:36:30Z; 334 s): 425 payable employees; X = `002261f6-…` (the lowest id). 424 registered
  by `e2e-payroll-processor` and verified by `e2e-payroll-approver` with the demo's reference, 0 refused; X's first account registered and
  left waiting. Accounts now: 424 `Active` and 1 `PendingVerification` of the preparation (`DPAY`), the checks' 16 `Rejected` and 7
  `Retired` as before; payable employees without an account in force: 1 (X). Undo: the backup's restore (or each retired by the approver).

- **D3.2 M1's attendance** (`D_attendance_m1`, 2026-10, 23:36:45–23:40:29Z; 221 s): Y = `01b28b6e-…` (the lowest id after X with exactly
  two seeded absent days in October; nothing to enter). The bulk entry from the root unit: «477 موظف، كُتب 1052 يوم عمل، … و8925 يوم لأن له
  سجلاً» (the 52 employees in service without a pay profile had no October record). The close for the whole agency by `e2e-delegate-hr`:
  200, `Closed`, 477 closed, 0 remaining; Y's summary 2 absent days; payroll's receipts 477 after 17 s, Y's 2. No run in October.
  Undo: the backup's restore (a closed period is not reopened; a change after it is a correction).

- **D3.2 M2's attendance** (`E_attendance_m2`, 2026-11, 23:40:39–23:44:28Z; 211 s): Y's two absent days entered one day at a time on the
  «تسجيل الحضور» screen (2026-11-01 and 2026-11-02); the bulk entry: «475 موظف، كُتب 10448 يوم عمل، … و2 يوم لأن له سجلاً»; the close: 200,
  `Closed`, 475 closed, 0 remaining; Y's summary 2 absent days; 475 receipts after 10 s, Y's 2. **No run of November** (0 live).
- The counts after D3.2 against the picture: regimes 500 → 0 unclassified; accounts 0 → 424 in force + 1 waiting; periods: 2026-08
  `PartiallyClosed` (17, the checks'), 2026-10 `Closed` (477), 2026-11 `Closed` (475); receipts 17 → 969; runs unchanged (23).

- **D3.3 the rehearsal of M1** (`F_rehearsal_m1`, 2026-10), three attempts, each acting through the product, none cancelling anything:
  - *1st* (23:44:37–23:49:10Z): sign-ins, steps 1–4 read, the run created (`b5903bdb-…`) by the processor, calculated (job 23:48:54–23:49:02Z,
    8 s for 425 employees) and validated (23:49:04Z); then the tool's own check of Y's deduction failed: it allowed 2 days by 30 or by the
    attendance week's 21 working days, but payroll's calendar has 20 in October 2026 (an official holiday): 297,000 × 2 / 20 = 29,700 — the
    engine is right, PLAN-59's driver allowed 21−1 and 21−2; the tolerance was restored. The run left `Calculated`, results frozen.
  - *2nd* (23:54:55–00:00:39Z): the tool reused the calculated run, but a second calculation is refused once results are frozen
    («لا يمكن إعادة الحساب بعد تجميد النتائج»), the product's rule; the tool now keeps a frozen calculation and goes on from its reads. Then
    steps 5 (reads: nobody missing; Y's «خصم غياب — فترة الحضور 2026-10» two days; provenance `LAW_50_2004` v1; bank readiness: X alone
    without an account, 424 lines with one), 6 (submitted; rejected by the approver with a note → `Draft`, revision 2), 7 (+25,000 for Y
    entered by the processor and approved by the approver on the adjustments screens; calculated, validated, submitted; net = gross −
    deductions + adjustments), 8 (approved by `e2e-payroll-approver` → «1 of 2», then by `e2e-payroll-approver-2` → `Approved`). Step 9's
    review through the API (`POST /api/payroll/runs/{id}/audit-records` as `e2e-auditor`, with the token of
    `/api/payroll/audit-records/antiforgery`) answered 400 (an empty ProblemDetails, the antiforgery refusal of an `[ApiController]`): the
    review API does not take a demo cookie session through the gateway's `/api/payroll` route (to look at in a plan; the acceptance stacks
    use bearer clients). The review screens are the presenter's path anyway: the tool now opens and closes the record there.
  - *3rd* (00:03:31–00:09:11Z, 5 min 25 s of which 100 s are six sign-ins): resumed at step 9 on the approved run. 9: `e2e-auditor` opened a
    record on «مراجعة الرواتب» («تم فتح سجل المراجعة؛ يغلقه مدقق آخر»), `e2e-auditor-2` closed it («تم إغلاق سجل المراجعة.»). 10: posted by
    `e2e-payroll-poster` → `Posted`, one `Pending` batch, 425 orders: 424 `Draft`, X `Held` `NO-ACCOUNT`. 11: processed → one `Initial` file,
    424 orders, control total 138,394,185.00 (= the sum of its orders), X not in it; no other hold (no proof-of-life or fraud hold came up).
    12: X's account verified by the approver → his order pinned, `NO-ACCOUNT` lifted. 13: `submit-held` → a `HeldRelease` file, 1 order,
    214,205.00. 14: 425 payslips read, each net equal to its order (0 mismatches); the orders add up to the run's net. 15: `ack`
    (`DEMO-ACK-2026-10`) and the settlement request (`DEMO-STMT-2026-10`, 138,608,390.00) by the poster; the poster's own decision 403; the
    approver's decision → batch `Settled`, 425 orders `Settled`.
  - **The figures:** 425 lines; net 138,583,390.00 after the first calculation, 138,608,390.00 after Y's adjustment (two approvals, above
    the 50,000,000 threshold); X = `002261f6-…`; files Initial 424 · 138,394,185.00 and HeldRelease 1 · 214,205.00; settled 138,608,390.00.
  - Undo: none by the product (a posted, settled run is history; a reversal would be a new act); the backup's restore.

- **D3.3 X held again for the live demo** (`G_hold_x_for_the_live_demo`, 00:09:46–00:11:36Z): X's account in force (verified at step 12)
  retired by the approver with the demo's reason, a new test number (`DPAYX…`) registered by the processor and left waiting. M2: period
  `Closed` (475), 475 receipts, **no run**.
- **D3.4 the end state** (the picture again, 00:12Z, `artifacts/demo-pay/picture-*-after.txt`, diffed with D0's): what moved is the
  preparation's and the rehearsal's only —
  - Payroll: M1's run (`Regular`, `Posted`, revision 2, 425 lines); accounts 424 `Active` + 1 `PendingVerification` (X) + `Retired` 7 → 8
    (X's first); one `Disbursement` batch `Settled` with 425 orders `Settled` and 2 bank files; one closed review record; one approved
    `BatchSettle` request; approvals +1 rejection +2 approvals; run jobs +2; adjustments: the 95 free `System` ones and Y's +25,000 now
    M1's (free 95 → 0, with a run 20 → 116); absence rows applied by M1 279, free 12 → 13 (Y's November row, which M2's run will take);
    receipts +477 (October) +475 (November).
  - HR.Core: 500 records `law50`, 500 exceptions resolved, 500 transitions; periods 2026-10 (477) and 2026-11 (475) `Closed`; daily records
    +1,052 (October, bulk, 52 employees) and +10,450 (November: 10,448 bulk and Y's 2).
  - Unchanged: employees (500 by status as before), the 23 earlier runs and their 6 batches, the 1,275 `REGIME-BLOCKER` holds of the
    cancelled 2028-09 runs, fraud alerts (none), the 4 open review records, the 5 `ArrearsAdjust` requests, 2026-08's period, records and
    17 receipts, the 12 free absence rows of August, the 13 framework versions.

- **Pushed** `fc771264` (00:26Z): the tool's server-side fixes (users from a sibling container, payroll's calendar for a day's pay, a frozen or
  approved run resumed, the review on its screens), the script header's note on `add-demo-user.sh`, the OPS rows. CI on it: every check
  green by 01:40Z.
- **D3.5 the older server checks** (`artifacts/demo-pay/older/`, one file at a time by their tests' names, each under
  `--blame-hang-timeout 20m`, 00:12:34–02:45:58Z, 2 h 33 min), then `smoke.ps1 -RequireIntegrationWiring`:

  | File | Result | Time |
  |---|---|---|
  | `AcPay54VpsChecks.cs` | 4/4 | 00:12:34–00:29:49 |
  | `AcPay55VpsChecks.cs` (adapted) | **5/5** | 00:29:49–00:49:28 |
  | `AcPay56VpsChecks.cs` (migration adapted) | 5/5 | 00:49:28–01:10:38 |
  | `AcPay58VpsChecks.cs` | 5/5 | 01:10:38–01:22:12 |
  | `AcPay59VpsChecks.cs` | 2/4, then 4/4 (below) | 01:22:12–01:25:43 |
  | `AcLva57VpsChecks.cs` (migration and gate adapted) | **5/5** | 01:25:43–01:58:57 |
  | `AcIam50VpsChecks.cs` | 4/4 | 01:58:57–02:10:30 |
  | `AcIam51VpsChecks.cs` | 4/4 | 02:10:30–02:15:02 |
  | `AcIam52VpsChecks.cs` | 4/4 | 02:15:02–02:24:45 |
  | `AcIam53VpsChecks.cs` | 3/4 (below) | 02:24:45–02:39:00 |
  | `AcOps39VpsChecks.cs` | 2/2 (36f-like recreate of every service included) | 02:39:00–02:45:58 |
  | `smoke.ps1 -RequireIntegrationWiring` | 50 pass, 0 fail, 1 warn (the client-side port probe, as always) | 02:46:55 |

  - AC-PAY-59 «nothing moved … as in the picture» and «the release runs …» failed on missing variables (`PAY059_VPS_*`, `PAY059_VPS_TAG`),
    which a plan sets from its pre-deploy picture: not the demo's state. With the picture taken at 02:47Z by the check's own expressions and
    the running tag `b48068776b84`, both pass alone (02:47:27–02:49:07Z).
  - AC-IAM-53 «the salary and reference change screens …»: three runs alone (02:49, 02:52, 03:00Z) failed in Chromium on this machine:
    `chromewebdata/` at sign-in, then `net::ERR_NETWORK_CHANGED` ×5, then a 60 s navigation timeout — while payroll-web answered the same pages
    in about 20 ms (its request log). This machine's known flicker (the owner's crash-looping `hrm-keycloak` dev container, «Restarting»
    during the runs; not touched); nothing of this task touches those pages. Not passed from here; the other three IAM-53 checks pass.
  - What the checks left, as on every run: two more cancelled 2028-09 runs of AC-PAY-56 (now with pinned lines, which the adapted readiness
    check skips), CHK55 accounts rejected (16 → 18) and retired (7 → 8), AC-PAY-55's account check retired the second-lowest employee's
    `DPAY` account by its own verification and gave it back (same number, verified with the demo's reference), cancelled salary changes,
    August corrections. Committed evidence the checks rewrote (`acceptance-evidence/AC-OPS-39/vps/`) restored.
- **The demo after the checks** (`Z_status`, 03:03–03:05:56Z): 0 open «unclassified» exceptions, 0 records without a regime; accounts 424
  `DPAY` in force, 1 waiting (X), 2 `DPAY` retired; payable without an account in force: 1 (X); M1 `Regular:Posted:revision 2`, period
  closed (477), 477 receipts; M2 period closed (475), 475 receipts, **no run**; no later month ended yet.
- Finished D3 (UTC): 2026-12-03T03:06:29Z

## D4 — The script and the documents, final

- `docs/runbooks/demo-payroll-cycle.md`: the rehearsal's figures and timings (no name, no account number): how to find X and Y on the screens,
  the calculation's 8 s, the net 138,608,390.00 above the threshold, the two files' controls, a day's pay on payroll's calendar, a frozen
  calculation, the review on its screens, the system time per step; `docs/runbooks/payroll-monthly-cycle.md` points to it; the OPS section's
  table complete (rows 1–9). Commit `a2f9f04e`.
- Finished D4 (UTC): 2026-12-03T03:07:40Z

## D5 — The report, the merge, the note

- `reports/demo-pay-final-report.md` written: the counts, the rehearsal step by step, the checks adapted and the meaning each keeps, the older
  checks' results, what the next plans must know, what was found, the backup and the undo, the timing.

- Pushed `aecf67f3` (03:08:16Z); CI run on it 03:08:21–03:30Z: every one of the 16 checks green (watched in the turn, five minutes at a time).
- **Merged** PR #63 with `gh pr merge 63 --merge` at 03:30:46Z: merge commit `e569ce0a` on `main`. `git switch main; git pull --ff-only`;
  this note on the local branch `docs/demo-pay-merge-note` (no second PR). The keep-awake process (PID 384100) stopped.
- The demo keeps its tag `b48068776b84`; nothing was deployed. M1 (2026-10) `Settled`; M2 (2026-11) closed with no run; X waiting.
- Finished D5 (UTC): 2026-12-03T03:31:07Z

Total: 2026-12-02T21:51:01Z → the stamp above (about 5 h 40 min), with no stand-still.
