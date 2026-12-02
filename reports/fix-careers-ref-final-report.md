# FIX-CAREERS-REF — final report

Prompt: `docs/acceptance-plans/execution/FIX-CAREERS-REF-AGENT-PROMPT.md`. Branch `fix/careers-reference-number`, PR #62
(https://github.com/omardefdev/HRManagement/pull/62). Record of every step: `reports/fix-careers-ref-progress.md`.

## The cause, with its evidence

HR.Core hands the candidate's reference number to the confirmation page, and every refusal of the portal to the page it lands on,
through its MVC flash cookie `.AspNetCore.Mvc.CookieTempDataProvider`. The gateway's cookie filter
(`GatewayUpstreamCookieForwarding.BuildUpstreamCookieHeader`) forwarded that cookie on the staff routes only (PLAN-42, `4cb066f8`)
and dropped it on the careers route (`careers-public`, `/careers/{**catch-all}`).

Reproduced on a lab stack before the fix (F0), through the gateway with a cookie jar, values never printed:

| Step | What was seen |
|------|---------------|
| `POST /careers/apply` (the seeded posting) | `302 /careers/submitted`, `Set-Cookie: .AspNetCore.Mvc.CookieTempDataProvider=…; path=/careers; samesite=lax; httponly` — written, reaches the browser, path base `/careers` |
| `GET /careers/submitted` | the browser sends the antiforgery cookie and the flash cookie; the badge holds 0 characters |
| What HR.Core receives | HR.Core refuses direct calls (gateway proof), so `main`'s own built filter was run on those names: careers route → the antiforgery cookie only; a staff route → both |
| A duplicate apply; an unknown posting | `302` with a new flash cookie each; no refusal on either landing page (no alert at all) |
| The demo, read only | an unknown posting's refusal not shown; a direct visit to `/careers/submitted` shows the empty badge |

None of the stop conditions held: the cookie is written, its `Set-Cookie` reaches the browser, and the path base is `/careers`.

## The fix

- **Gateway:** the flash cookie's exact name passes on every route, the careers route included, beside the antiforgery cookies and
  (careers only) `careers_session`. Every other cookie is still dropped (near-names included), and the careers route still carries
  no `Authorization`. The staff routes forward exactly what they did. The cookie is HR.Core's own: scoped to `/careers` by HR.Core's
  path base there, protected by HR.Core's keys, with no identity in it. No staff service or the gateway writes a flash cookie at `/`,
  so none can reach `/careers`.
- **Confirmation page** (one page for both apply paths): the badge shows the number, once (reading it ends the cookie), with «يظهر هذا
  الرقم مرة واحدة فقط، فدوّنه أو احفظه الآن». With no number — a reload, an expired cookie, a direct visit — no empty badge but
  «لا يوجد رقم مرجعي لعرضه»: the number is shown once and not kept, the agency's recruitment office can help, and only when
  `Notifications:Candidate:Provider` is not `None` a consenting candidate is told a message carrying the number will come. Both
  applies redirect with no route value: the number is in no URL, no log, no evidence name.
- **Competition page:** it printed `TempData["Error"]` itself and its layout printed it too; once the flash crossed, a refusal would
  have shown twice. The view's copy is removed.
- Documents: ADR S2S-042 and `CandidatePortalController`'s comment no longer say the flash stays dropped on the careers route;
  `docs/OPS_VPS_SINGLE_HOST.md` has the change, the backup, the rollback and the provider note.

## The tests that changed, and why

| Test | Why |
|------|-----|
| `GatewayUpstreamCookieForwardingTests` | The pinned «careers route drops every other cookie» test lost the flash's exact name (it now crosses) and gained its near-names; new tests: the careers route keeps the three names; the staff routes forward what they did; the transform carries the flash to HR.Core with no `Authorization` from a signed-in staff browser or a client Bearer |
| `FixCareersRefConfirmationPageTests`, `Hcm031IntakeTests` | Both applies hand the number through the flash only, never the URL; the page's promise follows the provider (None, empty, unknown → none; FileDrop, Smtp+Sms → promised) |
| `Ux067PortalRoutingTests` (HR.Core in process) | The page renders the number from a flash cookie as the gateway filter forwards it, and ends it (`path=/careers`); without one, no badge and the message; a refusal in the flash is shown once |
| `AcHcm30CandidateExperienceTests` (30a) | The number is read from the confirmation page, then checked against the citizen row, and used for the later steps; a reload shows no number and says so; a duplicate apply shows «تم تقديم طلب سابق لنفس الوظيفة بهذا الرقم الوطني.» on the posting page, nothing saved. The class's TempData note changed |
| `AcHcm31CompetitionTests` (31a) | A public competition apply shows its number the same way; a duplicate apply and an apply on the closed seeded competition show their refusals once on their own pages; national ids masked in the evidence; a 429 from the portal's window retried |
| `RecruitmentToHireJourneyE2ETests` (both journeys) | The number comes from the page and only is checked against the database; the portal sign-in uses the page's number |
| `AcCareersRefVpsChecks` (new, server) | On the demo, an apply to an unknown posting (refused before any write) shows «الإعلان غير متاح للتقديم» on `/careers` once; `/careers/submitted` without a number says so and follows the provider; nothing is created |

Results: unit suite 7,493/7,493; architecture 444/444 (the interface text guard among them); Testcontainers 344 + 1 skipped; local CI
steps 87 passed, 0 failed, 5 not run and named; lab stack AC-HCM-30 9/9, AC-HCM-31 2/2, AC-HCM-22 5/5, the lab journey 1/1; prod-like
stack the journey 1/1 and AC-UX-67d 1/1. One independent review (a fresh subagent) found nothing blocking; its smaller points were
taken (listed in the progress file).

## The demo, before and after

| | Before (`8e022f910a36`) | After (`b48068776b84`) |
|---|---|---|
| An unknown posting's apply | `302 /careers/index`, no message | `302 /careers/index`, «الإعلان غير متاح للتقديم» once; gone on the next visit |
| `/careers/submitted`, no number | an empty badge | no badge; «لا يوجد رقم مرجعي لعرضه» and what to do; no message promised (provider None) |
| `AC_CAREERS_REF_vps_…` | failed (the message missing) | passed; 53 citizen applications before and after, none with the visitor's id |

Deployed from GHCR (build run 46176211001, 17/17 images), first attempt, no migration; backup
`/opt/hrm/backups/pre-fix-careers-ref-20261128T183149Z` verified; smoke 50/0/1 (the known client-side port probe);
`AC_OPS_36a`..`k` (36j excepted) and the UX-67 portal check 11/11 (two rerun alone after this machine's network flickers).
Rollback: `scripts/vps/deploy.ps1 -Rollback` restores `8e022f910a36` at any time (a cookie filter and a view, no data). No
application was created on the demo; the demo was never left down.

## The notification gap — for the owner's decision

`Notifications:Candidate:Provider` is `None` in `HR.Core.Web/appsettings.json`; the acceptance stacks set `FileDrop`; Production and
the demo set nothing (`Notifications__Candidate__Provider` is empty in the demo's `hr-core-web`). So on the demo the «تم استلام الطلب»
message (`APP_RECEIVED`, which carries the number) and the portal's one-time code stay pending in `CandidateNotificationDispatcher`
until they expire. `/careers/track` (the number and the national id) works; `/careers/my` signs nobody in. The confirmation page now
says so honestly (no promise of a message under `None`). A real provider (`Smtp+Sms`) needs the owner's decision and the SMTP and SMS
gateway credentials, given only as environment variables (`Notifications__Candidate__Smtp__*`, `Notifications__Candidate__Sms__*`).
Nothing was configured here.

## The timing

| Stretch | Duration |
|---------|----------|
| F0: lab stack (no build), reproduction, demo read | 15:26Z → 15:49Z (stack 905 s) |
| F1: fix and tests; Debug and Release builds 484 s each; unit suite 653 s; format 310 s | → 16:19Z |
| F2: images 65 s + 170 s (+ one Docker Hub timeout) + 191 s; lab stack 934 s; prod-like stack 903 s; the classes ≈ 10 min; review 15 min alongside | → 17:24Z |
| F3: Testcontainers 933 s; local CI steps 46 min; pre-push 73 s; push and PR | → 18:28Z |
| F4: GHCR build 9 min 57 s; deploy 11 min 48 s; server checks ≈ 35 min with reruns; smoke 57 s | 18:30Z → 19:26Z, then 20:19Z–20:22Z on 2026-12-02 |
| Stood still | ≈ 4 days 0 h 46 min (2026-11-28 19:26Z → 2026-12-02 20:12Z): the session's process ended mid-wait and the machine rebooted on 2026-11-30 |
| PR #62's first CI run (`b4806877`) | all green but the prodlike stage (45 min 23 s): AC-WF-46j, «تعذّر الوصول إلى محرك الاعتماد» from idcard-web in the s2s42 overlay, a path this change does not touch; its rerun on 2026-12-02 could not start (the images artifact had expired) |

The CI run on the final head and the merge are recorded in the merge note (`docs/fix-careers-ref-merge-note`).
