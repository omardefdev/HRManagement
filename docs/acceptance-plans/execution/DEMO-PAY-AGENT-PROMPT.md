# Task: DEMO-PAY — The demo server ready to show a full payroll cycle to customers

The deliverables:
- **On the demo server** (`hr.161-97-185-71.sslip.io`, synthetic data only), every act done through the product's own screens and API, never by SQL:
  - **the people a posting needs,** one per role: a second approver, a poster and two auditors, added to the realm beside the existing processor and approver;
  - **its employees' service regimes classified,** so that a calculation no longer holds them all `REGIME-BLOCKER`;
  - **a verified bank account for every payable employee but one,** left with an account waiting for verification, to show the hold and its release;
  - **two ended months with their attendance closed for the whole agency:** M1 and M2;
  - **M1 taken through one complete rehearsal cycle,** from the calculation to `Settled`, as a finished example to browse;
  - **M2 ready for a live demo:** its attendance closed, and no payroll run yet.
- **A presenter's script in Arabic** (`docs/runbooks/demo-payroll-cycle.md`): who signs in as whom, which screen in which order, what to point out.
- **A repeatable preparation tool** (`DemoPayrollPreparation`, opt-in, never in CI), so that the owner can prepare the next month for the next demo.
- **The older server checks** whose premise was «no money moves on the demo» adapted, their meaning kept, so that the next plans' server phases stay green.

This is a side task outside the plan sequence, with no plan number. It changes no runtime code, so nothing is deployed: the demo keeps its tag. It runs in one session with no owner action: the owner asked the agent to merge, so you merge after green checks.

## How to run this task — read before anything else

