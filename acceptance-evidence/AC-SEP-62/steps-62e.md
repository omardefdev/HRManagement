1. Fixture: a copy with a privileged asset in its custody (Assets/CreateLegacy, handed over, approved through both steps) and a
   device (UserDevices/Create, a-it).
2. Its separation executed → the record Completed on its date (D-SEP-5); the clearance Open with two items (the asset, the
   device); the asset still InUse with its assignment open; the device still assigned; AssetsReturned and ItAccessRevoked open
   («بنود مفتوحة: 1»).
3. a-contracts-checker: the record's page shows «براءة الذمة» with no action on it; a POST to a guessed close path is refused.
4. a-logistics-maker's return without evidence → refused («دليل»), the item still open; with evidence → the item Closed.
5. a-it's ReturnFromLeaver with its reference → the device detached, its item Closed.
6. → the clearance Closed; AssetsReturned and ItAccessRevoked completed; HR.Contracts' outbox wrote the status change.