# Wave 2A — steps deferred to the wave's end (PLAN-83)

Each plan of wave 2A runs in the build-phase form (owner, 2026-12-17): what that form skips and must still happen once is listed here,
one section per plan, for PLAN-83 to do once for the wave.

## PLAN-75 — a governed disciplinary decision (ER-A)

1. **The older server checks** (PLAN-36..74) and **the picture's baseline and comparison** after PLAN-75's deploy: not run since
   PLAN-73's deploy (PLAN-74 ran them on 2026-12-19; PLAN-75 ran only its own four checks, `AcEr75VpsChecks.cs`, and the smoke).
   `AcWf46VpsChecks.cs`' warning check changed meaning (a decision with no closed inquiry is refused, nothing written) and
   `AcWf43VpsChecks.cs` lists the two new distinct-approver codes: both run then for the first time.
2. **`docs/HCM_006_EMPLOYEE_RELATIONS.md`**: the disciplinary flow as built (inquiry, chains by penalty, notification, window,
   finality, appeal), its states and the two roles.
3. **`docs/SOD_MATRIX.md`**: the creator, the submitter and the investigator never approve; nobody who took part decides the
   appeal; the investigator and the final authority as roles; the dismissal's legal review (hr-admin until a legal officer's role).
4. **FUN-004's documents**: the journey (an inquiry before a decision, the notification, the appeal), the exception paths (late
   appeal, refusal to receive with two witnesses, a participant refused, an expedited execution), the verification and the UAT pack
   (U5 and U6 describe the old appeal flag).
5. **The evidence lines of the cards FUN-004, HCM-006 and WF-001** (`docs/completion-backlog/`), naming AC-ER-75 and the PR's run.
6. **`docs/EVENT_PUBLISHER_INVENTORY.md` consumers**: `IDisciplinaryAppealDecided` has no consumer until PLAN-76; its row and
   `docs/rel-compat/event-schema-inventory.json` (consumers: none) to be completed when PLAN-76 consumes it.
7. **Owner setup (PLAN-82)**: give `er-investigator` and `er-decision-authority` to people in every agency, each investigator with
   his `employee_id`; a request whose step has no holder waits in the inbox (no service knows who holds a role).
8. **The decisions approved before PLAN-75** on the demo (listed for the owner in PLAN-75's after-push notes): decided by the owner;
   nothing was reopened or changed.
