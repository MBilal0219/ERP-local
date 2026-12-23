-- Module 06: product pictures join the RLS policy.
ALTER SECURITY POLICY security.TenantPolicy
    ADD FILTER PREDICATE security.fn_tenant_access(TenantId) ON dbo.ProductImages,
    ADD BLOCK  PREDICATE security.fn_tenant_access(TenantId) ON dbo.ProductImages AFTER INSERT,
    ADD BLOCK  PREDICATE security.fn_tenant_access(TenantId) ON dbo.ProductImages AFTER UPDATE;
