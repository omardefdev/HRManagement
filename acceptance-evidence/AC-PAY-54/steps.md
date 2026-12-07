## 54a

0. The dated limit (P-10): the two exceptions the pack cites, EX-STR2-TAX-INTERIM and EX-STR2-LAW50-UNCERTIFIED, are active
   today in docs/str-legal/control-catalog.json (both end on 2027-01-31). After that date this step fails by design.
1. Precondition, in before.json: agency A has no version of the code LAW_50_2004_AC54 (a second run of the class on the
   same stack stops here: it needs a fresh stack), and no payroll run of 2031-01.
2. Negative: payroll-processor posts the pack with the third bracket at 120% → 400, the error names
   $.taxBrackets[2].ratePercent in Arabic, and no row of any framework table is written.
3. payroll-processor imports docs/syr/payroll-framework-packs/law50-interim.json with the code LAW_50_2004_AC54 and the
   effective date 2031-01-01 (POST api/payroll/frameworks/import, with the antiforgery token) → 201, a Draft of
   fingerprint v2 with its five brackets, four statutory deductions, four holidays, three priority rules and nineteen
   field sources, every value interim under one of the two exceptions.
4. payroll-approver approves → Approved, with a fingerprint. a-payroll-approver-2 attests → an active attestation of that
   fingerprint that names both exceptions. payroll-approver publishes → Published and active, from 2031-01-01. Three
   different people: the importer, the approver, the attestor.
5. payroll-processor creates the Regular run of 2031-01 and calculates it → the run is pinned to the version
   (provenance.payrollConfigurationId and the fingerprint), its provenance says «إطار مؤقت — استثناء …», its job's log
   too, and a line holds the four statutory deductions of the version.

## 54b

1. payroll-processor imports the interim pack under the code LAW_50_2004_AC54B from 2031-01-01 → Draft. The agency's
   hr-admin (a-directory-checker, who holds Payroll.MasterData) sets its effective date → he is an
   editor of the version, like the importer.
2. Negative: payroll-approver publishes the draft → 400 «لا يُنشر إلا إصدار معتمد»; the version is as it was.
3. Negative: the editor approves → refused. Since PLAN-58 (D-PAY-20) hr-admin counts as processor and approver, so his token
   passes no approval at all: 403 with the conflict named (the editor rule «لا يعتمد النسخة من أنشأها أو استوردها أو عدّلها»
   is proved on the handler by the integration tests). payroll-processor (the importer) posts the approval → 403: he
   holds no approval policy at all.
4. payroll-approver approves → Approved.
5. Negative: payroll-approver attests the version he approved → 400 «لا يصادق قانونياً على النسخة من اعتمدها»; no
   attestation is written. The editor attests → 403 (PLAN-58: the attestation's policy reads Payroll.Approve, which refuses
   hr-admin's conflicting roles before the editor rule).
6. a-payroll-approver-2 attests → an active attestation.
7. Negative: the editor publishes → 403, the conflict named (PLAN-58); the version stays Approved.
   It is left approved, attested and unpublished: it governs nothing.

## 54c

1. Precondition, in before.json: 54a's version of LAW_50_2004_AC54 is Published and its run of 2031-01 is calculated
   and pinned to it. The run's result (the number of lines and an md5 of every component) is recorded.
2. payroll-processor exports the version (GET api/payroll/frameworks/{id}/export), changes DED-SOC's employee share from
   7 to 8 in the pack, and imports it under the same code from 2031-02-01 → Draft, version 2. payroll-approver approves,
   a-payroll-approver-2 attests and publishes (the attestor may publish) → Published. Its fingerprint differs from the
   first version's; the first version is Superseded, ends on 2031-01-31, and keeps its fingerprint.
3. The run of 2031-01, read again: pinned to the first version, with the same fingerprint and the same result.
4. payroll-processor creates and calculates the run of 2031-02 → pinned to version 2; DED-SOC on a line is 8% of its
   gross pay.
5. Negative: a statutory row is put in the general deduction types table for agency A, 50% of gross (test-only, psql:
   the table's screens no longer create a statutory type; an old database may hold one). payroll-processor creates and
   calculates the run of 2031-03, a new snapshot of the same version 2 (a calculated run is frozen and is not calculated
   again) → pinned to version 2, no component of any line comes from the general row, and the result equals February's
   to the unit: the same people, the same version, nothing read from the general table. The run of 2031-01, read once
   more, is as it was. The row is deleted at the end, whatever happens.

## 54d

1. payroll-processor imports the interim pack, with DED-SOC citing the exception EX-AC54-NOT-IN-CATALOG, under the code
   LAW_50_2004_AC54D from 2031-01-01 → Draft (the import checks the form of an exception number; whether it is in the
   catalog and active is the approval's question).
2. Negative: payroll-approver approves → 400; the message names the value («الخصم النظامي DED-SOC») and the exception
   («EX-AC54-NOT-IN-CATALOG»); the version stays a Draft with no fingerprint and no approver.

## 54e

1. Precondition, in before.json: an agency-A employee with an active pay profile and no manual input yet; an allowance
   type of agency A; a posted run of agency A (for the negative); no payroll run of 2031-06 or 2031-07 for agency A
   (the months this scenario takes for itself).
2. payroll-processor opens the allowance form and enters an allowance for June and July 2031 with a reason → the list says
   «بانتظار الاعتماد»; the row is PendingApproval, of origin Manual, entered by him.
3. payroll-processor creates and calculates the run of 2031-06 → the employee's line holds no component of the
   allowance.
4. Negative: payroll-processor posts the approval of his own allowance → 403 (he holds no approval policy); the row is
   as it was.
5. Negative: payroll-processor enters a deduction with a posted run's id in the field AppliedInRunId (and
   ApprovalStatus=Approved) → the row is PendingApproval with no run: the fields are not the form's and are ignored.
   payroll-approver rejects it with a reason → Rejected.
6. payroll-approver approves the allowance from the list → Approved, by another person than its author.
7. payroll-processor creates and calculates the next run, 2031-07 (June's run is calculated and frozen: it is not
   calculated again) → the employee's line holds the allowance, and his gross pay is June's plus its amount.

## 54f

1. Precondition, in before.json: agency A holds a posted payroll run whose period ends on or after 2026-03-01 (the seed's
   posted Regular runs; they are pinned to no version, so they count for every regime).
2. payroll-processor imports the interim pack under the code LAW_50_2004_AC54F from 2026-03-01 → Draft.
   payroll-approver approves; a-payroll-approver-2 attests.
3. Negative: payroll-approver publishes → 400; the message names the date and the posted period's end; the version stays
   Approved, attested and unpublished, and no version of agency A changed.