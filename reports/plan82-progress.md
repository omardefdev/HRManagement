# PLAN-82 progress

Started (UTC): 2026-12-31T07:48:09Z

The specification is `docs/acceptance-plans/execution/PLAN-82-AGENT-PROMPT.md` (the plan file is not in the tree, P-1). Branch
`feature/plan-82-ops-agency-import` from `65ef5ccb`. Keep-awake runs (`artifacts/plan82/keepawake.pid`); start it again after a
restart of the session (P-2).

## Phases

| Phase | Status |
|---|---|
| P0 start, preconditions, readings | done |
| P1 the files, the batch, the units and the employees | done |
| P2 the regime by two people | done |
| P3 Payroll's file and the bank's | done |
| P4 the balances | done |
| P5 the login accounts | done |
| P6 the reconciliation and the first setup | done |
| P7 acceptance class, older tests, review, stack | done |
| P8 release, push, server, merge | |

## Exact next step

P8, on `release/plan-82` (PR #90's branch merged in): everything P-16 names before the push has passed (final report, "Verified before the push"). Next: one
push, the PR, its checks; beside them the demo (backup, images by `deploy.yml`, `deploy.ps1`, smoke, `AcOps82VpsChecks`, `-CheckOnly`), notes in
`artifacts/plan82/after-push.md`; the merge when every check is green. Whoever continues reads `gh pr list --head release/plan-82` first.

## P7 — what stands

- **AC-OPS-82a..f** (`AcOps82AgencyImportTests`, one import made once by its fixture `Ops82Import`) in a job of its own, `prodlike-import`; the three
  server checks (`AcOps82VpsChecks.cs`); the made-up agency and its tool. The guards of CI's scope, the months and the skips know them.
- **The unit suite whole, alone: 9,108 of 9,108.** The architecture project 485 of 485.
- **The independent review** found four defects, all repaired with a test each: whoever left between the pay file's check and its application was put back
  on the payroll; a closed employment record opened again gave a regime without a second person; the second approver of a sensitive role was one
  of the first fifty logins; a role given to a login not provisioned yet was lost in silence. A fifth note (the unit cache, right again within 90 s)
  needs nothing.
- **The reference check** corrected three lines of the class (two containers' names, one count) and tightened three.
- **The stack.** `AcUx84ReachAndGradesTests` 4 of 4. The class's first run was stopped: the events of an import left HR.Core at two a second, because each
  is sent with a save on the step's own context, which still tracked the step's thousands of entities. A step lets go of them now (one method for the three
  runners, asserted after every step in the tests on PostgreSQL). On a fresh stack with the two images rebuilt: ten a second; 82a, b, c, e and f passed.
- **82d** failed there on the test's own line: it compared the officer's employee id with the login id a batch keeps. Corrected, it was run alone against the
  import that stack already held, through a local change that finds the import instead of making it (not committed): it passed. The whole class from a fresh
  stack in one run is CI's to prove.
- **Measured:** the check of 2,000 employees 6 s, their application 230 s (every service had them when it ended), the pay's check 8 s and application 43 s, the
  balances 14 s, a payroll calculation of 3,102 lines 15 s. The job's limits stay 60 and 85.
- The stack was taken down with its volumes.

## P6 — what stands

- «المطابقة والتوقيع» on an applied batch: what the file held beside what Payroll and Contracts answer about the same people (`POST
  api/internal/agency-import/presence` in each, the caller `svc-hr-core` alone), the missing named with what they lack, and a PDF. The signature is one
  row a batch, kept with the numbers it was given on; never the uploader's, never a delegate's; a note is asked for when the numbers do not agree.
- The agency's name and logo on every page and official document; the first start names the default agency from `Organization:Name`, and each later one too.
- `scripts/ops082-first-agency.ps1` (three keys, the logo, the deployment, then what is ready; `-CheckOnly` reads alone) and the guide
  `docs/runbooks/agency-import.md`; `docs/PILOT_DEPLOYMENT.md` points to both.
- Proved: the whole solution with warnings as errors; the whole architecture suite (485); 1,199 unit tests of the phase and what it touches (three guards
  failed first and pass after the repair: a name shared with the applier's method, a balance built outside the ledger in a test, a word of a comment);
  the 24 integration tests of `Ops082*`, the 5,000-row one among them now. The setup script's writing part was tried against a stand-in server.
- Not yet done, for P7 and P8: the readiness queries on a real database, the logo served by the gateway, any of the pages in a browser. The new tables
  (`AgencyImportSignatures` among them) in the classification document and its tests; the new scope in the trust inventory and the realm's files.

## P5 — what stands

- An imported employee's login is `Deferred` under a name from the database's sequence (`e1000001`), or provisioned at once when his row says so. A hire's
  event or a rehire provisions a deferred one, whichever of the two events comes first; a separation ends it here.
- `OrgUnitSnapshots` in the directory. HR.Core publishes every unit when it starts, so the directory knows them after a deploy.
- «المستخدمون» has its search, filters and pages; «دفعات تزويد الحسابات» (`AuthDirectory.Write`) says how many before it starts, one message a login, four
  at a time, one method with the hire's consumer; `POST api/auth-directory/admin/provision-batch` uses the same service. A filter that cannot be
  read finds nobody.
- «بطاقات الدخول» (`AuthDirectory.Approve`, a sensitive action of the guard's list): only a login without a password of its own or whose first one was
  never changed; the password is in the answer alone. The address on the card is `HrGateway:PublicBaseUrl`, set from `APP_DOMAIN` in production.
- «الأدوار»: how many of the agency's people hold each role, from Keycloak while the sync is on; the roles of the system nobody holds are found.
- Repaired here, found by the whole architecture suite: six tables and one date of P1 to P3's pages without their empty message or shared helper.
- Proved: the whole solution with warnings as errors; 1,509 unit tests (the phase's and what it touches), the whole architecture suite (485); on
  PostgreSQL as the application role the 3 of `Ops082ProvisionBatchPostgresTests` (a unit and what is under it, twelve events and four starts at
  once, the pages over HTTP). Not opened in a browser, and Keycloak was the tests' own: P7's stack does both.
- Not yet done, for P7: the directory's two new tables in `docs/TENANT_ENTITY_CLASSIFICATION.md` and its tests.

## P4 — what stands

- `LeaveOpeningSheet` reads the sheet «الأرصدة الافتتاحية» into the rows the CSV gives; the number is hashed there and kept nowhere. The content decides
  the format. All the file's rules and sentences stay in `LeaveOpeningBalanceImport`; an unread cell is an error of its row. The template
  (`LeaveBalances/OpeningTemplate`) lists the agency's types with a balance and the two years; the page says what the rules mean for an agency's start.
- Proved: the whole solution with warnings as errors; 325 unit and 304 architecture tests; the 4 of `Lva071Controls` on PostgreSQL.

## P3 — what stands

- `PayImports` (`Payroll.Process` uploads, `Payroll.Approve` applies and is never the uploader) and `BankConfirmations` (`Payroll.Approve` alone), central
  users only, on P-5's batch with Payroll's own two tables (`OPS082_PayImport`, row security forced), its `ImportStepConsumer` and the policy
  `Payroll.Import` for the pages both officers open. A line of the sheet is two rows: the pay and the account.
- The applier has one new door, `StageMigrationAsync`: a salary and a grade both given, no profile in force; the version starts on the grade's first
  day with the placeholder's unit and regime. Every other source stays closed (tested one by one).
- The bank's file verifies through the body of the verification page. «حسابات بانتظار التحقق» has its search, filters and pages: the search takes
  four characters at most, so a whole number never enters an address.
- `ImportSheets.cs` (the refused rows' file) moved to `HRManagement.Documents.Excel`, for both services.
- Found by the menu guard and repaired: P2's «طلبات نظام الخدمة» had no link in HR.Core's menu.
- Proved: the whole solution with warnings as errors; 1,328 unit and 313 architecture tests (the phase's and what it touches); on PostgreSQL the two
  scenarios over HTTP (upload, check, silence of HR.Core, application, the bank's file, the same file again, «إعادة الفحص»), the in-service list's
  two members, and the 17 of PLAN-53 and PLAN-55. The pages were not opened in a browser: P7's stack does that.
- Not yet done, for P7: the new tables of HR.Core and Payroll in `docs/TENANT_ENTITY_CLASSIFICATION.md` and its tests.

## P2 — what stands

- An employee's regime is a request of one person (`EmployeeRegimeClassificationRequest`, one open for an employee) decided by another
  (`ServiceRegimeRequests`): a first classification for up to a hundred at once, a change of a regime for one. The approval writes the record, the
  transition and the exception's end, and publishes `IEmployeeServiceRegimeSet` in one save. `/ServiceRegimeExceptions/Resolve` is gone.
- Both forms ask for the regime (the employee's, the employment record's). Nobody dismisses the exception of an employee without a regime.
- Payroll hears the event: his profile as a created employee's when he has none in force, else a new version through the applier.
- Proved: the whole solution with warnings as errors; 522 unit tests (the phase's and every guard it touches); on PostgreSQL the 4 tests of the request
  and the branch scope's 3 of HR.Core. The pages were not opened in a browser: P7's stack does that.
- The acceptance helpers send the regime with the form; `DemoPayrollPreparation` proposes with one person and approves with another. They compile;
  the acceptance run proves them.

## P1 — what stands

- `HRManagement.Documents.Excel` (template, reader), the batch and its rows (`SharedKernel/Imports`, `ServiceDefaults/Imports`), `AgencyImport` with its
  consumer, the pages, `IEmployeeCreated` v8 and the three consumers that know an import, P-13's two repairs.
- Proved: the whole solution builds with warnings as errors; the unit tests of the phase and of what it touches (218); on PostgreSQL as the application
  role 10 of 11 tests.
- **The eleventh passes only at a normal clock.** `An_upload_of_five_thousand_rows_answers_in_less_than_eight_seconds` took 10.9 s here (reading 7.1 s,
  storing 2.6 s) while the processor is held at 1.0 of 3.6 GHz by the firmware. The limit is unchanged: CI's runner decides.
- The rows are stored by one statement: through the change tracker 5,000 rows were 10,000 inserts (an audit row each) and 13.6 s.

## P0 — the start

- Preconditions pass: no other session of this project runs, PR #89's merge is `origin/main`, the tree was clean, `ssh hrm-vps` answers, the
  owner account is signed in with `gh`.
- **PR #90** is open and not green: `prodlike-identity` failed because a container ended while the stack started, and `prodlike-final` with it.
  Left alone (P-1); looked at again before the push.
- `main`'s last runs are green: no fix PR is needed.
- The machine: 11 GB free on the disk (96 %). Enough to build and test, not enough for an image build (15 GB): freed before P7 as P-2 says.

## The demo before this plan (read-only, numbers only)

Running tag `bd42937319b5` (a commit of `origin/main`), 36 GB free. Units 32 with one root `ROOT`, 32 unit versions, one agency. Employees 500
(425 active). Open employment records without a regime 0; open regime exceptions 0. Logins 500, all without a provisioning status and without a
Keycloak user; directory entries 500. HR.Core migrations 99.

## The readings the design rests on

- **One creation, two callers.** `EmployeeIntegrationService.CreateEmployeeWithEventAsync` saves by itself and publishes once per employee. The import
  needs the same writes for 500 at a time, so the method splits into a body that stages and the form's save.
- **The regime's services save by themselves** (`ApplyTransitionAsync`): the approval needs one save, so it gets a staging body too.
- **The provisioner** saves each unit (its path needs the parent's), writes no version, clears no cache, and publishes every unit of the agency.
- **The payroll's gate** reads the open records without a regime and the open exceptions of the asked employees, straight from the tables: an open
  request must therefore never resolve or open an exception before the approval.
- **`PayProfileChangeApplier`** accepts an activation from `ContractActivated` only and does not check a salary's bounds for an automatic source: the
  import checks the bounds itself and the applier checks its two extra conditions.
- **`VerifyBankAccountHandler`** opens a transaction and its rules clear the change tracker on a conflict: the bank's file needs a body per account.
- **Who hears `IEmployeeCreated`:** IDCard (draft), IT.Infra (ticket, then the directory's entry; a failure is kept on the ticket only) and
  Auth.Directory (the login and its Keycloak user) must know an import; the other seven work as for a hire.
- **The export job** (`IExportJobRequested`, `ServiceKey`) is the model of the step's message.

## Decisions

(none beyond the prompt's)

## Open issues

(none)

## Stood still

(nothing)
