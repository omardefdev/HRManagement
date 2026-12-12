# Task: PLAN-71 — Leave balances at an agency's scale: automatic entitlement, an audited ledger, corrections by two people, opening balances (LVA-B, and what is left of LVA-A)

The deliverables:
- **A balance for every employee without anyone typing it:** made at hire in proportion to the hire date, opened for each year by a job that can run twice without harm, and loadable once per agency from an approved opening file.
- **Every movement of a balance is an audited line** in one ledger, and the balance shown always equals the ledger's sum.
- **A correction takes two people and a reason:** the one who records an adjustment cannot approve it. The same holds for the opening file.
- **Leave types without a balance** (sick, unpaid, maternity, other) are measured by the policy's limits, not refused for a missing balance row.
- **Lists that work for a whole agency:** paging and filtering on the server, and a «waiting for my approval» list.
- **An approval completes its own request's transaction only,** and old broken requests are shown in a report and repaired by two people.
- **The demo server** runs it, and every active employee there has an annual balance.

It runs in one session with no owner action: the owner asked the agent to merge, so you merge after green checks (P-17).

## How to run this task — read before anything else

This is a **single prompt for one session**. Run it as phases **P0–P9** in order. **There are no owner actions inside this plan**: every decision is taken (see «Decisions»).

**Why this plan exists** (G-LVA-02, the no-balance part of G-LVA-12, and what is left of G-LVA-01, in `docs/HCM_002_LEAVE_ATTENDANCE_GAP_STUDY.md`; the card HCM-002):
- **No agency can run on today's balances.** A balance row is created for one employee, one type and one year at a time (`LeaveBalancesController.Create`), or by `InitializeYear`, which has no page (`Views/LeaveBalances` holds `Create` and `Index` only) and grants the whole of `MaxDaysPerYear` whatever the hire date. A missing balance refuses the leave, for every type: «لا يوجد رصيد إجازات مسجل لهذا الموظف/النوع/السنة».
- **A balance changes with no trace.** The approval debits `Used` and the cancellation credits it with `ExecuteUpdate`, which does not pass the audit interceptor: nobody can say who changed a balance, when, or why. There is no adjustment, no edit and no delete, so a wrong balance cannot be corrected at all.
- **An approval may complete somebody else's transaction.** A request without `ServiceTransactionId` makes `ApproveLeaveRequestHandler` take the employee's newest `LeaveAdvance` transaction — and advances use that type too.
- **The list shows the newest 100,** then filters by scope, status, type and employee in memory (`GetLeaveRequestsHandler`, `LeaveRequestsController.Index`): in an agency of thousands, an approver never sees most of what waits for him.
- **The demo's own leave check stops on 2026-12-21:** `AC_OPS_38_vps_leave_approval_and_id_card_creation_work_on_the_demo_server` needs an annual balance in the year of its leave, and nothing opens 2027.
- **Wave 1 closed the core of G-LVA-01** (PLAN-38's re-read after the claim, PLAN-40's one explicit transaction for the claim, the debit, the transaction and the event), and nobody recorded it. This plan records it and closes the rest.
- **PLAN-82 (the agency import) and the G2 gate (PLAN-83) build on this:** the import calls the opening-balance path, and a pilot agency needs balances on its first day.

**One plan at a time** (owner, 2026-11-07): this session works alone, in the main folder. There is no second clone and there are no locks.
- **The main folder** is `/home/omar/HRManagement` on the owner's Linux notebook, where PLAN-53..70 ran. If the owner opened this session elsewhere, that folder is the main folder: record it. A folder's path is never a reason to stop.
- **PLAN-70 is merged** (Preconditions).
- **Other tasks' work is theirs:** FIX-WF46J's PR #68, if still open; the owner's local branch `fix/candidate-notifications` (CANDIDATE-NOTIFY, postponed) and its files; the merged branch `fix/ac06-transfer-pick`. Never touch them. If a session of any is running, `BLOCKED:`.
- **Idle Claude Code sessions of earlier plans** may show in the process list. An idle session is not a running one.

**Complete execution** (owner, 2026-11-12, standing since PLAN-51): the owner wants every plan carried out in full, however long it takes.
- Time is never a reason to skip, defer or allowlist anything.
- Only what the plan itself assigns elsewhere stays out: its «Out of scope».
- Where the plan speaks in general, this prompt makes it concrete, and all of it is in scope:
  - **the baseline** (P-3): the data's inventory, what HR.Contracts knows about an employee, every writer and reader of a balance, every channel that approves a leave;
  - **the ledger, and the approval's own transaction** (§1, P-4);
  - **the entitlement at hire and the year's opening** (§2, P-5), and its agreement with the settlement's rule (P-6);
  - **adjustments and the opening file, each by two people** (§3, §4, P-7);
  - **types without a balance** (§5, P-8);
  - **lists and the approver's list** (§6, P-9);
  - **the integrity report and the repair** (§1, P-10);
  - **AC-LVA-71a..h** (P-11);
  - **what this plan changes for older tests, fixtures and checks** (P-13), each with its meaning kept;
  - **the demo server** (P-14, P-15).
- **From its first commit:** every new or changed action names its policy and its org-scope stance, and every new or changed write validates an antiforgery token.

**Where this prompt departs from the plan's text** (each with its reason in the decisions, and in the final report):
- **The plan file may be absent, and that does not stop you.** The wave-2A plans were given to the owner as a package and were not in the repository when PLAN-68..70 ran; the prompt served as the specification. The same holds here (P-1).
- **HR.Contracts does not know an employee's hire date, nor who is active** (P-5). `IEmployeeCreated` carries neither, and the service keeps only `EmployeeOrgUnitSnapshot` (employee, agency, unit). The plan's «in proportion to the hire date» and «every active employee» need a source: the event gains the hire date as an optional member, and the job asks HR.Core for the agency's active employees.
- **The unique index the plan asks for already exists** (`(TenantId, EmployeeId, LeaveType, Year)` in `ContractsDbContext`). P0 confirms it in the database; no migration for it.
- **Next year opens before it starts** (P-5). People ask in December for a leave in January, and the approval reads the balance of the leave's first day's year. So the job opens the next year a set number of days ahead (31 by default), and closes the previous year on the first day. The plan says «on the first day of the year».
- **The year's closing moves nothing until a policy says so** (P-6). The settlement of a separation (PLAN-64, D-SEP-3) counts the previous year's remaining days (`Separation:Settlement:LeaveCarryOverYears`, 1). An `Expiry` line written by default would change every settlement. So `CarryOverMaxDays` is empty by default, and an empty value writes neither `CarryOver` nor `Expiry`.
- **The settlement's proration and the accrual's must agree** (P-6). `SeparationLeaveBalanceCalculator` earns the year's entitlement from 1 January. With an entitlement already cut to the hire date, a first-year employee would be cut twice the wrong way. The two rules are made one; every existing settlement result stays as it is.
- **No number enters a balance from one person** (P-7). The plan gives the opening file a dry run and an apply; here the one who applies is not the one who uploaded. And `Create` no longer takes a free number: it makes the policy's entitlement, like the job.
- **The acceptance seed gains the leave policies the demo seed has** (P-13). Without them, whether a new hire gets a balance would depend on which class ran first.
- **The old approved requests' missing event is reported, and re-sent only if that is safe** (P-10): if the consumers are not idempotent by the request's id, the repair completes the transaction and does not publish.
- **The backup before the deploy is the backup service's own run** (P-15): PLAN-70 replaced the manual dumps.
- **No evidence is committed** (P-16), as in PLAN-69 and PLAN-70: the sixteen cards that wait for the owner's signature cite run 48211888199.
- **Local runs cover what this plan touches;** the full suite runs in CI (owner, 2026-11-06).
- **The work is pushed and merged by you** (P-17).

**Standing owner instruction on merges** (PLAN-38 to PLAN-70): **you** push the release branch, open the PR, wait for the checks, and merge — but **only when every check is green** (P-17).
- **Never ask the owner whether to merge:** his instruction is the permission. Asking cost PLAN-51 2 h 09 min.
- **Merge in the same turn as the green checks.**

If something truly needs the owner (a Stop condition), write `BLOCKED:` and end the turn.

**At the end of every phase:**
1. Build: `dotnet build HRManagement.slnx -warnaserror`, 0 errors.
2. Run the phase's tests.
3. Check formatting on the files you changed (see «Lessons»).
4. Commit, using the phase's commit message.
5. Update **`reports/plan71-progress.md`** — your checkpoint. It contains:
   - phase status;
   - decisions (with reasons);
   - files changed;
   - test results;
   - server changes and their undo commands;
   - open issues;
   - the exact next step.

**If you are resuming:** at start, or after any context compaction or restart, read `reports/plan71-progress.md` and `git log --oneline -20` **first**. Continue from the recorded next step. Never redo a committed phase. Before any remote or server step, check `origin/main` and the server's running tag.

**Timing (mandatory, the owner compares plans):**
- The **very first action** of the session is to create `reports/plan71-progress.md`. Its first line is:
  `Started (UTC): <timestamp>`
  where the timestamp comes from `date -u +%Y-%m-%dT%H:%M:%SZ`.
