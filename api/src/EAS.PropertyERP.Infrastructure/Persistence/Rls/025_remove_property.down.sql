ALTER SECURITY POLICY security.TenantPolicy
    ADD FILTER PREDICATE security.fn_tenant_access(TenantId) ON dbo.UserPlazaAccess,
    ADD BLOCK  PREDICATE security.fn_tenant_access(TenantId) ON dbo.UserPlazaAccess AFTER INSERT,
    ADD BLOCK  PREDICATE security.fn_tenant_access(TenantId) ON dbo.UserPlazaAccess AFTER UPDATE;
