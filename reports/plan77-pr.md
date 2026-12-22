## PLAN-77 (IDA-C): the card's journey — one way to issue with its message, one active card, every step from the page, a hire without a card

Closes G-IDA-03, G-IDA-04 and G-IDA-11 of `docs/FUN_005_IDENTITY_ASSETS_IT_GAP_STUDY.md`. The plan file was not in the repository; the
prompt `docs/acceptance-plans/execution/PLAN-77-AGENT-PROMPT.md` is the specification. Report: `reports/plan77-final-report.md`.

**One door.** `CardIssuanceService.IssueFromRequestAsync` is the only place a card is made: an approved, linked, uncancelled, unprocessed
request; a design the card office chooses on the request's page; an employee HR.Core says is in service (new route
`GET api/internal/employees/{id}/status`, svc-idcard alone, `hr-core.lookup`); no active card unless the request replaces it. The serial
from HR.Core's code service, the expiry from the design (60 months for a design with none), the replaced card revoked first, the request
Processed, its checklist, and `ICardIssued` — one transaction. `IssuedCards/Create` is gone. The hire's identity item completes from the
message.

**One active card, in the database.** Migration `IDA077_CardUniqueness`: a data step (an employee's newest active card stays, the others
revoked with their reason; every card gets an expiry; FORCE lifted and restored), then a partial unique index (one active card per
employee in an agency) and the serial's unique index.

**Every step from the page.** Printing; delivery to the holder or a proxy with a receipt; loss with its reason; a replacement request;
revocation with a reason and `ICardRevoked` (new, a code only); the urgent report (4 h) and its revocation, listed on the home page with
«تجاوز المهلة»; expiry by `CardExpiryJob` (daily, per agency) and a button; a request cancelled only with its reason.

**A hire without a card.** `HireWizard/CompleteIdentityStep`: a management approver, with evidence and a reason.

**Tests.** `AcIda77CardJourneyTests` a–f (prodLike main, required; fixture `AC-IDA-77-report-aged`); `AcIda77VpsChecks` (read-only);
unit `Ida077*`; PostgreSQL `Ida077CardUniquenessPostgresTests` as `idcard_app` under FORCE with the real bus outbox. Older classes that
issued a card for an invented id or through the removed page now hire their employee and process the request with a chosen design. The
prodlike job's limits +15 (QA-066).

**Demo.** Deployed inside CI's wait; the migration's revoked duplicates and the hires stuck on the identity item are listed for the owner
outside the repository (the session's reply); nothing on the demo is completed, revoked or issued by hand.

🤖 Generated with [Claude Code](https://claude.com/claude-code)
