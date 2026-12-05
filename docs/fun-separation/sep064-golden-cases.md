# PLAN-64 — the golden cases of the final settlement (for the legal and payroll signatures)

> **الحالة:** القواعد كلها مؤقتة (`Interim`) باستثناءات STR-002 (`EX-STR2-LAW50-UNCERTIFIED`، `EX-STR2-LAW53-UNCERTIFIED`) حتى
> 2027-01-31 — هذا الجدول هو ما يُعرض على الشؤون القانونية والرواتب للتوقيع قبل اعتماد القواعد.
>
> **Status:** every rule here is interim (`Interim`) under STR-002's exceptions until 2027-01-31. This table is what the legal and
> payroll owners sign before the rules are ratified.

Each case is a unit test of `Sep064CalculatorGoldenTests` (`src/Tests/HRManagement.UnitTests/`): its inputs, the end-of-service rule of
its framework version (the packs' interim rules: `docs/syr/payroll-framework-packs/law50-interim.json`, `law53-interim.json`), and
the lines the one calculator (`EndOfServiceCalculator`) gives. The test `The_signature_document_holds_every_case_as_the_calculator_gives_it`
keeps this document equal to the calculation (`SEP064_WRITE_GOLDEN=1` writes it again). The acceptance class AC-SEP-64 computes each
scenario's table the same way on the production-like stack; its tables are in the PR run's evidence (folder `AC-SEP-64`).

Read a table as: the last days (one line per unpaid month, by the version's proration basis), the leave payout (the balance, capped
by the rule, × the base ÷ the rule's divisor), the gratuity (none for a regime with a pension — D-SEP-2; by the law53 tiers —
D-PAY-7), what a posted run paid past the effective date (recovered), the unapplied advance installments (once), then the net: a
positive net is payable, a negative one is a receivable on the employee (never cut to zero).

### a — law50 — استقالة نافذة 2026-05-20، خدمة من 2006، سلفة 6 أقساط سُدد منها 3

Inputs: service regime `law50`, type `Resignation`, service start 2006-03-01, effective 2026-05-20, base 750,000.00, fixed allowances 100,000.00, first unpaid day 2026-05-01, leave balance 7.51 days, clearance Open.

Rule: `law50/*` of `LAW_50_2004` v1 — gratuity None [], leave payout True (cap none — pending ratification, divisor 30), last days True, tax Exempt, payee Employee, Interim `EX-STR2-LAW50-UNCERTIFIED`.

| # | Component | Basis | Quantity | Rate | Amount |
|---|---|---|---:|---:|---:|
| 1 | FinalPay | 2026-05-01..2026-05-20 (أيام العمل) | 14 | 40,476.19 | 566,666.67 |
| 2 | LeavePayout | رصيد الإجازات 7.51 يوماً (بلا سقف — بانتظار التصديق) | 7.51 | 25,000.00 | 187,750.00 |
| 3 | Gratuity | 20.22 سنة خدمة | 20.22 | 0.00 | 0.00 |
| 4 | AdvanceRecovery | 3 قسط سلفة غير مطبق | 3 | 60,000.00 | -180,000.00 |
| 5 | AssetLiabilityInfo | براءة الذمة Open | 1 | 0.00 | 0.00 |

Service years 20.22; entitlements 754,416.67; recoveries -180,000.00; **net 574,416.67**; payable 574,416.67; receivable 0.00; payee Employee.

### b — law53 — استقالة نافذة 2026-05-20، خدمة من 2019 (أربعة عقود متتالية)

Inputs: service regime `law53`, type `Resignation`, service start 2019-02-01, effective 2026-05-20, base 600,000.00, fixed allowances 0.00, first unpaid day 2026-05-01, leave balance 12 days, clearance Closed.

Rule: `law53/*` of `LAW_53_2021` v1 — gratuity Tiered [{"upToYears":5,"rate":0.5},{"upToYears":null,"rate":1}], leave payout True (cap none — pending ratification, divisor 30), last days True, tax Exempt, payee Employee, Interim `EX-STR2-LAW53-UNCERTIFIED`.

| # | Component | Basis | Quantity | Rate | Amount |
|---|---|---|---:|---:|---:|
| 1 | FinalPay | 2026-05-01..2026-05-20 (أيام العمل) | 14 | 28,571.43 | 400,000.00 |
| 2 | LeavePayout | رصيد الإجازات 12 يوماً (بلا سقف — بانتظار التصديق) | 12 | 20,000.00 | 240,000.00 |
| 3 | Gratuity | شريحة حتى 5 سنة | 5 | 300,000.00 | 1,500,000.00 |
| 4 | Gratuity | شريحة بعد 5 سنة | 2.3 | 600,000.00 | 1,380,000.00 |

Service years 7.30; entitlements 3,520,000.00; recoveries 0.00; **net 3,520,000.00**; payable 3,520,000.00; receivable 0.00; payee Employee.

### c — law50 — دين أكبر من الاستحقاق: سلفة 1,200,000 لم يُسدد منها شيء

Inputs: service regime `law50`, type `Resignation`, service start 2024-01-01, effective 2026-05-20, base 400,000.00, fixed allowances 0.00, first unpaid day 2026-05-17, leave balance 0 days, clearance Closed.

Rule: `law50/*` of `LAW_50_2004` v1 — gratuity None [], leave payout True (cap none — pending ratification, divisor 30), last days True, tax Exempt, payee Employee, Interim `EX-STR2-LAW50-UNCERTIFIED`.

| # | Component | Basis | Quantity | Rate | Amount |
|---|---|---|---:|---:|---:|
| 1 | FinalPay | 2026-05-17..2026-05-20 (أيام العمل) | 4 | 19,047.62 | 76,190.48 |
| 2 | LeavePayout | رصيد الإجازات 0 يوماً (بلا سقف — بانتظار التصديق) | 0 | 13,333.33 | 0.00 |
| 3 | Gratuity | 2.38 سنة خدمة | 2.38 | 0.00 | 0.00 |
| 4 | AdvanceRecovery | 6 قسط سلفة غير مطبق | 6 | 200,000.00 | -1,200,000.00 |

Service years 2.38; entitlements 76,190.48; recoveries -1,200,000.00; **net -1,123,809.52**; payable 0.00; receivable 1,123,809.52; payee Employee.

### d — law50 — رواتب أيار مُرحّلة كاملة، النفاذ 2026-05-20

Inputs: service regime `law50`, type `Resignation`, service start 2015-01-01, effective 2026-05-20, base 500,000.00, fixed allowances 0.00, first unpaid day 2026-06-01, leave balance 3 days, clearance Closed.

Rule: `law50/*` of `LAW_50_2004` v1 — gratuity None [], leave payout True (cap none — pending ratification, divisor 30), last days True, tax Exempt, payee Employee, Interim `EX-STR2-LAW50-UNCERTIFIED`.

| # | Component | Basis | Quantity | Rate | Amount |
|---|---|---|---:|---:|---:|
| 1 | FinalPay | لا أيام غير مدفوعة حتى 2026-05-20 | 0 | 0.00 | 0.00 |
| 2 | LeavePayout | رصيد الإجازات 3 يوماً (بلا سقف — بانتظار التصديق) | 3 | 16,666.67 | 50,000.00 |
| 3 | Gratuity | 11.38 سنة خدمة | 11.38 | 0.00 | 0.00 |
| 4 | OverpaymentRecovery | فترة مرحّلة 2026-05-01..2026-05-31 | 7 | 26,666.67 | -186,666.67 |

Service years 11.38; entitlements 50,000.00; recoveries -186,666.67; **net -136,666.67**; payable 0.00; receivable 136,666.67; payee Employee.

### death — law53 — وفاة نافذة 2026-05-20، تُصرف للتركة بعد حصر الإرث

Inputs: service regime `law53`, type `Death`, service start 2010-07-01, effective 2026-05-20, base 900,000.00, fixed allowances 0.00, first unpaid day 2026-05-01, leave balance 20 days, clearance Closed.

Rule: `law53/Death` of `LAW_53_2021` v1 — gratuity Tiered [{"upToYears":5,"rate":0.5},{"upToYears":null,"rate":1}], leave payout True (cap none — pending ratification, divisor 30), last days True, tax Exempt, payee Estate, Interim `EX-STR2-LAW53-UNCERTIFIED`.

| # | Component | Basis | Quantity | Rate | Amount |
|---|---|---|---:|---:|---:|
| 1 | FinalPay | 2026-05-01..2026-05-20 (أيام العمل) | 14 | 42,857.14 | 600,000.00 |
| 2 | LeavePayout | رصيد الإجازات 20 يوماً (بلا سقف — بانتظار التصديق) | 20 | 30,000.00 | 600,000.00 |
| 3 | Gratuity | شريحة حتى 5 سنة | 5 | 450,000.00 | 2,250,000.00 |
| 4 | Gratuity | شريحة بعد 5 سنة | 10.89 | 900,000.00 | 9,801,000.00 |

Service years 15.89; entitlements 13,251,000.00; recoveries 0.00; **net 13,251,000.00**; payable 13,251,000.00; receivable 0.00; payee Estate.

## Signatures

| Case | Legal (name, date, signature) | Payroll (name, date, signature) |
|---|---|---|
| a — law50 — استقالة نافذة 2026-05-20، خدمة من 2006، سلفة 6 أقساط سُدد منها 3 |  |  |
| b — law53 — استقالة نافذة 2026-05-20، خدمة من 2019 (أربعة عقود متتالية) |  |  |
| c — law50 — دين أكبر من الاستحقاق: سلفة 1,200,000 لم يُسدد منها شيء |  |  |
| d — law50 — رواتب أيار مُرحّلة كاملة، النفاذ 2026-05-20 |  |  |
| death — law53 — وفاة نافذة 2026-05-20، تُصرف للتركة بعد حصر الإرث |  |  |
