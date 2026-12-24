# PLAN-79 progress

Started (UTC): 2026-12-24T10:58:35Z

## Phases

| Phase | Status |
|---|---|
| P0 | done — prompt committed, readings below, the two waits fixed |
| P1 | done (28c061bb) — clinical catalog, policies, accident split, menu, guard |
| P3 | done (376897dd) — input models, cancellation, guard deletes, card uniqueness and lifecycle (both P3 commits in one) |
| P2 | done (1650f8f4) — filter, stances, lists, personas, reach, Tbh079HealthScopeHttpTests green with Iam052's three |
| P4 | done (5d27f651, 38dd51e9) — guard, titles, consumer, deprecation entries; three scrub data steps green on PostgreSQL |
| P5 | done (fafeb085, 079da9fa) — protection, canary, start-time pass, text columns; 15 PostgreSQL tests green |
| P6 | done (59c50bfd, 64815487) — AC-TBH-79a..e, its server checks, AC-TBH-78a/c adapted, the lists; reference check clean; the review's 13 findings fixed or listed; every image built once after the fixes; one prod-like stack: AC-TBH-79 5/5, AC-TBH-78 + SEP-61 14/14, SEP-62 8/8, SEP-63 8/8; `down -v`; nothing committed rewritten |
| P7 | in progress — the release branch, the checks before the push, the push, the server, the merge |

## P0 facts

- Preconditions: no other session running (list_sessions: all idle); PR #85's merge on origin/main; tree clean but the untracked
  `vuln-report.txt` from an earlier scan (left, never committed); ssh `hrm` and the ED25519 host key as the prompt says; gh has the
  owner account with repo+workflow (active account is omar2def: push with the owner's token per command).
- Machine at start: on AC power, battery 76 %; disk 9.0 GB free (prune build cache before images); load 2.7; 12 GB RAM available.
- The plan file `docs/acceptance-plans/PLAN-79-…` is absent everywhere (no wave-2A package in the tree): this prompt is the
  specification (P-1).
- main's last runs: the push run of PR #85 green; the scheduled run of 2026-12-24 08:31 red only because «Acceptance images» was cut
  at its 25 minutes (CI, E2E, CodeQL green) — the wait fixed in the second commit, no scenario red.

## Readings the design rests on (P-3)

- **HR.Health controllers** (`src/Services/HRHealth/HR.Health.Web/Controllers`): MedicalRecords (clinical, hand-made scope 403),
  MedicalRecommendations (clinical; root Index checks the policy inside), EmergencyOverrides (clinical, central only),
  MedicalCommittees / MedicalCommitteeReports (committee access, central only), PeriodicMedicalChecks, HealthStatusEntries,
  HealthRetirementRecords (module policy only, writes `HrHealthWrite`), WorkplaceSafety (accidents, inspections, first aid),
  InsuranceContracts, InsuranceCards (lifecycle), Dashboard (four counts, one of them medical records), Home.
- **Lists:** org-scope list 10 rows (ceiling 10); entity-binding list 14 rows. Hard deletes: checks, accidents, contracts.
- **Scope (PLAN-52):** `AddOrgScopeFilter<TContext>(service, Configure)` + `AddSnapshotOrgScopeProvider<TContext>()`; the filter resolves
  every id of an `[OrgScoped]` action (parameters and bound-model properties named `id`/`…Id`) through the registry before the action
  runs (404 by default), 403 on `[OrgScopeCentralOnly]`; lists filter with `InOrgScopeAsync`/`WhereInOrgScope`. Model for HR.Health:
  `ContractsOrgScopeKeys` (records keyed through `EmployeeOrgUnitSnapshot`; `employeeId` → the snapshot). Coverage:
  `OrgScopeCoverageTests` (Configurations table, ceilings), reach: `OrgScopeReach.Users` (a new restricted user makes the service's
  controllers actual). HTTP harness: `Iam052PgServiceHost` + `Iam052ScopeHttp.RunAsync` (Iam053PayrollScopeHttpTests is the model).
- **Encryption model:** `PiiFieldEncryptionService` (purpose `HRManagement.PiiField.v1`, prefix `CfDJ8`), `EmployeePiiKeyRingCanary`
  (an `IHrStartupCheck`, run by `TryMigrateAsync` before migrations, in registration order after `DataProtectionStartupGuard`;
  enforced in Production or with `DataProtection:RequirePersistentKeyRing=true`; emergency switch `DataProtection:AllowKeyRingReset`,
  counter `dataprotection_key_ring_reset_total`; empty ring folder with protected data → refused without unprotecting).
  HR.Health: `AddHrDataProtection("HR.Health.Web")`; production volume `dp_hr_health:/var/hrm/dpkeys`; prod-like overlay sets
  `RequirePersistentKeyRing=true` for hr-health-web; acceptance stacks share one ring volume.
- **Write-once guard** (`MedicalWriteOnceGuard`): consent, override, attendance, report deletes; the protection of existing rows must go
  around it (raw SQL), as the prompt says.
- **Medical messages:** `IMedicalRecommendationIssued` (RecommendationType, Details, RecommendationEnum, SourceSystem),
  `IMedicalDecisionIssued` (MedicalRef, Notes, SourceSystem, CorrelationId, LegalReference), `IMedicalDecisionRevised`
  (OriginalMedicalRef, SourceSystem). Readers of the two text members: Records.Archive's two consumers (title) and HR.Contracts'
  `MedicalDecisionIssuedConsumer` (separation reason). HR.Core, HR.Movements, Payroll, Compliance read neither.
- **Old copied text (P-8):** HR.Core wrote, before PLAN-78, `MedicalDecision:<id>[ Source=X] — <retirement line> — <notes>` or
  `— <notes or code>`, and `MedicalRecommendation:<id>[ Source=X] — توصية طبية — بانتظار قرار اللجنة — <details>`, in
  `EmploymentStatusHistories.Reason` and, for limited duties, `EmploymentRecords.Notes`. The archive titles were
  `ملف طبي — قرار لجنة <code> للموظف <id>: <notes> [<ref>]` and `ملف طبي — توصية <type> للموظف <id>: <details> [<id:N>]`.
- **Copies beyond the four columns (P-3's list, counted on the demo, not rewritten):** the `EntityAuditLogs` rows of HR.Core
  (EmploymentStatusHistory/EmploymentRecord updates), HR.Contracts (SeparationRecord updates of Reason) and Records.Archive
  (ArchiveItem updates of Title) — the interceptor writes old/new values on updates only; Records.Archive's export files (ExportJobs
  with a result file: the CSV carries titles); HR.Health's own audit rows of the not-yet-redacted fields (check summary/vitals, status
  notes, retirement reason, accident description). Not copies: the separation's approval (title, type, date, employee id only), the
  separation's decision (subject from name, type and date), HR.Core's workflow approvals.
