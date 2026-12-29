# PLAN-81 — final report (ARC-A: an archive that can be trusted and searched)

The plan file `docs/acceptance-plans/PLAN-81-…` was **not in the tree**: the agent prompt
(`docs/acceptance-plans/execution/PLAN-81-AGENT-PROMPT.md`) was the specification.

## For the owner

**What you do now:** nothing to run. After the deploy, three leaves of the demo that HR.Contracts completed and the archive never answered for
are on «بانتظار الأرشفة» (العقود); a click on «إعادة الإرسال إلى الأرشيف» asks the archive again. They were left for you to see.

**The rules as built, for your word:**

| Kind | Class of the records matrix | Kept |
|---|---|---|
| hire, separation, a medical committee's decision, a medical recommendation | `employee-file` | 75 years |
| leave, advance | `administrative-decision` | 30 years |
| disciplinary decision | `investigation-case` | 20 years |
| complaint | `complaint-grievance` | 10 years |

- A medical recommendation is put in the employee's file, with the committee's decision (D-81-1).
- The inventory is one file up to 50,000 rows; above that one ZIP of consecutive files, each with its heading (D-81-2).
- A link of an item to an employee takes two people (D-81-3). The second may be any holder of the archive's role, or the administrator.
- An item with no employee, or whose employee has no known unit, is seen by central users only.
- A confirmation and a job update are still marked «مؤرشف» by hand, because no event archives them. Nobody marks a hire, a separation, a leave
  or an advance by hand any more.

## What was built

- **P1 — one complete item per event.** One method makes the item of all eight kinds: its source as a unique key in its agency, class,
  retention, employee, unit, checklist and custody event. Nothing is acknowledged in silence: HR.Core that cannot answer is retried and then
  parked; a kind with no class is refused with its reason; a second message is answered with the same reference.
- **P2 — the old items.** A migration reads fourteen known forms of title: it sets the source, the employee and the class, and writes a title with
  no id, no complaint's text and no medical word. A duplicate is marked, never merged or deleted.
- **P3 — «مؤرشف» only after the archive.** The five places that said it early stopped. The answer is kept if it comes before the end;
  «بانتظار الأرشفة» lists what waits, and a click asks again.
- **P4 — forms, files, the branch.** The forms for a paper file, a loan, an index entry and a digital file answered 200 and **saved nothing**; they
  save now. A file's size and SHA-256 are the file store's, after the scan. A branch's clerk works in his branch only.
- **P5 — finding.** Search by reference, title and keyword, filters, pages and a total; a picker that searches the server; an item's page with all
  it holds; «ملف الموظف الأرشيفي»; the link by two people.
- **P6 — the inventory export**, in the background with the list's filters and the requester's reach. No service's container could write an export
  file until now; the folder is in every image.
- **P7 — AC-ARC-81a..f** in the group `archive` of `prodlike-identity`; two read-only reviews and their fixes.

**What the two reviews changed.** The independent review found no false «مؤرشف», no silent archive and no reach beyond a branch. Fixed, each with
a test: «this employee has no unit» was kept as a final answer, so an employee given a unit later stayed out of his branch's archive; a reason
longer than 256 characters on a hold, a disposal or its cancel answered 500; a filter value the page cannot read was passed over in silence. The
reference check of AC-ARC-81 found no wrong path, field or text.

## Where this prompt departed, with the outcome

- The plan file absent: the prompt was the spec. Five places said «مؤرشف» early, not one: all stopped.
- A duplicate is answered again. The reference is unique in its agency. The unit comes from the archive's own snapshots, and from HR.Core for an
  employee it does not know yet.
- A separation's old item is adopted when its event or a resend arrives. The pending report is a page with a button; no tool replays `_error`.
- «مؤرشف» stays a button for a confirmation and a job update. The twelve forms no longer bind entities.
- A file's checksum comes from the store; checking it again later stays ARC-C's.
- A branch archive clerk (`a-archive-br1`) was added to the acceptance personas. «Another agency» is proved from inside agency A.
- The five hundred items are the seed's own. No baseline report; no evidence committed.
- **On the way:** the first release's titles without a reference were added to the seven known forms (fourteen patterns in all).

## Verified before the push

- On one local production-like stack: **AC-ARC-81a..f**, 37d, 63h and 79c passed. 81f passed at its second run: the first failed on the test's own
  queue counter, not on the product. No product change came out of the stack.
- On the release branch: the Release build with no warning; the unit suite whole, 8,951 of 8,951; the architecture project, 483 of 483; 228
  integration tests on PostgreSQL and RabbitMQ containers; the format check; gitleaks, actionlint, the forbidden and the non-production checks; and
  three steps as CI runs them (the locked restore, the vulnerability scan, the MassTransit in-memory tests).
- The unit suite's first Release run was lost: its host crashed in the .NET runtime itself (a segmentation fault in `libcoreclr`, no test failed)
  after 3,334 tests, under a load of 16. It was run again whole, alone. PLAN-80 met the same crash.

## Older tests adapted

By the source instead of the title: 37d, 79c, the INT-037, LVA, DFD and ER-076 archive tests. «مؤرشف» only after the reply: the SEP-060 and
SEP-063 tests, and 63h now ends with the archive's own reference. A finished hire counts as closed: the hire tests of FUN-001, FUN-029 and
IDA-077. Two harness tests that gave up after a second of silence wait ten (`G3SeparationMidSagaFailure…`, `EstablishmentHire…`); no assertion
was changed.

## Defects seen for later plans

- A hire's transaction can be moved to `Completed` by hand, without its saga.
- HR.Core's demo seeder fails at every start on the demo: it does not find its first employee by the national number and inserts it again
  (a duplicate key), so what follows it, the counters' reseeding, is not reached. Why the number is not found has not been read.
- Nobody deletes an expired export's file (ARC-D). A retention does not start at its event, and a hold is not checked by an edit or a delete
  (ARC-B). A stored file is not checked again (ARC-C).
- An upload needs the role `file-storage` (SEC-003): an archive clerk without it cannot attach a file himself.
- The exports of HR.Contracts, HR.Core, Payroll and Compliance could not write their file in a container until now, and were never proved on a
  stack.
- Two tests fail by chance: `AcHcm31CompetitionTests` 31e, and two PDF classes that start side by side (`HrQuestPdfBootstrap` raises its flag
  before the licence and the fonts are set).

## For the plans after

- **PLAN-82:** a transaction made by an import must not say `Archived` without the archive's reference; `KeepArchiveAnswer` and
  `ArchiveWhenAnswered` are the only way.
- **PLAN-85:** the archive's list, filter and picker are a model for a server-side picker of another module's records.
- **PLAN-86:** the item list has search, pages, a total and a stable order; the standard can start from it.
- **PLAN-83:** the deferred items of `reports/wave2a-deferred.md` § PLAN-81.
- **ARC-B:** the class and the years are on every item; the retention's start and the hold's checks are what is missing.

## Time

Started 2026-12-28 20:49 UTC; ready to push 2026-12-29 01:55 UTC, about five hours. Nothing stood still and nobody was asked anything; the long
stretches were the migrator's image (22 minutes), the stack's identity sync (15) and the unit suite (10 minutes each time). What comes after the
push (the server, CI, the merge) is in the closing reply.
