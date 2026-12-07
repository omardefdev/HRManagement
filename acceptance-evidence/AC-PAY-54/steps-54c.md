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