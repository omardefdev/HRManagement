# PLAN-73 — a movement's pay effect, applied once, through the salary-change applier (MOV-B, G-MOV-04, G-MOV-12, Payroll's part of G-MOV-07)

**What was wrong.** A transfer's pay effect was applied twice: Payroll's party step in the saga and the final `ITransferExecuted`
event each raised the base in place and each made one-off payments (on PostgreSQL: +100,000 instead of +50,000, and four adjustments
of 100,000 in all); a secondment paid an allowance twice; a compensation undid nothing. The amount applied was typed by the executor
(or on a free «financial impact» page), and no one saw the effect before approving.

**What changes.**
- **One point of application** (`MovementPayEffectService`): the saga's party step alone, through PLAN-53's applier — one dated
  version of the pay profile, the source «نقل», the request as its reference (`TransferRequest:{id}`). The final events only check
  and count a missing row (`movement_pay_effect_missing_total`). No movement makes a `PayrollAdjustment`. An architecture test fails
  any second path.
- **One row per request** (`MovementPayEffect`, migration `MOV073_MovementPayEffects`, forced row security): a unique index on
  (agency, kind, request) — a redelivery, a resume's resend or two deliveries at once find the row and change nothing.
- **The rule** (D-MOV-5): the new base is the larger of the current base and the target grade's scale value (a transfer never lowers
  it), within the grade's bounds; no allowance; a secondment pays nothing (D-MOV-6).
- **The date** (P-6, D-MOV-8): the version starts on a month's first day after any month settled for the employee; the days before
  are a pending difference in a new report («الفروق الرجعية المعلّقة», `GET api/payroll/movement-retro-pending`), never paid here. A
  month's run now reads the version in force in that month (a month before a transfer's version reads the one it replaced).
- **The estimate before the approval** (P-8, P-9): HR.Movements asks Payroll (`api/internal/movement-pay-preview`, a new service
  scope for its client alone); the approver sees it in the decision panel; it is stored with the approval and recomputed at the
  execution — a different result refuses Payroll's step by name. The execution has no amount field; the free page is gone (404).
- **The compensation** (P-7): one reverse change, once; refused by name when the profile changed since (a newer version or a request
  on the transfer's version) or a month from the start is settled. A cancel compensates Payroll whenever its step was sent.
- **Contracts by addition** (REL-004): the decision's date and the target grade on the party commands and the final event; earlier
  versions are still accepted, their amounts ignored and counted. `IMovementPayEffectApplied` feeds HR.Movements' read model.

**Proof.** Unit (the rules, the service, the compensation, the run's version selection, the estimate, the architecture rule), PostgreSQL
with Payroll's real consumers as the application role (the doubling reproduced first, red on main; idempotency; the run's snapshot of
a closed version), HTTP with signed service tokens, and AC-MOV-73a..f on the production-like stack beside the movement and payroll
classes (41/41 on one stack; AC-PAY-59 and AC-SEP-64 on their own stacks). An independent review's nine findings were fixed or
documented; the stack found one more (the run's snapshot text), fixed with a PostgreSQL test.

The demo: no movement ever wrote to pay there (no movement adjustment, no transfer snapshot, no executed transfer; the secondment
percent is 0.00) — nothing to correct.

Details: `reports/plan73-final-report.md`, `reports/plan73-baseline.md`, `reports/plan73-progress.md`.

🤖 Generated with [Claude Code](https://claude.com/claude-code)