- **One session at a time** (owner, 2026-11-07). Start only when no other session is running, a plan's or a side task's such as FIX-CAREERS-REF: after PLAN-60's merge and before PLAN-61 starts, or before PLAN-60 starts if it has not. If another session is running, write `BLOCKED:` in one line. This task merges before the next plan begins, so that plan branches from a `main` that holds the adapted checks.
- **Run it as phases D0–D5 in order.** Keep a checkpoint in **`reports/demo-pay-progress.md`**. Its first line is `Started (UTC): <timestamp>`, the timestamp taken from `date -u +%Y-%m-%dT%H:%M:%SZ`. It records each phase's `Finished (UTC):`, every server change with its undo command, and the exact next step. Never edit an earlier stamp.
- **If you are resuming:** read the progress file and `git log --oneline -20` first, and continue from the recorded next step.
- **Record the durations** of the account registrations, the classifications, the attendance closes, the rehearsal cycle and every CI run, and any time the session stood still, with its cause.
- **Merges** (the owner's standing instruction since PLAN-38): you push the branch, open the PR, wait for the checks and merge with `gh pr merge <n> --merge` **only when every check is green**. Never ask the owner whether to merge. Never use «Merge when ready» or auto-merge.
- **Waiting:**
  - wait in the turn, never by ending it: `gh pr checks <n> --watch --interval 60` with a limit of about five minutes, again and again until every check ends;
  - poll a long background job in calls of about five minutes at most;
  - a turn ends only with the final reply, `BLOCKED:` or `WAITING-CI:` (the PR, its run, the next step);
  - stop a process by its id, never by a pattern.
- **Economy:** at most two subagents at a time, one independent review before the push. Long outputs go under `artifacts/demo-pay/`; nothing there is committed.
- **Blocking:** when a Stop condition is hit, write `BLOCKED:` with the question and options, commit what is complete, and end the turn.

## Where things stand

- **The demo server** (read in D0, never assumed):
  - it runs the tag of the last plan's deploy (PLAN-60's; PLAN-59's `8086ac8629af` if PLAN-60 has not run) in Production demo mode (`Deployment__Mode=demo`), with synthetic data only;
  - its last backup is that plan's (`/opt/hrm/backups/pre-plan60-<utc>/` or `pre-plan59-20261127T115333Z`);
  - **its realm's people** (`docker/keycloak/realm-manifest.json`, `demoUsers`, 20 users):
    - `e2e-payroll-processor` (`payroll`, `payroll-processor`) and `e2e-payroll-approver` (`payroll`, `payroll-approver`);
    - `e2e-delegate-hr` (`hr-core`) and `e2e-checker-mgmt` (`hr-management-approver`, `hr-core`);
    - `e2e-hr-admin` and `hradmin` (`hr-admin`). `hradmin` is refused in payroll's financial acts, with the conflict named (D-PAY-20);
  - **why it cannot run a cycle today** (PLAN-59's final report §12):
    - no poster, no second approver (its runs are above `Payroll:Approval:DualApprovalThreshold`, 50,000,000) and no auditor;
    - no service regime classified, so a calculation holds all its employees (about 425) `REGIME-BLOCKER`;
    - no bank account at all.
- **Adding a demo user** takes two steps:
  - the user goes into `demoUsers` of `docker/keycloak/realm-manifest.json`, and whatever test reads that list follows (`Ops039RealmManifestParityTests` among them);
  - then into the live realm through `scripts/vps/add-demo-user.sh`, run inside the Keycloak container as its header says. It is idempotent, and the password is the demo's own (`DEMO_USERS_PASSWORD`), never printed.
- **The roles** (`HrManagementRoles.cs`): `payroll-processor`, `payroll-approver`, `payroll-poster`, `auditor`, with the module role `payroll`. One person per role: a token with two conflicting payroll roles is refused (PLAN-58).
- **The cycle's calls, and their people, are PLAN-59's** (`reports/plan59-final-report.md` §4, `docs/runbooks/payroll-monthly-cycle.md`, `PayrollCycleDriver`):
  - **the framework** in force for the month;
  - **the accounts:** the processor registers, the approver verifies, with the bank's reference;
  - **the attendance:** the bulk entry from the agency's root unit, one day's entry for an absence, then `POST api/attendance/periods/{yyyy-MM}/close` with no unit, by a central `hr-core` user. Then wait until `GET api/payroll/attendance/receipts?periodStart=` holds one receipt per closed employee;
  - **the run:** calculate, validate, submit; reject with a note; an adjustment entered by the processor and approved by the approver; calculate again;
  - **the approvals and the review:** two approvals; the review opened by one auditor and closed by the other;
  - **the money:** the posting, then `process` (the `Initial` file), the held employee's account verified, `submit-held` (the `HeldRelease` file);
  - **the end:** the payslips, then the poster's `ack` and settlement request, approved by the approver → `Settled`.
- **The service regime is classified through HR.Core's `ServiceRegimeExceptions/Resolve`** (`HrCoreWrite`): the act the acceptance helper `ClassifyRecordsAddedSinceTheSeedAsync` does by psql, done here by the product.
- **The server checks are one partial class,** `AcOps36VpsBootTests`, spread over the `Ac*VpsChecks.cs` files, with tests named `AC_<PLAN>_vps_…`.
- **The demo's sign-in:** the password grant is closed there. Sign in as the server checks do, with their helpers (`AcOps36VpsBootTests.SignInAsync`, a cookie session; `VPS_SSH_HOST=hrm-vps` with `VPS_TARGET_IP` and the domain variables). Those helpers are `private` today: make `internal` what the tool needs, and change nothing else in them. Read pages with the token each renders, and API writes with their antiforgery token. The gateway limits each user's requests: wait as `Retry-After` says.
- **The months the older server checks reserve:** August 2026 (AC-LVA-57 needs a past month no demo run covers), 2028-09 and after (AC-PAY-56's runs), and the next month (AC-IAM-53's scheduled change). M1 and M2 avoid all three.
- **The older server checks that assume the demo moves no money** (find every other one in D0):
  - `AC_PAY_55_vps_the_migration_ran_no_account_was_moved_and_the_pay_profiles_kept_their_values` asserts no account in force or waiting, none outside the checks', and no line or snapshot with an account;
  - `AC_PAY_55_vps_the_readiness_report_of_an_existing_run_lists_every_line_as_without_an_account` reads the newest run with lines, which will be M1's.
- **STR-002:** the interim legal pack's exceptions expire on 2027-01-31. After that date the demo cannot calculate (`PayrollInterimGate`) until the owner renews them. The script says so.
- **Practical notes:**
  - Arabic text goes through the Edit or Write tools, never a bash heredoc;
  - readiness means `/health/ready`;
  - Damascus is UTC+3 all year;
  - in this prompt's table, `\|` stands for `|`.

## Decisions

| # | Decision |
|---|----------|
| D-1 | **Where and how.**<br>• Branch `ops/demo-payroll-cycle` from `origin/main`, in the main folder. Commit this prompt first.<br>• **Leave the last plan's merge-note branch (`docs/plan-60-merge-note` or `docs/plan-59-merge-note`) untouched:** the next plan brings it in.<br>• The machine's rules are the plans' (P-2 of the PLAN-59 and PLAN-60 prompts): keep it awake with `systemd-inhibit` stopped by its PID, read the disk before a build, and run one heavy job at a time. No image is built: nothing is deployed. |
| D-2 | **The four new demo users,** each in the manifest and then in the live realm, on the demo's tenant like the others:<br>• `e2e-payroll-approver-2` (`payroll`, `payroll-approver`);<br>• `e2e-payroll-poster` (`payroll`, `payroll-poster`);<br>• `e2e-auditor` and `e2e-auditor-2` (`auditor`).<br>Each signs in and opens his screens before any money is touched. A role the live realm lacks: Stop. |
| D-3 | **The product does every act:**<br>• screens with the token each renders, APIs with their antiforgery token, so that every act carries its person and its audit;<br>• **no SQL write on the demo;** psql only reads, for the picture and the checks;<br>• an act the product has no path for (an employee whose regime has no exception to resolve, say) is a Stop: name the gap, and leave it to a plan. |
| D-4 | **The demo's data:**<br>• **every regime** resolved as `law50` by a central `hr-core` user (`e2e-delegate-hr`), with a resolution text that says it is the demo's synthetic classification;<br>• **every account:**<br>&nbsp;&nbsp;– a test IBAN with computed check digits, from `AcceptancePayrollAccounts.UniqueIban`'s digest of the whole id: never written out, never logged, never in evidence or a URL;<br>&nbsp;&nbsp;– verified with a bank reference marked as the demo's;<br>• **X,** one employee, keeps an account registered and not verified, to show the hold;<br>• **Y,** another, has two absent days in M1, to show the deduction;<br>• every reference the cycle writes (the channel's acknowledgement, the statement's) is marked as the demo's, so nobody takes it for a bank's;<br>• the PAY029 review holds and fraud alerts the demo already has stay as they are: the script names them. |
| D-5 | **The months.**<br>• M1 and M2 are two ended months, consecutive if possible, with no live regular run in the demo's agency and none of the months the older checks reserve. Find them by reading the runs, never by creating one to try.<br>• Close each month's attendance for the agency, as `e2e-delegate-hr`. A 409 names who lacks a working day: give them their days by the product.<br>• **M1:** one complete rehearsal of the runbook's fifteen steps, with the people of D-2 and the existing processor and approver. Step 3, the salary change, is left out: D-53-1 refuses a past month.<br>• **M2:** attendance only. A presenter creates its run in front of customers. |
| D-6 | **`DemoPayrollPreparation`** (`src/Tests/HRManagement.AcceptanceTests/DemoTools/`):<br>• it runs only with `DEMO_PAY_PREP=run` and `VPS_SSH_HOST=hrm-vps`. It is a class of its own, not a part of `AcOps36VpsBootTests`, and its name holds no «Vps», so a plan's sweep of the server checks never runs it;<br>• `tests/acceptance/ci-scope.json` lists it in `excluded[]` with that reason;<br>• each step is idempotent, and its evidence goes to `artifacts/demo-pay/`: the users; the regimes; the accounts; M1's and M2's attendance; the rehearsal on M1; and `PrepareNextMonth`, which takes a later ended month, gives its new employees their regimes and accounts, and closes its attendance;<br>• it reuses `PayrollCycleDriver`'s calls where they fit, with the demo's cookie clients. |
| D-7 | **The older server checks** (every check D0's inventory finds whose premise was a demo with no money flow): each is adapted to keep its meaning on a demo that now has one. For example:<br>• AC-PAY-55's migration check keeps «no account was moved by the migration» (no account without a registrar), and «every account is the checks' or the preparation's»;<br>• its readiness check reads an existing run calculated before any account existed.<br>Each change is in the PR, with its reason. |
| D-8 | **The presenter's script and the documents:**<br>• **`docs/runbooks/demo-payroll-cycle.md`** (Arabic):<br>&nbsp;&nbsp;– the people per role (the password is «كلمة مرور العرض», never written);<br>&nbsp;&nbsp;– the screens in order, after the runbook's steps, with what to point out: four eyes, the review by two auditors, the hold and the supplementary file, payslips equal to the orders, the settlement by two people;<br>&nbsp;&nbsp;– how long the calculation takes on the demo;<br>&nbsp;&nbsp;– **reuse:** a run cancelled before its posting frees its month again; a posted month is spent, and the next demo takes `PrepareNextMonth`;<br>&nbsp;&nbsp;– **the limits:** synthetic data; demo bank files (CSV), no bank; STR-002's 2027-01-31;<br>• **`docs/OPS_VPS_SINGLE_HOST.md`:** a section on what the demo now holds (the users, the regimes, the accounts, M1 and M2), the backup, and the undo (restoring the backup). |

**Never:**
- run while another session runs, or deploy, build images, or change runtime code;
- write SQL to the demo's data, or touch the older checks' reserved months;
- print the demo password or an account number, or rotate a server secret;
- use `hradmin` or one person in two payroll roles;
- weaken a check to make it pass: an adapted check keeps its meaning;
- commit evidence, a bank file, a payslip, a screenshot or anything under `artifacts/`;
- touch the side PRs, the owner's branches, or another project's Docker objects;
- leave the demo down, or a run of M2.

**Stop (`BLOCKED:`) if:**
- another session is running;
- the backup cannot be verified;
- a role is missing in the live realm;
- an act has no product path (D-3);
- no two months satisfy D-5;
- a calculation is refused by STR-002's expiry;
- the rehearsal cannot reach `Settled` for a cause in the product: name it, and leave it to a plan.

---

## D0 — Preconditions, the picture, the inventory

1. **Preconditions:**
   - `Started (UTC)`, and no other session running;
   - `git fetch origin`: the last plan merged on `origin/main` and no plan branch open, and a clean tree but for the owner's `global.json` and `tmp-vendors.html`;
   - `ssh -o BatchMode=yes hrm-vps whoami` prints `hrm`, with the host key `SHA256:qWIfQls882KM/nQ99yV/WFU2Wk08t6DIb8o+pUMGsto`;
   - `gh auth status` with push rights.
2. **The demo's read-only picture** (no name, no number, no amount):
   - the running tag and the free disk;
   - the realm's demo users and their roles;
   - the employees by status, the employment records without a regime, the regime exceptions by status;
   - the runs by period and status, the bank accounts by status, the active holds by type and the open fraud alerts;
   - the attendance periods by month and status;
   - the payroll checksums the server checks use.
3. **The inventory** (`artifacts/demo-pay/inventory.md`):
   - every older server check that asserts the demo has no account, no pinned line, no posted cycle of its own, no batch with orders, or a fixed user count;
   - every month a server check reserves;
   - the product path of each act D-3 needs.
4. **The backup:** `pg_dumpall` under `/opt/hrm/backups/pre-demo-pay-<utc>/` (700/600), verified (every `CREATE DATABASE`, `SHA256SUMS`).

Commit: `chore(demo-pay): the demo's picture, the checks that assume no money moves, the backup's place`.

## D1 — The users, the tool, the adapted checks, the script (D-2, D-6, D-7, D-8)

- The four users in the manifest, and its tests; `DemoPayrollPreparation`, and its `excluded[]` entry; the adapted checks; the Arabic script's draft and the OPS section.
- **Tests:** build with `-warnaserror` and the Release build; the unit suite and the format check; the architecture tests; the acceptance project builds.

Commit: `feat(demo-pay): four demo users for a full cycle, an opt-in preparation tool, the older checks adapted to a demo that moves money, the presenter's script`.

## D2 — The PR (merge rules above)

1. **One independent review** (a fresh subagent) of the diff against this prompt, before the push. It looks for:
   - an act done by SQL, or an account number that can leak;
   - a check whose meaning changed;
   - a tool that a sweep or CI could run;
   - one person in two roles.
2. Push `ops/demo-payroll-cycle`. Then `gh pr create --base main --head ops/demo-payroll-cycle --title "DEMO-PAY: the demo server ready to show a full payroll cycle"`, with a short body from `reports/demo-pay-pr.md`.
3. Wait for the checks beside D3. A red check is fixed on the branch, which is pushed again.

## D3 — The demo server (D-2..D-5), beside the PR's checks

1. **Add the four users** to the live realm (`add-demo-user.sh`). Sign each in, and record the screens each reaches.
2. **Run `DemoPayrollPreparation`'s steps** in order: the regimes, the accounts, M1's attendance with Y's absences, M2's attendance. After each, compare the counts with the picture.
3. **The rehearsal on M1:** the fifteen steps but the third. Record:
   - each step's person, call and answer;
   - the lines and the total;
   - X's hold and its release;
   - both files' control figures;
   - the payslips' sum against the orders;
   - the settled batch.
4. **The end state:** M1 `Settled`; M2's attendance closed, with its receipts, and no run; nothing else of the demo moved (the picture's other checksums).
5. **The older server checks** that touch payroll, attendance and the realm, one file at a time by their tests' names, each run under `--blame-hang-timeout 20m`:
   - the tests of `AcPay54VpsChecks.cs` .. `AcPay59VpsChecks.cs`, `AcLva57VpsChecks.cs`, `AcIam50VpsChecks.cs` .. `AcIam53VpsChecks.cs` and `AcOps39VpsChecks.cs` (`AC_PAY_54_vps…`, `AC_LVA_57_vps…` and so on);
   - then `scripts/vps/smoke.ps1 -RequireIntegrationWiring`.
   The adapted ones must pass. Every other failure is either the demo's new state (fix its check, meaning kept, on the branch) or this machine's known flicker (rerun alone).

Commit (pushed to the branch): `test(demo-pay): the demo prepared and rehearsed — M1 settled, M2 ready; the older payroll, attendance and realm checks green`.

## D4 — The script and the documents, final

- The script with the rehearsal's real figures and timings (no name, no account number); the OPS section; `docs/runbooks/payroll-monthly-cycle.md` points to the script.

Commit: `docs(demo-pay): the presenter's script for a full payroll cycle on the demo`.

## D5 — The report, the merge, the note

1. **`reports/demo-pay-final-report.md`:**
   - what was done, with the counts (users, regimes, accounts, months);
   - the rehearsal, step by step;
   - the checks adapted, each with the meaning it keeps;
   - what the next plans' server phases must know: the demo now moves money, its months, the new users;
   - the backup and the undo;
   - the timing.
2. **Merge** when every check is green. Then `git switch main; git pull --ff-only`. Record the merge in `reports/demo-pay-progress.md` on a local branch `docs/demo-pay-merge-note`, with no second PR. Stop the keep-awake process by its PID.

## Definition of done

- The four users sign in to the demo, each in his own role.
- Every payable employee's regime is classified, and every account but X's is verified, all through the product.
- M1 is `Settled`, with its two files and payslips equal to its orders; M2's attendance is closed, and it has no run.
- The adapted checks and the older payroll, attendance and realm checks pass on the demo.
- The script and the OPS section are on `main`. The tool runs again for the next month, and only when asked.
- The merge is done by you after green checks; the demo was never down.

Then reply in Arabic, briefly:
- what the demo now has, and the months M1 and M2;
- the users, by role;
- the script's path and how to prepare the next month;
- the rehearsal's figures (lines, total, the held employee, both files, the settlement);
- the checks that changed;
- the time it took;
- the PR link.