- Every phase records `Finished (UTC):`.
- Every resume records `Resumed (UTC):` with the reason.
- Record the duration of:
  - the baseline's readings;
  - each of the two image builds (the migrator's apart) and the stack starts;
  - each acceptance run: this plan's class, the classes that hire in both orders, the cycle and settlement stacks, the reruns; the 2,000-employee and 5,000-request tests;
  - the GHCR build, the deploy, the server checks, and every GitHub Actions run — the PR's and `main`'s.
- Record the time spent waiting for CI, and **any time the session stood still** (a stopped turn, the usage limit, the machine asleep or restarted, a full disk, a blocked port, GitHub), each with its cause.
- Never edit an earlier stamp.

**Economy mode** (the owner runs this session in Claude Code at `xhigh`). Economy is about tokens, never about doing less of the plan:
- Use **at most two subagents at a time**. Good uses: the P0 inventories, read-only (they return text; you write the files); the reference check before the first stack; root-causing separate failures.
- Run **one independent review**, before the push and the server phase, so that the server's images carry its fixes. Use a refuter only for findings rated high.
- If the owner switches the session's multi-agent mode on, use it for one read-only verification of the review's fixes, two agents at a time.
- Write long outputs (inventories, logs, trx files, the validators' reports) under `artifacts/plan71/`. Read only the failing parts.
- Do not re-read large documents you have already read in this session; take notes in the progress file instead.
- Build the acceptance images once per code state. Run the unit and integration filters before a stack run, and rerun only the classes that failed.

**Long commands.** A foreground command that outlives the tool's time limit ends the turn. So:
- Run anything that can outlive the limit in the background or detached, with its log under `artifacts/plan71/`, and poll it. That covers the unit suite, the Testcontainers step, an image build, a stack start, each acceptance run, the local CI steps, the GHCR build and the server suites.
- **Keep every wait short: poll a background job with calls of about five minutes at most, never one call near the tool's limit.**
- **A wait that returns is not the end of anything: the very next action is another wait or check, in the same turn.** A turn ends only with the final reply, `BLOCKED:` or `WAITING-CI:`.
- Run **one heavy job at a time**: never an image build beside a host test run or a browser check (P-2).
- Stop a process **by its id**, never by a pattern: PLAN-53's watch loop killed its own shell with a pattern that matched itself.
- **Keep the progress file's next step exact before every long wait.** PLAN-65's machine shut down for 5 h 31 min in the middle of its server checks, and the plan resumed from its record.

**Waiting — for CI and for your own work.**
- **Never end the turn to wait** for CI or for work you started (a review, a build, a stack, a long check). Wait for it in the turn.
- **For CI:** run `gh pr checks <n> --watch --interval 60` in the foreground with a time limit of about five minutes. When it returns because of the limit, run it again, until every check has finished. A call that returns at the limit is not a refusal: run it again.
  - **For a run that is not a PR's** (the GHCR build, `main`'s full run): `gh run watch <id> --exit-status` blocks until the run ends; give it the same limit of about five minutes and run it again, or poll `gh run view <id> --json status,conclusion`.
  - Do not lean on a background watch whose end may never wake you: PLAN-52 stood still 4 h 51 min after its run had finished.
- **Then act at once:**
  - every check green → merge (P-17), with no question to the owner;
  - a red check → read its log as soon as it fails, without waiting for the other checks; fix it on the release branch, push that branch only, and wait again the same way.
- **A stage that failed from the environment** is rerun with `gh run rerun <id> --job <id>` **the same day**: the images artifact the stages share expires.
- **Only if this app truly cannot keep you in the turn:**
  1. End the turn with `WAITING-CI:` (see below), and ask nothing.
  2. On the owner's next message, whatever it says, check **once** with `gh pr checks <n>`.
  3. Every check green → merge at once. A check still running → wait for it in that turn, as above.
  4. Record the path you took, with the times. Do not use GitHub's auto-merge.
- **A run that never starts:** if a run stays queued with no jobs for 15 minutes, look at GitHub's status page. Close and reopen the PR to start a new run on the same HEAD, as PLAN-50 did, and record it.
- **The app's controls:** if the owner turns on **Auto-fix** for the PR, its wake-ups are welcome, but they do not replace your waiting. Never use **Merge when ready**: it squashes, and you merge with `gh pr merge <n> --merge`. If the app's PR tools do not answer, read the checks with `gh`.
- **`WAITING-CI:`** ends the turn with a line that starts with `WAITING-CI:` and names the PR or run, the run id, its URL and the exact next step.
- Never merge on a guess.

**Blocking decisions.** When a "Stop" condition is hit:
1. Write `BLOCKED:` with the question and options.
2. Commit what is complete.
3. End the turn. **Do not guess.**

---

## Role

You are a senior engineer of HR systems for the public sector, where a leave balance is money owed to a person and every day of it must be explained:
- **leave accounting:** entitlement in proportion to service within the year, opening and closing a year, carry-over and expiry, opening balances from a legacy system, a ledger whose sum is the balance;
- **controls:** corrections by two people with a reason and a ceiling, a maker who cannot approve his own entry, reports of broken records instead of silent repairs;
- **concurrency on PostgreSQL:** claims and debits as row counts inside one explicit transaction, unique indexes as idempotency, advisory locks for a limit counted across rows, jobs that can run twice;
- **multi-tenant work under enforced row-level security:** jobs that loop over agencies with one scope each, consumers bound to an agency, data migrations as the migrator with `FORCE` lifted per statement, tests as the application role;
- **messaging:** an event extended without breaking its consumers, an inbox that makes a redelivery harmless, a consumer that fails loudly and is retried;
- **lists at scale:** filters, scope and paging in the query, a total count, an approver's queue ordered by age;
- **ASP.NET Core MVC behind a gateway:** policies per action, org scope, antiforgery, Arabic pages that follow the product's interface rules;
- **scripting:** PowerShell (ASCII, 5.1-compatible syntax, run by `pwsh` 7 here), bash and SQL.

You work on the `HRManagement` repository on the owner's Linux notebook (P-2), and you operate the demo server through `ssh hrm-vps`, as PLAN-36..70 did.

**Where things stand** when this prompt was written (2026-12-12):
- **`main` is `aea4a4cb`:** PLAN-70 merged through PR #75 at 2026-12-12T03:13:25Z. (PR #74, a fix of AC-06's test, merged the day before.)
  - **PLAN-70's merge note is the local branch `docs/plan-70-merge-note`** on the owner's machine (if it was made).
  - Read it and `reports/plan70-final-report.md` (§1, §4, §12, §14–§16).
- **What the last plans left that this plan builds on:**
  - **PLAN-69, the roles and the scopes:** every acceptance stack runs the applications on their `*_app` roles under enforced row-level security (RLS), with `Database:Rls:ThrowOnMissingTenant=true`. A job runs inside `TenantScope.RunForEachAsync` (one scope per known agency; the hosted services are listed, and a test refuses one outside the loop or the named global list). A consumer is bound to an agency or named as national (`Ops069ConsumerTenantBindingTests`); a message without its agency fails by name. A receipt carries its message's agency;
  - **tests and scripts** read as `hrm_backup` and write as a database's migrator: indexed fixtures (`tests/acceptance/fixtures/`, `scripts/acceptance-apply-fixture.ps1`), and a class's own SQL arrangement with `FORCE` lifted inside one transaction;
  - **PLAN-70, the backup:** `hrm-backup` runs every night on the demo at 02:30 UTC; `docker exec hrm-backup backup-now` runs it at once, and `docker exec hrm-backup /opt/hrm-backup/verify-backup-catalog.sh` prints `backup-nightly` and `backup-offsite`. The off-site copy is off (the owner's, D-OPS-5); the smoke warns of it by name. The CI stage `prodlike-restore` runs AC-34's drill;
  - **PLAN-68, the server checks:** every check that writes carries `[VpsWrites]`; `scripts/vps/refresh-picture.ps1 -Baseline -DeployTag <tag>` before a deploy and `-Compare` after.
- **The demo server runs PLAN-70's tag `0367e4ba8ada`** (previous `5cc904bb29d0`; the release before PLAN-70 is `86c218698944`): your rollback target, on GHCR. The merged head differs from it by one acceptance test file.
  - **22 containers** (`hrm-backup` among them), about 45 GB free, 18 release images.
  - **Its database posture is `demo`** in the server's `.env`: the move to `least-privilege` waits for the owner (D-69-4). Not this plan's; work in the posture you find.
  - **Its deploys in PLAN-70:** about 12 minutes each (pull about 5, up about 4.5, bootstrap about 1.2, reconcile about 1.5); the services are recreated inside `up`.
  - **Its server checks: 123** (six of them compare the picture with the state before the deploy and hold only right after it). The known items: one blocked for data (AC-IAM-50's second step), four blocked for no vacant funded position, two by D-69-4. **`AC_OPS_38_vps_leave…` is this plan's to bring back** (P-14).
  - **Its leave data** (the demo seed): one policy per leave type (annual 30, sick 15, unpaid 90, maternity 120, other 10 days a year), and for each active seeded employee one annual balance for the seed's year: entitlement 30, used between 0 and 15, written straight into the table.
  - **Its RabbitMQ health flag flips under load;** RabbitMQ is fine; a check that fails on it is rerun alone (OPS-H's).
  - **DEMO-PAY's demo moves money:** take Payroll's picture just before the deploy.
- **Dated, and not this plan's:** CI turns red on 2027-01-21 (the items due on 2027-01-28) and stays red from 2027-01-24. The owner has both files. You renew nothing and move no date.
- **The sixteen cards** wait for the owner's signature, each pointing to run 48211888199. Never touch their lines.
- **PLAN-70 took 18 h 26 min** from its start (2026-12-11T08:47:42Z) to its merge:
  - the PR's CI ran four times, about 45–65 minutes each; three GHCR builds (13–15 min) and three deploys for fixes found on the server;
  - the migrator image 34 min, fifteen service images about 70 min; stacks ready in 1,036–1,635 s; Testcontainers 31 min on the host; the local CI steps in a fresh clone 90 min;
  - **its stops:** this machine's disk fell to 0 MB three times and its load rose to 25–50, both from another project's builds on the same machine (its `target` folder reached about 40 GB); seven local stack starts were lost to it. That project and its files are not yours to touch.
- **The owner's machine** (PLAN-53..70 progress files):
  - Linux, 8 CPUs, 15 GB RAM with a 4 GB swap; PowerShell 7.7 at `~/bin/pwsh`, with `~/bin/powershell` linked to it as CI has; .NET SDK 10.0.400;
  - `/` is 233 GB, with 9 to 50 GB free across the last plans. Docker also holds other projects' images, containers and volumes, and the owner's dev containers: never touch them;
  - images are built one service at a time from local base images (16 services in about 23 min); **the migrator image through `docker compose build`** (about 20 min; retry it on NuGet connection resets; no buildx here);
  - a prod-like stack starts in 13.5–17 min; the Testcontainers step takes about 17.5 min;
  - **`scripts/ci-local.ps1` cannot run there:** the same `scripts/ci/steps.json` runs natively with `scripts/ci/run-steps.sh --all` in a fresh clone of HEAD, every step not run named, and `scripts/plan035-prepush.ps1` accepts those by name;
  - **its compiler servers go stale**, and a host-side build's MSBuild nodes attach to the clone's builds: run the local CI steps with `UseSharedCompilation=false`, `UseRazorBuildServer=false`, `MSBUILDDISABLENODEREUSE=1` and `DOTNET_CLI_USE_MSBUILD_SERVER=0`, run `dotnet build-server shutdown` before them and after such a failure, and stop a leftover node by its PID;
  - **the owner's dev container `hrm-keycloak` restarts about every minute:** Chromium then meets `ERR_NETWORK_CHANGED`. The browser checks launch Chromium without QUIC, probe page by page, and never run beside a build. **Never confuse the owner's containers with the acceptance stack's;**
  - **its memory:** with a prod-like stack up, about 3 GB are left;
  - port 22 reached the server without the VPN, but refused this machine for 8 minutes after many ssh connections (PLAN-56); `kubectl` is absent (`Ac42i` fails locally only); use the Chromium in `~/.cache/ms-playwright`;
  - **power:** read `/sys/class/power_supply/*/online` at P0 and before every long job; on battery, say so in the progress file and in one line to the owner, and go on;
  - **another project builds on this machine** and can fill the disk or raise the load within two hours: read both before every heavy step, wait for the load to fall, and never clean that project's files;
  - **`gh` here has two accounts.** The active one may be `omar2def`, which cannot push; PLAN-69 and PLAN-70 pushed with the owner account's token per command, and left the active account as it was. Do the same; never print a token, never commit the helper.
- **The side PRs** about the E2E Playwright install (#40, #42) and Dependabot's PRs, if still open: never touch them. `main` is strict, so if one merges before your PR, you merge `main` and wait for a rerun.
- **CI today:**
  - a PR run has 21 checks. The required checks on `main` are `CI`, `CodeQL`, `Gitleaks`, `E2E` and `Acceptance`;
  - **the stage jobs** are the `stageJobs[]` of `tests/acceptance/ci-scope.json`, mirrored by the `acceptance-stage` matrix of `ci.yml`, each with two limits (the job's, and `stage_timeout` for the step «Run the stage»; QA-066's rule): `lab-main`, `lab-rest`, `prodlike`, `prodlike-identity`, `prodlike-cycle`, `prodlike-settlement`, `prodlike-v1`, `prodlike-policy`, `prodlike-restore`, `leastpriv`, `prodlike-final` and `meta`. Each job starts its own stack, and the acceptance project runs one class at a time, in an order that changes from run to run;
  - **the build and test steps live in `scripts/ci/steps.json`;** `CiStepsParityTests` keeps `ci.yml` in line with it;
  - **the E2E stack is the developer stack** (administrator connections, migrations at start, the developer seed).
- **The code today** (read on `aea4a4cb`; `HR.Contracts` is under `src/Services/HRContracts/`):
  - **The entities** (`HR.Contracts.Domain/Entities/`):
    - `LeaveBalance`: `EmployeeId`, `LeaveType`, `Year`, `TotalEntitlement`, `Used`, and `Remaining` computed; a unique index on `(TenantId, EmployeeId, LeaveType, Year)`;
    - `LeavePolicy`: `LeaveType`, `MaxDaysPerYear`, `RequiresMedicalCertificate`, `IsPaid`, `MinNoticeDays`, `Description`; unique on `(TenantId, LeaveType)`;
    - `LeaveRequest` (with `ServiceTransactionId`, `OrgUnitId`, `DurationDays`, `Status`), `ServiceTransaction` (type `LeaveAdvance` for leaves and for advances);
    - `LeaveType`: `Annual`, `Sick`, `Unpaid`, `Maternity`, `Other`.
  - **The handlers** (`HR.Contracts.Application/Features/LeaveRequests/LeaveRequestHandlers.cs`):
    - `GetLeaveRequestsHandler`: the newest 100;
    - `CreateLeaveRequestHandler`: makes the request's `LeaveAdvance` transaction and links it;
    - `ApproveLeaveRequestHandler`: the engine's policy check, `ValidateMaxDuration` (limits written in code: annual 30, sick 15, maternity 90, unpaid 60, other 30), `ValidateLeavePolicy`, the balance of the leave's first day's year, `ValidateLeaveBalance` (a missing balance refuses); then the claim, the debit and the transaction inside one explicit transaction; without `ServiceTransactionId` it takes the employee's newest `LeaveAdvance` transaction;
    - `LeaveCancellation` (shared by the cancel handler and PLAN-57's path): the claim, and the credit with `ExecuteUpdate`;
    - `RevertApprovalClaimAsync` and `CreditBalanceBackAsync` for a failure after the claim.
  - **The rules** (`HR.Contracts.Domain/Services/LeaveAndAdvanceRules.cs`): `ValidateLeaveBalance`, `ValidateLeavePolicy`, `GetMaxDuration`, `ValidateMaxDuration`, `OverlapsApprovedLeave`.
  - **The pages** (`HR.Contracts.Web`): `LeaveBalancesController` (`[OrgScoped(typeof(LeaveBalance), OutOfScope = OrgScopeAnswer.Forbid)]`; `Index`, `Create`, `InitializeYear` with no view), `LeaveRequestsController` (`Index` filtering in memory; `Create`, `Edit`, `Delete` under `HrContractsWrite`; `Approve`, `Reject`, `Cancel`, `ApproveAjax`, `RejectAjax` under `HrContractsApprove`), `LeavePoliciesController`. Both policies are held by the roles `admin` and `hr-contracts`; `GatewayPathAuthorizationMiddleware` maps the approving paths to `HrContractsApprove`.
  - **What HR.Contracts knows about an employee:** `EmployeeOrgUnitSnapshot` (`EmployeeId`, `TenantId`, `PrimaryOrgUnitId`), filled by `EmployeeCreatedConsumer` from `IEmployeeCreated` (schema version 6: the employee, the name, the national number's hash, the employment type, the agency, the unit, the position, the regimes — **no hire date**); its own `CommencementRecord`, `Contract` and `SeparationRecord`. HR.Core holds `Employee.HireDate` and `CurrentStatus`; `LookupApiController` and the internal controllers (`EmployeeServiceRecordInternalController`, `EmployeeLifecycleInternalController`) answer service callers, and HR.Contracts already calls them (`HrCoreLookupClient`, `HrCoreServiceRecordClient`).
  - **Who else reads a balance:** `SeparationLeaveBalanceCalculator` (PLAN-64, D-SEP-3): the effective year's annual entitlement × the days elapsed since 1 January ÷ the year's days − used, plus the remaining days of up to `Separation:Settlement:LeaveCarryOverYears` (1) previous years.
  - **Who hears a leave:** `ILeaveApproved` and `ILeaveCancelled` are consumed by HR.Core (attendance, `LeaveAndAdvanceApprovedConsumer.cs`; PLAN-57's rule for a locked period) and by Payroll (`PayrollEventConsumers.cs`).
  - **The seeds:** `DemoContractsSeeder` writes the policies and the balances; the acceptance seed writes neither.
  - **The tests that make a balance by hand:** `AcceptanceLeaverFixture` (and its settlement part), `AcPol49EngineScopeTests`; in the integration project `Ops038DemoDefectTests`, `Data001ConcurrencyMatrixTests`, `Iam052ServiceScopeHttpTests`, `Sep063ContractsCompensateTests`; in the unit project `Sep064LeaveBalanceTests`, `Pol049LeaveChannelsTests` and others.
  - **The server's leave check** (`AcOps38VpsDemoDefectChecks.cs`): it files a leave, has it approved and cancelled, and needs an employee with an annual balance of 10 days or more in the leave's year; without one it blocks itself naming LVA-B (PLAN-71).
  - **The personas** (`testdata/acceptance/personas.json`): `acc-a-contracts-maker` and `acc-a-contracts-checker` (role `hr-contracts`), `acc-a-management-approver`, `acc-br1-mgr` (a branch manager), `acc-central-a`.
- **Lessons for every plan:**
  - **A data change in a migration on a tenant table is invisible under forced row security** to `*_migrator` (PLAN-43): lift `FORCE` per statement, and prove it as the migrator, on a database seeded with the older schema by SQL of that schema (PLAN-63).
  - **A superuser, and a table's owner without `FORCE`, skip every policy.** Every integration test of this plan connects as `hr_contracts_app` on a database the migrator migrated.
  - **A job, a consumer and a seeder need an agency** (PLAN-69): the new jobs run inside `TenantScope.RunForEachAsync` and join the hosted services' list; the consumer's work runs under its message's agency; a seeder writes inside its agency's scope. On the test stacks a command without an agency fails.
  - **vstest can print a summary above «Test Run Aborted».** A run counts only with its end line. Read a failing log whole, not its tail.
  - **The prod-like stack runs `ASPNETCORE_ENVIRONMENT=Acceptance`,** so it does not load `appsettings.Production.json`. A value in a Production file must be mirrored in the acceptance overlays.
  - **The classes of an acceptance group run one at a time in an order that changes from run to run.** A class never relies on what another class did, and leaves nothing that changes another class's work. **This plan makes hiring produce a balance: every class that hires is touched by it** (P-13).
  - **The clock:** a test never assumes the month it runs in. In December two years' balances exist; on 1 January the year changes in Damascus three hours before it does in UTC. Read the year from the system's answer, and build dates relative to it.
  - An EF migration file must not carry a byte order mark: the format gate refuses it (PLAN-45).
  - **Formatting:** before every commit, run `dotnet format whitespace HRManagement.slnx --verify-no-changes --no-restore --include <the files you changed>`. CI runs the full check.
  - **Acceptance tests:**
    - an API write needs the antiforgery token (PLAN-47, PLAN-53);
    - **run a read-only reference check of a class's paths, fields and texts against the source before the first stack** (PLAN-57);
    - **read a state only after the event that makes it,** within a window: the accrual at hire arrives by a message;
    - **a test that starts a script runs `pwsh -NoProfile -ExecutionPolicy Bypass -File …`** (`ScriptInvocationArchitectureTests`);
    - **every value in `db-checks` comes from a query,** no tautology, no SQL write in a scenario script, a write only through an indexed fixture or the class's migrator arrangement — **and never a balance or a ledger line by SQL:** it would break the reconciliation the plan proves.
  - **The pages follow PLAN-67's rules** (`InterfaceTextGuardTests` and its ratchets): Arabic texts, the shared layout and components, no raw enum name on a page.
  - **CI builds Release, where a nullable warning is an error:** run `dotnet build HRManagement.slnx -c Release -warnaserror` before the push.
  - **The stage jobs' limits follow QA-066's rule:** a class added to a group adds its time; measure, set both limits, and look again after the PR's first runs.
  - **CodeQL runs in CI only:**
    - a new POST or PUT without `[ValidateAntiForgeryToken]` fails `cs/web/missing-token-validation`;
    - a file a person uploads is untrusted: read it as data, with a size limit and a row limit, never as a path;
    - a log line that writes a value built from the request or a file's row is `cs/log-forging`;
    - never answer CodeQL with a baseline entry or an ignore attribute.
  - **Gitleaks reads every commit of the branch,** in git mode. Never write a literal that looks like a key; never rewrite history after a push.
  - **PowerShell 7's `Invoke-RestMethod` returns a JSON array as one object in a pipeline:** unroll the items before counting.
  - **A read-only subagent cannot write files:** it returns its findings, and you write them.
  - **The machine** (P-2): the disk (remove the fresh clone of the local CI steps as soon as they end); its memory under a stack start and with a stack up; stale compiler servers and MSBuild nodes; never delete build outputs while a step uses them; never change `~/.ssh/config` in the middle of a run; after the host sleeps, the Docker VM's clock may lag.
  - **A monitor's filter must be line-buffered** (`grep --line-buffered`).
  - **The session may stand still.** Keep the progress file's next step exact, and go from the pre-push check straight to the push and the PR, in the same turn. Commit the PR's description before the pre-push check: the check compares its commit with HEAD.
  - **The commit scope carries the plan's number** (`lva071`): `scripts/plan-timing.ps1` finds a plan by it.
  - **The server:**
    - **the GHCR path:** images are built in GitHub Actions from a pushed branch, so the push comes before the server phase; nothing is built on the server; a rollback pulls an earlier tag from GHCR;
    - **a fix found on the server costs a build and a deploy** (about 27 minutes): PLAN-70 paid that three times. Prove on the local stack what the server will do, with data shaped like the demo's (balances without ledger lines);
    - **keep ssh connections few:** never poll in a tight ssh loop;
    - **run the server checks class by class, and the browser tours one at a time, each under `--blame-hang-timeout 20m`,** with `VPS_TARGET_IP` set as the server-check runs do;
    - **a deploy may stop at `keycloak-reconcile` after PostgreSQL is recreated:** run the same deploy again at once. After any recreate, check that every container is running;
    - the server suites write into the committed `acceptance-evidence/` and `reports/`: restore those files, or move them under `artifacts/plan71/vps/`;
    - **Production and the demo keep the password grant closed:** a script that signs in there uses a signed-in session's cookie or a bearer token, as the server checks do;
    - **a new server check that writes declares it with `[VpsWrites]`;**
    - in a psql concatenation, `||` with a `NULL` gives `NULL`: use `coalesce`.
  - **Before the push, and before any fix pushed to the release branch:** run the unit suite (its tests scan every source file) and the format check; compare the seeded counts of `scripts/acceptance-verify.ps1` on your local stack; run the full Testcontainers step on the host with CI's filter.
  - **The E2E suite runs in CI only.**
- **Practical notes:**
  - Bash heredocs containing Arabic fail in this environment: edit Arabic text with the Edit or Write tools, or a script that reads and writes UTF-8 without a byte order mark. Keep each document's encoding, line endings and tables.
  - The acceptance services have no container health check: readiness means `/health/ready`.
  - Damascus is UTC+3 all year; the leave year is the calendar year in Damascus.
  - «Agency» in this prompt is the code's tenant (`TenantId`).
  - In this prompt's tables, `\|` stands for `|`.

## Read first (mandatory)

1. **The specification:**
   - `docs/acceptance-plans/PLAN-71-lva-leave-balances-agency-scale.md` — the plan, **if it is there** (P-1). Where this prompt deviates from it, this prompt wins, and the deviation goes into the final report. If it is absent, this prompt is the specification.
   - G-LVA-01, G-LVA-02 and G-LVA-12 in `docs/HCM_002_LEAVE_ATTENDANCE_GAP_STUDY.md`.
2. **These reports:**
   - `reports/plan70-final-report.md` and its merge note;
   - `reports/plan38-final-report.md` (the approval's fix on PostgreSQL) and `reports/plan40-final-report.md` (the explicit transaction, the outbox);
   - `reports/plan57-final-report.md` (a leave's effect on a locked attendance period, AC-LVA-57), `reports/plan64-final-report.md` (the leave balance in the settlement, D-SEP-3), `reports/plan49-final-report.md` (the engine's check on every channel that approves a leave);
   - `reports/plan69-final-report.md` (§7 system work, §9 messages, §10 the stacks, §11 the guards), `reports/plan67-final-report.md` (the pages' rules), `reports/plan68-final-report.md` (§8 the fixtures, §12 the server checks).
3. **These documents:**
   - `docs/HCM_002_ATTENDANCE.md` (HCM-002's document; the plan's text names it `HCM_002_LEAVE_ATTENDANCE.md`, which does not exist), `docs/OPS_VPS_SINGLE_HOST.md` (the deploy, the backup service, what each plan left on the server);
   - `tests/acceptance/ci-scope.json`, `tests/acceptance/ac-ownership.json`, `tests/acceptance/fixtures/README.md`;
   - the rows D-LVA-1, D-LVA-6, D-SEP-3, D-QA-20 and D-71-1..5 (if present) of `docs/OWNER_DECISIONS_REGISTER.md`.
4. The code named in «The code today».

## Preconditions (check in P0; `BLOCKED:` if any fails)

1. **No other session is running** (a plan's, FIX-WF46J's or CANDIDATE-NOTIFY's; idle ones do not count), and you are in the main folder (see «How to run»), on `main` or on `docs/plan-70-merge-note`.
2. **`git fetch origin`**, and `origin/main` holds PLAN-70: the merge of PR #75 is in `git log origin/main --merges --oneline -6`.
3. **The working tree is clean,** except for these, which may be present:
   - the owner's local edits to `global.json` and `tmp-vendors.html`, if any;
   - git-ignored files (`artifacts/`, `.env`, the generated env files of the acceptance stacks, the local key rings of the dev scripts);
   - untracked prompt files under `docs/acceptance-plans/execution/`, this one included;
   - **the wave-2A package, if the owner unpacked it without committing:** the plan files `docs/acceptance-plans/PLAN-68-…` to `PLAN-83-…`, `docs/gap-study-verification/WAVE2A_REVIEW.md`, and edits to `docs/PROGRAM_COMPLETION_ROADMAP.md` and `docs/OWNER_DECISIONS_REGISTER.md` (P-1).

   Anything else uncommitted: leave it untouched, record it, and go on if it does not touch this plan's files. `BLOCKED:` only if it does. Restore any test-rewritten `testdata/*/out/*.json` with `git checkout -- testdata/*/out`, and any locally rewritten evidence with `git checkout -- acceptance-evidence; git clean -fd acceptance-evidence`.
4. **`ssh -o BatchMode=yes hrm-vps "whoami"` prints `hrm`.** The ED25519 host key is still `SHA256:qWIfQls882KM/nQ99yV/WFU2Wk08t6DIb8o+pUMGsto`; never bypass host-key checking.
   - **If port 22 is blocked** from the owner's network, this precondition does not stop P0. Record it, take the server's read-only readings at the start of P8, and go on with the local phases.
5. **A GitHub account with push rights** to `omardefdev/HRManagement` and the `repo` and `workflow` scopes is signed in with `gh` (it need not be the active one; see the machine's notes). P8 starts `deploy.yml`.

## Decisions — already taken (no owner questions)

The plan's defaults stand (its table «قرارات مطلوبة قبل التنفيذ»): the owner runs this prompt with them. If the owner changed one in a message before P0 starts, his message wins; record it.

- **D-LVA-6, how balances come to be:** automatically and in proportion, at hire and at the year's start. An opening balance comes from an approved migration file, once per agency (a dry run, then an apply).
- **D-LVA-1, the entitlement's values:** the yearly value is the agency's `LeavePolicy.MaxDaysPerYear`, as today, marked «مؤقتة» on the pages until the legal catalog (LVA-D, wave 2B). No value comes from code.
- **D-71-1, which types have a balance:** `Annual` alone. The others are measured by a limit per request and a limit per year from the policy. A flag `UsesBalance` on each policy changes that.
- **D-71-2, rounding the proportion:** down to a whole day (`Leave:Accrual:Rounding=Floor`). The other value is `HalfUp`.
- **D-71-3, carry-over between years:** none until the catalog decides (`LeavePolicy.CarryOverMaxDays`). The job writes a `CarryOver` or an `Expiry` line by it — and neither while it is empty (P-6).
- **D-71-4, adjustments:** a reason is required; a second person with the role `hr-contracts`, not the maker, approves; one adjustment is at most `Leave:Adjustments:MaxDays` days (30) in either direction, and more is refused.
- **D-71-5, old broken requests:** a report only. A repair is recorded by one person and approved by another, request by request. No automatic repair in bulk.
- **D-SEP-3 (PLAN-64):** the settlement counts the effective year's earned entitlement and the remaining days of up to one previous year. This plan changes no settlement result.
- **D-QA-20:** the committed evidence comes only from a CI run on `main`. This plan commits none (P-16).

## Prompt-level decisions

| # | Decision |
|---|----------|
| P-1 | **Where and how.**<br>• Branch `feature/plan-71-lva-balances` from `origin/main` (plan 0.1), in the main folder.<br>• **The first commits, in this order:**<br>&nbsp;&nbsp;– cherry-pick the merge note of `docs/plan-70-merge-note`. If the branch is gone, rebuild its record from GitHub (PR #75, its runs, its merge commit, `main`'s runs after it), and say so;<br>&nbsp;&nbsp;– **the plan file, wherever it is:** on `origin/main` → nothing to do; on a branch (local or remote, or an open PR's head) → merge that branch into yours (documents only; never merge or close the owner's PR itself); uncommitted in the tree → commit exactly the package's files (Preconditions 3) as `docs(wave2a): the wave-2A plans, their review, the roadmap and the decisions register`; **nowhere → go on: this prompt is the specification,** and the final report says so in its first lines. Do not write `BLOCKED:` for it;<br>&nbsp;&nbsp;– commit this prompt file. If the owner pasted it into the session rather than saving it, write it from the session's text first;<br>&nbsp;&nbsp;– then delete `docs/plan-70-merge-note` once its content is on your branch (`git branch -D`, after checking).<br>• **Every commit's scope is `lva071`** (Lessons).<br>• **Never commit another task's prompt or progress file.**<br>• **One plan at a time:** no locks and no second clone (the fresh clone of the local CI steps is a tool, removed as soon as its run ends). |
| P-2 | **The machine (Linux): awake, the power, the disk, the memory, Docker, the ports.**<br>• **Keep the machine awake for the session, changing no setting:** `systemd-inhibit --what=sleep:idle --who=plan71 --why="PLAN-71" sleep infinity`, detached. Record its PID in `artifacts/plan71/keepawake.pid`, and stop it **by that PID** at the end. If the machine restarts, start it again and record it.<br>• **The power, and the other project's builds:** as the machine's notes say.<br>• Bring every stack you start down with `down -v` when you are done with it.<br>• **Remove only this repository's leftovers:** compose projects `hrm-*`, Testcontainers, this plan's images and this repository's build cache (by id). Never prune, stop or remove another project's images, containers, volumes or build folders, or the owner's dev containers.<br>• **The disk:** read `df -h /` and `docker system df` before every image build, every stack start and the deploy. Build an image only with at least 12 GB free; below that, prune this repository's build cache and remove this plan's unused images first. If 12 GB cannot be reached without touching other projects: `BLOCKED:`, one line.<br>• **The memory, before a stack start:** nothing heavy beside it; read `uptime` and `free -m` first, and start only when the load is below the number of CPUs; a start that fails from the load is retried after the load falls, three times at most, each failure recorded; a start lost to the other project's load does not count against the three, and is recorded with the load. No unit or solution build while a stack is up.<br>• **The images:** this plan changes HR.Contracts (code and migrations), HR.Core (the event's new member, a lookup if one is added), the shared message contracts — which every service carries — and the acceptance seed. **Plan for two full builds:** one when P1–P5 are in, one after the review's fixes; between them rebuild only the image a fix reaches. One service at a time from the local base images (check they are there first); the migrator through `docker compose build`, detached. Never commit a helper.<br>• **After an image build,** check that every image the stack runs was built from this tree.<br>• **Before each stack start,** check the stack's host ports with `ss -ltn` and `docker ps`. A port held by something that is not this repository's: `BLOCKED:` with the port.<br>• **The local CI steps:** `scripts/ci/run-steps.sh --all` natively in a fresh clone of HEAD, with the compiler servers and node reuse off and `dotnet build-server shutdown` first, naming each step not run and why; the clone removed at once. |
| P-3 | **The baseline (plan 0.2–0.4, and what this prompt adds),** into `reports/plan71-baseline.md`.<br>• **0.2:** the build, and the plan's filters (`Leave\|Ops038\|Lva057\|SeparationLeaveBalance\|Sep064`).<br>• **0.3, the data, read-only,** on the demo server and — when the first stack is up — on the production-like stack: balances per agency, type and year; active employees without an annual balance for this year (the list of active employees from HR.Core's database, the balances from HR.Contracts'); approved requests without `ServiceTransactionId`, or with a transaction not completed; balances whose `Used` differs from the sum of their approved requests' days; balances of types other than annual.<br>• **0.4, the unique index:** present in the database on `(TenantId, EmployeeId, LeaveType, Year)`, and no duplicate.<br>• **Every writer of a balance** (each `ExecuteUpdate`, `Add`, `Remove` and property set on a `LeaveBalance`, in code and in seeds) **and every reader** (the settlement, the pages, reports, exports, the server checks).<br>• **Every channel that approves, rejects or cancels a leave** (the pages, the Ajax actions, an API, PLAN-57's path, a saga), with PLAN-49's test that keeps them alike.<br>• **What HR.Contracts can learn about an employee:** the snapshot's fields; what `IEmployeeCreated` and `IEmployeeStatusChanged` carry and who publishes them when (a wizard hire, a recruitment hire, an import); what HR.Core's lookup and internal routes return (the hire date, the status, a list of an agency's active employees with paging), and which of them HR.Contracts' service account may call.<br>• **The settlement's rule** (`SeparationLeaveBalanceCalculator.Calculate`, its options, its tests, AC-SEP-64's numbers): what it assumes about `TotalEntitlement`, for P-6.<br>• **The leave's listeners:** whether HR.Core's and Payroll's consumers of `ILeaveApproved` are idempotent by the request's id or only by the message's id, for P-10.<br>• **The outbox:** how long a delivered message's record stays, so «no event was ever published» can or cannot be read.<br>• **Who hires in the tests:** every acceptance, integration and E2E class and fixture that creates an employee, and every one that makes a balance by hand, with the agency it works in — the list P-13 works through.<br>• **The server's leave check,** read in full; and the picture tool's values that count leave rows.<br>• **The last nightly run on `main`,** and `main`'s runs after PLAN-70's merge. |
| P-4 | **The ledger, and the approval's own transaction (§1).**<br>• **`LeaveBalanceEntry`** (`HR.Contracts.Domain/Entities/`, migration `LVA071_BalanceLedger`): the balance, the kind (`Opening`, `Accrual`, `Debit`, `Credit`, `Adjustment`, `CarryOver`, `Expiry`), the days with their sign, which side they move (the entitlement or the used days), the source (a request, an adjustment, a job's run, a file's import, the migration), the actor, the time. A unique index on `(LeaveBalanceId, Kind, SourceRef)` makes a repeat impossible. It is a tenant table: `ENABLE` and `FORCE` with the standard policy, in the model's classification.<br>• **`LeaveBalanceLedger`** (`HR.Contracts.Application/Services/`): the only code that changes `TotalEntitlement` or `Used`, creates a balance, or writes a line — each change and its line in the same transaction, the change still a guarded row count (`Used + days <= TotalEntitlement`), so two approvals cannot overdraw. The approval, the cancellation, `LeaveCancellation`, the failure paths after a claim, the settlement if it moves a balance, and the seeds all go through it.<br>• **`Lva071LedgerArchitectureTests`:** no `ExecuteUpdate`, `Add`, `Remove` or assignment on a `LeaveBalance` or a `LeaveBalanceEntry` outside the ledger and the migrations, in any project; a planted one fails by file and line.<br>• **The migration's data step** (as the migrator, `FORCE` lifted per statement): for every existing balance, an `Opening` line for its entitlement and, when it has used days, one `Debit` line for them, both with the source `LVA071-migration`. After it every balance equals its lines. Proved on PostgreSQL from an older schema seeded by SQL, with balances shaped like the demo's.<br>• **The approval:** the search for «the employee's newest `LeaveAdvance` transaction» goes. A request without a transaction is refused before anything is claimed — «الطلب بلا معاملة خدمة؛ راجع تقرير سلامة الطلبات» — with nothing changed. The same on every channel P-3 listed.<br>• **`LeaveBalanceReconciliationJob`** (daily, inside `TenantScope.RunForEachAsync`, in the hosted services' list): for each agency, the balances whose `TotalEntitlement` or `Used` differs from their lines' sum. It counts and shows them (a page for `hr-contracts`, a log line, a counter); it corrects nothing.<br>• **The audit:** a ledger line is the trace; it is inserted through the context, so the audit interceptor sees it. |
| P-5 | **The entitlement at hire, and the year's opening (§2, D-LVA-6, D-LVA-1, D-71-2).**<br>• **The rule, in one place** (`LeaveEntitlementRules`, pure, in the Domain): for a policy that uses a balance, a year and a service start date — the whole of `MaxDaysPerYear` when the start is before the year; when it is inside the year, `MaxDaysPerYear` × the days from the start date to 31 December, both included, ÷ the year's days, rounded by `Leave:Accrual:Rounding`; nothing when it is after the year. `Lva071ProrationTests`: 1 January, 1 July (half), 31 December, a leap year, both roundings.<br>• **The service start date** is HR.Core's hire date. `IEmployeeCreated` gains it as an optional member (schema version 7, by REL-004's rules: `Rel004CompatibilityTests` green, every other consumer untouched); HR.Contracts keeps it on its snapshot (migration `LVA071_EmployeeSnapshotDates`). For an employee whose snapshot has none, the service asks HR.Core through the route P-3 found, as a service account inside the agency. An employee with no hire date anywhere gets no balance and a named line in the run's record — never a guess.<br>• **`LeaveEntitlementService.EnsureAsync(employee, year)`** (`HR.Contracts.Application/Services/`): for each policy of the employee's agency with `UsesBalance`, one balance with one `Accrual` line, through the ledger; the unique indexes make a second call a no-op. An agency without such a policy gets nothing, and the run's record says so.<br>• **At hire:** `EmployeeCreatedConsumer` calls it for the current year in Damascus (and for the next one inside the opening window). A failure is thrown, so the message is retried; it is never swallowed. A redelivery adds nothing.<br>• **`LeaveYearOpeningJob`** (hosted, inside `TenantScope.RunForEachAsync`, in the hosted services' list), every day:<br>&nbsp;&nbsp;– **opening:** for the current year, and for the next year from `Leave:YearOpening:DaysAhead` days before it (31), every active employee of the agency without a balance gets one. The agency's active employees come from HR.Core (P-3's route, in pages); HR.Core unreachable → the agency's run fails by name and is tried again, with nothing marked done;<br>&nbsp;&nbsp;– **closing** (P-6): on or after the first day of a year in Damascus, once per agency and year;<br>&nbsp;&nbsp;– **a run's record** per agency, year and step (`LeaveYearRun`: the counts made, skipped and refused, the time, the actor — the job or a person), shown on the page;<br>&nbsp;&nbsp;– in batches with one transaction each. `Lva071YearOpeningPostgresTests`: 2,000 employees in two agencies as `hr_contracts_app`, twice — the second run changes nothing — with the time recorded.<br>• **The page** (`Views/LeaveBalances/InitializeYear.cshtml`, the existing actions): a dry run that shows, per type, how many balances would be made and for whom none can be, then an apply. It calls the same service, for a year the job could open; `HrContractsWrite`, org scope as the controller has it.<br>• **`Create`** (one employee, one type, one year) makes the policy's entitlement through the service, for a type that uses a balance and has none. It takes no free number (P-7).<br>• **«مؤقتة»:** the balances' pages say the entitlement's values are provisional until the legal catalog (D-LVA-1).<br>• **The seeds:** `DemoContractsSeeder` makes its balances through the ledger, inside its agency's scope. |
| P-6 | **The year's closing, and the settlement's rule (D-71-3, D-SEP-3).**<br>• **`LeavePolicy.CarryOverMaxDays`** (nullable, migration `LVA071_PolicyLimits`): empty → the closing writes nothing, and the previous year's balance stays as it is; 0 → an `Expiry` line for what remains; n → a `CarryOver` line of up to n days into the new year and an `Expiry` for the rest. The default is empty, on every existing policy.<br>• **Why empty:** the settlement counts the previous year's remaining days (`LeaveCarryOverYears` = 1). A default `Expiry` would change settlements; with the value empty, no settlement changes. The approval already reads only the balance of the leave's first day's year, so nothing of an old year is spent on a new leave.<br>• **The closing is built and tested** with a value set (`Lva071YearClosingTests`, and on PostgreSQL), so the catalog (LVA-D) only has to set it. What the settlement should then count is LVA-D's and SEP's to agree: record it.<br>• **The two prorations agree.** The settlement earns the effective year's entitlement from 1 January to the effective date. When the balance's entitlement was itself cut to a hire date inside that year, the earned part is the entitlement × the days from the hire date to the effective date ÷ the days from the hire date to 31 December. For a balance that covers the whole year the two formulas are the same number, so **every existing settlement result is unchanged** — prove it on PLAN-64's own tests and on AC-SEP-64's numbers. The balance carries what the rule needs (the date its entitlement counts from, set by the accrual; empty means 1 January, as for every existing balance). `Sep064LeaveBalanceTests` gains the first-year cases. |
| P-7 | **Adjustments and the opening file, each by two people (§3, §4, D-71-4, D-LVA-6).**<br>• **`LeaveBalanceAdjustment`** (entity, migration `LVA071_Adjustments`, a tenant table): the balance, the days with their sign, the reason, the maker, the state (`Pending`, `Approved`, `Rejected`), the approver, the times.<br>• **The actions** (`LeaveBalancesController`): `Adjust` (record; `HrContractsWrite`), `ApproveAdjustment` and `RejectAdjustment` (`HrContractsApprove`), each with antiforgery and the controller's org scope — an employee outside the caller's scope is forbidden. `GatewayPathAuthorizationMiddleware` maps the two deciding paths like the other approvals.<br>• **The rules, on the server** (`Lva071AdjustmentRulesTests`): the approver is not the maker; the reason is not empty; the days are not zero and not beyond `Leave:Adjustments:MaxDays` in either direction; an approval that would take the entitlement below the used days, or below zero, is refused; a decided adjustment cannot be decided again (a claim by row count). The approval writes one `Adjustment` line through the ledger, in the same transaction.<br>• **The pages:** a balance's page shows its lines (the ledger) and its adjustments; a list of adjustments that wait, without the caller's own.<br>• **`LeaveOpeningBalanceImport`** (`HR.Contracts.Application/Services/`; pages, and `POST api/hr-contracts/leave-balances/opening/dry-run` and `…/apply`):<br>&nbsp;&nbsp;– **the file** (CSV, UTF-8, a size and a row limit): the employee by his number or by `NationalIdHash`, the type, the year, the entitlement, the used days;<br>&nbsp;&nbsp;– **the dry run** (`HrContractsWrite`): every row checked — the employee known in this agency and in the caller's scope, the type uses a balance, the year the current or the previous one, the numbers in range, no row twice — with an error per row; nothing written but the import's record (the file's SHA-256, its rows, the uploader);<br>&nbsp;&nbsp;– **the apply** (`HrContractsApprove`, **not the uploader**): only an import whose dry run had no error, and whose file is the same by its hash; one transaction per batch; for each row the balance is made or — when the accrual already made it — brought to the file's numbers, with `Opening` lines whose source is the import;<br>&nbsp;&nbsp;– **once per agency and year:** a second apply for the same agency and year is refused by name, and adds nothing; what is wrong after it is corrected by an adjustment.<br>• **PLAN-82 (the agency import) calls this path;** the guide says how. |
| P-8 | **Types without a balance (§5, D-71-1).**<br>• **`LeavePolicy.UsesBalance` and `MaxDaysPerRequest`** (migration `LVA071_PolicyLimits`): existing policies get `UsesBalance` true for `Annual` and false for the others, and `MaxDaysPerRequest` from today's values in `GetMaxDuration` — so no approval that passes today is refused tomorrow, and the code's table goes. The policy's page edits them.<br>• **`LeaveAndAdvanceRules`:** `ValidateLeaveBalance` applies to a type that uses a balance; `ValidateLeaveLimits` to one that does not: the request within `MaxDaysPerRequest`, and the employee's approved days of that type in the leave's year plus this request within `MaxDaysPerYear`. `Lva071LimitsTests`.<br>• **The yearly limit holds under two approvals at once:** the count and the claim run in the approval's transaction under a lock two approvals of the same employee, type and year cannot both hold (a transaction-level advisory lock keyed by them). `Lva071ConcurrentLimitTests` on PostgreSQL.<br>• **Balances of those types that already exist** (P-3 counts them) stay, with their lines; the pages show them as not in use. |
| P-9 | **Lists at an agency's scale (§6).**<br>• **`GetLeaveRequestsQuery`** takes the filters (status, type, employee, dates), the caller's allowed units, a page and a size, and returns the page and the total — all in the database query. `LeaveRequestsController.Index` filters nothing in memory.<br>• **`LeaveRequestsController.Pending`** («بانتظار اعتمادي», `HrContractsApprove`): the pending requests in the caller's scope, without his own leave and without what he recorded (the approval would refuse those), oldest first, paged; a link on the list.<br>• **`LeaveBalancesController.Index`:** the same paging and filters.<br>• **An integration test on PostgreSQL** as `hr_contracts_app`: 5,000 requests in two agencies and several units — a page is one query with a limit, the scope is in it, and the 5,000th-oldest pending request is reachable. |
| P-10 | **The integrity report, and the repair (§1, D-71-5).**<br>• **The report** (a page, and `GET api/hr-contracts/leave-requests/integrity-report`; `HrContractsWrite`, in scope): approved requests without a transaction, or whose transaction is not completed; approved requests of a type that uses a balance with no `Debit` line; and, if P-3 found the outbox can tell, approved requests with no event.<br>• **The repair, request by request:** one person records it with a reason (`HrContractsWrite`), another approves it (`HrContractsApprove`, not the maker). Its approval, in one transaction: a transaction of the request's own is made or completed (with a history line naming the repair); a missing `Debit` line is written only when the balance's used days already include the request — otherwise the repair is refused with the numbers, and an adjustment is the way.<br>• **The event:** the repair publishes `ILeaveApproved` for the request only if P-3 found that HR.Core's and Payroll's consumers are idempotent by the request's id. If they are not, it publishes nothing, the report keeps showing «لا حدث», and the item is recorded for LVA-E.<br>• **No repair in bulk,** and none by the job. |
| P-11 | **AC-LVA-71a..h** (the plan's scenarios), on the production-like stack on the roles. The class is `AcLva71LeaveBalancesTests` (`[RequiredAcceptance]`, `[Trait("Plan","71")]`), in `prodLike[]` as `required: true`, in the group whose stack it needs, its time added to that stage's limits; the evidence folder is `AC-LVA-71`; its rows in `ac-ownership.json`. It hires its own employees through the product.<br>• **a:** an employee hired with a date inside the year → an annual balance equal to the rule's value for that date (computed in the test from the policy's value and the date, not by the product's code), one `Accrual` line, shown on the balances page. Where the product lets the hire date be 1 July of the current year, use it: half the entitlement. **Negative:** `IEmployeeCreated` delivered again → no second balance, no second line.<br>• **b:** the year's opening for agency A from the page: a dry run with the counts, then an apply → one balance for every active employee. **Negative:** a second apply → no change, and the run's record says so.<br>• **c:** an annual leave approved, then cancelled → a `Debit` and a `Credit` line, and the balance equals its lines.<br>• **d:** an adjustment of +3 with a reason by `acc-a-contracts-maker`, approved by `acc-a-contracts-checker` → an `Adjustment` line. **Negative:** the maker approves his own → refused by the server; no reason, or beyond the ceiling → refused.<br>• **e:** an opening file: the dry run reports the faulty row; the corrected file's dry run is clean, and its apply by the second person writes `Opening` lines. **Negative:** the uploader applies → refused; the same agency and year applied again → nothing added.<br>• **f:** a sick leave with no balance row, within the limits → approved. **Negative:** one that passes the yearly limit → refused with the limit's message.<br>• **g:** 150 pending requests: the oldest is on «بانتظار اعتمادي» and in the list filtered by its employee. **Negative:** `acc-br1-mgr` sees no request from outside his branch on any page.<br>• **h:** the integrity report shows an approved request without a transaction (made by the indexed fixture `tests/acceptance/fixtures/AC-LVA-71-approved-without-transaction.sql`, applied as the migrator), and two people repair it. **Negative:** approving a pending request without a transaction → refused, and no advance's transaction changes.<br>• **The server's part** (`AcLva71VpsChecks.cs`, read-only): every active employee of the demo's agency has an annual balance for the current year (and the next, inside the window); every balance equals its lines; the job's record has the agency's runs; the reconciliation counts zero. |
| P-12 | **Local testing** (the owner's rule of 2026-11-06: what this plan touches; the full suite runs once in CI).<br>• **The plan's filters:** `Lva071\|LeaveAndAdvanceRules\|LeaveEntitlement\|Sep064\|Pol049Leave\|Rel004\|Ops069\|InterfaceTextGuard\|WriteActionsHaveExplicitPolicy\|OrgScopeCoverage\|GatewayApproverReach` on the unit project; the architecture project; `Lva071\|Ops038\|Data001\|Sep063\|Sep064\|Iam052` on the integration project with `RUN_TESTCONTAINERS=true`, as `hr_contracts_app`.<br>• **A fresh production-like stack** (`RUN_ACCEPTANCE=true`, `ACCEPTANCE_REQUIRE_ALL=true`):<br>&nbsp;&nbsp;– `journey` first, then `AcLva71LeaveBalancesTests`;<br>&nbsp;&nbsp;– every class P-3 found that hires or makes a balance — `AcLva57AttendancePeriodTests`, `AcPol49EngineScopeTests`, `AcMsg40AtomicPublishingTests`, the separation classes and the leaver fixture's users (`AcSep63SagaCompensationTests`, `AcSep64FinalSettlementTests` on its stack), the hiring classes of `main` and `v1` — each in two orders against `AcLva71LeaveBalancesTests` where they share a stack;<br>&nbsp;&nbsp;– on the stack, at the end: the reconciliation counts zero in each agency; no active employee without an annual balance; the missing-agency counter has no sample; the seeded counts of `scripts/acceptance-verify.ps1`, with the new leave rows it now expects.<br>• **The migration on demo-shaped data:** a database with balances and no lines (the older schema, by SQL), migrated as the migrator, then the application started on it as `hr_contracts_app` — the opening job, the reconciliation, an approval and a cancellation.<br>• **The cycle and settlement stacks,** fresh: `AcPay59FullCycleTests` and `AcSep64FinalSettlementTests` — no payroll result and no settlement result moves.<br>• **E2E:** in CI only (the developer seed is touched if it makes balances). Known local-only failures (`Ac42i` without `kubectl`) are recorded, not chased. |
| P-13 | **What this plan changes for older tests, fixtures and checks** (each adapted with its meaning kept).<br>• **The acceptance seed gains the leave policies** the demo seed has, for each of its three agencies, inside each agency's scope — so a hire's balance does not depend on which class ran first. `scripts/acceptance-verify.ps1` expects them.<br>• **Fixtures and classes that gave a fresh hire a balance by hand** (`AcceptanceLeaverFixture` and its settlement part, `AcPol49EngineScopeTests`, and what P-3 found): a hire now has its balance from the accrual. Each waits for it by query within a window, then brings it to the number its scenario needs through an adjustment by two people — or asserts on what the accrual gave, where the scenario needs no fixed number. None races the consumer, none writes a balance by SQL, and no test-only way to set a balance is added to the product. A scenario in an agency that has only one `hr-contracts` persona gets its second person from the personas file's existing users of that agency; if none can approve, say which class, and use agency A for it.<br>• **Integration and unit tests that built a `LeaveBalance` directly** arrange through the ledger, or build the entity only where no database is involved.<br>• **Tests that passed a balance row for a sick, unpaid, maternity or other leave** follow the new rule; a test that asserted «a missing balance refuses» keeps that for the annual type.<br>• **Tests of `InitializeYear` and `Create`** follow the service (no full grant whatever the date; no free number).<br>• **`AC_OPS_38_vps_leave…`:** it finds its employee again once the year is open; its declaration of what it writes gains the ledger's table. Its blocked branch stays for a year that is truly not open.<br>• **`AcceptanceCiScopeTests`, `CiStepsParityTests`, QA-066's tests, the hosted services' and consumers' lists, `ProductionWiringMatrixTests`** if a setting is wired: follow the new jobs, class and limits.<br>• **The picture tool** (`scripts/vps/refresh-picture.ps1`): its leave counts are a declared change of this release (P-14). |
| P-14 | **The demo server's facts.**<br>• **This release changes there:** migrations in `hr_contracts_db` (the ledger with its data step, the adjustments, the policy's new fields, the snapshot's dates, the runs' record) and whatever HR.Core's part needs; after the start, the opening job gives every active employee without one an annual balance for 2026 and, inside the window, for 2027; the reconciliation runs.<br>• **Expected after the deploy,** computed in P0 from the demo's own numbers and written down before the deploy: how many `Opening` and `Debit` lines the migration writes (one or two per existing balance), how many balances the job adds for each year, and that every balance equals its lines. A difference is a finding, read before anything else is done.<br>• **The picture** (`-Baseline -DeployTag <tag>` before the deploy): the leave tables' counts move by exactly those numbers; Payroll's checksums and every other value do not move. `-Compare` after the checks says what moved, declared or not.<br>• **No settlement on the demo changes:** the frozen leave balance on every existing separation record is as before.<br>• **The server's leave check runs again** (it writes inside its declared scope: a leave filed, approved and cancelled — three lines in the ledger, netting to zero).<br>• **This plan's own checks are read-only.** |
| P-15 | **The demo server's deploy** (the GHCR path of `docs/OPS_VPS_SINGLE_HOST.md`).<br>• **When:** the release branch is pushed (P7), and the running tag is on `origin/main` (`git branch -r --contains 0367e4ba8ada`).<br>• **Backup first, by the backup service:** `docker exec hrm-backup backup-now`, then the catalog's last line (`ok`, a `verified` snapshot — note its id) and `verify-backup-catalog.sh`. That snapshot is the way back for the data. No manual dump, and no new folder under `/opt/hrm/backups/`.<br>• **The disk:** at least 15 GB free before the pull; below that, remove unused images of release tags older than the running one — never the running tag's or the previous one's, never Seq's volume, never a backup.<br>• **Build** in GitHub Actions: `gh workflow run deploy.yml --ref release/plan-71 -f action=build`, find its run, and wait in short polls (about 14 minutes). 18 images tagged with the first 12 characters of the branch's head, Trivy-clean and signed.<br>• **Deploy:** `scripts/vps/deploy.ps1 -Tag <sha12>`, and again at once if it stops at `keycloak-reconcile`. Then every container running, the readiness, the migration's and the job's numbers against P-14's, the smoke.<br>• **The rollback:** `scripts/vps/deploy.ps1 -Rollback` brings back `0367e4ba8ada` from GHCR. The older images do not know the new tables and columns and ignore them; a leave approved under the older images would move a balance without a line, which the reconciliation would then show — so after a rollback, record the time, and say in the report that a forward deploy needs the differences explained by adjustments. A rollback of the data itself is a restore of the snapshot you noted (`scripts/ops070-restore.sh`), the owner's call. Record it in `OPS_VPS_SINGLE_HOST.md`.<br>• **The demo stays usable** at the end of every turn. If a step fails and cannot be fixed in the turn: roll back, prove the demo works, and record the downtime. |
| P-16 | **The evidence and the documents.**<br>• **Nothing under `acceptance-evidence/` is committed by this plan,** and the sixteen cards' lines are not touched.<br>• **AC-LVA-71's evidence of record** is the folder `AC-LVA-71` in the artifact of the PR's last green run, and then of `main`'s first full green run after the merge: name both runs in the final report.<br>• **`docs/HCM_002_ATTENDANCE.md`,** in a leave section (add it if the document has none): balances and the ledger; the entitlement's rule with worked dates; the year's opening and closing; adjustments; types without a balance; the lists; the integrity report. What is provisional is said to be.<br>• **A guide to the opening file** (`docs/HCM_002_LEAVE_OPENING_BALANCES.md`, Arabic): the columns with an example, the dry run and the apply by two people, once per agency and year, what to do after.<br>• **The «الحالة» lines** in `docs/HCM_002_LEAVE_ATTENDANCE_GAP_STUDY.md`: G-LVA-01 (what PLAN-38, PLAN-40 and this plan closed), G-LVA-02, the part of G-LVA-12 — each naming the run.<br>• **The card HCM-002:** its evidence lines name what is now live; its status follows the closure rule, and the owner's signature is his.<br>• **`docs/OPS_VPS_SINGLE_HOST.md`:** what this plan left on the server and the rollback note. |
| P-17 | **Merge, by you, only after green checks.**<br>1. Push the release branch **once**, in P7, after the local CI steps, the Release build and the pre-push check are green, in the same turn as the pre-push check. `gh pr create`, then wait («Waiting»), with the server phase (P8) beside it.<br>2. Only when every check is green: `gh pr merge <n> --merge`, in the same turn.<br>3. A red check: fix it on the release branch, run the unit suite and the format check, push that branch only, and wait again. A stage that failed plainly from the environment: `gh run rerun <id> --job <id>` the same day, and record it. If the fix changes an image the demo runs, build and deploy that head.<br>4. `main` is strict: if another PR merges first, merge `origin/main` into the branch and wait for the rerun.<br>**Never** push to `main` directly, force-push, or commit evidence. |
| P-18 | **No regression of PLAN-25, PLAN-36..70, FIX-CAREERS-REF and DEMO-PAY.** These stay green:<br>• **every acceptance class** that `ci-scope.json` lists as required, wherever it runs;<br>• **the payroll and the settlement:** every existing payroll result and every existing settlement result, unit for unit;<br>• **the leave's earlier proofs:** `Ops038DemoDefectTests` (the approval on PostgreSQL), PLAN-40's atomic publishing, `Data001ConcurrencyMatrixTests` (no overdraw), AC-LVA-57 (a leave and a locked period), PLAN-49's check on every approving channel;<br>• **PLAN-69's and PLAN-68's rules:** the roles and the guards, the hosted services' and consumers' lists, `ThrowOnMissingTenant` on the test stacks, the SQL guard and the fixtures' index, `VpsCheckWriteDeclarationArchitectureTests`; **PLAN-70's:** the backup's health, the stage `prodlike-restore`;<br>• **the guards:** the architecture tests (`WriteActionsHaveExplicitPolicyTests`, `ModuleOverridesAreDeclaredTests`, `GatewayApproverReachTests`, `GatewayAuditorReachTests`, `OrgScopeCoverageTests`, `InterfaceTextGuardTests`, `GuardSelfTests`, `ScriptInvocationArchitectureTests`, `AcceptanceSkipPatternArchitectureTests`), `OutboxPublishOrderingArchitectureTests`, `Rel004CompatibilityTests`, `ProductionWiringMatrixTests`, `CiStepsParityTests`, `Pay059PayrollMonthsRegistryTests`, `V1DocTruthValidatorTests`;<br>• **the scripts:** the validate scripts of PLAN-50..64 and `ux067`, `syr001`, `syr003`, `pol049`; `scripts/vps/lint-compose.ps1`; `scripts/int037-wiring-check.ps1`; `scripts/v1-doc-truth-validate.ps1`. |

## Scope boundaries

**Out of scope** (from the plan):
- **The legal catalog** of leave types, durations, pay and counting by working days: LVA-D (wave 2B), D-LVA-1. This plan takes every value from the agency's policy and marks it provisional.
- **The approval chain through the engine, the direct manager, overlap and interruption of a leave:** LVA-E (wave 2B).
- **Leave in self-service:** LVA-F (wave 2B).
- **The agency's whole import:** PLAN-82; it calls this plan's opening path.
- **A leave day's pay in payroll:** it exists (PLAN-57); historical pay is PAY-H (wave 2B).
- **A leave that crosses the year's end** (it is counted in its first day's year, as today): LVA-D. Record what you saw.
- **What the settlement counts once a carry-over value is set:** LVA-D and SEP.
- **The demo's posture, the dated obligations, the signatures, the cards' closure.**

**Never commit:**
- the owner's local edits (`global.json`, `tmp-vendors.html`) — check `git diff --cached --name-only` before every commit;
- `scripts/__pycache__/*`, `docs/thesis_diagrams/source/.$*`, or anything under `artifacts/`;
- a generated env file; another task's prompt or progress file; a helper of the local image builds or of the push;
- test-rewritten `testdata/*/out/*.json`, or **anything under `acceptance-evidence/`**;
- an opening file with real people's data; a screenshot or any other image;
- any secret, token or password (templates keep their placeholders), or a literal gitleaks would read as one.

**Never:**
- push to `main` or force-push, or rewrite a branch's history after it was pushed;
- merge with a pending or red check;
- touch the side PRs (#40, #42), Dependabot's PRs, FIX-WF46J's PR, `fix/candidate-notifications`, or their branches;
- disable host-key checking;
- **change a balance anywhere but through the ledger:** by SQL, by a seed, by a test-only route, by a migration without its lines;
- **let one person put a number into a balance:** an adjustment, an opening file or a repair approved by its maker; a ceiling raised to pass a test;
- **correct a difference automatically:** the reconciliation and the integrity report show; people decide;
- **guess a hire date or who is active;** grant a whole year's entitlement to someone hired inside it; write a `CarryOver` or an `Expiry` while the policy's value is empty;
- **change an existing settlement result or payroll result;**
- complete another request's or an advance's transaction; publish a leave's event twice to consumers that are not idempotent by the request;
- take an entitlement, a limit or a ceiling from code instead of the policy and the settings;
- filter a list in memory, or load an agency's rows to count them;
- put a job outside `TenantScope.RunForEachAsync`, or use a system bypass (PLAN-69's guards);
- widen a policy, a scope or a role to make a page or a test work; show a request or a balance outside the caller's scope;
- make a test pass by weakening its assertion, allowlisting it, marking it not required, moving it out of CI, or excluding it;
- hide a product defect: a failing claim stays `Fail` with its owner;
- write SQL in a scenario script, or a fixture the index does not list;
- write a signature, mark a card «Done», touch the sixteen cards' lines, or commit evidence;
- renew an exception or move a date; do the demo's posture switch;
- add a CodeQL baseline entry, a gitleaks entry, a row to any ceiling list or allowlist, or shrink a ratchet;
- on the demo: add a realm user, write a Keycloak user, run anything inside the Keycloak container, write outside a check's declared scope, fix a balance by hand, or delete a backup;
- stop or recreate the owner's dev containers; touch another project's Docker images, containers, volumes or build folders;
- print a password or a token, or rotate a secret that exists on the server;
- weaken a guard, lower a coverage floor, or delete a CI step;
- leave the demo server down at the end of a turn.

## Stop (record `BLOCKED:` and end the turn) if

- **A precondition fails** (port 22 at P0 excepted: Preconditions 4). The plan file's absence is not one.
- **HR.Core cannot tell HR.Contracts a hire date or who is active** without a change to HR.Core's model that another plan owns: name what is missing and the options.
- **Making the two prorations agree would change an existing settlement result,** or any existing payroll result would change.
- **A required class of an earlier plan turns red** on this branch for a reason this plan cannot fix without changing that plan's design (its owner named). A class that made balances by hand is this plan's to adapt.
- **The demo's data cannot be brought to «every balance equals its lines»** by the migration's rule (P-4) — a balance the rule cannot explain: name the rows by count and shape, with nothing changed.
- **12 GB free for an image build cannot be reached** without touching other projects, **or a port the tests read is held** by something else (P-2).
- **The server's free space is under 15 GB** before the pull, even after removing the older release images (P-15).
- **Port 22 is still blocked when P8 starts:** one line asking the owner to restore it.
- **A server deploy fails,** and the rollback does not bring the demo back.

---

## P0 — Timing, keep-awake, preconditions, baseline

1. Write the `Started (UTC)` line (see «Timing»). Start the keep-awake process and read the power, the disk and the load (P-2). Check the Preconditions.
2. `git switch -c feature/plan-71-lva-balances origin/main`. Bring in PLAN-70's merge note, the plan file if it is anywhere, and this prompt file (P-1).
3. **The baseline** (P-3), and the demo's expected numbers (P-14). Two read-only subagents may take the writers and readers of a balance, and the classes that hire.
4. If port 22 is blocked, record it, and take the demo's readings at the start of P8.

Commit: `chore(lva071): baseline — the leave data on the demo and in the lab, every writer and reader of a balance, every channel that decides a leave, what HR.Contracts can learn about an employee, the settlement's rule, who hires in the tests`.

## P1 — The ledger, and the approval's own transaction (§1; P-4)

- **`LeaveBalanceEntry`, `LeaveBalanceLedger`, the migration with its data step, the approval, the cancellation and the failure paths through the ledger, the search for another transaction removed, the reconciliation job and its page, the architecture test.**
- **Tests:** `Lva071LedgerArchitectureTests`; `Lva071LedgerPostgresTests` as `hr_contracts_app` (an approval and a cancellation → two lines and equal sums; two approvals at once → no overdraw, one line or two; a repeat → no second line); the migration from an older schema as the migrator; `Ops038`, `Data001`, `Pol049Leave` green.

Commit: `feat(lva071): every movement of a leave balance is a line in one ledger — the approval, the cancellation and their failure paths write through it in the same transaction, existing balances get their opening lines, a daily reconciliation shows any difference; an approval completes its own request's transaction only`.

## P2 — The entitlement at hire, the year's opening and closing, the settlement's rule (§2; P-5, P-6)

- **`LeaveEntitlementRules`, the event's hire date and the snapshot's, `LeaveEntitlementService`, the consumer's call, `LeaveYearOpeningJob` with its record, the page, `Create` through the service, the policy's carry-over field and the closing, the two prorations made one, the demo seed through the ledger.**
- **Tests:** `Lva071ProrationTests`, `Lva071YearClosingTests`, `Sep064LeaveBalanceTests` with the first-year cases and every old case unchanged, `Rel004CompatibilityTests`; `Lva071YearOpeningPostgresTests` (2,000 employees, two agencies, twice, the time); the consumer delivered twice.

Commit: `feat(lva071): a balance for every employee without typing — the entitlement in proportion to the hire date at hire, a daily job that opens the year (and the next one a month ahead) for every active employee and can run twice, a page with a dry run; the year's closing waits for a policy value, and the settlement's proration agrees with the accrual's`.

## P3 — Adjustments and the opening file, each by two people (§3, §4; P-7)

- **`LeaveBalanceAdjustment`, its three actions and pages, the gateway's mapping; `LeaveOpeningBalanceImport`, its record, the dry run and the apply, once per agency and year.**
- **Tests:** `Lva071AdjustmentRulesTests`, `Lva071OpeningImportTests` (each row error; the hash; the uploader refused; the second apply); on PostgreSQL as `hr_contracts_app`; the policy, scope and approver-reach guards.

Commit: `feat(lva071): a balance is corrected by two people — an adjustment with a reason and a ceiling that its maker cannot approve, and an opening file checked in a dry run and applied by a second person once per agency and year`.

## P4 — Types without a balance, the lists, the integrity report (§5, §6, §1; P-8, P-9, P-10)

1. **The policy's `UsesBalance` and `MaxDaysPerRequest`, the limits' rule under a lock, the code's table removed.** Tests: `Lva071LimitsTests`, `Lva071ConcurrentLimitTests`.

   Commit: `feat(lva071): leave types without a balance are measured by their policy's limits — per request and per year, counted from the approved requests under a lock; no limit is written in code`.
2. **The query with filters, scope and paging; «بانتظار اعتمادي»; the balances' list.** Tests: the 5,000-request test.

   Commit: `feat(lva071): leave lists at an agency's scale — filters, scope and paging in the query, and a list of what waits for the caller's approval, oldest first`.
3. **The integrity report and the repair by two people.** Tests: the report's three kinds; the repair's refusals; the event's rule as P-3 found it.

   Commit: `feat(lva071): old broken leave requests are shown and repaired one by one by two people — never in bulk, never by a job`.

## P5 — The acceptance seed, the older tests, AC-LVA-71, the server checks (P-11, P-13)

1. **The acceptance seed's leave policies; `acceptance-verify.ps1`; every fixture and class of P-13 adapted.**
2. **`AcLva71LeaveBalancesTests`, its fixture in the index, its place in `ci-scope.json`, `ac-ownership.json`; `AcLva71VpsChecks.cs`; the server's leave check adapted.** Before the first stack, **the reference check** (one read-only subagent) of the class's paths, fields, texts and personas against the source.
3. **The documents** of P-16, as far as they can be written before the server phase.
4. **Tests:** `AcceptanceCiScope`, `CiStepsParity`, QA-066's, `VpsCheckWriteDeclaration`, the fixtures' index.

Commit: `test(lva071): AC-LVA-71a..h; the acceptance seed has leave policies, and every class that gave a hire a balance by hand takes the accrual and adjusts it by two people`.

## P6 — The local stacks, then the independent review (P-12)

1. **The first full image build** (P-2). Check the power, the disk and the load. Record each stack's time to ready.
2. **P-12's order,** each stack ending with its checks.
3. The validate scripts of P-18, `down -v`, and the committed evidence restored.
4. **The full Testcontainers step on the host,** with CI's filter, read to its end line.
5. **Independent review** (one fresh subagent), before the push. It reads this prompt, the plan if present, and the diff, and hunts for:
   - **a balance that can move without a line:** a writer the ledger and the architecture test miss, a seed, a migration, a path after a failed claim, the settlement;
   - **a number from one person:** an approval by the maker through another channel, a rule checked on the page only, a ceiling or a limit that can be bypassed, an import applied without its dry run or with another file;
   - **an entitlement that is wrong:** the proration's edges (the first and last day, a leap year, a hire in another year), the rounding, a hire date guessed, an inactive employee given a balance, a year opened twice with different results;
   - **a settlement or payroll result that changes,** or a carry-over written by default;
   - **work silently not done:** a consumer that swallows a failure, a job outside the agency loop, an agency skipped, a run marked done when HR.Core was unreachable;
   - **a list that leaks or loses:** a request outside the caller's scope on any page or count, a page that skips or repeats rows, filtering in memory left somewhere;
   - **a race:** two approvals, an approval beside an adjustment, an import beside the job, a redelivered message;
   - **the data migration:** as the migrator under `FORCE`, on balances like the demo's, twice;
   - **an older test whose meaning was lost** in its adaptation; a weakened test; a product defect hidden as a test change;
   - a deviation that defers part of the plan, or a part skipped or listed to save time.

   Use a refuter only for high findings. Fix what survives, with tests; then **the second full image build** if a fix reaches a shared image, and rerun only the classes the fixes touch.

Commit: `test(lva071): the production-like, cycle and settlement stacks with balances from the accrual, the classes that hire in both orders, the migration on demo-shaped data; review fixes`.

## P7 — `main`, the local gates, the release branch, the PR (P-17)

1. **`main`:** if `origin/main` moved, merge it (never rebase), keeping both sides in the shared list files (`ci-scope.json`, `ac-ownership.json`, `steps.json`, the fixtures' index). Rerun the guards and the classes the merge touched. Commit only if the merge needed fixes: `fix(lva071): main merged, conflicts resolved`.
2. **Local gates, before any push:**
   - the full Testcontainers step on the host, with CI's filter (P6's, if nothing it builds or tests changed since; otherwise again);
   - `dotnet build HRManagement.slnx -c Release -warnaserror`;
   - the local CI steps (P-2) on HEAD;
   - then `pwsh -NoProfile -File scripts/plan035-prepush.ps1`.

   All must be green, with every step not run named.
3. **In the same turn as the pre-push check:**
   1. Merge the feature branch into a new `release/plan-71` from `main` (`--no-ff`).
   2. Write `reports/plan71-pr.md` (short), and commit it before the pre-push check compares HEAD.
   3. `git push -u origin release/plan-71`
   4. `gh pr create --base main --head release/plan-71 --title "PLAN-71: leave balances at an agency's scale — automatic entitlement, an audited ledger, corrections by two people, opening balances" --body-file reports/plan71-pr.md`
4. **Start waiting** for the checks («Waiting»), and begin P8 beside them: alternate short waits on the PR's checks and on the server's work. A red check is read whole and fixed at once (P-17). The stage limits are looked at again after the first runs.

## P8 — The demo server (P-14, P-15), beside the PR's checks

Record every server change and its undo command **as you make it**.

1. Check SSH and P-15's condition; read the disk on this machine too.
2. **The backup by the service,** verified, its snapshot's id noted. Take the picture's baseline (P-14) and read the demo's leave numbers again against P0's.
3. **The disk, the GHCR build of `release/plan-71`, then the deploy** (P-15). Record the build's run id and duration, the deploy's stretches, the downtime, and the time to all healthy.
4. **The numbers:** the migration's lines, the job's runs for each year, the reconciliation — against what P-14 wrote down.
5. **Then check**, with evidence in `artifacts/plan71/vps/` (summarised in the final report, never in `acceptance-evidence/`), with nothing heavy beside the suites:
   1. **The release:** the running tag, every container running and healthy, no migration pending, `backup-nightly` OK.
   2. **Every server check, class by class** — the 123 older ones, `AC_OPS_38_vps_leave…` now expected to pass, and this plan's — the browser tours one at a time; the checks that flicker from this machine or from RabbitMQ's health flag rerun alone. The known items are recorded as PLAN-70 recorded them.
   3. **The picture again** (`-Compare`): the leave counts moved by the declared numbers, nothing else.
   4. `scripts/vps/smoke.ps1 -RequireIntegrationWiring` green (`backup-offsite` warns, as before).
   5. Their table — class, result, time — goes into the final report.
6. **If anything fails and cannot be fixed in the turn:** roll back as P-15 says, prove the demo works, and record it. A fix to a server check found here goes onto the release branch (P-17), and the check is rerun.

No commit of server evidence: its summary goes into the final report (P9).

## P9 — The merge and the final report

1. **The merge (P-17), when every check of PR `release/plan-71` is green:** `gh pr merge <n> --merge`, in the same turn. Then `git switch main; git pull --ff-only`.
2. **`main` after the merge:** the push's run, and the next full run — the nightly one if it starts while you work, or a manual one (`gh workflow run ci.yml --ref main`) if the session would otherwise end without it. Wait for it in the turn; name it in the report with AC-LVA-71's result in it.
3. **`reports/plan71-final-report.md`** (English), with these sections:
   1. **For the owner, first:** anything only he can decide (a Stop condition met, employees with no hire date, balances the rule could not explain); and what he can now do on the demo — where the balances, the year's opening, the adjustments and the opening file are, and that the values are provisional until the legal catalog.
   2. Summary per phase.
   3. Commits.
   4. **Decisions applied and deviations:** each item of «Where this prompt departs», with its outcome. No deviation defers part of the plan.
   5. **The baseline:** the data's numbers before, every writer and reader, the channels, what HR.Contracts learned about an employee and from where.
   6. **The ledger:** the entity, the one writer, the migration's lines by kind and count (lab and demo), the reconciliation, the architecture test.
   7. **The entitlement:** the rule with worked dates, the source of the hire date and of «active», the job (opening window, closing, the runs' record), the 2,000-employee test's time, the settlement's rule before and after with the proof that no result moved.
   8. **The controls:** adjustments, the opening file, the repair — each rule and its negative.
   9. **Types without a balance, the lists:** the limits, the lock, the paging test.
   10. **AC-LVA-71a..h:** each with its evidence.
   11. **Older tests and fixtures adapted,** each with what it proved before and proves now.
   12. Unit, architecture, integration and acceptance results; the PR's run and `main`'s full run.
   13. **The server:** before and after, the backup's snapshot, the migration's and the job's numbers against the expected ones, the table of every server check, the picture's comparison, the rollback note.
   14. **Product defects found,** each with its owner plan; what was seen for LVA-D (the year-crossing leave, carry-over and the settlement), LVA-E (the event's repair, the approval chain), LVA-F and PLAN-82.
   15. **Timing:**
       - total wall-clock;
       - active time, waiting for CI, and every stop with its cause;
       - the image builds, each stack, each acceptance run, the GHCR build, the deploy and the server checks;
       - Actions minutes;
       - the output of `pwsh -NoProfile -File scripts/plan-timing.ps1 -From 25 -To 71`.
   16. **A readiness note for PLAN-72 and PLAN-82:** what they can rely on (the ledger, the opening path, the event's hire date), and what is provisional.
4. **The documents** of P-16. The report and these documents reach `main` in the PR; what is known only after the merge (the merge commit, `main`'s run) goes into the merge note.
5. **Then:**
   - `git switch main; git pull --ff-only`, and verify that `main` = `origin/main`;
   - record the PR's link, each check's result, the merge commit and `main`'s runs in `reports/plan71-progress.md`, stamped `Merged by agent on owner instruction (UTC): <timestamp>`;
   - commit that note on a local branch `docs/plan-71-merge-note`, as the plans before did. **Do not open a second PR for it;**
   - stop the keep-awake process by its PID (P-2).

## Definition of done

- **No active employee is without an annual balance** after a hire or the year's opening, in the lab and on the demo server — except one with no hire date, named in the run's record.
- **No movement of a balance without a ledger line;** every balance equals its lines; the daily reconciliation counts zero.
- **No number enters a balance from one person:** adjustments, the opening file and repairs take two, with their rules on the server.
- **An approval completes its own request's transaction only;** old broken requests are in a report.
- **Leave types without a balance** are approved within their policy's limits, and no limit is in code.
- **Lists and the approver's list** page and filter in the query, inside the caller's scope.
- **AC-LVA-71a..h = Pass** in the PR's run and in `main`'s full run; the server's checks pass, the demo's own leave check among them.
- **Every existing payroll result and settlement result is unchanged,** and the older classes keep their meaning (P-18).
- **The «الحالة» lines** of G-LVA-01, G-LVA-02 and the part of G-LVA-12 are updated.
- **Nothing in the plan was deferred to save time;** the deviations are those of «Where this prompt departs», each with its reason.
- **The merge** is done by you, through a PR, after green checks.

Then reply with a short summary in Arabic:
- **what the owner must do, first** — nothing, or what only he can decide;
- balances: how an employee gets one now (at hire, at the year's opening, from the opening file), with a worked example of the proportion;
- the ledger: what a balance's page shows now, and what the migration did to the existing balances;
- the controls: what takes two people, and what is refused;
- leave types without a balance, and the lists;
- the old broken requests: how many the report found, in the lab and on the demo;
- the settlement: that no result changed, and what was made to agree;
- the demo: the release, the balances the job added, the server checks, the leave check back;
- AC-LVA-71's result;
- the deviations in plain words;
- how long the plan took, how long it waited for CI, and every stop with its cause;
- the PR's link;
- the path of the final report.
