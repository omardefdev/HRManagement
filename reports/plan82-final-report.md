# PLAN-82 — final report (OPS-G: an agency brought in from Excel files)

The plan file `docs/acceptance-plans/PLAN-82-…` was **not in the tree**: the agent prompt (`docs/acceptance-plans/execution/PLAN-82-AGENT-PROMPT.md`)
was the specification.

## For the owner

**What you do now:** nothing to run.

**The rules as built, for your word:**

- **Three templates by three offices, and a second person for each** (D-OPS-7). Human resources bring the units and the employees, Payroll the salaries and
  the accounts, Contracts the opening balances. Whoever uploads a file never applies it, the administrator included.
- **What a row must have:** the national number (eleven digits), the first and the family name, the sex, the birth date, the hire date, the unit, the job,
  the regime, the grade and the day it was given. A hire before the age of fifteen and a person whose service ended here are refused; an age over
  sixty is a warning.
- **The bank accounts come in «بانتظار التحقق»** (D-82-1). One act verifies them against the bank's own file, with the letter's reference; whoever
  registered an account never verifies it, and a holder's name that differs stays for a person to look at.
- **The pay is approved by the file's second person,** and the import ends with a signed reconciliation (D-82-2).
- **A service regime takes two people, also when it changes,** and is asked for with every new employee (D-82-3).
- **Login accounts come in stages** (D-OPS-8): a name a person can type (`e1000001`), a card with a first password shown once and stored nowhere. Whoever has
  chosen his own password gets no card.
- **The «HR director» who signs** is a holder of `hr-management-approver` or the administrator, and never the uploader or a delegate.
- **The agency's name and logo** come from the deployment's settings (D-OPS-3).

**What an agency needs before its first file** (`docs/runbooks/agency-import.md`; `scripts/ops082-first-agency.ps1 -CheckOnly` says what is missing):

1. its name and its logo, set by the server's operator;
2. two people in human resources and two in Payroll, with their roles;
3. the salary scale in force, with its grades, and the published legal framework;
4. the jobs' catalogue, each job with its grade;
5. the templates taken from their pages on the day they are filled: their lists are the agency's own.

## What was built

- **P1 — the files, the batch, the units and the employees.** A reader and a template that share one definition; a batch that is checked, applied in steps by
  messages and can stop and go on; units before employees, parents before children; the same writes as the employee's form, 500 at a time.
- **P2 — the regime by two people:** a request for up to a hundred employees, another person's approval, and Payroll told by an event.
- **P3 — Payroll's file and the bank's:** a salary through the one applier from the day of the grade, an account that waits, and the bank's file that verifies.
- **P4 — the balances** from a sheet with the national number, which is hashed when it is read and kept nowhere.
- **P5 — the logins:** deferred by an import, provisioned by unit, the cards, and the roles that nobody holds.
- **P6 — the reconciliation** (page, PDF, signature), the agency's name and logo on every page and document, the first-setup script and the guide.
- **P7 — AC-OPS-82a..f** in a job of its own (`prodlike-import`) with a made-up agency of 120 units and 2,000 employees; a review and its fixes.

**How long 2,000 employees took** (one production-like stack on a notebook): the check of the file 6 s; the application of
the units and the employees 230 s, and every service had all of them when it ended; the pay file's check 8 s and its application 43 s; the opening balances
14 s. The first run was far slower (two events a second, about twenty minutes): a step of an import kept what it had written on the context that then sent
its events one by one. That was a defect of this plan, found on the stack and repaired in it.

**What the two reviews changed.** The independent review found four defects, each repaired with a test: whoever left between the pay file's check and
its application was put back on the payroll; a closed employment record, opened again, gave a regime without a second person; the second approver of
a sensitive role could be chosen only among the first fifty logins, so an agency of thousands could not name him; a role given to a login that was
not provisioned yet was lost in silence. The reference check of AC-OPS-82 corrected three lines of the class.

## Where this prompt departed from the plan, with the outcome

- The plan file absent: the prompt was the spec.
- Three templates, each read by the service that owns its data: HR.Core never holds a salary or an account.
- A second person for every file; not through an API, a second session or the administrator's role either.
- The list of unclassified employees is the page that existed. New are the request, its approval and Payroll's being told.
- Two forms made an employee without a regime; both ask for it now.
- The event says that an employee was imported, so no ticket, card request or Keycloak user appears that the file did not ask for.
- A unit has no type in this system, and the template has none.
- The agency's name is a deployment setting; the script asks for nobody's password.
- AC-OPS-82e starts from an employment record without a regime, the only form that still makes one.
- Deferred: the funded positions and their holders, the cards people carry, contracts, the history of a service.
- No baseline report; no evidence committed.

## The older tests adapted

The tests and helpers that post the employee's form send a regime with it. The preparation of the demo's payroll and the acceptance personas propose a
regime with one person and approve it with another. The pinned lists (messages, consumers, tables, scopes, months, CI's jobs, server checks) name what the
import adds. No assertion was weakened.

## Defects seen, for later plans

- **HR.Core's unit cache** may show the old tree for up to 90 seconds after an import's units are committed.
- **The directory's «second approver»** is a name the granter types; the approver himself is not asked (G-IDA-09, older than this plan).
- **A calculation of payroll answers inside one request:** the gateway gives it 100 seconds. On the stack 3,102 lines took 15 s.

## Verified before the push

- `dotnet build HRManagement.slnx -c Release -warnaserror`: no warning, no error.
- The unit suite whole, alone: 9,120 of 9,120. The architecture project: 485 of 485.
- Integration tests, by CI's own two steps: the in-memory one 739 passed, 4 skipped as before; the PostgreSQL one 547 passed, 1 skipped, 0 failed. Two finds on the way:
  - **four tests of this plan** lacked the mark that sends them to the step with a database and would have failed in CI: marked;
  - **a mixed run is not valid:** the suites P-16 names, run in one process, failed 139 times on EF Core's limit of twenty differently configured hosts in a
    process. All of them pass where CI runs them. Run them by CI's two steps, not by one filter.
- Gitleaks over the whole history, actionlint, the forbidden files, the data policy: pass.
- CI's locked restore and its scan for known vulnerabilities: pass.
- On a production-like stack: `AcUx84ReachAndGradesTests` 4 of 4; of AC-OPS-82, a, b, c, e and f in one run on a fresh stack. **82d** failed in that run on a line
  of the test itself (it compared an employee's id with a login's). Corrected, it passed alone against the import that stack held, through a local change
  that is not in the tree. The class whole, from a fresh stack, in its committed form, is proved by the PR's run (`prodlike-import`).
- PR #90's change (`fix/stage-wait-deadline`) is merged into this branch, with its own unit tests.

## For the plans after

1. **PLAN-85:** `HRManagement.Documents.Excel` (one definition for the template and the reader) and `SharedKernel/Imports` with `ServiceDefaults/Imports`
   (batch, rows, steps, the second person) are ready for another file: a kind, a table of two and a step consumer.
2. **PLAN-86:** the login names `e…`, the provisioning batches and the cards are in Auth.Directory; a hire's login is still `u_…`.
3. **PLAN-87:** `SyntheticAgency` with `scripts/ops082-make-synthetic-agency.ps1` makes an agency of any size, with the errors asked for.
4. **PLAN-83:** the reconciliation's signature is one row a batch, kept with the numbers it was given on: a model for signing other sheets.
5. **All:** `IEmployeeCreated` v8 says that an employee was imported. A new consumer must decide what it does for two thousand at once.
