-- Store users join the RLS policy.
ALTER SECURITY POLICY security.TenantPolicy
    ADD FILTER PREDICATE security.fn_tenant_access(TenantId) ON dbo.StoreUsers,
    ADD BLOCK  PREDICATE security.fn_tenant_access(TenantId) ON dbo.StoreUsers AFTER INSERT,
    ADD BLOCK  PREDICATE security.fn_tenant_access(TenantId) ON dbo.StoreUsers AFTER UPDATE;
