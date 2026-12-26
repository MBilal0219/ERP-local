-- Module 05: undo 030.
ALTER SECURITY POLICY security.TenantPolicy
    DROP FILTER PREDICATE ON dbo.InventorySettings,
    DROP BLOCK PREDICATE ON dbo.InventorySettings AFTER INSERT,
    DROP BLOCK PREDICATE ON dbo.InventorySettings AFTER UPDATE;
