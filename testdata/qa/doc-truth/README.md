# Doc truth fixtures (PLAN-65, AC-V1-65e)

Planted documents for `scripts/v1-doc-truth-validate.ps1`, read by `V1DocTruthValidatorTests` with `-DocsDir`, `-EvidenceDir`,
`-SkipRunLookup` and `-SkipHistory` (`fail/docs` and `pass/docs` are the two `-DocsDir`). `scope-fail.json` names a «Done» card without its three lines and a UAT pack claiming
«ReadyForSign-off» without a signature: the validator exits 1. `scope-pass.json` names a «Done» card with its three lines, a
«Blocked» card with its reason and a UAT pack that is a «Template»: the validator passes.
