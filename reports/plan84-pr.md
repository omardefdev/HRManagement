## PLAN-84 — what stopped the manual test (UX-B)

- **One vocabulary for the grade.** The demo's codes `G1`..`G10` join the reference at every Demo start; nothing that exists is edited.
  A refusal names the code and says where it is added. The position's form shows the grade's name, or what is wrong with it, before any
  post. A new pay grade's code (or a changed one) must be in HR.Core's reference, checked at the submission and at the decision;
  could not ask → refused.
- **The unit picker follows the branch.** `org-units?under=` (a scope key) and one contract for a dependent picker.
- **A link to every page.** 17 menu links, 2 portal cards, 3 «عرض الكل» links on the employee's page, 6 direct entries in the gateway's
  list for roles from outside a door; `NavigationReachabilityTests` refuses a page with no link. Owner's word (2026-12-28): the e-learning
  page is opened to the employee at the gateway; the authority is not offered the catalogue's list.
- **The English that was left.** 4 drop-downs, 4 menu texts, 2 titles, 8 card ids; three new rules in the text guard.
- **AC-UX-84a..d** in a group of its own (`reach`) of `prodlike-identity`. No migration.

Report: `reports/plan84-final-report.md`. Rollback: `docs/OPS_VPS_SINGLE_HOST.md` (PLAN-84 section).

🤖 Generated with [Claude Code](https://claude.com/claude-code)
