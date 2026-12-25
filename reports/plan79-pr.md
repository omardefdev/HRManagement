## PLAN-79 (TBH-B) — health data privacy and the record's integrity

**G-TBH-03, G-TBH-10.** Prompt: `docs/acceptance-plans/execution/PLAN-79-AGENT-PROMPT.md`. Report: `reports/plan79-final-report.md`.

- **Clinical data is for clinicians alone:** the periodic checks, the status entries and the retirement files under `HrHealthClinical` on
  every read and write; an accident's medical description is a clinical field on its own page (old descriptions moved whole); the
  administrative pages and models carry no clinical field; the menu shows each link to who passes its page's policy.
- **The branch scope on every page:** `HealthOrgScopeKeys` and the filter; a record outside a restricted user's branch is 404, a
  central-only page 403; lists and counts filtered; a transfer moves the reach; the org-scope list empties (ceiling 0); two restricted
  clinicians (`acc-a-clinician-br1/-br2`).
- **No clinical text outside HR.Health:** `Notes` and `Details` deprecated (DEP-2026-004/005), sent empty, read by nobody, guarded; the
  archive's titles and HR.Contracts' Draft carry no text; `TBH079_ScrubClinicalText` replaces what earlier releases copied into HR.Core,
  HR.Contracts and the archive.
- **Encrypted clinical fields** with HR.Health's own key ring; existing values protected at the service's start; `ClinicalKeyRingCanary`
  refuses a start over data the ring cannot read.
- **No record moved or erased:** input models on every form (binding list 14 → 0); a cancellation with its reason replaces the three
  deletes; no health record is deleted; one active insurance card per employee and provider (partial unique index; duplicates suspended,
  not revoked); an active card changes only by its lifecycle (Renew added).
- **Acceptance:** AC-TBH-79a..e as the group `health`, first in `prodlike-identity` (limits 63/88). CI: «Acceptance images» 40 min; RabbitMQ's
  health check given time.

No evidence committed: AC-TBH-79's evidence of record is the folder `AC-TBH-79` in this PR's last green run's artifact.

🤖 Generated with [Claude Code](https://claude.com/claude-code)
