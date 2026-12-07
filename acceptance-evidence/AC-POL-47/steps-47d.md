1. Negative: a rollback draft with no reason -> 400.
2. central-a creates a rollback draft to v2 with a reason; central-a cannot publish it (403); a-management-approver publishes it.
3. The new version's rules print equals v2's; the publication is Rollback, RolledBackFromVersionId = v2, maker central-a, checker the approver; it is the effective version.