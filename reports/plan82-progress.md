# PLAN-82 progress

Started (UTC): 2026-12-31T07:48:09Z

The specification is `docs/acceptance-plans/execution/PLAN-82-AGENT-PROMPT.md` (the plan file is not in the tree, P-1). Branch
`feature/plan-82-ops-agency-import` from `65ef5ccb`. Keep-awake: `artifacts/plan82/keepawake.pid` (the lid's part accepted).

## Phases

| Phase | Status |
|---|---|
| P0 start, preconditions, readings | done |
| P1 the files, the batch, the units and the employees | done |
| P2 the regime by two people | next |
| P3 Payroll's file and the bank's | |
| P4 the balances | |
| P5 the login accounts | |
| P6 the reconciliation and the first setup | |
| P7 acceptance class, older tests, review, stack | |
| P8 release, push, server, merge | |

## Exact next step

P2.1: the request (`EmployeeRegimeClassificationRequest`), `ServiceRegimeRequests` (proposed by one, decided by another), its page, then the event and
Payroll's consumer, the two forms, the older tests that post the employee's form or use «حل».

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
