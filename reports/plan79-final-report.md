# PLAN-79 — final report: health data privacy and the record's integrity (TBH-B)

**The plan file `docs/acceptance-plans/PLAN-79-tbh-health-data-privacy-integrity.md` was not in the repository** (and no wave-2A package
was in the tree): `docs/acceptance-plans/execution/PLAN-79-AGENT-PROMPT.md` was the specification (P-1).

## For the owner

**Nothing to run.** What only you can decide:

- **The rules as built, for your word:**
  1. A branch's clinician is restricted only by holding `branch-manager` with his unit's claim (D-IAM-3) — which also opens HR.Core's
     branch pages to him — until scope becomes a property of any role (IAM-H). `acc-a-clinician-br1/-br2` are built that way;
     `acc-a-clinician` stays central.
  2. A record outside a restricted user's branch does not exist for him (**404**, D-52-5); a central-only page answers **403**.
  3. The committees, their reports and the emergency overrides are **central only**.
  4. **Old accident descriptions are clinical, whole:** each moved into the new medical description; the page says «نُقل الوصف إلى القسم
     السريري» where the administrative one is now empty.
  5. **A duplicate active insurance card is suspended, the newest kept** (issue day, then id), «بطاقة نشطة مكررة — أُوقفت عند فرض بطاقة
     نشطة واحدة لكل مزوّد»; none revoked. Providers compare trimmed and case-insensitively; a card with no provider is one provider.
  6. **An insurance contract with an active card is not cancelled.**
  7. **A separation's medical reason is replaced whatever it held** («قرار اللجنة الطبية — المرجع في سجل الفصل»), HR's own text included.
  8. **The clinical fields** are P-9's list (record history, conditions, allergies, disabilities; recommendation details; report findings,
     rejection and revision reasons; check summary and vitals; status entry notes; retirement reason; accident medical description;
     override reason and review note). **A consent's purpose and withdrawal reason stay in clear.** **No text search in clinical fields.**
- **The key ring:** from this release **HR.Health's ring (`dp_hr_health`) is as vital as its database** — both are in the backup; **a copy
  of the ring off the server is still your open decision**. **A rollback shows protected values** on the clinical pages: nobody edits a
  clinical record until the forward deploy (`docs/OPS_VPS_SINGLE_HOST.md`, PLAN-79).

## Every action of HR.Health — policy and scope stance, before → after

`M` = the module's policy (every user of the module, `hr-health` included); `W` = `HrHealthWrite`; `C` = `HrHealthClinical`;
`CA` = `HrHealthCommitteeAccess`; `D` = the director's policy; `A` = `HrHealthApprove`. Stances: `S` = `[OrgScoped]` (404 outside the
branch), `C-only` = central only (403), `n/a` = not applicable, `latent` = a row of the org-scope list (no stance).

