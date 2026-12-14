## PLAN-71 (LVA-B, and what is left of LVA-A): leave balances at an agency's scale

Specification: `docs/acceptance-plans/execution/PLAN-71-AGENT-PROMPT.md` (no plan file exists). Progress and decisions:
`reports/plan71-progress.md`; baseline: `reports/plan71-baseline.md`; final report: `reports/plan71-final-report.md`.

### What changes

- **One ledger for every movement of a leave balance** (`LeaveBalanceEntries`, forced row security): `LeaveBalanceLedger` is the only
  writer of `TotalEntitlement`/`Used`, inside its caller's transaction, never overdrawing; `Lva071LedgerArchitectureTests` fails any
  other writer. The migration writes each existing balance's opening and used days as lines (as the migrator under `FORCE`,
  re-runnable). A daily reconciliation counts balances that differ from their lines; nothing corrects them automatically.
- **A balance for every employee without typing:** at hire (`IEmployeeCreated` v7 carries the service start) in proportion to the
  hire date (entitlement × days served ÷ days of the year, floored); a daily job inside `TenantScope.RunForEachAsync` opens the year
  (and the next, 31 days ahead) for every employee in service, can run twice, and names whom it refused. The Create page has no number
  and makes open years only. The year's closing writes nothing while `CarryOverMaxDays` is empty.
- **Corrections by two people:** an adjustment with a reason, approved by another person within a ceiling; an opening file per agency
  and year — a dry run naming every faulty line, then the same file applied by another person, in one transaction, keeping the days
  the system itself approved.
- **Types without a balance** are measured by their policy's limits (per request, per year under an advisory lock), not by code.
- **An approval completes only its own request's transaction.** Lists filter, scope and page in the query; «بانتظار اعتمادي».
- **Old broken requests** are shown in an integrity report and repaired one by one by two people.
- **The settlement agrees with the accrual** for a first year; a whole-year balance is computed as before.

### Evidence (local, this machine)

- Unit filters 333/333, architecture 447/447, the full Testcontainers step 414 + 1 (the migrator image's test, run apart: pass).
- Three fresh production-like stacks: journey; AC-LVA-71 8/8 (after AC-LVA-57, AC-POL-49, AC-SEP-60/61, AC-INT-37, AC-MSG-40,
  AC-SEP-60 sweep, AC-OPS-69, AC-OPS-39, AC-15, AC-16 — all green); AC-SEP-63; AC-PAY-59 (cycle); AC-SEP-64 (settlement, its year
  before by a two-person opening file). At each stack's end: the reconciliation zero in every agency, every employee in service with
  an annual balance of 2026 and 2027, no missing-agency sample.
- One independent review: 2 high and 4 medium findings fixed with tests; the rest recorded as open issues.

🤖 Generated with [Claude Code](https://claude.com/claude-code)
