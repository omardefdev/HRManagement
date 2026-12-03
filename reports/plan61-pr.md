# PLAN-61 — one catalog of separation types per regime, and one entry to ending a service (SEP-B)

**The catalog (v2 `separation_rules` in `docs/syr/service-regimes.json`):** each regime lists its types — law50, special_banking and
special_judiciary seven (with `death`), law53 eight (`contract_end`) — each with its notice (resignation 30 days, 60 in the judiciary),
approval path (sensitive for disciplinary and judicial), evidence, legal source and status `ApprovedInterim` (no article invented).
`SeparationTypeCatalog` judges a record at creation (with the notice), submission (with the evidence) and execution, fail-closed; the
screens list the employee's own types (`SeparationRecords/AllowedTypes`).

- **One entry to a terminal status:** `TryChangeStatus` takes a required `StatusChangeSource`; Terminated, Retired, Resigned and
  Deceased come only from `SeparationCompletedConsumer`. The employee edit page offers none and refuses one with the wizard's link; a
  correction that sets one is refused; HR.Health's events set none. A Roslyn architecture test reads every call and write.
- **Every inbound source opens one Draft** with its source and reference (a partial unique index): an approved dismissal from
  Compliance (new consumer), a medical committee's retirement, a resignation, a judgment. Permanent refusals are counted
  (`separation_inbound_rejected`), the others retried; an open record takes the reference.
- **G-ER-02 contained:** Payroll no longer deactivates a pay profile on discipline. `api/payroll/disciplinary-deactivations` lists
  what it deactivated before; a payroll approver restores one by one with a reason (never automatically, never after the separation
  reached Payroll, 409 while a calculation is pending or running). `scripts/sep061-disciplinary-profiles.ps1`.
- **G-ER-03 contained:** a legal case's close publishes nothing; `SEP061_CancelEmptyEmployeeSeparations` cancels any record with an
  empty employee (none on the stacks or the demo). Both migrations proved as the migrator under forced row security.
- **Found on the way and fixed:** the employee edit page never showed the status refusal; the committee report form never saved (a
  non-nullable navigation); the deactivation script counted any list as one entry.

**Acceptance:** AC-SEP-61a..h, required, prod-like `main`. Locally on the prod-like profile: 8/8 twice on one stack, the rest of
`main` 94/94 after them, the isolated classes alone (AC-SEP-60i, the journey, AC-INT-37, AC-MSG-40, AC-WF-46), s2s42 (42i needs
`kubectl`), leastpriv 9/9; Testcontainers 349 (+1 skipped). One independent review; nine of its ten findings applied. The prod-like
job's limit is 65 minutes (QA-066).

Details: `reports/plan61-progress.md`, `reports/plan61-final-report.md`.

🤖 Generated with [Claude Code](https://claude.com/claude-code)
