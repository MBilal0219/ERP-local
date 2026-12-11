-- Module 06: product tables join the RLS policy.
ALTER SECURITY POLICY security.TenantPolicy
    ADD FILTER PREDICATE security.fn_tenant_access(TenantId) ON dbo.ProductCategories,
    ADD BLOCK  PREDICATE security.fn_tenant_access(TenantId) ON dbo.ProductCategories AFTER INSERT,
    ADD BLOCK  PREDICATE security.fn_tenant_access(TenantId) ON dbo.ProductCategories AFTER UPDATE;
ALTER SECURITY POLICY security.TenantPolicy
    ADD FILTER PREDICATE security.fn_tenant_access(TenantId) ON dbo.ProductFamilies,
    ADD BLOCK  PREDICATE security.fn_tenant_access(TenantId) ON dbo.ProductFamilies AFTER INSERT,
    ADD BLOCK  PREDICATE security.fn_tenant_access(TenantId) ON dbo.ProductFamilies AFTER UPDATE;
ALTER SECURITY POLICY security.TenantPolicy
    ADD FILTER PREDICATE security.fn_tenant_access(TenantId) ON dbo.Products,
    ADD BLOCK  PREDICATE security.fn_tenant_access(TenantId) ON dbo.Products AFTER INSERT,
    ADD BLOCK  PREDICATE security.fn_tenant_access(TenantId) ON dbo.Products AFTER UPDATE;
ALTER SECURITY POLICY security.TenantPolicy
    ADD FILTER PREDICATE security.fn_tenant_access(TenantId) ON dbo.ProductAttributes,
    ADD BLOCK  PREDICATE security.fn_tenant_access(TenantId) ON dbo.ProductAttributes AFTER INSERT,
    ADD BLOCK  PREDICATE security.fn_tenant_access(TenantId) ON dbo.ProductAttributes AFTER UPDATE;
ALTER SECURITY POLICY security.TenantPolicy
    ADD FILTER PREDICATE security.fn_tenant_access(TenantId) ON dbo.ProductBranches,
    ADD BLOCK  PREDICATE security.fn_tenant_access(TenantId) ON dbo.ProductBranches AFTER INSERT,
    ADD BLOCK  PREDICATE security.fn_tenant_access(TenantId) ON dbo.ProductBranches AFTER UPDATE;
ALTER SECURITY POLICY security.TenantPolicy
    ADD FILTER PREDICATE security.fn_tenant_access(TenantId) ON dbo.ProductUnits,
    ADD BLOCK  PREDICATE security.fn_tenant_access(TenantId) ON dbo.ProductUnits AFTER INSERT,
    ADD BLOCK  PREDICATE security.fn_tenant_access(TenantId) ON dbo.ProductUnits AFTER UPDATE;
ALTER SECURITY POLICY security.TenantPolicy
    ADD FILTER PREDICATE security.fn_tenant_access(TenantId) ON dbo.ProductUnitPrices,
    ADD BLOCK  PREDICATE security.fn_tenant_access(TenantId) ON dbo.ProductUnitPrices AFTER INSERT,
    ADD BLOCK  PREDICATE security.fn_tenant_access(TenantId) ON dbo.ProductUnitPrices AFTER UPDATE;
