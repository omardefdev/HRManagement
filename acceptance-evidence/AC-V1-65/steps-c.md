1. stageJobs[] entries with "repeat": true (prodlike-v1): their required classes.
2. Their TestResults: every test of the first pass (<stage>.trx) passed, and passed again in the second (<stage>-repeat.trx), run on
   the same stack without a reset (scripts/ci/acceptance-job.ps1, -Repeat).
3. Their evidence: every scenario of repeat/<part>-<group>/<AC>/result.json is Pass, as in the first pass's <AC>/result.json.