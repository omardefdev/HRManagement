1. Precondition, in before.json: agency A holds a posted payroll run whose period ends on or after 2026-03-01 (the seed's
   posted Regular runs; they are pinned to no version, so they count for every regime).
2. payroll-processor imports the interim pack under the code LAW_50_2004_AC54F from 2026-03-01 → Draft.
   payroll-approver approves; a-payroll-approver-2 attests.
3. Negative: payroll-approver publishes → 400; the message names the date and the posted period's end; the version stays
   Approved, attested and unpublished, and no version of agency A changed.