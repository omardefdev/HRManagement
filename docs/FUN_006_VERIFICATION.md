# FUN-006 — تحقق الإغلاق

| تحقق | دليل |
|---|---|
| ADR + matrix | `ADR-FUN-006-*.md`, `fun-archive/journey-matrix.json`, `FUN_006_JOURNEY_MATRIX.md` |
| hold + approved disposal + custody/hash | ArchiveRetentionRules, ArchiveItemsController, CustodyEvent |
| org dims + rebuild/freshness | AnalyticsEvent.OrgUnitId, ReadModels.Rebuild, AnalyticsProjectionRules |
| branch ≠ national + ExportJob | WorkforcePlanningController, Analytics/Archive ExportJob |
| Tests | `Fun006*` |
| UAT | `FUN_006_UAT_PACK.md` Template (لم توقَّع بعد؛ D-V1-2) |
| Backlog | FUN-006 Blocked في `04-P3` (PLAN-65) |

**الحالة:** Blocked — لا دليل حي (PLAN-65، D-V1-1): لا AC حي للأرشيف والتحليلات والتقارير (`AC-13` يثبت الترقيم وحده)، وحزمة UAT قالب لم يوقَّع. كانت: Done.
