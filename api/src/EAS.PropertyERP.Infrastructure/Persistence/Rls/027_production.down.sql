-- Module 09: undo 027.
ALTER SECURITY POLICY security.TenantPolicy
    DROP FILTER PREDICATE ON dbo.ProductionOrders,
    DROP BLOCK PREDICATE ON dbo.ProductionOrders AFTER INSERT,
    DROP BLOCK PREDICATE ON dbo.ProductionOrders AFTER UPDATE;
ALTER SECURITY POLICY security.TenantPolicy
    DROP FILTER PREDICATE ON dbo.ProductionMaterials,
    DROP BLOCK PREDICATE ON dbo.ProductionMaterials AFTER INSERT,
    DROP BLOCK PREDICATE ON dbo.ProductionMaterials AFTER UPDATE;
ALTER SECURITY POLICY security.TenantPolicy
    DROP FILTER PREDICATE ON dbo.ProductionIssues,
    DROP BLOCK PREDICATE ON dbo.ProductionIssues AFTER INSERT,
    DROP BLOCK PREDICATE ON dbo.ProductionIssues AFTER UPDATE;
ALTER SECURITY POLICY security.TenantPolicy
    DROP FILTER PREDICATE ON dbo.ProductionScrap,
    DROP BLOCK PREDICATE ON dbo.ProductionScrap AFTER INSERT,
    DROP BLOCK PREDICATE ON dbo.ProductionScrap AFTER UPDATE;
