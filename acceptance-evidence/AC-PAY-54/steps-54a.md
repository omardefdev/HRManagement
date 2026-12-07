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