## PLAN-82 — an agency brought in from Excel files (OPS-G)

- **Three templates, each read by the service that owns its data:** human resources bring the units and the employees, Payroll the salaries and the bank accounts,
  Contracts the opening balances. HR.Core never holds a salary or an account.
- **A dry run, then a second person.** Every row is checked before anything is written, and the refused ones are named with their reason. Whoever uploads
  a file never applies it. The same file again adds nothing. The file is not kept, and its rows' content goes when the batch ends.
- **Pay and accounts:** a salary enters by the one applier, from the day of the grade; an account waits, and one act verifies the accounts against the
  bank's own file. Whoever left between the check and the application is not put on the payroll.
- **A service regime takes two people,** also when it changes, and is asked for with every new employee; Payroll is told.
- **Accounts in stages:** a login name a person can type, provisioned by unit, and a card with a first password shown once and stored nowhere. An import makes
  no ticket, no card request and no Keycloak user that the file did not ask for.
- **A signed reconciliation:** what the file held beside what each service received, on a page and as a PDF, signed by the HR director, never by the uploader.
- **The agency's name and logo** on every page and official document, a first-setup script that says what is missing, and a guide in Arabic.
- **AC-OPS-82a..f** in a job of its own (`prodlike-import`): 120 units and 2,000 employees. Six migrations; two scopes for `svc-hr-core`; no new role.
- **Carries PR #90** (`fix/stage-wait-deadline`: a stage waits for the other stages by its own limit), still open when this was pushed; its branch is untouched.

Report: `reports/plan82-final-report.md`. Guide: `docs/runbooks/agency-import.md`. Rollback: `docs/OPS_VPS_SINGLE_HOST.md` (PLAN-82 section).

🤖 Generated with [Claude Code](https://claude.com/claude-code)