- **Restore drill:** `BACKUP_SET_VOLUMES` holds `dp_hr_health`; `ops070-restore.sh` restores every volume of the set, and the drill
  runs the production chain, so HR.Health starts with its restored ring. No stop.
- **Audit interceptor:** writes old/new values of modified, non-`[AuditRedact]` properties; added and deleted rows carry no values.

## Decisions (with reasons)

- **P3 before P2, and P3's two commits as one:** the scope's stances on controllers that still bound entities would have needed
  throwaway key exceptions (a posted `ReportId`, a new entity's random `Id` resolved as a foreign record); the card's lifecycle and
  the input models live in the same controller file, so they went in one commit.
- **The accident's medical description has its own controller** (`WorkplaceAccidentMedical`, clinical, `[OrgScoped]`): the
  administrative pages read `WorkplaceAccidentView` (a projection that never selects the clinical column). New accidents are
  recorded administratively; a clinician adds the medical description on its page.
- **The dashboard's clinical counts** are read and shown only to who passes the clinical policy (the guard's one named count reader).
- **Insurance contracts and safety inspections:** reference data — `[OrgScopeNotApplicable]` on reads, `[OrgScopeCentralOnly]` on
  their writes and forms.
- **The provider key** of the card's uniqueness is `lower(btrim(coalesce(Provider,'')))`, a stored computed column, so the previous
  release still writes a card.
- **The two branch clinicians** have employees (RIF ordinal 2, ALEP ordinal 2), so DATA-DIRECTORY 69 → 71 as the prompt says.

- The two waits: «Acceptance images» 25 → 40 minutes; RabbitMQ's health check timeout 20 s, 12 retries, start period 60 s
  (docker-compose.yml, which every chain extends).

## The independent review (13 findings) and what was done

1. HR.Health seeded no org-unit snapshots (a fresh stack could deny every branch clinician) → **fixed**: DemoHealthSeeder seeds them
   per agency when the service has none, as the other scoped services do.
