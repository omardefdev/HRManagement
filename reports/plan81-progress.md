# PLAN-81 — progress

Started (UTC): 2026-12-28T20:49:24Z

The specification is `docs/acceptance-plans/execution/PLAN-81-AGENT-PROMPT.md` (the plan file is not in the tree, P-1). Branch
`feature/plan-81-arc-archiving` from `572d9bf9`. Keep-awake: `artifacts/plan81/keepawake.pid`.

## Phases

| Phase | Status |
|---|---|
| P0 start, preconditions, readings | done |
| P1 one complete item per event | done |
| P2 the old items | done |
| P3 «مؤرشف» only after the archive | done |
| P4 forms, files, the branch | done |
| P5 finding an item, the link by two | done |
| P6 the inventory export | done |
| P7 acceptance class, older tests, review, stack | done |
| P8 release, push, server, merge | next |

## Exact next step

P8: the checks before the push passed on `release/plan-81`. Push, PR, then the demo (P-18) beside CI's run, and the merge when every check is green.
What happens after the push is in `artifacts/plan81/after-push.md`.

## P7 — what was built, and why so

- 37d and 79c find their items by the source; 79c also holds the two titles to the kind and the day. 63h ends with the separation's transaction
  `Archived` under its item's reference. The hire tests that accept `Completed` or `Archived` stay: both are still right, by who answers first.
- The class's queue helpers look at a parked message once, never in a loop: a quorum queue gives a message up after a number of deliveries. A
  scenario takes or moves its own message and puts every other back as it was.
