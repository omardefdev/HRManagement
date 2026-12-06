## PLAN-64: the final settlement — explainable, approved by another, paid by order

**What changes**
- **Inputs:** HR.Core's service record over a new S2S endpoint (hr-contracts, payroll); the execution freezes the service start, the
  interruption days and the prorated leave balance on the separation record and sends them on the saga's messages (v4).
- **Rules in the framework version:** `EosRule` per service regime and separation type, in the packs (`eosRules[]`; a new
  `law53-interim.json`), fingerprint v3 for a version with rules; the legacy v1 versions gain the packs' interim rules (STR-002
  exceptions, incl. the new `EX-STR2-LAW53-UNCERTIFIED`). The version governing the **effective date** decides; no rule faults the party.
- **One calculator** with explained lines (the last unpaid days, leave payout, gratuity, recovery of what was paid past the date, the
  advances once — marked so no later run, nor a rehire's, takes them again); a negative net is a receivable.
- **Governance:** no typed settlement (`Create` and `MarkPaid` removed); recalculation (reason), approval and payment request by different
  people; held until the separation's clearance closes, or the estate is known; legacy settlements read-only.
- **Payment only by order on PLAN-58's path:** a run-less final-settlement batch with one order to the verified account, sent by
  `process`, acknowledged and settled by two people; `Paid` only from that settlement.
- PLAN-63's follow-ups (compensation of the new statuses and marks, the rehire's previous episode), a read-only legacy report.

**Proof:** AC-SEP-64a..i (required, a stage job of its own, `prodlike-settlement`); unit, architecture, integration (Testcontainers)
suites; `scripts/sep064-validate.ps1 -SelfTest`; the golden cases for the legal and payroll signatures in
`docs/fun-separation/sep064-golden-cases.md`. Details: `reports/plan64-final-report.md`.

**Notes for reviewers:** the batch's and order's run and salary line are now nullable (every reader adapted); AC-MSG-40e's synthetic
separation (no snapshot) now faults Payroll's party into an intervention instead of closing a seeded employee's pay profile.

🤖 Generated with [Claude Code](https://claude.com/claude-code)
