1. Open the inventory create form as the Agency A logistics maker.
2. Submit valid business fields plus forged Id, TenantId, CreatedAt (five years ago) and ApprovedBy fields -> 302.
3. admin_db.InventoryItems: the row has a server-generated Id (not the forged one), agency A's tenant (not the forged one), a
   CreatedAt of this run (not five years ago) and the maker as CreatedBy; the table has no ApprovedBy column.
4. Search for the same unique row as Agency B and prove tenant isolation hides it.