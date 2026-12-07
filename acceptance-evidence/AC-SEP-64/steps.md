## 64a

1. M0 (D-PAY-22 on prodlike-settlement): its regular run created first; two copies hired by AC-HCM-29's path from M0's first day;
   a's employment record 2006-03-01 → the day before M0 (HR.Core's form, central-a); a's advance of 30 000 (a-contracts-maker,
   a-contracts-checker) → six installments by Payroll; the first three due on M0's first day (the named allowance); a's
   annual entitlement of 30 days for the effective year and the year before (LeaveBalances, a-contracts-maker).
2. M0 calculated, approved, reviewed and posted (payroll-processor, payroll-approver, a-payroll-approver-2, the auditors,
   a-payroll-poster): the copies' lines in it; three installments applied.
3. a resigned (notice exception) with an effective date in M0+1, executed by a-contracts-checker → Completed.
4. Payroll's party: a settlement whose inputs are the execution's snapshot (service from 2006) and whose lines equal those computed
   here from the governing law50 version's rule and the inputs; PayrollSettled's evidence eos:{settlement}.

## 64b

1. Fixture: a copy of a-leaver-53 (its own record classified law53, no contract); an employment record 2019-01-01 → the day before
   its hire date (central-a).
2. Its EndOfContract (today) approved, decided, notified and executed by a-contracts-checker → Completed.
3. Payroll's party: the governing LAW_53_2021 version's law53 rule (tiered), the service from 2019; the lines equal those computed here
   (each tier's years, its rate, the copy's base salary — its pay profile is the placeholder a copy with no contract has).

## 64c

1. Fixture: a copy of a-leaver (law50); an advance of 100 000 filed by a-contracts-maker and approved by a-contracts-checker →
   Payroll's installments.
2. Its Termination (today) executed by a-contracts-checker → Completed.
3. Payroll's party: the lines computed here; net < 0 → NetPayable 0, ReceivableAmount = −net, one EmployeeReceivable of that
   amount; every installment marked by the settlement.

## 64d

1. M0 as AC-SEP-64a's (one month for both, posted in full).
2. d resigned (notice exception) with M0's 20th as its effective date, executed → Completed.
3. Payroll's party: FinalPay 0 (M0 paid him past the date), OverpaymentRecovery = the posted line's gross × the working days after the
   date ÷ M0's working days (the version's days and holidays), computed here; the posted line's gross read from the run.

## 64e

1. Fixture: a copy hired by AC-HCM-29's path from the previous month's first day (its last days unpaid: a net to pay); its verified
   account (payroll-processor registers, payroll-approver verifies); its custody (PLAN-62's CustodyAsync).
2. Its Termination (today) executed → Completed, the clearance Open → the settlement held «بانتظار براءة الذمة».
3. payroll-approver approves it on its page (its stage Approved, still held); a-payroll-poster's request → refused with the hold.
4. The custody returned (a-logistics-maker) → Closed → the settlement Approved; a-payroll-poster's request → accepted: one batch,
   one order of the net payable to the verified account.
5. a-payroll-poster processes and acknowledges; asks the settlement with the statement; payroll-approver decides → Paid.
6. Negative: a second copy terminated → Draft; a-payroll-multirole (every payroll role in one token) approves it, then asks its
   payment → both refused by Payroll's conflict check (D-PAY-20: such a token passes no financial act, 403); nothing changes.
   The application's own rule behind it (the approver never asks the payment) is Sep064PaymentPathTests' and the state tests'.

## 64f

1. Fixture: a copy of a-leaver, terminated today → its settlement Draft (no clearance item: Closed).
2. GET and POST ui/payroll/EndOfService/Create (with amounts) → 404; POST ui/payroll/EndOfService/MarkPaid/{id} → 404.
3. a-payroll-multirole (every payroll role in one token) recalculates it with a reason → 403, then approves it → 403 (D-PAY-20:
   such a token passes no financial act); nothing changes.
4. payroll-processor recalculates it with a reason → revision 2, recalculated by him (HR.Core's service record read again);
   his approval → 403 (the recalculator holds no approval); payroll-approver, another person, approves → Approved.

## 64g

1. Fixture: a copy of a-leaver. The governing LAW_50_2004 version of today (PLAN-54's order) read; its law50 rules for «*» and
   Termination re-keyed (the named allowance, reversible).
2. Its Termination (today) executed → the saga AwaitingIntervention: Payroll's party faulted with the missing rule's message; an
   open intervention; no settlement; PayrollSettled not completed.
3. Cleanup (finally): the rules' keys put back; the intervention resumed by a-contracts-checker → the settlement made →
   Completed, its evidence eos:{settlement}.

## 64h

1. Fixture: a copy of a-leaver with an approved advance (Payroll's installments, none applied).
2. Its Retirement (today) executed → Completed; its settlement takes every installment (marked by it).
3. Rehired on PLAN-63's path (an accepted application, central-a links him, the hire through its saga) → Active, a new pay profile
   from his new start.
4. The regular run of the month of that start (rule rehire-month) created and calculated by payroll-processor: his line is in it,
   none of the installments applied by it, no advance recovery among his line's components; then the run cancelled.

## 64i

1. Fixture: a copy of a-leaver; its Death (today) with the certificate's number and date, executed → Completed.
2. Payroll's party: the law50 Death rule — PayeeKind Estate; the settlement OnHold «بانتظار حصر الإرث».
3. payroll-approver approves it (its stage Approved, still held); a-payroll-poster's payment request → refused (the estate's).