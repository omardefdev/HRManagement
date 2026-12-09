1. Every scripts/**/acceptance-*.ps1 read by the guard (comments out, here-strings in): no write but into a temporary table the
   same SQL text created; tests/acceptance/sql-write-allowlist.json has no Open entry.
2. tests/acceptance/fixtures/index.json: AC-08-pre-migration-orphan and AC-19-read-model-drift with the SHA-256 of their files;
   scripts/acceptance-apply-fixture.ps1 -CheckOnly accepts each with its variables' names, refuses a fixture it does not list.
3. Negative: testdata/qa/false-evidence/acceptance-planted-sql-insert.ps1.txt -> four writes named, the INSERT at line 10.