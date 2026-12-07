1. central-a creates a Shift through the gateway (the row exists, psql).
2. Negative: a-supervisory-reader POST /ui/hr-core/Shifts/Create → 403; a-management-approver POST /ui/hr-contracts/Contracts/Create
   → 403. No row is added.