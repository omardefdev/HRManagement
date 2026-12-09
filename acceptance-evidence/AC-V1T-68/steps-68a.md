1. scripts/acceptance-baseline-validate.ps1 -Committed -SkipRunLookup on fixture summaries of a workflow_dispatch and a schedule
   run on refs/heads/main with empty inputs: PASS.
2. The same with this run's own GITHUB_EVENT_NAME, GITHUB_REF and inputs: the verdict the rule gives (PASS for a pull request,
   a push, or a full run on main; refused otherwise).
3. Negative: classes set -> "a narrowed manual run"; simulate_missing set -> "a narrowed manual run"; a manual run on
   refs/heads/release/plan-68 -> "a manual run on refs/heads/release/plan-68, not on main".
4. Negative: scripts/v1-doc-truth-validate.ps1 with history on, a Done card whose folder's sourceSha is the test-merge commit
   7a43823c of PR #70's run -> refused, "is not in the history of".