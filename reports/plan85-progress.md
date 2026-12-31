# PLAN-85 — progress

Started (UTC): 2026-12-31T22:27:43Z

## Status

| Phase | State |
|---|---|
| P0 — start | done |
| P1 — the contract | in progress |
| P2..P8 | not started |

**Next step:** P1.1, the two attributes in `HRManagement.SharedKernel/Input`, then the filter, the tag helper and the script.

## P0 — what was read

- Preconditions pass: no other session of this project works (PLAN-82's is idle); PR #91's merge is `origin/main` (`42613054`); `ssh hrm-vps` answers;
  the owner account is signed in with `gh` (the active account cannot push: a token per command). The plan file and UX-005 are not in the tree: the
  prompt is the specification.
- The tree held two uncommitted edits of an earlier session, both of this plan's list: the register's rows of PLAN-81 and PLAN-82 (approved by the owner)
  and their «Done» lines in the deferred list. They are the first commit.
- `main`'s last scheduled `ci` run (2026-12-31) is green: no fix PR.
- The machine: on battery at 58 % at the start, 7.7 GB free on the disk (15 GB are needed before the images, P-2), load 2.
- **The recount** (`artifacts/plan85/recount.py`, 99 text fields by name): nothing beyond P-7 and P-9. `LegalReferrals.ReferredTo` is the name of an authority,
  `CodePolicies.parentCode` is PLAN-88's.

## The demo before this plan (read-only, numbers only)

Running tag `5f709ad3fafd` (a commit of `origin/main`), 25 GB free. Employees 500.

| Page | Values that name nothing in their list |
|---|---|
| Qualifications (HR.Core) | 999 of 999: `SEC` 500, `UNI` 333, `MSC` 166 — right at once when the demo's patch adds the three codes |
| Employment records, position's code | 647 of 647 name no funded position |
| Permissions, devices (IT.Infra) | 0 of 200, 0 of 200 |
| Tickets, reporter / assignee (IT.Infra) | 3 of 3, 3 of 3 |
| Legal cases, assignee (Compliance) | 2 of 5 |
| Complaints, assignee / protected reporter (Compliance) | 18 of 25, 4 of 4 |
| Findings with an audit's id (Compliance) | 15 rows carry one |
| Payroll alerts, owner | none set |
| Receipts, receiver (Admin.Logistics) | 1 of 1 |
| Commencements, notifier (HR.Contracts) | 0 of 100 |
| Deductions, type (Payroll) | 500 rows, each a code of `DeductionTypes` (10 codes); none a system's word, none free text |

## Decisions

- **An optional field is not filled by itself.** P-4 says that a single option that fits is chosen at once. For a field that may stay empty (a
  transfer's target regime, a record's position) that would write something nobody chose, so it is done for required fields, and where P-10 names it.

## Open issues

(none)

## Stood still

(nothing)
