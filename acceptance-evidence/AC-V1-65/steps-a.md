1. The required classes of ci-scope.json whose stage this stage can see (its own folder and the stage folders it downloaded, or the
   stages before final in one run): every test of each in the TestResults passed.
2. The one summarizer on this run's evidence: no AC Stale, Incomplete, Fail or Blocked; every Pass of this run's commit, its
   images built from that commit (summary.md "N x <sha>").
3. The required classes of the stages it cannot see (after final, or not waited for) are named: the Acceptance job's guard reads them.
Negative: a required scenario that fails or is blocked makes the guard red and the summary names it with its owner
(ACCEPTANCE_SIMULATE_MISSING, PLAN-41's negative, and AC-QA-41a).