| Controller | Actions | Policy before → after | Stance before → after | What `hr-health` keeps |
|---|---|---|---|---|
| PeriodicMedicalChecks | Index, Create, Details, Edit, **Delete → Cancel** | M / W → **C** on every action | latent → **S** | **nothing** |
| HealthStatusEntries | Index, Create, Details, Edit | M / W → **C** | latent → **S** | **nothing** |
| HealthRetirementRecords | Index, Create, Details, Edit | M / W → **C** | latent → **S** | **nothing** |
| WorkplaceAccidentMedical (new) | Edit (GET, POST): the accident's medical description | — → **C** | — → **S** | **nothing** |
| MedicalRecords | Index, Summary, Create, Details, Edit, RecordConsent, WithdrawConsent, Cancel | C (unchanged) | latent, checks by hand (403) → **S** | nothing (as before) |
| MedicalRecommendations | Index (the module's root: C inside the action), Create, Details, Edit | C (unchanged) | latent → **S** | the root redirects him to the dashboard (as before) |
| EmergencyOverrides | Index, Review | C (unchanged) | C-only (unchanged) | nothing |
| MedicalCommittees / MedicalCommitteeReports | their actions | CA / C / D (unchanged) | C-only (unchanged) | nothing |
| WorkplaceSafety | Index, Create, Details, Edit, **Delete → Cancel**, FirstAid, CreateFirstAid | M / W (unchanged) | latent → **S** | every action, **without the medical description** (`WorkplaceAccidentView`) |
| WorkplaceSafety | Inspections, CreateInspection | M / W (unchanged) | latent → n/a read, **C-only** write | every action |
| InsuranceCards | Index, Create, Details, Edit (**a draft only**), Activate, Suspend (**with a reason**), **Renew (new)**, MarkExpired, Revoke (A), Cancel | M / W / A (unchanged) | latent → **S** | every action |
| InsuranceContracts | Index, Create, Details, Edit, **Delete → Cancel** | M / W (unchanged) | latent → n/a read, **C-only** create, edit, cancel | every action |
| Dashboard | Index | M (unchanged) | latent → **S** (counts of his branch) | administrative counts only; the clinical counts for a clinician |
| Home | Index, Privacy, Error | M (unchanged) | latent → n/a | every action |

## What was built

- **P0** — the readings in `reports/plan79-progress.md`; «Acceptance images» 25 → 40 minutes; RabbitMQ's health check 20 s × 12 with a
  start period (`docker-compose.yml`).
- **P1 (P-4)** — `ClinicalDataCatalog`, the one table of clinical entities, fields and readers; the three controllers under the clinical
  policy; the accident split (`MedicalDescription`, its own page; `TBH079_AccidentMedicalDescription` moves every old description);
  administrative models; the menu by policy and scope; `Tbh079ClinicalPolicyArchitectureTests`.
- **P2 (P-5)** — `HealthOrgScopeKeys` and the filter; every controller's stance; scoped lists and counts; the two personas (agency A
  57 → 59, DATA-AUTH 78 → 80, DATA-DIRECTORY 69 → 71); the reach matrix's new user; `Tbh079HealthScopeHttpTests`.
- **P3 (P-6)** — input models on every form (the binding list 14 → 0); cancellations in place of the three deletes; the write-once guard
  refuses every health record's delete; the card's partial unique index, lifecycle (Renew new), duplicates suspended by
  `TBH079_RecordIntegrity`, the compensation's per-provider restore.
- **P4 (P-7, P-8)** — the two members deprecated (DEP-2026-004/005), sent empty, read by nobody (`Tbh079ContractTextGuardTests`); the
  archive's titles; HR.Contracts' Draft takes no reason; `TBH079_ScrubClinicalText` in HR.Core, HR.Contracts and Records.Archive.