2. Medical separations made before PLAN-61 have SourceKind 'Manual' and keep the notes in their reason → **not scrubbed** (P-8 names the
   records whose source is HR.Health; a Manual row may be HR's own text): counted on the demo before the deploy and listed for the owner.
3. HealthStatusEntry.StatusCode is free text, not a closed list → **[AuditRedact] added and the catalog's reason corrected**; a closed
   list or its encryption is listed for later (P-9's list does not name it).
4. HR.Health's keys were not translated on SQLite → **fixed**: hr-health joins Iam052OrgScopeKeysTranslation (SQLite and PostgreSQL); the
   provider key uses trim(), not btrim().
5. ProviderKey varchar(200) over a text provider → **fixed**: text (the un-deployed migration edited in place, its Designer and snapshot).
6. The archive's oldest titles (no reference) were not scrubbed → **fixed**: a second rule removes the text after the employee's id.
7. A compensation restores the newest card of a provider as the active one, whatever was active before the separation → **left as
   today's behaviour** (the separation's cancel overwrote the status); listed as a defect for later.
8. Two weak assertions in AC-TBH-79 → **fixed** (79d posts what the Edit page's textarea holds and asserts it is the text; 79e checks
   «ملغى» on the contract's own row).
9. Links and forms a branch-restricted user gets a 403 from → **fixed** (committee report links, the overrides' list, the contracts' and
   inspections' writes shown to central users only).
10. IMedicalDecisionIssued.LegalReference is free text (PLAN-78's member) → **listed** for later (a pattern or a catalogue).
11. Two rollback lines missing → **fixed** in docs/OPS_VPS_SINGLE_HOST.md.
12. No concurrency token on status entries and retirement files → **fixed** (xmin; TBH079_ReviewConcurrency; their edits refuse a stale write).
13. Progress per batch → **fixed** (a log line per batch); the medical description's limit 4000 → 20000 (old descriptions had none); a
    clear value that happens to begin with «CfDJ8» → listed (vanishingly rare).

## Open issues

- Disk: 9 GB free — prune build cache older than 24 h before the image builds (P-2).
- **The shared compiler server corrupts Razor parsing here** (RZ1021 on unchanged views of `main`, in HR.Health and Auth.Directory):
  build with `-nodeReuse:false -p:UseSharedCompilation=false` after `dotnet build-server shutdown`.

## Stood still

- 2026-12-24 12:34–14:27 UTC: the lid was closed and the notebook suspended (systemd-logind «Lid closed. Suspending…»; the
  sleep:idle inhibitor does not cover the lid). It came back on battery (93 %).
- From 2026-12-24 15:28 UTC: on battery at 33 % (falling about 30 % an hour under builds); the image build and the stack wait for AC
  power (P-2: below 30 % no image build and no stack). 15:40 UTC: 20 %, still unplugged.
- 2026-12-24 ~18:08 UTC: the migrator's export took the disk to 1.2 GB free; this session's own build cache (by id) and the
  checkout's `bin/Release` (3.1 GB, rebuilt in P7) brought it back to 11 GB. Nothing else touched.
- 2026-12-24 18:13–18:20 UTC: the first stack start failed: Keycloak took 199 s to start at load 35–42 (the stack's own fourteen
  services starting at once) and its reconcile step's 300 s login window ran out. Waited for load < 8; the second run of
  `acceptance-up.ps1` (no reset) came up at 18:55 UTC, verification Pass.

## Next step

P7, on `release/plan-79` (main 63c48312 + the feature branch `--no-ff`, 330e8dfa; the evidence fix 5319a682). Before the push, done:
Release build `-warnaserror` 0/0; the unit suite whole 8768/8769 (the one failure, AC-TBH-79's constant evidence, fixed and its test green);
architecture 459/459; format clean; integration with Testcontainers 99 + 1 skipped (the migrator image's run, then run by hand with
`HRM_MIGRATE_IMAGE=hr-migrate:local`: green); gitleaks, actionlint, forbidden, nonprod PASS; the locked restore and the scan PASS. The
MassTransit InMemory step: 735/741 — Int037's publish timed out at load (green alone); `EstablishmentHireIntegrationTests.HirePartyCompensate`
fails here every time (published 1, consumed 0, no fault; not the time zone) — main's build in `artifacts/plan79/main-wt` decides whether it is
this branch's. The demo read before the push: tag 4b23f0d0acd8 (on main), the key ring's three readings pass, the inventory in
`artifacts/plan79/demo-inventory-before.txt`, two old tags' images removed (20 GB free). Then: the report, push, PR, deploy, merge.
