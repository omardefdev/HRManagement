# FUN-005 — تحقق الإغلاق

| تحقق | دليل |
|---|---|
| ADR + matrix | `ADR-FUN-005-*.md`, `fun-identity/journey-matrix.json`, `FUN_005_JOURNEY_MATRIX.md` |
| delivery proof + party revoke + lost/renew | IssuedCardsController, SeparationPartyAckConsumer, CardIssuanceWorkflow |
| single open holder + lost | AssetAssignmentRules, filtered unique index, MarkLost |
| provision fail/retry + device detach | ProvisioningStatus, RetryProvision, SeparationCompletedConsumer |
| Tests | `Fun005*` |
| UAT | `FUN_005_UAT_PACK.md` Template (لم توقَّع بعد؛ D-V1-2) |
| Backlog | FUN-005 Blocked في `04-P3` (PLAN-65) |

**الحالة:** Blocked — لا دليل حي (PLAN-65، D-V1-1): `AC-WF-45` و`AC-33` (العهدة والفقد) و`AC-SEP-62` (قطع الوصول) تثبت أجزاء؛ دورة الهوية وتقنية المعلومات كاملة بلا AC حي، وحزمة UAT قالب لم يوقَّع. كانت: Done.

## Auth.Directory Retry (ضيق)

إعادة محاولة حساب الدليل للمستخدم تتم عبر `AuthUsersController.SyncFromKeycloak` القائم — لا إعادة بناء IAM-004. تذاكر IT تستخدم `RetryProvision` لمسار `IDirectoryEntrySyncService`.
