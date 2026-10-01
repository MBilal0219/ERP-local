-- M04: add the tenant-owned property tables to the RLS policy created by 001.
ALTER SECURITY POLICY security.TenantPolicy
    ADD FILTER PREDICATE security.fn_tenant_access(TenantId) ON dbo.Plazas,
    ADD BLOCK  PREDICATE security.fn_tenant_access(TenantId) ON dbo.Plazas AFTER INSERT,
    ADD BLOCK  PREDICATE security.fn_tenant_access(TenantId) ON dbo.Plazas AFTER UPDATE,
    ADD FILTER PREDICATE security.fn_tenant_access(TenantId) ON dbo.Units,
    ADD BLOCK  PREDICATE security.fn_tenant_access(TenantId) ON dbo.Units AFTER INSERT,
    ADD BLOCK  PREDICATE security.fn_tenant_access(TenantId) ON dbo.Units AFTER UPDATE;
