1. br1-mgr orders supplies for RIF; a-logistics-checker (central) approves; br1-mgr fulfils it and records the receipt; br1-mgr
   records a maintenance of the RIF custody asset (AcceptanceAssetBr1).
2. br2-mgr orders supplies for ALEP.
3. Positive: br1-mgr's supply order, receipt and maintenance lists show RIF's records; br2-mgr's order list shows ALEP's.
4. Negative: his supply order list does not show the ALEP order; the ALEP order's details, edit (GET and POST), add line, cancel,
   fulfil and the receipt form for it → 404; an order in ALEP's unit → 404; an inventory item and a vendor → 403 (D-52-3).
5. The ALEP order's row, its lines and receipts, and the rows a refused write would add are read before and after: identical.