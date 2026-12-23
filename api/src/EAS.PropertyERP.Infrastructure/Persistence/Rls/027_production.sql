-- Module 09: production orders, their materials, issues and scrap join the RLS policy.
ALTER SECURITY POLICY security.TenantPolicy
    ADD FILTER PREDICATE security.fn_tenant_access(TenantId) ON dbo.ProductionOrders,
    ADD BLOCK  PREDICATE security.fn_tenant_access(TenantId) ON dbo.ProductionOrders AFTER INSERT,
    ADD BLOCK  PREDICATE security.fn_tenant_access(TenantId) ON dbo.ProductionOrders AFTER UPDATE;
ALTER SECURITY POLICY security.TenantPolicy
    ADD FILTER PREDICATE security.fn_tenant_access(TenantId) ON dbo.ProductionMaterials,
    ADD BLOCK  PREDICATE security.fn_tenant_access(TenantId) ON dbo.ProductionMaterials AFTER INSERT,
    ADD BLOCK  PREDICATE security.fn_tenant_access(TenantId) ON dbo.ProductionMaterials AFTER UPDATE;
ALTER SECURITY POLICY security.TenantPolicy
    ADD FILTER PREDICATE security.fn_tenant_access(TenantId) ON dbo.ProductionIssues,
    ADD BLOCK  PREDICATE security.fn_tenant_access(TenantId) ON dbo.ProductionIssues AFTER INSERT,
    ADD BLOCK  PREDICATE security.fn_tenant_access(TenantId) ON dbo.ProductionIssues AFTER UPDATE;
ALTER SECURITY POLICY security.TenantPolicy
    ADD FILTER PREDICATE security.fn_tenant_access(TenantId) ON dbo.ProductionScrap,
    ADD BLOCK  PREDICATE security.fn_tenant_access(TenantId) ON dbo.ProductionScrap AFTER INSERT,
    ADD BLOCK  PREDICATE security.fn_tenant_access(TenantId) ON dbo.ProductionScrap AFTER UPDATE;
