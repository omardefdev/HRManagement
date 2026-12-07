# Doc truth fixtures (PLAN-65, AC-V1-65e)

Planted documents for `scripts/v1-doc-truth-validate.ps1`, read by `V1DocTruthValidatorTests` with `-DocsDir`, `-EvidenceDir`,
`-SkipRunLookup` and `-SkipHistory` (`fail/docs` and `pass/docs` are the two `-DocsDir`). `scope-fail.json` names a «Done» card without its three lines and a UAT pack claiming
«ReadyForSign-off» without a signature: the validator exits 1. `scope-pass.json` names a «Done» card with its three lines, a
«Blocked» card with its reason and a UAT pack that is a «Template»: the validator passes.

The fail set also holds a «Done» card whose folder failed (`evidence/AC-FIXTURE-FAIL`) with a signature that names no one (ZZ-004), a
«Done» card whose evidence is not one of its scope's `acs` and whose run line is not the run that recorded the folder (`ciRunId` in
`metadata.json`; ZZ-005), and claims in a list item and a table row (`FIXTURE_CLAIMS.md`). With the history check on, the pass set's
folder (commit of zeros) is refused: its commit is in no history of `main`.
