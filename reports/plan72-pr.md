# PLAN-72 — a correct conflict gate for employee movements (MOV-A, G-MOV-03, the «one open request» part of G-MOV-14)

**What was wrong.** `MovementWorkflowRules.HasConcurrentMovementConflict` counted any other transfer approved **or executed** as a
conflict, with no dates, from the beginning of time, at three execution points only, for three kinds of five, without the employee's
status and without a lock: an employee transferred once could never be moved again.

**What changes.**
- **One definition of an open movement and one table of conflicts** (`MovementConflictRules`, D-72-1, D-72-2) for transfer,
  secondment, loan, delegation and pending promotion: an executed transfer is finished; a conflict is an overlap of periods between
  open movements; the answer is a list of Arabic reasons naming the other movement's kind and reference. The old gate is removed.
- **One guard** (`MovementConflictGuard`) for every change of a movement's state — each approval, execution and activation of the five
  kinds, the saga's end and the compensation's reopening — inside one transaction: `pg_advisory_xact_lock` per agency and employee,
  re-read, the employee's eligibility, the open movements and the table, the change and its outbox messages, commit. An architecture
  test fails any opening state change outside it.
- **The database's last word** (migration `MOV072_OneOpenTransfer`): one approved-not-executed transfer per employee (partial unique
  index) and no overlapping period of a temporary kind (exclusion constraints; `btree_gist` created by the administrator's bootstrap).
- **The employee's status from its owners** (D-72-3, D-72-4): HR.Core `GET api/internal/employees/{id}/movement-eligibility` and
  HR.Contracts `GET api/internal/employees/{id}/open-separation`, each under its own policy for `svc-hr-movements` alone (new scope
  `hr-contracts.lookup`, audience `api-hr-contracts`, in the wiring matrix and the realm render); 5-second timeout, no cache; any
  failure refuses with «تعذّر التحقق من حالة الموظف».
- **The approver sees it first:** a panel on the five details pages (conflicts with links, «خارج نطاقك» outside the caller's scope,
  the employee's refusal reasons, a leave's notice).
- **A read-only report** of the requests the old gate held (`scripts/mov072-blocked-report.ps1`), nothing re-executed.

**Proof.** Unit (the whole table, the client's failures, the policies, the panel's scope), PostgreSQL as the application role (two
decisions at once — the lock proven by a mutant without it; the constraints; no trace after a refusal; the migration as a non-superuser
owner on demo-shaped data), HTTP with signed service tokens, and AC-MOV-72a..f on the production-like stack (with HR.Core stopped in its
own isolated class). AC-06, AC-IAM-50 (now cancels what it approves), AC-MSG-40 and the AC-IAM-50 server check pick employees by the new
definition. The wiring matrix's scope-count pin (Ops039, AC-OPS-39a) is 10 with the new scope, as PLAN-42 raised it for its own.

Local results: the unit suite whole (P4) and the plan's filters after the review's fixes (308); architecture 447; Testcontainers step 422 + 1 skipped (the Ops039 pin fixed,
10/10 after); the production-like stack in P-10's order — AC-MOV-72a..f 6/6, the outage class alone, the movers before and after green.

Details: `reports/plan72-final-report.md`, `reports/plan72-baseline.md`, `reports/plan72-progress.md`.

🤖 Generated with [Claude Code](https://claude.com/claude-code)
