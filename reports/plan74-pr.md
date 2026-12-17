# PLAN-74 — a real promotion: the grade from its source, eligibility from the legal pack, one effect in Payroll and in HR.Core (MOV-C, G-MOV-05, the promotion's part of G-MOV-15)

**What was wrong.** A promotion changed nothing: the request carried two typed numbers for the grades (never compared with the
employee's real grade, and of another type than Payroll's grade codes), its eligibility rules were loaded and never applied, no
position was taken, Payroll never consumed the final event, and HR.Core only added a line to the employment record's notes. A
promotion and a delegation could be neither rejected nor cancelled; a delegation's end reached no one.

**What changes.**
- **The grade from Payroll** (P-4, D-MOV-3): the form reads the employee's grade in force (`api/internal/movement-pay-preview/grade-standing`)
  and offers the higher grades of the scale in force («higher» by the scale's value); the request carries `FromGradeCode`/`ToGradeCode`.
  The grade is read again at the approval, the execution and Payroll's step — a grade that moved refuses by name. Requests recorded
  before this plan (no grade code) are refused at a decision and recorded again.
- **Eligibility from the legal pack** (P-5, D-74-1): the employee's regime in `docs/syr/service-regimes.json` (`promotion_rules`): whole
  months in the grade up to the decision's date (from an applied change in Payroll, otherwise from the hire date, said so on the page),
  and a free funded position of the target grade in the employee's unit or above where the regime asks for one. Every failed check is
  shown with its measure and its source; a service that does not answer refuses. A hook (`IPromotionEligibilityCheck`) for PLAN-76.
- **The position** (P-6, D-74-2): held at the approval through the outbox (HR.Core: the nearest free position, under the position's
  row lock and two unique indexes — one hold per request, one held row per position); «free» is defined once and read by recruitment,
  separation, reinstatement and the promotion. Occupied at the execution with the old position vacated; released by a rejection or a
  cancellation. A held position can be neither requisitioned nor frozen.
- **One effect** (P-7, P-8, D-74-4): the execution starts a saga whose only party is Payroll; Payroll applies through PLAN-73's
  `MovementPayEffectService` (one row per attempt under its unique index, the base never lowered, the bounds, the first open month, the
  pending difference reported and not paid, applied only when it matches the approved estimate); `IPromotionExecuted` v2 then marks the
  request executed and HR.Core records the grade, the step and the decision's date (no notes line). A fault or a timeout opens an
  intervention; a cancel compensates Payroll once and never overwrites a later change.
- **Reject and cancel** (P-10): a promotion and a delegation, each with a required reason stored with who and when, through the guard;
  the approver rejects, the recorder cancels; a hold is released. An executed promotion — or one Payroll has applied — is not cancelled.
- **The delegation** (P-9): a structured record in HR.Core and `IDelegationEnded` (on its close and on the cancellation of an active one).
- **Contracts by addition** (REL-004): `IPromotionExecuted` v2; earlier versions are received and counted, never applied.

**Proof.** Unit (the grade rules, the eligibility and its sources, the estimate, the states, the execution's blocking rules), PostgreSQL
as the application roles (the hold and its races, the occupancy, the records, the effect; the baseline's empty promotion reproduced
first, now one tuple of grade, pay and positions), HTTP with service tokens, the saga on MassTransit's harness, and AC-MOV-74a..g on the
production-like stack beside the movement, payroll and separation classes. An independent review's findings were fixed with tests.

The demo has no promotion (none executed before this plan: nothing to correct) and no free position in any grade today.

Details: `reports/plan74-final-report.md`, `reports/plan74-baseline.md`, `reports/plan74-progress.md`.

🤖 Generated with [Claude Code](https://claude.com/claude-code)
