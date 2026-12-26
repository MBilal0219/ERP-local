-- Module 06: undo 028.
ALTER SECURITY POLICY security.TenantPolicy
    DROP FILTER PREDICATE ON dbo.ProductImages,
    DROP BLOCK PREDICATE ON dbo.ProductImages AFTER INSERT,
    DROP BLOCK PREDICATE ON dbo.ProductImages AFTER UPDATE;
