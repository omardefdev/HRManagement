## 06

1. hr_core_db: a seeded employee of BR1's subtree, active, classified law50, not one of the seed's fixed ids, with no open
   transfer (hr_movements_db) and no separation (hr_contracts_db), at random among them: a different one each run.
2. Before: br1-mgr's lookup of him -> 200, br2-mgr's -> 403.
3. a-movements records a transfer BR1 -> BR2 effective today; a-management-approver approves it (another person); a-movements
   executes it.
4. hr_movements_db: the request Executed and its saga Completed (ITransferExecuted); hr_core_db: his unit is BR2's, his old
   employment record closed and a new one open.
5. After: br1-mgr's lookup -> 403, br2-mgr's -> 200.