- The leaves of 81a and 81b are recorded and approved on their pages; those of 81d and 81e are published, 200 days ahead.
- The realm's scope is read from Keycloak's database: no container is started on the demo for it.
- The unit suite whole, alone: 8,949 passed (before the reviews' fixes).
- **The independent review** found no false «مؤرشف», no silent archive and no reach beyond a branch. Fixed, each with a test: «no unit» was kept as an
  answer, so an employee given a unit on HR.Core's form stayed central for good; a reason longer than 256 characters on a hold, a disposal or its
  cancel answered 500; a value the filter cannot read was passed over in silence. Added: a test of the archive's three unit consumers. Listed: an
  item the older image makes between the migration and the new container's start keeps its old title (the server notes; counted after the deploy).
- **The reference check** found no wrong path, field, text or persona. Changed: evidence held in tuples would have been written empty; a session is
  opened anew after each long wait; the moved message is waited for by its own receipt.

- **The stack** (one start, 2026-12-29 00:43–01:16 UTC): 81a, b, c, d, e, 37d, 63h and 79c passed at the first run; 81f failed on a helper of its own (the
  broker answers an empty list for a queue made a moment ago) and passed alone after it was fixed. No product change came out of the stack.
- The start's own verification failed one check of its list, SEED-03 (one seed fingerprint): HR.Movements, HR.Training and Compliance ran in the
  images of `main`'s code, which do not know this plan's persona. CI builds every image from one commit.
- **The disk:** old cache could not be pruned by age alone, because a prune re-dates the layer above what it removes; the two old migrator chains were
  pruned by id. The Release and Debug outputs of the checkout were removed for the build (15 GB) and are built again.

## P6 — what was built, and why so

- The job is HR.Contracts' model with three differences, each for a reason. (1) The consumer runs it in a scope of its own: the bus runs a
  consumer inside its outbox's transaction, where nobody sees a job's progress and a cancel waits for a row lock until the job has ended.
  (2) Every step is one conditional update by the lease's owner, so a cancel or a second worker is not written over. (3) A message that comes
  again while a lease is live waits for the lease to lapse; HR.Contracts' starts a second run at once.
- The next chunk starts after the last row (time, then id), not at a count: what is archived while a job runs moves no line.
- A file is refused (410) once expired, once it is gone with its container, and when the requester's reach is no longer the recorded one.
- The error a user reads is one of two sentences; the exception goes to the log with the job's id alone.
- The limit of rows in a file is `ExportJobs:InventoryRowsPerFile` (50,000).
- `/app/export-artifacts` is made in every service's image. The files last as long as the container: a deploy empties them, and the page says so
  when one is asked for. Expired files are not deleted, by any service (the model's own; not this plan's).
- P6's closing checks: solution 0/0, architecture 483/483, unit group 1399, integration export and HTTP 11/11, the other Arc081 and scope 19/19.

## P5 — what was built, and why so

- `ArchiveItemSearch` holds the search and the one state expression; the list, the filter, the item's page and the export read it. The state is
  spliced into the row's projection, so it is one SQL expression and not two that may drift.
- The text is looked for with `Contains`: Npgsql escapes `%`, `_` and `\`. The days are the user's calendar's.
- The picker's lookup searches the reference and the title only: the picker itself filters what it shows by the option's text, so an item found by
  a keyword would come back and stay hidden. The list searches the index entries too.
- `fromItem` is what sends a saved form back to the item's page; a form opened from its own list goes back there as before.
- The item's page prints an event's evidence only where a person wrote it (a hold's reason, a disposal's note).
- The link of an item with no employee (`ArchiveEmployeeLinks`): the decision holds the item's row, so two decisions, or a decision and an event
  that names the employee, follow one another. The custody event's actor is who decided and its evidence names who asked.
- A complaint's item is not on «تحتاج ربطاً يدوياً» (its event names no employee); its own page still takes a request.
- P5's closing checks: solution 0/0, architecture 483/483, unit group 895/895, integration Arc081 13/13 and the HTTP class 7/7.

## P4 — what was built, and why so

- **The fact the forms rest on** (a throwaway test posted each form as it was): items and classes saved; a paper file, a loan, an index entry and a
  digital file answered 200 with no message and saved nothing — the bound entity's own item was «required».
- An edit names its item and never moves it; neither a retention nor an employee is on an item's form. A class change leaves the retention.
- A digital record has a file: a record without one says nothing a paper file does not. Its size and SHA-256 are the store's answer at the
  registration; `ScanError` reads as «not scanned yet», `Infected`/`Quarantined` as refused (and the reference is given back).
- The completeness proof asks again for the files whose checksum is empty, keeps what it learned even when it is refused, and ends with the next
  change of files: a person proves again. An item with no digital file has nothing to prove.
- A loan's state follows its dates; the page's button and the loans' form call one method.
- **The branch:** an item is its employee's, through his present unit. The filter judges every id but one: the employee a branch clerk names in a
  new item is judged by the action, because an employee the archive has not met is asked for first (P-6); another branch's, or unknown, is 404.
- File.Storage's stance named «only the anonymous probe» as what a restricted user reaches; the new persona uploads there, so its reason was
  rewritten. Its rules are unchanged: a file is read by its grant, and there is no list.
- The guard for tables without an empty message caught P3's page «بانتظار الأرشفة» (its words, not its message); the whole architecture project
  runs at every phase's end from here on, not its named classes.

## P3 — what was built, and why so

- `ServiceTransaction.KeepArchiveAnswer` and `ArchiveWhenAnswered` are the one way to «مؤرشف» for a hire, a separation, a leave and an advance:
  the answer is kept when it comes first, and the end archives. Both endings take the transaction's row lock (the separation's record's), so an
  end and an answer at once cannot miss each other; the test runs eight such pairs per kind.
- A hire says «مكتمل» from its publish, while its saga still runs: `CompletedAt` is set by the saga's end alone, and that is what «open» now means.
- The data step reads the archive's answer only from a history row no person wrote: a person's «Archived: …» is not the answer.
- «بانتظار الأرشفة» does not count a hire whose saga runs among the transactions with no source: it is neither.
- A leave a separation withdrew before anyone approved it (`StatusBeforeSeparation = Pending`), and an advance a separation withdrew, are no
  source: neither was approved.
- A resend writes a row in the transaction's history with the person who asked; the transaction's state does not move.
- `EstablishmentHireIntegrationTests.HirePartyCompensate_*` failed here on every run, alone too, and step 1 was committed before it was looked
  into. The branch changes nothing it runs through; the cause is `G3…`'s: the harness gives up after a second of silence. Ten seconds now, no
  assertion changed.

## P2 — what was built, and why so

- `ArchiveLegacyTitles` holds fourteen patterns: the seven forms with a reference, and the first release's seven without one (one commit, before
  2026-10-21, wrote them; the plan names only the medical ones). A bare form gives everything but the source's id.
- The migration is named `20261229000500_ARC081_BackfillSource`; the test runs its constant as the tables' owner under forced row security.
- An index entry of a duplicate names the first item's reference, except where that reference holds an employee's id (the first release's did).
- An old item gets no unit: the archive has none to give at the migration. It is central until the employee's snapshot arrives.
- An adopted separation gets its checklist; no custody event is made up for it.

## P1 — what was built, and why so

- `ArchiveIngestionService.ArchiveSourceAsync` is the one way an event becomes an item; the seven consumers and the disciplinary one call it.
  The class and the unit are found before a number is asked for, so a refusal spends none.
- An employee's unit HR.Core cannot give is thrown as `ArchiveEmployeeUnitUnavailableException`, which the bus retries: `InvalidOperationException`
  would go straight to `_error`.
- The two staging methods carry `[StagesOutboxMessages]` and names no other class uses: the publish scanner reads calls by name.
- `ITransactionArchived` grew by `SourceType` and `SourceId`, optional; the employees' by-ids lookup by `OrgUnitId`, optional.
- `Sec002LookupProtectionTests` lists the fourth field of the lookup (a unit's id beside its name).
- A medical decision published before PLAN-78 names no decision id: its item takes the report's id, which is what PLAN-78 calls the decision's.
- `G3SeparationMidSagaFailureIntegrationTests.PartyFault_*` failed here on every run, alone too: its harness gives up after about a second of
  silence and a cold process is slower. It now waits ten seconds; no assertion changed.

## P0 — what was found

**Preconditions:** all five pass (no running session, PR #88 on `origin/main`, clean tree, ssh answers with the recorded key, the owner
account's token has `repo` and `workflow`). The charger is online. **The disk has 11 GB free: below the 15 GB an image build needs — prune the
build cache before P7.**

**`main`:** the last finished push run (572d9bf9) is green. An older scheduled run failed on `AcHcm31CompetitionTests` 31e: the scenario marks
the last two rows of a list ordered by a random exam number as absent, and by chance the objecting applicant was one of them. A flake of the
test, not of this plan; a rerun answers it. Listed for the report.

**The demo** runs `249986059e37` (a commit of `origin/main`), 43 GB free. Inventory, read-only:
- 365 items: 300 of the seed (all with a class) and 65 approved leaves in `HRContracts/LeaveApprovals`, every title in the known form, none cut,
  no class, employee or source. No other kind, no duplicate title, no title in an unknown form in a consumer's location.
- Transactions: `LeaveAdvance` 62 `Archived` with the archive's answer in the history and a leave behind them, 3 `Completed` with a leave and no
  answer; the seed's made-up rows, one per kind and state; 27 separations `Cancelled`, 1 `Draft`. No row in `HireCaseSagaStates`.
- `hr-contracts-web-transaction-archived_error` holds 3 messages (the three leaves above); no archive `_error` queue holds any.
- HR.Core has 32 units.
- Databases are named `archive_db`, `hr_contracts_db`, `hr_core_db`.

**HR.Contracts:** the five places are as the prompt says. `HireCaseSagaStates` keeps the ended row (`CurrentState = 'Completed'`, `UpdatedAt` the
end). `PublishHireCaseHandler` sets `Completed` by `ExecuteUpdate` with no history row. Readers that take only `Archived`/`Cancelled` as closed:
`HireWizardController.Index`, `HireCaseSupport.GetOpenAppointmentTransactionAsync`, `HireWorkflowRules` (`HasOpenAppointmentTransaction`,
`IsRejectedOrCancelled`), `CardIssuedHireChecklistConsumer`, `EmployeeCreatedConsumer.TryMarkPersonalFileStepAsync`; `ProcessCandidateAccepted`
and `HireCommencementWatcher` already handle `Completed`.

**The images' folder:** `docker/DotnetService.Dockerfile` leaves `/app` to root; the gateway's audit folder is the model of the repair. The
read-only roots of the compose files are not services that run export jobs; `deploy/k8s/base/pod-security/security-context-defaults.yaml` names a
read-only root for the gateway and is a reference text.

**The forms:** whether a post is refused is settled by one HTTP test in P4 — the host (`Iam052PgServiceHost`) needs the unit snapshots, which the
archive gets in P1.

**CI:** the last green PR run (52358976406): `prodlike-identity` 25 min, its stage 21.5. With this class about 40, times 1.5 = 60: the present
limits (stage 66, job 91) stay, by QA-066's rule. `prodlike-final` waits for `prodlike` (83 min), which this plan does not lengthen.

**What a new page must satisfy (PLAN-84):** a link in `_Layout.cshtml` for each `Index` view; no loop that prints a raw enum, no Latin word in a menu
or a page's title, no card id on a page.

## Decisions taken on the way

The departures and their outcomes are in `reports/plan81-final-report.md`.

## Open issues

- Defects seen for later: `AcHcm31CompetitionTests` 31e's flake (above); `Sep063RehireRulesTests.A_rehire_enables_only_the_login_*` failed once
  with four test jobs running (the harness's second of silence again) and passed three times out of three alone — watch it in P7's whole run.
- `HrQuestPdfBootstrap.EnsureInitialized` raises its flag before it sets the licence and the fonts: a second thread that comes between the two makes
  a PDF without them (`ArabicPdfGenerationTests.AssetHandoverPdfService_*` failed once so, beside another PDF class; three runs alone passed).
  The services call it at their start, so no user meets it; not this plan's code. A task of its own.

## Stood still

(none)