- **P5 (P-9)** — `ClinicalFieldProtection` (converter through one holder; only the host's contexts protect); text columns; the start-time
  `ClinicalValueProtectionPass`; `ClinicalKeyRingCanary`; their PostgreSQL tests.
- **P6** — AC-TBH-79a..e (group `health`, first in `prodlike-identity`, limits 63/88) and `AcTbh79VpsChecks`; AC-TBH-78a/c adapted; the
  reference check (clean) and the independent review (13 findings; fixed or listed below).

## The stack and the checks before the push

- **Images:** every image built once after the review's fixes: the seven its fixes do not reach were built before them and held, the
  nine others after (181–279 s each; the migrator 52 min).
- **One production-like stack** (`RUN_ACCEPTANCE=true`, `ACCEPTANCE_REQUIRE_ALL=true`, through `scripts/ci/acceptance-job.ps1 -SkipStackUp`).
  The first start failed: Keycloak took 199 s to start at load 35–42 and its reconcile step's 300 s window ran out. The second run of
  `acceptance-up.ps1` came up (29 min, verification Pass).
- **The classes, once each, in P-11's order, none rerun:** AC-TBH-79 **5/5** (4 min 10 s); AC-TBH-78 with SEP-61 **14/14** (11 min 9 s);
  SEP-62 **8/8** (15 min 54 s); SEP-63 **8/8** (15 min 33 s). Then `down -v`; no committed file rewritten.
- **The E2E tours** visit HR.Health only anonymously (a challenge on the medical records, a root that is not 500): nothing to adapt.
- **Before the push:** the Release build `-warnaserror` (0 warnings); the unit suite whole and alone (8769: one failure, AC-TBH-79's
  constant evidence, fixed — see the departures); the architecture project (459); the format check; this plan's integration tests and the
  suites of what it changed with `RUN_TESTCONTAINERS=true` (99, and the migrator image's own run with `HRM_MIGRATE_IMAGE`); gitleaks,
  actionlint, forbidden, nonprod; the locked restore and the scan for known vulnerabilities. **The MassTransit InMemory step: 739 of 741
  here** — `Int037PublishOutputTests` timed out its publish at load 12 (green alone), and
  `EstablishmentHireIntegrationTests.HirePartyCompensate_VacatesPosition_RevertsApplicationAndOffer` fails on this machine **on `main`'s
  own build as well** (published, never consumed; not the time zone): not this branch's; CI's run is the reading.

## Where this prompt departed from the plan — outcomes

- The plan file was absent: the prompt was the specification.
- `Notes` and `Details` stay in their contracts, deprecated (DEP-2026-004/005, earliest removal 2027.Q2.1), sent empty, guarded.
- The scope follows D-IAM-3: the branch clinicians hold `branch-manager` beside the clinical roles.
- A foreign record answers 404; a central-only page 403. The committees', reports' and overrides' pages stay central only.
- Old accident descriptions moved whole into the clinical field.
- The scrubs are SQL inside each service's migration; four columns in three services; copies beyond them counted, not rewritten.
- The existing rows are protected by the service at its start; the canary's refusal is proved on PostgreSQL
  (`Tbh079ClinicalEncryptionPostgresTests`).
- Duplicate active cards suspended, not revoked. The class runs in `prodlike-identity` as the group `health`.
- The table of actions is above; the demo's counts are in `artifacts/plan79/after-push.md` and the reply. The DPIA, FUN-004's documents and
  the UAT pack are deferred. No evidence is committed.
- **Two more:** P3's two commits went in one, and P3 before P2 (the stances on entity-binding controllers would have needed throwaway key
  exceptions); the independent review ran before the stack, so its product fixes reached the images.
- **A third:** the whole unit suite, after the stack, found two evidence values of AC-TBH-79 written as constants (`unchanged = true`, a
  seed unit) — and the run's evidence showed every tuple as `{}`. The class now records what it read (the unit from HR.Health's snapshot,
  the foreign posts' row and count before and after) and names every value. A test-side change only: not rerun on a second local stack —
  CI's `prodlike-identity` runs it.

## Older tests adapted

AC-TBH-78a and 78c (a digest of the clinical column instead of its text; the text read from the page); `Sep061InboundMappingTests` (no
reason from the message); `HealthPartyCompensationTests` (a restore beside another active card); `MassAssignmentArchitectureTests` and
`OrgScopeCoverageTests` (ceilings 0, the registry of hr-health); `OrgScopeReach` (the new user); `Iam052OrgScopeKeysTranslation` (hr-health on
SQLite and PostgreSQL); `DisciplineJourney.HireAsync` (a unit); `AcMov72ConflictGateTests.ExecuteTransferAsync` (shared).

## Defects seen for later plans

- Medical separations made before PLAN-61 carry `SourceKind = 'Manual'` and may hold a committee's notes in their reason: the scrub (by the
  source HR.Health) does not reach them — counted on the demo.
- `HealthStatusEntry.StatusCode` is free text: a closed list, or its encryption, is a later decision.
- `IMedicalDecisionIssued.LegalReference` (PLAN-78) is free text that travels to Payroll.
- A separation's compensation brings back the newest card of a provider as the active one, whatever was active before (the separation's
  cancel overwrote the status).
- The protector's holder is one per process; a clear value that happens to begin with «CfDJ8» would be taken for a protected one.
- The shared compiler server corrupts Razor parsing on this machine after a few builds (`UseSharedCompilation=false`).

## For the plans after

- **PLAN-80:** read `main`'s run first; the identity job now carries AC-TBH-79 (limits 63/88).
- **PLAN-81:** the archive's medical items and their titles (now code/type, employee, reference) — retrieval and the archive's key.
- **ARC-B / ARC-C:** retention of medical records, and of the audit rows that recorded clinical text before redaction (counted on the demo).
- **IAM-H:** scope as a property of any role — so a branch clinician need not hold `branch-manager`.
- **PLAN-83:** the deferred list's PLAN-79 section (DPIA, FUN-004, UAT, cards' evidence, the deprecated members' removal, the older server
  checks and the picture).
