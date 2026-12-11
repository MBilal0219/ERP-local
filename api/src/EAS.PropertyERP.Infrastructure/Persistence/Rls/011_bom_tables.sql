-- Module 06 step 3: bill of materials tables join the RLS policy.
ALTER SECURITY POLICY security.TenantPolicy
    ADD FILTER PREDICATE security.fn_tenant_access(TenantId) ON dbo.ProductBoms,
    ADD BLOCK  PREDICATE security.fn_tenant_access(TenantId) ON dbo.ProductBoms AFTER INSERT,
    ADD BLOCK  PREDICATE security.fn_tenant_access(TenantId) ON dbo.ProductBoms AFTER UPDATE;
ALTER SECURITY POLICY security.TenantPolicy
    ADD FILTER PREDICATE security.fn_tenant_access(TenantId) ON dbo.ProductBomLines,
    ADD BLOCK  PREDICATE security.fn_tenant_access(TenantId) ON dbo.ProductBomLines AFTER INSERT,
    ADD BLOCK  PREDICATE security.fn_tenant_access(TenantId) ON dbo.ProductBomLines AFTER UPDATE;
ALTER SECURITY POLICY security.TenantPolicy
    ADD FILTER PREDICATE security.fn_tenant_access(TenantId) ON dbo.ProductBomLabour,
    ADD BLOCK  PREDICATE security.fn_tenant_access(TenantId) ON dbo.ProductBomLabour AFTER INSERT,
    ADD BLOCK  PREDICATE security.fn_tenant_access(TenantId) ON dbo.ProductBomLabour AFTER UPDATE;
ALTER SECURITY POLICY security.TenantPolicy
    ADD FILTER PREDICATE security.fn_tenant_access(TenantId) ON dbo.ProductBomOverheads,
    ADD BLOCK  PREDICATE security.fn_tenant_access(TenantId) ON dbo.ProductBomOverheads AFTER INSERT,
    ADD BLOCK  PREDICATE security.fn_tenant_access(TenantId) ON dbo.ProductBomOverheads AFTER UPDATE;
