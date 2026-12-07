# PAY-004 — Treasury Liquidity, Partial Disbursement & Arrears Ledger

**Card:** PAY-004
**Status:** Blocked — no live evidence (D-V1-1, PLAN-65). The arrears ledger and the partial disbursement are in the code (below);
paying arrears in a later cycle, the tax of a settlement and a reconciliation report are not (PAY-I, wave 2). No live acceptance run,
CI-linked output or named signature closes the card.
**Priority:** P1-National / L
**Owner:** Payroll + Treasury + Legal

## Overview

The card's aim is the reality of constrained public treasury funding: when a payroll cycle cannot be fully funded, a partial disbursement by legally authorized priority rules and a per-person arrears ledger, with catch-up payments that reduce the arrears without paying twice. **In the code today (PLAN-65):** the funding decision and the partial disbursement (PLAN-58, `AC-PAY-58`) and the arrears ledger entry (`Payroll.Domain` `ArrearsLedgerEntry`, below). Paying the arrears in a later cycle, and its tax, insurance and reconciliation, are not built (wave 2, PAY-I): see "What is not done".

## Arrears Model

### ArrearsLedgerEntry (what the code has)

Each arrears row is an `ArrearsLedgerEntry` in `src/Services/Payroll/Payroll.Domain/Entities/ArrearsLedgerEntry.cs` (table
`ArrearsLedgerEntries` in `payroll_db`). PLAN-65 deleted the unused model of the same name that `SharedKernel/Payroll/` held: nothing
referred to it, and its fields and states were not the ones the payroll uses.

| Field | Type | Description |
|-------|------|-------------|
| `Id`, `TenantId`, `CreatedAt`, `UpdatedAt` | — | From `AuditableEntity` |
| `EmployeeId` | Guid | Person owed |
| `PayrollRunId` | Guid | The run whose posted batch was partly funded |
| `OriginalAmount` | decimal | What the employee was entitled to in that run |
| `PaidAmount` | decimal | What was funded and paid |
| `ArrearsAmount` | decimal | `OriginalAmount - PaidAmount` |
| `Reason` | string? | Why the row was opened, or why it was voided |
| `CurrencyEra` | string | `SYP-new` by default |
| `Status` | `ArrearsLedgerStatus` | Pending / PartiallyPaid / FullyPaid / Voided |
| `SettledByBatchId` | Guid? | The batch that settled it, when one does |

### Invariants the code holds

- `PaidAmount + ArrearsAmount = OriginalAmount` after every change (`ApplyPayment`, `TryManualUpdate`).
- A voided row is neither paid nor adjusted (`VoidForReversal`, PLAN-58: the reversal of a run whose funded batch never left).
- A manual change of amounts needs a second person (`TryManualUpdate` refuses the same actor); through the API it is a request an
  approver decides (PLAN-58, below).
- The employee sees the entitled, paid and arrears totals (`ArrearsSettlementService.GetBalance`, used by `EssController` and
  `ArrearsController`).

## Disbursement priority

The order in which a partial funding pays is the pinned framework version's `DisbursementPriorityRules` (PLAN-54's legal framework;
`FundingRules.ForRunAsync` in `CreateFundingDecisionCommand.cs`), not an operator setting.

## What is not done (wave 2, PAY-I)

- **Paying arrears in a later cycle.** `ArrearsSettlementService.Settle` describes what a settlement would pay; it saves nothing and
  sends nothing (its own summary). When it is built, the money leaves through `PaymentBatchIssuer` like every other payment.
- **Tax and insurance of a settlement, and a reconciliation report over cycles:** not in the code.

## Dependencies

PAY-002, PAY-003, EXT-003, EVD-001, SYR-004, SYR-005, SYR-011

## Artifacts

- `src/Services/Payroll/Payroll.Domain/Entities/ArrearsLedgerEntry.cs`, `Payroll.Domain/Enums/ArrearsLedgerStatus.cs`
- `src/Services/Payroll/Payroll.Application/Services/ArrearsSettlementService.cs` (the balance; the settlement is described only)
- `scripts/pay004-validate.ps1`, `Pay004ArrearsTests` (unit: the entity's rules and this document)
- The behaviour through the API on a stack: AC-24 (the funding decision and its arrears) and AC-PAY-58a (prod-like)

## PLAN-58: holds per employee, and arrears on a reversal

- **A partial disbursement is a funding decision on a posted batch** (`POST api/payroll/payment-batches/{id}/funding-decisions`,
  `Payroll.Approve`, once per batch). Its approved amount is spread over the orders by the pinned framework's priority rules; the unfunded
  part becomes arrears rows and `PaymentBatch.ArrearsAmount`. `POST api/payroll/runs/{id}/partial-disburse` is gone.
- **A held employee holds back nobody.** His order stays `Held` with its reason and keeps its funded amount; the others are sent. After a
  four-eyes release (or, for `NO-ACCOUNT`, a verified account) `submit-held` sends it alone by a supplementary bank file.
- **Arrears on a reversal:** the reversal of a run whose funded batch never left voids the batch and its arrears rows
  (`ArrearsLedgerStatus.Voided`, `ArrearsLedgerEntry.VoidForReversal`); a voided row is neither paid nor adjusted.
- **An arrears row's manual adjustment is a request** (`POST api/payroll/arrears/{id}/adjustment-requests`, the processor) that an
  approver decides; never one person's act.
